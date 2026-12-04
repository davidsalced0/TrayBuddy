# Phase 0 — Hook spike

Goal: record the **real** sequence of hook events for every situation the tray app must show, so the state machine (PLAN.md §2) is built on facts, and the recordings become test fixtures.

## How to run

```powershell
# 1. Register the logging hook for sessions started in this repo folder
./tools/spike/install-spike-hooks.ps1          # add -Scope User to log sessions in any folder

# 2. Open a NEW Windows Terminal tab here and start `claude`, then go through the scenarios below.
#    Tip: run /clear between scenarios (that starts a new session_id) so each scenario is its own block.

# 3. Look at the result
./tools/spike/summarize-events.ps1             # all sessions
./tools/spike/summarize-events.ps1 -Last 1     # just the latest session
./tools/spike/summarize-events.ps1 -Fields     # payload fields per event type

# 4. When done
./tools/spike/install-spike-hooks.ps1 -Uninstall
```

The raw log is `%LOCALAPPDATA%\ClaudeTray\spike\hooks.events.jsonl`. It contains your prompts and truncated tool output, so it stays out of the repo. Hook errors (if any) go to `hooks.errors.log` in the same folder.

Each hook adds about 1 s of PowerShell startup time to the session it logs. That's expected for the spike; the real hook will be a ~20 ms native exe.

## Scenarios

Use a throwaway prompt for each, e.g. in this repo. ✅ = already recorded.

| # | Scenario | How | What we want to learn |
|---|---|---|---|
| 1 | ✅ Simple turn with a tool | `claude -p` headless | Base sequence |
| 2 | Plain answer, no tools | "What is 2+2?" | Is `Stop` the only end signal? |
| 3 | **Permission → allow** | Ask for something not allowed yet, e.g. "create a file test.txt with hello" in default mode, then press *Yes* | Order of `PreToolUse` / `PermissionRequest` / `Notification(permission_prompt)` / `PostToolUse`; time to notification |
| 4 | **Permission → deny** | Same, press *No* | What follows a denial: `PermissionDenied`? `Stop`? |
| 5 | **Permission → wait** | Same, wait 2 min before answering | Do we get repeated notifications? |
| 6 | **Claude asks a question** | "Ask me with the AskUserQuestion tool which color I prefer, then say it back" | Does it show as `PreToolUse(AskUserQuestion)`, `Notification(elicitation_dialog)`, or both? |
| 7 | **Interrupt with Esc** while a tool runs | "Run `Start-Sleep 30` in PowerShell", press Esc during it | Confirm no `Stop`; anything else we can use? |
| 8 | **Interrupt with Esc** while thinking | Long prompt ("write a 2000-word essay"), Esc while text streams | Same |
| 9 | **Idle after done** | Finish a turn, then leave the session alone for 2 min | When does `Notification(idle_prompt)` arrive? |
| 10 | **Subagent** | "Use a subagent to count the .ps1 files in this repo" | `SubagentStart/Stop` payloads; do the subagent's tool events carry `agent_id`? |
| 11 | **Compaction** | Run `/compact` | `PreCompact` / `PostCompact` / `SessionStart(source=compact)` order |
| 12 | **/clear** | Run `/clear` | `SessionEnd(reason=clear)` + new `SessionStart(source=clear)` with a new session_id? |
| 13 | **Resume** | Exit, then `claude --continue` | Does the old session_id come back? |
| 14 | **Exit normally** | `/exit` or Ctrl+D twice | `SessionEnd` reason |
| 15 | **Close the terminal tab** while claude runs | Close the tab with the X | Do we get `SessionEnd` at all? (probably not, which is why the PID watch exists) |
| 16 | **Plan mode** | Shift+Tab into plan mode, ask for a plan, approve/reject it | How plan approval shows up (`ExitPlanMode` tool + permission?) and `permission_mode` values |
| 17 | **Background task** | "Run `Start-Sleep 60` in the background, then stop" | What `Stop.background_tasks` holds |
| 18 | API error (optional) | Hard to force; note it if a rate limit happens naturally | `StopFailure` payload |
| 19 | Two sessions in parallel | Two tabs, both working | Ancestry differs per tab; same `WindowsTerminal.exe`? |

## Findings from the first headless run

From scenario 1 (Claude Code 2.1.335), recorded before the interactive run:

- **Hook events available** in this version (found in the binary): everything in PLAN.md §1 plus `PermissionDenied`, `PostToolBatch`, `PostCompact`, `Elicitation`, `ElicitationResult`, `CwdChanged`, `Setup`, `UserPromptExpansion`, `TaskCreated`, `TaskCompleted`, `TeammateIdle`, `FileChanged`, `InstructionsLoaded`, `ConfigChange`, `WorktreeCreate/Remove`.
- **Notification types** present: `permission_prompt`, `idle_prompt`, `elicitation_dialog`, `elicitation_complete`, `elicitation_response`, `auth_success`.
- **Hook options:** `async: true` ("runs in background without blocking") and `asyncRewake` exist. Async hooks lose exact ordering, so the real hook should stay synchronous and fast.
- **Hooks run through Git Bash.** The process chain is `hook ← bash.exe ← bash.exe ← claude.exe ← pwsh.exe ← WindowsTerminal.exe`. The real hook must walk up **until it finds `claude.exe`** rather than taking its direct parent.
- **Settings changes are picked up live.** A running session started firing the hooks right after they were installed, so no restart is needed.
- Sequence for a simple turn: `SessionStart(startup) → UserPromptSubmit → PreToolUse → PostToolUse → PostToolBatch → Stop → SessionEnd(other)`.
- Useful extra fields: `prompt_id` (on every event after the prompt, which identifies a turn), `permission_mode`, `effort`, `tool_use_id` (pairs Pre/Post), `duration_ms` on `PostToolUse`, `last_assistant_message`, `background_tasks` and `session_crons` on `Stop`.
- `SessionStart` has no `permission_mode`; `SessionEnd` has `reason`.

## Findings from the interactive run

Recorded on 2026-12-03 in four sessions, now in `tests/fixtures/hooks/*.jsonl` (sanitized with `export-fixtures.ps1`), plus transcript lines in `tests/fixtures/transcripts/`.

### Permissions and questions
- **`PermissionRequest` is the immediate signal** that a dialog is showing (~1.5 s after `PreToolUse`). `Notification(permission_prompt)` follows **~6 s later and only if you haven't answered yet**. It's sent **once**: a 222 s wait produced no second notification.
- If a permission is answered within a couple of seconds, we see `PermissionRequest` → `PostToolUse` with no notification. The icon can flash orange briefly, so **toasts need a short grace period** (send only if still waiting after ~5 s).
- **`AskUserQuestion` arrives as `PermissionRequest(tool_name=AskUserQuestion)`** and never as a `Notification`. `elicitation_dialog` is for MCP elicitation, not for this.
- **Plan approval arrives as `PermissionRequest(tool_name=ExitPlanMode)`**, followed by `Notification(permission_prompt, "Claude Code needs your approval for the plan")`.
- `permission_mode` values seen: `default`, `auto`, `plan`.

### Events that DON'T fire (must come from the transcript)
- **Denying a permission fires no hook at all**: no `PermissionDenied`, no `PostToolUseFailure`, no `Stop`. The session just waits for a new prompt.
- **Esc while Claude is working fires no hook either** (confirmed: no `Stop`).
- Both leave a transcript line: `type=user`, `rowSource=harness`, text starting with `[Request interrupted by user` (`… for tool use` after a denial; the denied `tool_result` also has `toolDenialKind=user-rejected`). An Esc interrupt also sets `interruptedMessageId`.
- ⇒ **Watching the transcript is required**, not just a fallback for stale sessions: while a session is Working or waiting on a permission, watch its `transcript_path` for new lines.
- A tool blocked by Claude Code's own validation (e.g. a standalone `Start-Sleep 30`) fires no `PreToolUse`/`PostToolUse`, only a `PostToolBatch` with `tool_calls: null`. That's harmless.

### Subagents and background work
- The `Agent` tool is **async**: `PreToolUse(Agent)` → `PostToolUse(Agent)` right away → `SubagentStart` → the main thread **fires `Stop` while the subagent is still running**.
- That `Stop` lists the running work in **`background_tasks`** (`type: "subagent"` or `"shell"`, `status: "running"`).
- When the subagent finishes, its hand-back arrives as a **synthetic `UserPromptSubmit`** (prompt starts with `<agent-message from=…>`), then `SubagentStop`, then a new `Stop`. ⇒ A `Stop` with running subagents means "will continue by itself": show it as working, no toast.
- Tool events from a subagent carry `agent_id` / `agent_type`.
- **Internal helper agents** (e.g. the next-prompt suggestion and compaction agents) fire `SubagentStop` **without a `SubagentStart` and with an empty `agent_type`** after almost every `Stop`. Ignore those.
- A background shell task shows up in `Stop.background_tasks` (`type: "shell"`). No hook fires when it finishes.

### Session lifecycle
- `/compact`: `PreCompact(manual)` → internal `SubagentStop` → `SessionStart(source=compact)` with the **same** session_id → `PostCompact`. There's no `Stop`, so after a manual compaction the session is idle.
- `/clear`: `SessionEnd(reason=clear)` for the old id, then `SessionStart(source=clear)` with a **new** id, **same claude.exe PID** ⇒ replace the row instead of showing "ended".
- Resume (`claude --continue/--resume`): `SessionStart(source=resume)` with the **old** session_id and a **new** claude.exe PID ⇒ re-bind the session to the new process.
- Exit: `SessionEnd(reason=prompt_input_exit)`. Closing the terminal tab produced `SessionEnd(reason=other)` (to be confirmed: was the last block of the clear/resume session a tab close?).
- `Notification(idle_prompt)` arrives exactly ~60 s after `Stop`. Not useful for state changes.

### Processes and windows
- Process chain: `hook ← bash.exe ← bash.exe ← claude.exe ← pwsh.exe ← WindowsTerminal.exe`.
- **All Windows Terminal windows and tabs share one `WindowsTerminal.exe` process**, so the process tree can't identify the window.
- What works: **`AttachConsole(claudePid)` → `GetConsoleWindow()`** returns a hidden `PseudoConsoleWindow` whose **root owner (`GetAncestor(GA_ROOTOWNER)`) is the exact WT window** (`CASCADIA_HOSTING_WINDOW_CLASS`). The tab can't be found from the process tree. *(Later, Phase 3: it can be selected through UI Automation by matching claude's console title to the tab name; see PLAN.md §4.2.)*
- `AttachConsole` redirects the calling process's console output, so it must run in the **tray app** (a GUI process, serialized), never in the hook.

### Other payload facts
- `prompt_id` is present on almost every event (it identifies the turn); `scratchpad_dir` on every event.
- `PermissionRequest` has `permission_suggestions` and `mcp_server`.
- `Stop` and `SubagentStop` have `last_assistant_message`, `background_tasks` and `session_crons`.
- The logging hook averaged ~400 ms of work per event (plus PowerShell startup).
