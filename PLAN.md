# Tray Buddy — Design Plan

A Windows 11 tray app (C#, WinUI 3) that shows the live state of every Claude Code CLI session running in your terminals, and tells you when one needs you.

---

## 1. How we learn what Claude Code is doing

**Claude Code hooks** are the right signal source. Claude Code runs a command at each lifecycle event and sends JSON on stdin. The JSON always includes `session_id`, `transcript_path`, `cwd`, `hook_event_name` and `permission_mode`, plus fields specific to the event. That gives us push-based, accurate state with no screen-scraping and no polling of the terminal.

Options considered:

| Option | Verdict |
|---|---|
| **Hooks → small helper exe → named pipe → tray app** | ✅ **Chosen.** Fast, works offline, and the helper can walk the process tree (claude PID, terminal window). |
| Hooks of type `http` → localhost endpoint in the tray app | Simpler setup, but we lose process info (PID / terminal window), so we can't detect crashes or focus the terminal. Kept as a possible fallback. |
| Tail `transcript_path` JSONL files | Useful as a *supplementary* signal (see §3.3), too fragile as the main one. |
| Read the console buffer / window title | Fragile, depends on the terminal. Rejected. |

### Hook events we subscribe to (verified in Phase 0, Claude Code 2.1.335)

| Hook event | What it tells us |
|---|---|
| `SessionStart` | Session opened. `source`: `startup`, `resume` (old session_id, **new claude PID**), `clear` (**new** session_id, same PID), `compact` (same session_id) |
| `UserPromptSubmit` | A turn starts. Also fires **synthetically** when a subagent hands back (`<agent-message …>` prompt) |
| `PreToolUse` | About to run a tool (`tool_name`, `tool_input`, `tool_use_id`, and `agent_id` when inside a subagent) |
| `PostToolUse` / `PostToolUseFailure` | Tool finished |
| `PermissionRequest` | **A dialog is waiting on the user**: a tool permission, an `AskUserQuestion` question, or `ExitPlanMode` plan approval. Arrives ~1.5 s after `PreToolUse` |
| `Notification` | `permission_prompt` (6 s after `PermissionRequest`, once, only if still unanswered and untouched: key presses in the dialog postpone it), `idle_prompt` (60 s after `Stop`), `elicitation_dialog` (MCP), `auth_success` |
| `SubagentStart` / `SubagentStop` | Real subagents. `SubagentStop` **without** a start and with empty `agent_type` = internal helper agent → ignore |
| `PreCompact` / `PostCompact` | Compaction (`trigger`: `manual` / `auto`) |
| `Stop` | Main turn finished. `background_tasks` lists still-running subagents / shells |
| `StopFailure` | Turn ended by an API error (not seen yet in the spike) |
| `SessionEnd` | `reason`: `clear`, `prompt_input_exit`, `other` (tab closed / headless), `logout` |

Not delivered by hooks (they must come from the **transcript**, see §3.3):
- **Permission denied** (no `PermissionDenied`, no `Stop`)
- **Esc interrupt** (no `Stop`)

Both write a transcript line with `type=user`, `rowSource=harness` and text starting with `[Request interrupted by user`.

---

## 2. Session states

### 2.1 State catalog

| # | State | Category | Meaning | Tray color / icon | Toast? |
|---|---|---|---|---|---|
| 1 | **Ready** | Idle | Session opened, no prompt yet | Gray outline | No |
| 2 | **Thinking** | Working | A turn is running, no tool in progress | Blue, animated | No |
| 3 | **Running tool** | Working | `PreToolUse` without its `PostToolUse` yet. Detail: "Bash: npm test", "Edit: Foo.cs" | Blue, animated | No |
| 4 | **Waiting on subagents** | Working | Main turn has stopped but `background_tasks` has running subagents. It will continue by itself | Blue, animated + badge | No |
| 5 | **Compacting** | Working | Between `PreCompact` and `PostCompact` | Blue, animated | No |
| 6 | **Needs permission** | Attention | `PermissionRequest` for a normal tool | **Orange**, pulsing | **Yes**, after a 5 s grace period |
| 7 | **Needs answer** | Attention | `PermissionRequest` for `AskUserQuestion`, or `Notification(elicitation_dialog)` | **Orange**, pulsing | **Yes**, after 5 s |
| 8 | **Plan ready** | Attention | `PermissionRequest` for `ExitPlanMode` | **Orange**, pulsing | **Yes**, after 5 s |
| 9 | **Done (unseen)** | Attention-lite | `Stop` with no running subagents, and you haven't looked yet | **Green** dot | Only if the turn took > 30 s |
| 10 | **Idle** | Idle | Done and seen, or interrupted / denied by you (you were there) | Gray | No |
| 11 | **Error** | Attention | `StopFailure` | **Red** | **Yes** |
| 12 | **Unresponsive** | Problem | claude.exe is gone without `SessionEnd` (crash) | Red / gray, dashed | No |
| 13 | **Ended** | Terminal | `SessionEnd`. Removed after 30 s (or replaced at once on `/clear`) | — | No |

**Badges (not states):** `permission_mode` (`default` / `auto` / `plan` / `acceptEdits` / `bypassPermissions`), running subagents, running background shells (from `Stop.background_tasks`).

### 2.2 Transitions

```
 SessionStart(startup) ──► [Ready]
 SessionStart(resume)  ──► [Idle]                 (re-bind to the new claude PID)
 SessionStart(clear)   ──► [Ready]                (new row replaces the ended one with the same PID)
 SessionStart(compact) ──► (no change)

 UserPromptSubmit ─────────────────────► [Thinking]           from ANY state
 PreToolUse (main thread) ─────────────► [Running tool]
 PostToolUse / PostToolUseFailure ─────► [Thinking]           (main thread)
 PermissionRequest ────────────────────► [Needs permission] / [Needs answer] / [Plan ready]  (by tool_name)
 Notification(elicitation_dialog) ─────► [Needs answer]
 Notification(permission_prompt) ──────► (stay; mark "notified": Claude Code saw it unanswered and untouched for 6 s)
 Needs permission, no notification after 8 s ──► [Running tool]   (assumed approved; a late notification puts it back)
 Notification(idle_prompt) ────────────► (ignored)

 Stop, no running subagents ───────────► [Done (unseen)]  ──user looked──► [Idle]
 Stop, running subagents ──────────────► [Waiting on subagents] ──(synthetic UserPromptSubmit)──► [Thinking]
 StopFailure ──────────────────────────► [Error]

 PreCompact ───────────────────────────► [Compacting]
 PostCompact(manual) ──────────────────► [Idle]
 PostCompact(auto) ────────────────────► [Thinking]

 Transcript: "[Request interrupted by user…" ──► [Idle]   (Esc or permission denied)
 claude.exe died, no SessionEnd ──────────────► [Unresponsive] ──2 min──► removed
 SessionEnd(clear) ───────────────────────────► removed at once (a new session follows)
 SessionEnd(other reasons) ───────────────────► [Ended] ──30 s──► removed
```

Rules:
- **Subagent events don't change the main state.** Tool events with `agent_id` only update the detail line ("subagent: Glob **/*.ps1").
- **Subagent count:** +1 on `SubagentStart`, −1 on a `SubagentStop` whose `agent_id` we saw start. Ignore unmatched `SubagentStop`s (internal helpers). `Stop.background_tasks` is the source of truth and replaces the counter on every `Stop`.
- **Parallel tools:** `PreToolUse` can fire several times before the matching `PostToolUse`s (seen with 6 WebSearch calls). Track open `tool_use_id`s and stay in Running tool until all are closed.
- **Attention states** stay until an event shows the user acted: `PostToolUse` of that tool, `UserPromptSubmit`, `Stop`, or the transcript interrupt marker.
- **Toasts** for attention states wait 5 s. Permissions answered quickly (common) never produce a toast. Permission and plan toasts also wait for `Notification(permission_prompt)`, so an approved long-running tool, or a user busy in the dialog, gets none.
- **Approved permissions:** approving fires no hook until the tool finishes. Claude Code sends `Notification(permission_prompt)` 6.0 s after the dialog appears if nobody answers or touches it (measured: also with the terminal in front; key presses in the dialog postpone it). So a tool permission with no notification after 8 s is taken as approved and shown as Running tool. If the notification comes later, the dialog comes back with its original start time and the toast goes out at once. Questions and plans are excluded: answering them ends their tool at once.
- **"User looked"** = the user **clicked the session's row** in the session window (§4.2) or its notification (§4.4), which also brings its terminal to the front. Opening the window alone changes nothing. (A new prompt also leaves Done, as always.) On by default since beta.4 (it was off): `markSeenOnTerminalFocus` (§4.5) also counts bringing the terminal window to the front.

### 2.3 Aggregate tray icon (many sessions)

The tray icon shows the **highest-priority** state across all sessions:

`Error > Needs permission / answer / Plan ready > Done (unseen) > Working > Unresponsive > Idle > (no sessions)`

The tooltip shows a summary, e.g. `Claude: 1 needs you · 2 working · 1 done`.

### 2.4 Remaining gaps

1. **Tray app not running when events fire.** The hook also writes a per-session snapshot file, so the app can rebuild state when it starts.
2. **Long thinking with no events** is normal. Never mark a session Unresponsive for silence; only when claude.exe is dead.
3. **A background shell finishing** fires no hook. Only shown as a badge until the next `Stop`.
4. **Transcript format is internal** to Claude Code and may change. We match only the interrupt marker, and the parser fails safe (no match = state unchanged).
5. **Tab-level focus** relies on the tab being named after claude's console title (§4.2). A renamed tab, `suppressApplicationTitle`, or claude in a pane that isn't focused defeats it; then we focus the window only. The exact pane is never selected.
6. **Esc before Claude's first output** (while it's still thinking) puts the prompt back in the input box and writes **no** interrupt marker to the transcript, and no hook fires. The session stays in Thinking until the next prompt. (Found live 2026-12-04.)
7. ~~**Approving a permission fires no hook** until the tool finishes, so a long tool stayed in Needs permission and got a wrong toast.~~ Fixed 2026-12-04: see "Approved permissions" in §2.2. Left: while a user presses keys in the dialog, it shows as Running tool from 8 s until Claude Code reports it waiting (6 s after the last key).

---

## 3. Architecture

```
┌──────────── PowerShell / Windows Terminal ────────────┐
│  pwsh ─ claude.exe ─ bash ─ bash                       │
│                          └─ TrayBuddy.Hook.exe (stdin) │
└──────────────────────┬─────────────────────────────────┘
                       │ 1) named pipe  \\.\pipe\TrayBuddy-<user> (fire & forget, 300 ms timeout)
                       │ 2) snapshot    %LOCALAPPDATA%\TrayBuddy\sessions\<session_id>.json
                       ▼
┌──────────────── TrayBuddy.App (WinUI 3) ──────────────┐
│ PipeServer → SessionStore (state machine per session) │
│ ProcessWatcher (claude PID alive?)                    │
│ TranscriptWatcher (interrupt / denial detection)      │
│ WindowLocator (claude PID → Windows Terminal window)  │
│ TrayIconService · FlyoutWindow · ToastService         │
│ HookInstaller · Settings                              │
└────────────────────────────────────────────────────────┘
```

### 3.1 Projects (one solution)

| Project | Type | Responsibility |
|---|---|---|
| `TrayBuddy.Core` | .NET class library | Event models (`HookEvent`), `SessionState` enum, the **pure state machine** (`SessionStateMachine.Apply(state, evt) → state`), the aggregation rules, settings model. No UI. 100% unit-testable. |
| `TrayBuddy.Hook` | Console exe, **Native AOT** | Reads stdin, adds process info, sends to the pipe, appends to the session journal, **always exits 0 fast** (measured ~50–60 ms per event including ~36 ms of process launch) so it never slows Claude down. |
| `TrayBuddy.App` | WinUI 3 (Windows App SDK) | Tray icon, flyout, toasts, pipe server, installer UI. |
| `TrayBuddy.Core.Tests` | xUnit | State machine tests driven by recorded hook payloads from Phase 0. |

### 3.2 The hook helper (`TrayBuddy.Hook.exe`)
- Single registration for every event: `TrayBuddy.Hook.exe` (it reads `hook_event_name` from the JSON).
- Adds:
  - `claudePid`: walk up the process tree until `claude.exe`. Hooks run through Git Bash, so it isn't the direct parent (verified in Phase 0).
  - `claudeStart`: claude.exe start time, so the app can detect reused PIDs.
  - `shellPid`: the PowerShell process above it.
  - `timestamp`.
  - The window is **not** resolved here: `AttachConsole` has side effects on the calling process's console, so the app does it (§3.3).
- Trims `tool_input` to a short summary (command's first line, file name) so we never push large payloads or secrets into the pipe. **Never forwards prompt text or file contents.**
- Keeps a per-session journal (`%LOCALAPPDATA%\TrayBuddy\sessions\<id>.jsonl`): appends each envelope, restarts it at `Stop` (no running subagents) and non-compact `SessionStart`, deletes it at `SessionEnd`. Replaying it gives the same state as the full history, so the app can recover after starting late.
- Fails silently. A missing tray app must never break Claude Code.

### 3.3 Tray app internals
- **PipeServer:** `NamedPipeServerStream`, current-user ACL only, newline-delimited JSON.
- **SessionStore:** `ObservableCollection<SessionViewModel>` keyed by `session_id`, updated on the UI thread through `DispatcherQueue`.
- **ProcessWatcher:** every 5 s, checks `claudePid` is alive (and still the same process: compare start time to avoid reused PIDs). Dead without `SessionEnd` → Unresponsive → removed after a grace period.
- **TranscriptWatcher:** while a session is Working or in an attention state, watches its `transcript_path` (poll the file length every ~1 s, read only the new bytes). A new line with `type=user`, `rowSource=harness` and text starting with `[Request interrupted by user` → Idle. Covers Esc and permission denial, which fire no hook. Stops watching when the session is Idle/Done.
- **WindowLocator:** `AttachConsole(claudePid)` → `GetConsoleWindow()` (a hidden `PseudoConsoleWindow`) → `GetAncestor(GA_ROOTOWNER)` = the Windows Terminal window (`CASCADIA_HOSTING_WINDOW_CLASS`) → `FreeConsole()`. Done once per claude PID, serialized (a process has one console at a time), cached. Verified in Phase 0.
- **On startup:** load snapshot files, drop those whose PID is dead.

### 3.4 Tray icon in WinUI 3
WinUI 3 has **no built-in NotifyIcon**. Options:
- ✅ **H.NotifyIcon.WinUI** (NuGet): tray icon and right-click menu (native popup menu mode). In use since Phase 2.
- Alternative: P/Invoke `Shell_NotifyIcon` yourself via **CsWin32**, if we want zero dependencies.

The left-click session window is **our own WinUI `Window`**, not H.NotifyIcon's built-in tray popup, so we control the acrylic backdrop, placement and behavior fully (§4.2).

Icons (since Phase 6) are drawn at runtime from one vector definition (`StatusIconArt`) at the small-icon size of the taskbar's monitor, so no `.ico` files are shipped. The default icon is a **buddy**, a rounded head in the state's color with two leaves in a V on top, whose face tells the state: tall open eyes when idle, three jumping dots while working (as a chat shows someone writing), wide eyes that look left, stop, look right, stop and rest when a session needs you, happy arcs when done, crosses on error. No sessions is a hollow gray head with closed eyes, Unresponsive a dashed red one with dot eyes. High contrast adds a solid edge. Animated looks have a cycle of 24 frames swapped every 150 ms (the shorter movements repeat every 8), only while one of them is shown (`animateIcon`, §4.5). Colors come from `StatusPalette` in Core (shared with the session rows), with darker shades on light taskbars (the Simple dots also keep a dark edge). Icons are redrawn when the taskbar mode, high contrast or scale changes (`SystemEvents`, then re-read: `SystemUsesLightTheme`, the taskbar's DPI).

The **application icon** (the exe's, so also Start with Windows, Task Manager and the like) is the same buddy as a Fluent-style product icon: a head in Windows sky blue that turns a little violet toward the bottom, with cream eyes and two violet leaves in a V, the right one in front, in soft vertical gradients. Blue and violet keep it apart from Claude's clay orange (agreed 2026-12-07; it was clay with sage leaves before) with a faint light from above. Below 48 px the highlight is dropped, as Fluent asks for simpler icons at small sizes. It is drawn by `tools/icon/TrayBuddy.IconGen` (a console project that writes src/TrayBuddy.App/Assets/AppIcon.ico with 16, 20, 24, 32, 40, 48, 64 and 256 px); change the art there and run it again. The same run draws the installer's splash, `tools/dev/InstallerSplash.png` (§10.2).

---

## 4. UI / UX

### 4.1 Tray icon
- **Picture:** the buddy and its animations described in §3.4. That is the **Buddy** style, the default. The **Simple** style (`trayIconStyle`, §4.5) is colored discs and rings: a spinner arc turns around a smaller disc while working and the disc pulses for Needs you. With `animateIcon` off it is the plain dots and rings first used. Both follow the taskbar's colors and high contrast, and both stay still with `animateIcon` off.
- **Hover tooltip:** aggregate summary.
- **Left click:** opens or closes the **session window** (§4.2).
- **Right click:** command menu (§4.3). No session list there any more.
- **Middle click (optional, later):** jump to the most urgent session.

### 4.2 Session window (left click)

An acrylic window anchored above the tray corner, like Windows 11's Quick Settings and calendar flyouts. It has two views: the **sessions**, described here, and the **settings** (§4.5). Sessions are **grouped by status**:

```
┌──────────────────────────────────────┐
│ Claude Code      1 needs you · 1 done│
├──────────────────────────────────────┤
│ NEEDS YOU                            │
│ ● my-api                     ◷ 02:14 │
│   Needs permission · Bash: npm test  │
│   ⛨ plan mode      ▣ 412 MB ✎ clean  │
│ WORKING                              │
│ ◐ web-client                 ◷ 12:05 │
│   Running tool · Edit: Login  ⏱ 00:41│
│   ⎇ main         ▣ 389 MB ✎ clean    │
│   ⚇ 2 subagents                      │
│ DONE                                 │
│ ✓ infra                      ◷ 05:02 │
│   Finished in 3m 12s                 │
├──────────────────────────────────────┤
│ 1 hidden session          ⚙   ⏻      │
└──────────────────────────────────────┘
```

#### Look and placement
- WinUI 3 `Window` with **`DesktopAcrylicBackdrop`** (follows light/dark theme automatically). System acrylic turns solid when the window is inactive, which doesn't matter because the window closes when it loses focus.
- Borderless: `OverlappedPresenter` without title bar (`SetBorderAndTitleBar(true, false)`), which keeps Windows 11's rounded corners and shadow. Not resizable, no min/max, always on top, and **not shown in the taskbar or Alt+Tab** (`AppWindow.IsShownInSwitchers = false`).
- **Placement:** in the corner of the work area next to the notification area, 12 px from the edges, on the monitor where the icon was clicked. The taskbar edge (bottom/top/left/right) comes from comparing that monitor's work area with its full bounds. Sizes are in effective pixels, scaled with the monitor's DPI.
- **Size:** 380 px wide. The sessions view fits its content, up to 70% of the work area; beyond that the list scrolls. The settings view always takes that 70%, to keep scrolling low.
- A short slide-and-fade entrance like the system flyouts.

#### Behavior
- Left click on the icon **toggles** it. It also closes on **click outside** (focus lost), **Esc** (from the sessions; in the settings Esc goes up one level, §4.5), and after **clicking a row**.
- A click on the icon that arrives within ~300 ms of a focus-lost close is ignored. Otherwise clicking the icon to close the window would close it and reopen it straight away.
- Created once, then shown and hidden (opens instantly, keeps scroll position). It always opens on the sessions, even when it was closed from the settings.
- **Updates live** while open. Elapsed times tick every second, only while it's visible.
- **Opening it changes no state.** Done rows stay green until you click them.
- Keyboard (§4.7): the **shortcut** (Ctrl+Alt+Shift+K by default) or Enter on the tray icon opens it at the icon and hides it again. The first session has the focus when it opens. The list is one Tab stop: the arrow keys, Home and End move between rows, Enter acts like a click, Shift+F10 opens a row's menu, Ctrl+, opens the settings and Esc closes. Rows have screen-reader names, which include their details in words.

#### Content
- **Header:** "Tray Buddy" (it said "Claude Code" until beta.4) and the same summary as the tooltip.
- **Groups**, in this order, empty ones hidden (they map 1:1 to `StatusCategory` in Core):
  1. **Needs you**: Error, Needs permission, Needs answer, Plan ready
  2. **Working**: Thinking, Running tool, Waiting on subagents, Compacting
  3. **Done**
  4. **Idle**: Ready, Idle
  5. **Problems**: Unresponsive

  Within a group, the most recent status change comes first.
- **Row:**
  - Line 1: status glyph (Segoe Fluent Icons, same colors as the tray icon), **session name**, and on the right **how long the session has been open** (since claude.exe started).
  - Line 2: status name · detail (tool summary, Claude's question, error text, or "Finished in 3m 12s" for Done). One line, trimmed with "…". On the right, under the session timer, the **step timer**: time in the current status, only while something is going on (working or waiting for you).
  - Line 3, only when there's something to show: the details, each with **its own icon**: permission mode (when not `default`), working folder (when Claude `cd`'d away from where it started), git branch, running subagents, background shells, and "headless" for sessions without a terminal window. **Memory** of the whole session (claude.exe and its child processes, private working set, sampled every second while the window is open) and **uncommitted changes** (orange while there are some) keep to the right of the first of these lines. Details that don't fit **wrap** onto further lines. Both timers have an icon too.
  - Each detail can be turned off, and so can the icons (§4.5); without icons the details are separated by dots. Hovering a detail says what it is, so the icon isn't the only clue.
  - Tooltip: launch and current folder, session id, and which window it's in.
  - Session name = last folder of the **launch directory** (the first `cwd` seen, renewed by a startup or resume), so it never changes when Claude runs `cd`. Duplicate names are disambiguated (`api (2)`).
- **Click a row:** brings its Windows Terminal window to the front (restored if minimized), marks the session seen (Done → Idle), and closes the window. It first selects the session's tab (see the implementation notes). The `rowClickAction` setting (§4.5) chooses between tab, window only, or no action. Rows of headless/editor sessions can't be focused.
- **Right-click a row:** *Open folder*, *Copy path*, *Copy session id*, *Remove from list*.
- **Empty state:** "No Claude Code sessions". If the hook isn't installed or needs repair, a warning bar with an *Install* / *Repair* button.
- **Footer** (sessions view only): memory of all Claude Code, "N hidden sessions" (click to show them, same as the menu toggle), settings ⚙ (§4.5), exit ⏻. The exit button asks for confirmation (a small flyout) unless `confirmExit` is off; the tray menu's Exit never asks.

#### Implementation notes
- `SessionWindow` holds both views. The sessions are `SessionPanel` + `SessionListViewModel` with grouped `SessionItemViewModel`s, **updated in place by session id**, so rows don't flicker or lose focus when an event arrives. A row's layout is `SessionRow`, shared with the settings preview; `DetailsPanel` wraps its details.
- Changing view in the open window takes three steps: the old view slides out, the window resizes **while nothing is on it**, and the new view slides in once the new size has been drawn. Resizing under visible content showed it doubled, with black where the window had grown (found by recording the switch frame by frame). `WindowEraseColor` paints newly uncovered areas in the theme's background color for the same reason. The height changes in one step; animating it would take a transparent window that draws its own background, border and shadow.
- Placement math goes in Core as a pure function (`FlyoutPlacement.Calculate(workArea, bounds, anchor, size, margin)`) with unit tests for each taskbar edge and DPI. The window only applies the result.
- Focus: when you click a row, our process is in the foreground, so `SetForegroundWindow` on the terminal window is allowed (`ShowWindow(SW_RESTORE)` first if it's minimized).
- Tab: Windows Terminal names each tab after the console title of the program in its focused pane, and exposes its tabs through UI Automation (`TabItem` with `SelectionItemPattern`). So `TerminalTabSelector` reads claude's console title (`AttachConsole` + `GetConsoleTitle`) and selects the tab of that window with that name. When several tabs share it (two fresh "✳ Claude Code"), it sets a unique title on claude's console for a moment (ConPTY passes it to the tab within ~100 ms), selects the tab showing it, and puts the old title back unless claude changed it meanwhile. UI Automation calls run off the UI thread, because our own window is a UI Automation provider. Measured: ~20–80 ms, ~90 ms with a collision. Any failure leaves only the window focus.
- The tray icon's `LeftClickCommand` toggles the window; `NoLeftClickDelay` is already on, so there's no double-click wait.
- Core additions: "Finished in …" text from `LastTurnDuration`, duplicate-name disambiguation, group labels for `StatusCategory`, details marked with their kind (`DetailKind`) and described in words, and a made-up session for the settings preview (`SampleSession`).

### 4.3 Right-click menu (commands only)
- Open sessions, with the shortcut beside it while it works (§4.7). It is also the way in for the keyboard: Win+B, the arrows to the icon, Shift+F10.
- Show headless and editor sessions ✔ (exists since Phase 2)
- Add / Repair Claude Code hooks (label shows the current state)
- Do not disturb ✔ (submenu: Off / 30 min / 1 h / until tomorrow 08:00), from Phase 5. The end time is saved as `doNotDisturbUntil`, so it survives a restart; the submenu title and the tooltip show it. Muted toasts are dropped, not queued.
- Start with Windows ✔ (also on the General settings page). A value named `TrayBuddy` in `HKCU\Software\Microsoft\Windows\CurrentVersion\Run` holding the exe's quoted path (`StartupService`, `StartupEntry` in Core). It counts as on only if it starts this exe and Task Manager hasn't turned it off (`…\Explorer\StartupApproved\Run`, odd first byte); turning it on clears that mark. Read again every minute and when the settings refresh. An MSIX package would use `StartupTask` instead.
- Settings… (opens the session window on the settings home, §4.5)
- Exit

### 4.4 Toast notifications
`AppNotificationManager` (Windows App SDK), registered at startup (unpackaged). Sent on entering Needs permission, Needs answer, Plan ready or Error, and Done after a long turn. Timing lives in Core (`ToastPlanner`, unit-tested): attention states wait `notificationDelaySeconds` (5 s) and are dropped if the user acts first; permission and plan toasts also wait for `Notification(permission_prompt)` (§2.2); Error and Done are sent at once. Hidden (headless/editor) sessions are never notified.
- Text: `ProjectName needs your permission — Bash: rm -rf dist`
- Click → does what `rowClickAction` (§4.5) says, like a row click: select the tab or bring up the window, and mark the session seen. When the terminal can't be brought up (headless, gone, or `none`), the session window opens instead. A click after the app exited starts it again and does the same.
- Skipped if that terminal window is already in the foreground (you're already looking at it).
- Debounced per session: one toast per session at a time (tag = session id, so a new one replaces the old). A second toast for the same session within 20 s goes to Action Center silently, without a pop-up.
- Withdrawn from Action Center as soon as the session leaves the status it was about (permission answered, Done seen, session ended).

### 4.5 Settings (JSON in `%APPDATA%\TrayBuddy\settings.json` + the settings view)
The model is `AppSettings` in Core. The app watches the file, so hand edits apply at once, also on an open settings page; a file that can't be parsed leaves the current settings.

The settings are a view of the session window (§4.2), opened with its ⚙ or the tray menu's *Settings…* (`SettingsHost`, built with the CommunityToolkit `SettingsCard` controls). Every change saves at once. A **home** lists seven sections, each opening **its own page** (drill-in, with a short slide):

| Page | Contents |
|---|---|
| Session list | A **live preview** of a session row, kept in place above the settings; a toggle per detail, each with the detail's icon; under *Miscellaneous*, *Show icons on session items* |
| Tray icon | A **preview of every icon state**, enlarged and named on the taskbar's color, drawn by the same code as the real icon and moving like it; `trayIconStyle`, `animateIcon` |
| Clicking a session | `rowClickAction`, `markSeenOnTerminalFocus` |
| Notifications | The three notification types, each with its switch and the icon and color of the session rows: *Session done* (`notifyDone`, with `doneNotificationMinSeconds`), *Session needs you* (`notifyNeedsYou`, with `notificationDelaySeconds`) and *Session error* (`notifyErrors`). A time setting sits under its type, always shown, disabled while the type is off. Below them, Do not disturb |
| Claude Code hooks | Add, repair or remove the hooks, and what Tray Buddy sees (§5) |
| General | Start with Windows, `theme`, the keyboard shortcut (§4.7), `endedRetentionSeconds`, `confirmExit`. The first three have icons |
| About | Version and links to the app's files; *Run setup again* (§4.6) |

A header holds a square back button (40 × 40) and the page's title, centered on its capitals so it lines up with the arrow. The back arrow, Esc and Alt+← go up one level: page → home → sessions. A page's preview stays between the header and the settings, which scroll beneath it; one that moves (the tray icon's) only does so while it is on screen (`ILivePinned`).

The separate settings window built first (`SettingsWindow`, `SettingsPanel`) is no longer opened. Its files are kept as an archive and still compile.

Keys (camelCase; booleans are `true` by default unless noted). Defaults changed for beta.4 apply to new installs only, since `settings.json` keeps every value:
- What a row shows: `showCurrentDirectory`, `showBackgroundWork`, `showStepTimer`; off by default (since beta.4, to keep a row to the basics): `showPermissionMode`, `showGitBranch`, `showGitChanges`, `showMemory`
- `showDetailIcons` (default `false` since beta.4): icons beside a row's details and timers
- `theme` (`system` / `light` / `dark`; an unknown value reads as `system`): the colors of the windows (session window with its settings, setup, dialogs). `system` follows the Windows mode (taskbar and Start), as the windows always did; the tray icon follows the taskbar whatever this says. Applies at once (`ThemePolicy`, `SystemTheme.IsLightFor`)
- `confirmExit`: ask before exiting from the session window
- `rowClickAction` (`tab` / `window` / `none`): what clicking a session's row does (§4.2). `tab` (default): select the session's tab and bring its window up; `window`: bring the terminal window up without changing tab; `none`: nothing in the terminal. Every choice still marks the session seen (Done → Idle). With `none` the session window stays open. Toast clicks (§4.4) follow the same setting.
- `markSeenOnTerminalFocus` (default `true` since beta.4): a Done session also becomes Idle when its terminal window comes to the front (Alt+Tab, taskbar, any way), or is already in front when the turn ends. A window can hold several tabs, so this clears every Done session in that window, not only the tab you look at. Implemented with a WinEvent hook on foreground changes (`TerminalFocusWatcher`).
- Notifications: `notifyNeedsYou`, `notifyErrors`, `notifyDone` (on/off per category), `doneNotificationMinSeconds` (30; 0–600, 0 = every finished turn), `notificationDelaySeconds` (5; 0–60; a minimum for permission and plan toasts, see §4.4), `doNotDisturbUntil` (set by the tray menu or the Notifications page)
- `endedRetentionSeconds` (30; 0–600, 0 = removed at once): how long an ended session stays listed. Crashed (Unresponsive) sessions keep a fixed 2 minutes.
- `trayIconStyle` (`buddy` / `simple`; the old name `dynamic` still reads as `buddy`): how the tray icon draws the states (§4.1)
- `animateIcon`: animate the tray icon (§3.4)
- `shortcutEnabled`, `shortcut` (`"Ctrl+Alt+Shift+K"`): the system-wide shortcut that opens and hides the session list (§4.7)
- `setupCompleted`: the version of the first-run setup that was finished; 0 while it was started but not finished; missing in files from before the setup (§4.6)
- Start with Windows is **not** in this file: the registry holds it (§4.3), so a change made in Task Manager shows up in the app too.
- Numbers outside their range are clamped.

### 4.6 First-run setup (agreed and built 2026-12-06, not yet checked live)
A welcome for someone who just installed the app, in **its own window**: about 640 × 560, centered, Mica, a title bar with the app icon, listed in the taskbar and Alt+Tab. It reuses the settings cards and the tray icon preview. **Step by step**, with Back and Next; every choice saves at once, as in the settings.

1. **Welcome:** the app icon and one sentence on what the app does.
2. **Connect to Claude Code:** the hook control shared with the settings' *Claude Code hooks* page (§5). It says what it changes (entries added to `~/.claude/settings.json`, a backup first, the user's other hooks left alone), shows the state (not installed, installed, needs repair) and installs or repairs. Claude Code reads its hooks when a session starts (found live, 2026-12-06), so after installing it tells the user to restart the sessions already open. *Skip for now* is allowed, with a warning.
3. **Tray icon:** Buddy or Simple, with the live preview, and the animation switch.
4. **All set:** new tray icons go into the overflow (^); a button opens `ms-settings:taskbar` to pin it. The text names the shortcut while it works, and follows it when it's changed below. Then, as cards rather than steps of their own (decided 2026-12-06: they don't need a whole page):
   - **Your preferences:** *Start with Windows* (one switch, **on** by default); the *Keyboard shortcut* control shared with the General settings page (§4.7): on or off, the keys, and a warning when it doesn't work; *Notifications*, an expander, open at first, with the **three switches** (done, needs you, error, with the names, icons and order of the Notifications page) and a *Send a test* button, under a warning with a link to `ms-settings:notifications` when Windows blocks the app's notifications.
   - **Tips:** choosing what each session shows (Settings, Session list).

When it appears: on launch while `setupCompleted` (a number, so a later version can show only new steps) is missing or older. Finish saves it; **closing it midway asks to confirm, then quits Tray Buddy; the setup shows again at the next launch** (*Run setup again* just closes). Existing users (a settings file without the value, hooks installed) are marked done quietly and **never see it**. *Run setup again* in About opens it on demand.

Built as `SetupWindow` + `SetupView`; the decision is `FirstRunSetup.Decide` in Core (`setupCompleted`: null in older files, 0 while started, then the setup's version). On a first run Start with Windows is turned on as the last step shows (not with *Run setup again*), not sooner, since someone who quits halfway never saw the switch. Moving choices onto the last step didn't change `FirstRunSetup.Version`: the choices are the same, so those who finished the setup don't see it again. Otherwise closing a window never ends the app (`DispatcherShutdownMode.OnExplicitShutdown`), and starting it again while the setup is open brings the setup back. Finish closes the window; there is no button to open the session window from it, since that window is placed by the mouse near the tray.

Build order: Start with Windows ✅ → deploying the hook exe from the app's folder + the *Claude Code hooks* settings page (install, repair, remove) ✅ → the setup window ✅ → the first-run check and *Run setup again* ✅.

### 4.7 Keyboard (agreed, built and checked live 2026-12-06)
**The shortcut.** A system-wide shortcut opens the session list at the tray icon and hides it again; on by default, **Ctrl+Alt+Shift+K**. Why that one: Win+… shortcuts belong to Windows, which keeps claiming new ones; Ctrl+Shift+… are used by many apps, terminals and editors first, and a global shortcut takes the keys from all of them; Ctrl+Alt+… is AltGr on many keyboards (AltGr+E is €, AltGr+2 is @ on a Spanish one). Three modifiers are rarely bound by apps. It was Ctrl+Alt+Shift+C at first ("C for Claude"), but on the development PC something swallowed that combination before Windows delivered it, while K arrived (found live 2026-12-06).
- `Hotkey` in Core (tested) reads and writes `"Ctrl+Alt+Shift+K"` and judges a shortcut: **at least two modifiers**; a warning for Ctrl+Alt alone (AltGr) and for the Windows key. Keys: letters, digits, F1–F24, Space and the navigation keys; no punctuation, whose key differs per layout.
- `HotkeyService` registers it with `RegisterHotKey` on a hidden message-only window (`HotkeyWindow`). If another app has it, the General page warns, the tray menu shows no shortcut, and it is tried again every minute. Windows lets the app that gets a hotkey take the foreground, so the window comes up in front.
- Registering can succeed and the keys still never arrive, when another program swallows them first (a low-level keyboard hook; seen live with Ctrl+Alt+Shift+C). Only a press tells, so the *Shortcut* card says *Press it once to check that it works* until one arrives, then *Works*.
- The window opens at the tray icon (`Shell_NotifyIconGetRect`), or at the notification area when the icon is behind the ^ arrow, with the first session focused and its focus rectangle shown.
- **Changing it:** a key-cap button opens a dialog that records the keys pressed and says at once whether they can be used: *Available*, *Available, with a catch* (the warnings above), *Already in use* (it registers the shortcut for a moment to know), or not allowed. *Use default* puts Ctrl+Alt+Shift+K back. The shortcut is let go of while the dialog is open, so it can be pressed in it. Tab, Enter, Space and Esc on their own still work the dialog.
- Shown on the General settings page and on the setup's last step (§4.6).

**Moving around without a mouse.**
- Tray icon: Win+B, the arrows to it, then Enter or Space opens the session list like the shortcut; Shift+F10 opens its menu, whose first item is *Open sessions*.
- Session list: see §4.2. A row that moves keeps the focus.
- Settings: each page gives the focus to its first control (the home to its first section); Esc and Alt+← go back.
- Setup: Next has the focus on each step; Alt+← goes back; Esc closes, asking first on a first run.
- Esc, Alt+← and closing leave an open menu, list or dialog alone; it takes the key first. Tooltips don't count.

---

## 5. Hook installation

The app's *Add hooks* command (called installing in the code, `HookInstaller`):
1. Reads `~/.claude/settings.json` (creates it if missing) and saves a backup of it first: `%APPDATA%\TrayBuddy\backups\claude-settings-<date>-<time>.json` (`ClaudeSettingsBackup`), keeping the 5 newest. Install, repair, remove and the uninstall cleanup all do this. **Not next to the file** (changed 2026-12-08; it was `settings.json.bak-<time>` there): `~/.claude` is Claude Code's folder, which some people keep under version control or sync, and the copies piled up there unseen. Old `.bak-` files there are left alone. In `%APPDATA%` they outlive uninstalling, which matters because the uninstall changes the file too; `%LOCALAPPDATA%\TrayBuddy` would not do, since uninstalling and Setup delete it.
2. **Merges** (never replaces) one entry per event, pointing at the installed `TrayBuddy.Hook.exe`, marked so we can find it again (by exact command path).
3. Leaves the user's other hooks alone. *Uninstall* removes only our entries.
4. Detects when our entries are missing or out of date (exe moved) and offers *Repair*.

**Wording (since beta.4):** the UI says the hooks are *added to Claude Code's settings* and are *set up*, never that something is *installed* or that Tray Buddy is *connected* to Claude Code: it only edits a local file, and "connected" reads as if it reached the user's Claude account. Under the state, a short **Your conversations stay private** note says what Tray Buddy sees, with a link to `docs/privacy.md` (*How Tray Buddy sees your sessions*: the hooks, the allow-list, the transcript check, what is stored and where, what leaves the PC, how to check it). Keep that page true when the sanitizer, the transcript check, the logs or the network use change.

Where it's done: the session window's empty state, the tray menu, the **Claude Code hooks** settings page and the setup (§4.6). The page and the setup share `HookConnectionControl`: the state (`HookStatusText` in Core, the same words everywhere) with its Install / Repair button, the result of the last action with a link to the backup, and what installing changes. The page adds *Remove* (with a confirmation) and links to Claude Code's settings file and the hook program. The app installs in-process (`HookInstaller.InstallToFile`), not through the hook's `--install`, so it can show the backup and errors (for example a settings file that isn't valid JSON, which is left untouched). After installing, repairing or removing, every place says the same: Claude Code reads its hooks when a session starts, so the sessions already open must be restarted (they keep the old hooks until then). The empty state shows the result under its warning; the tray menu, with nothing on screen, sends it as a notification.

**Deploying the program:** the app carries the hook in a `hook` folder beside its exe; installing first copies it to the fixed place (`HookDeployment`, when the files differ, retrying while Claude Code runs it). At startup a registered hook is replaced when the app carries another version, so an updated app updates its hook. A development build carries none and uses what `tools/dev/deploy-hook.ps1` deployed; putting the hook in that folder is part of packaging. *Remove* leaves the deployed program in place.

Example of the result:
```json
{
  "hooks": {
    "Stop": [ { "hooks": [ { "type": "command", "command": "\"C:\\...\\TrayBuddy.Hook.exe\"", "timeout": 5 } ] } ],
    "PreToolUse": [ { "matcher": "*", "hooks": [ { "type": "command", "command": "\"C:\\...\\TrayBuddy.Hook.exe\"", "timeout": 5 } ] } ]
  }
}
```

---

## 6. Tech choices

| Topic | Choice |
|---|---|
| Runtime | .NET 10 (LTS) |
| UI | WinUI 3 / Windows App SDK (latest stable), **unpackaged** (simpler for a tray app + hook exe path), installed and updated with Velopack (§10) |
| Tray | H.NotifyIcon.WinUI |
| MVVM | CommunityToolkit.Mvvm |
| Interop | CsWin32 (process tree, `SetForegroundWindow`, window lookup) |
| JSON | System.Text.Json source generators (AOT-safe in the hook) |
| IPC | Named pipe, current-user only |
| Single instance | `AppInstance.FindOrRegisterForKey` |
| Tests | xUnit + recorded payload fixtures |

---

## 7. Delivery phases

| Phase | Goal | Done when |
|---|---|---|
| **0. Spike** ✅ | Register a logging hook for every event, use Claude Code normally (prompts, tools, permission yes/no, AskUserQuestion, Esc interrupt, subagents, `/compact`, `/clear`, exit, rate limit if possible). Save the payloads as test fixtures. | We have the real event sequences and the §1/§2 tables are confirmed or fixed. |
| **1. Core + Hook** ✅ | `TrayBuddy.Core` state machine + aggregation, `TrayBuddy.Hook` AOT exe, unit tests replaying the fixtures. | Tests green (131), hook ~50–60 ms per event. |
| **2. Minimal tray** ✅ | WinUI app, pipe server, tray icon changes color with the aggregate state, tooltip. | Icon follows a real session live. |
| **3. Session window** ✅ | Acrylic window on left click (§4.2): grouped live list, click row → focus terminal + mark seen, row context menu, empty state with hook install/repair. Right-click menu reduced to commands (§4.3). Placement math in Core with tests. | Matches the §4.2 mockup with 3+ real sessions; correct placement on each taskbar edge and on a second monitor; keyboard and Esc work; no flicker while events arrive. Verified on the primary and a second monitor with the taskbar at the bottom; other edges covered by the placement tests. Starting the exe again opens the window of the running instance. |
| **4. Robustness** ✅ | ProcessWatcher, snapshots/startup recovery, TranscriptWatcher for interrupts and denials, single instance. | Kill a terminal / interrupt → correct state. Startup recovery verified live (7 journals: 6 dead dropped, the running session kept). Verified live (2026-12-04): closing the terminal window → `SessionEnd(other)` → Ended → removed after ~35 s; killing claude.exe → Unresponsive within 2 s → removed after exactly 2 min; Esc at a permission dialog (denial) and Esc while a tool runs → Idle within ~0.7 s via the transcript. Known gaps found: §2.4 items 6 and 7. |
| **5. Notifications** ✅ | Toasts, DND, foreground suppression. | `ToastPlanner`, `DoNotDisturb` and the new settings are unit-tested (295 tests with the approved-permission fix). Verified live (2026-12-04): a toast 5 s after an unanswered permission; none when it's answered within 5 s, when its terminal is in front, or during DND (and none sent late once DND ends); Done toasts only for turns > 30 s; a toast is replaced or withdrawn when the session moves on; clicking it brings up the terminal and marks the session seen. DND was set through `settings.json`, not the tray menu. |
| **6. Polish** (in progress) | Hook installer UI ✅ (the Claude Code hooks page, §5), settings ✅ (a view of the session window with a page per section), icons on session rows ✅, start with Windows ✅, keyboard shortcut and keyboard navigation ✅ (§4.7), icon set (light/dark, animation) ✅, app icon ✅, theme setting ✅, packaging and updates ✅ (§10; four betas released and updates checked live 2026-12-08), first stable release 0.1.0 ✅ (2026-12-08); still to do: signing, size, winget. | Installable by someone else. Icon set checked live (2026-12-04): the icon turns while working and pulses when a session needs you, and stops with `animateIcon` off; a changed ended-session retention applies. Settings view checked live (2026-12-04): opened with ⚙, every page reached and left with the back arrow, the preview following its toggles and hand edits to the file, rows with icons on and off, and the switch between views recorded without doubled or black frames (dark theme); closing mid-switch reopens correctly. Tray icon page checked live (2026-12-04): both styles on the page (dark, and light by forcing it) and on a dark taskbar, picking the style and turning animation off, and the preview moving only while the page is on screen. Also checked (2026-12-04): after closing on a settings page the window reopens on the sessions (reopened by starting the exe again, not with the tray icon), and the settings header at 125 % scale (dark theme). Not yet checked live: the tray menu's *Settings…*; keyboard use (Tab, Enter, Esc, Alt+←); Do not disturb and the drop-downs inside the flyout; the About links; the view switch in the light theme; switching the taskbar between light and dark; high contrast; the Simple icons on a light taskbar. Start with Windows checked live (2026-12-06). Not yet checked live either: the Claude Code hooks page (install, repair, remove, the backup link), deploying the hook from the app's folder, and the first-run setup (each step, closing midway, Finish, *Run setup again*, an existing user not seeing it). Keyboard shortcut and keyboard navigation checked live (2026-12-06): the shortcut opening and hiding the list at the tray icon, Enter and Shift+F10 on the icon, the shortcut in the tray menu, recording a new one, and Tab through the list, Settings and the setup. |

---

## 8. Decisions (agreed 2026-12-03)
1. Toasts by default: Needs permission, Needs answer, Error. Done only for turns > 30 s.
2. Packaging: unpackaged first, MSIX later. *(Revised 2026-12-07: unpackaged with Velopack for install and updates, §10.)*
3. "Done (unseen)" clears **only when the user clicks the session's row** in the session window (or sends a new prompt). Opening the window or switching to the terminal yourself doesn't count. No timeout, so the "auto idle" setting in §4.5 is dropped. *(Revised 2026-12-03.)* Clicking the session's notification counts too, and the `markSeenOnTerminalFocus` setting (on by default since beta.4) makes bringing its terminal window to the front count. *(Added 2026-12-04.)*
4. Only Windows Terminal needs "focus" support.
5. The hook is registered **once, globally**, in `~/.claude/settings.json`, pointing at a fixed copy in `%LOCALAPPDATA%\TrayBuddy\hook\` (dev: `tools/dev/deploy-hook.ps1`; the exe also has `--install`, `--uninstall`, `--status`).
6. **Only sessions in a Windows Terminal window are shown** by default. Headless (`claude -p`) and editor-hosted sessions are tracked but hidden; a menu toggle shows them.
7. **Left click opens an acrylic session window**, anchored above the tray corner and grouped by status (§4.2). **Right click is commands only** (§4.3).
8. **The app is renamed Tray Buddy** (`TrayBuddy` in code, files and names), so it isn't tied to Claude Code if it later reports on other tools. Only git history keeps the old name: nobody else had installed it, so there is no migration code. *(Agreed 2026-12-07.)*

## 9. Verified toolchain (2026-12-03)
- .NET SDK 10.0.402 builds an unpackaged WinUI 3 app with `dotnet build` (Microsoft.WindowsAppSDK 2.7.0 + H.NotifyIcon.WinUI 2.4.1).
- Native AOT works through VS Build Tools 2026 (MSVC 14.51), but `vswhere.exe` must be on PATH (`C:\Program Files (x86)\Microsoft Visual Studio\Installer`).
- Claude Code 2.1.335 (has hooks).

## 10. Packaging, versioning and updates (agreed 2026-12-07; steps 1–6 built; updates checked live with betas and the first stable release 0.1.0, 2026-12-08)

Goal: someone else installs the app, and later versions (features, fixes) reach them on their own, without losing their settings or leaving Claude Code pointing at a missing hook.

### 10.1 Where it stood (before step 1)
- `dotnet publish` gives an unpackaged, self-contained folder with the AOT hook in `hook\`; it is zipped by hand. 96 MB zipped, 241 MB unpacked, much of it Windows App SDK parts the app doesn't use (DirectML, `Microsoft.Asg.SemanticIndex…`).
- No version is set (everything is 1.0.0, `app.manifest` says `1.0.0.0`), and there are no git tags. About already shows `InformationalVersion`.
- `settings.json` has no schema version, and `SettingsStore.Save` writes only the keys it knows: a key added by a newer version is lost when an older one saves.
- Already ready for upgrades: `setupCompleted` + `FirstRunSetup.Version` (§4.6), and the hook copy in `%LOCALAPPDATA%\TrayBuddy\hook\`, which stays put while the app changes and is replaced at startup when the app carries another version (§5).

### 10.2 Packaging: Velopack
| Option | Updates | Why not / why |
|---|---|---|
| Zip | By hand | Fine for testers; no update path. |
| MSIX (sideload or Store) | App Installer / Store | Sideloading needs a certificate the PC trusts; packaged apps get AppData writes redirected, which fights Claude Code running the hook from `%LOCALAPPDATA%`; Start with Windows and notification registration would change (`StartupTask`). The Store may come later as a second channel. |
| Inno Setup / WiX | Write our own | A classic installer, but the updater is ours to build and keep. |
| **Velopack** | Built in (GitHub Releases, delta packages, channels) | **Chosen.** Per-user, no admin, a fixed install path (`%LOCALAPPDATA%\<packId>\current\`) so the Run key and notification registration stay valid across updates; hooks for first run, update and uninstall. |
| winget | Through winget | A channel, not a format: later, a manifest pointing at the Velopack `Setup.exe`. |

- **packId `TrayBuddy`, files laid out the way Velopack expects** (agreed 2026-12-07, made in the rename to Tray Buddy, §8 decision 8). Velopack installs into `%LOCALAPPDATA%\<packId>\`, replaces only `current\` on an update, deletes the whole folder on uninstall, and advises `%AppData%\<packId>` for data that must outlive it:

  ```
  %APPDATA%\TrayBuddy\                 kept: what the user chose
      settings.json
      state.json                       (§10.4)
  %LOCALAPPDATA%\TrayBuddy\            machine-local, disposable; Velopack's root
      current\ Update.exe TrayBuddy.exe   (Velopack)
      hook\TrayBuddy.Hook.exe          fixed path for Claude Code, outside current\ so updates leave it
      sessions\*.jsonl
      app.log, hook-errors.log
  ```

  No `%LOCALAPPDATA%\Programs\` folder. `AppPaths` stays a set of fixed paths, so development and zip builds behave like installed ones.

  **Checked with a real install (2026-12-07):** an update (`Update.exe apply`) replaces only `current\` and keeps `hook\`, `sessions\` and `app.log`. Setup, though, **empties the folder** when it installs, also over an existing install: the hook, journals and log go. Nothing lost matters (journals rebuild, the log restarts), but Claude Code's entries would point at a missing hook, so the after-install hook deploys it again at once (`HookStatusService.DeployIfRegistered`), and the app does too at startup whenever our entries are registered. Velopack adds `Update.exe`, `packages\` and a `Tray Buddy.exe` launcher beside `current\`. Not checked: an install moved elsewhere with `--installto`.

  **Setup asks to overwrite whenever the folder isn't empty** (read in Velopack 1.2.161's `install.rs`, seen 2026-12-08): it checks for files, not for an install, so `hook\` and `sessions\` left by a development build or the portable zip make it say Tray Buddy is already installed. Overwriting is safe (the folder is moved aside, then deleted once the install succeeds, or put back if it fails). Updates never ask: `Update.exe` replaces `current\` without that check. **Kept as it is (decided 2026-12-08):** moving our files to a folder of their own would only spare developers and people moving from the portable zip to the installer.
- **Velopack 1.2.161, pinned** (checked 2026-12-07): Velopack left 0.x in May 2026 (1.0.1), and 1.2.161 (2026-09-29) is the latest stable release on GitHub and NuGet. It is pinned in `Directory.Packages.props`, and the `vpk` tool at the same version in `dotnet-tools.json`. Raise both on purpose, after reading the release notes, never through a floating range.
- **Updates behind an interface** (built): the app talks to an `IUpdateService` (`CanUpdate`, `ReadyVersion`, `CheckAndDownloadAsync`, `ApplyOnExit`), and only `VelopackUpdateService` references Velopack's update API. Everything that installs or uninstalls stays in plain classes that the Velopack hooks call (`HookInstaller`, `StartupEntry`, `HookStatusService.DeployIfRegistered`). If Velopack stalls, Inno Setup + NetSparkle replaces only that class, `Program.cs` and the release workflow.
- **Own `Main`** (built, `Program.cs`, `DISABLE_XAML_GENERATED_MAIN`): `VelopackApp.Build()…Run()` first (it runs the installer's hooks and applies an update downloaded but not applied), then what the generated `Main` did. The single-instance mutex stays.
- **Notifications:** installed, `VelopackApp` gives the process the AUMID `velopack.TrayBuddy` (the Start menu shortcut's too), and the notification registration follows it (checked: name "Tray Buddy" and the installed icon). Development builds keep the path-based registration.
- **Uninstall cleans up after us** (built, `UninstallCleanup`, checked with a real uninstall): our entries in `~/.claude/settings.json` (otherwise every Claude Code event runs a missing exe, with a backup), the Run value if it starts this copy, and the notification registration; then Velopack deletes the root and the Start menu shortcut. Settings and `state.json` stay in `%APPDATA%`, so a reinstall finds them. Claude Code sessions already open keep their hooks until restarted.
- **Packing:** `tools/dev/pack.ps1` publishes the app self-contained and the AOT hook into its `hook\` folder, then runs `vpk pack` (`--packId TrayBuddy`, version from MinVer, Start menu shortcut only) into `artifacts\releases`: `TrayBuddy-win-Setup.exe` (~110 MB), the full package (~103 MB), a delta from the previous release there (~270 KB between two builds), a portable zip, and the feed files.
- **Setup's splash** (built 2026-12-08): while `Setup.exe` installs it shows `tools/dev/InstallerSplash.png` (`--splashImage`), a light card with the app icon, "Tray Buddy" and "Installing…", with a thin outline because the window has no frame or shadow. Velopack draws its progress bar as a solid 12 px strip across the image's bottom edge, green unless told otherwise, so the card is square at the bottom with a track there, and `--splashProgressColor` is the icon's blue (`#4D6DD1`). The image is shown at its pixel size times the screen's scale, so it is drawn for 100 % (400 × 220) and looks a little soft above that. Nothing shows with `Setup.exe --silent` (which also doesn't start the app afterwards); without it the splash shows however Setup is started, winget included unless it passes `--silent`. Drawn by `tools/icon` (`SplashArt`).

### 10.3 Versioning (built 2026-12-07)
- SemVer, **git tags as the only source** (`v0.1.0`): MinVer 8 in `Directory.Build.props` (`MinVerTagPrefix` `v`, `MinVerMinimumMajorMinor` 0.1), so App, Core and Hook share one number. A build on a tag is that version; any other commit is `0.1.0-alpha.0.<height>` until the first tag, then `<next patch>-alpha.0.<height>`. About shows it without the `+commit` part; the exe's file version is `X.Y.Z.0`.
- MinVer needs the git history at build time: CI checks out with `fetch-depth: 0`.
- `app.manifest` keeps `assemblyIdentity version="1.0.0.0"`: that is the side-by-side identity Windows uses for the manifest, not the app's version, and nothing shows it. The version people see comes from the file version resource.
- `0.x` until the first public release; `feat` raises the minor, `fix` the patch, a breaking change the minor while below 1.0 (`bump-minor-pre-major`).
- **release-please** (`.github/workflows/release-please.yml`, `release-please-config.json`, `.release-please-manifest.json`) runs on pushes to `main`: it reads the Conventional Commits, keeps a release PR open with the bump and `CHANGELOG.md`, and on merge tags `vX.Y.Z` and makes the GitHub release. The first release is 0.1.0. The release PR changes only `CHANGELOG.md` and `.release-please-manifest.json`, release-please's own record of the last version; builds read only the tag. The changelog is also the in-app release notes.
- The repository must allow GitHub Actions to create pull requests (Settings → Actions → General).
- **For step 5:** a tag or release made with the workflow's `GITHUB_TOKEN` does not start other workflows, so the release build runs as a job in the same workflow when release-please reports `release_created`, not on a tag push.

### 10.4 Settings and state across versions (built 2026-12-07)
- **Two files:** `settings.json` stays the user's preferences (hand-editable). The app-owned `state.json` (`AppState`, `AppStateStore`) holds `lastRunVersion`, `firstInstalledVersion` and `lastUpdateCheck` (when the app last looked for a new version, shown on About, §10.6). No skipped version: the update modes cover not installing one. `setupCompleted` stays in `settings.json`: moving it would be a migration with nothing gained.
- **`schemaVersion` in `settings.json`** (`SettingsSchema`): an integer separate from the app version, raised only when the format changes; missing or unusable means 1. Written first in the file. The current version is the number of migration steps plus one, so adding a step raises it.
- **Migrations on the raw JSON** before deserializing: an ordered list of steps on a case-insensitive `JsonObject`, for renamed keys and changed types. At startup an older file is copied to `settings.v{n}.bak.json` and rewritten in the current format; a live reload migrates in memory only. There are no steps yet. `tests/fixtures/settings/settings.v1.json` is a real version 1 file with every setting changed; each new step gets a test that runs it on the previous version's fixture.
- **Downgrade-safe:** saving keeps every key the build doesn't know (from a newer version, or typed by hand), merged from the file being replaced after migrating it. Done on save rather than with `[JsonExtensionData]`, because `AppSettings` is a record compared to notice changes, and a dictionary in it would make every reload look like a change. A file whose `schemaVersion` is newer than the build knows is read as well as possible and never written: changes then last until the app exits, and the log says so once. `state.json` keeps unknown keys with `[JsonExtensionData]`.
- **Upgrade steps:** at startup, `AppStateStore.RecordRun` returns the previous and running versions and saves the running one; the app logs a first run or a version change. Silent hook re-registration uses it in step 3. There is no "Updated to X" notification (§10.6: no notifications for updates); About links the running version's release notes instead.

### 10.5 Everything else that outlives a version (built 2026-12-07)
- **Claude Code hook entries:** if a version subscribes to other events, `Check` reports `NeedsRepair`. At startup, when `state.json` shows another version ran last (or none was recorded) and our entries are present but out of date, the app reinstalls them without a message (`HookUpgrade.ShouldRepair`, `HookStatusService.RepairAfterVersionChangeAsync`; it merges and backs up), so nobody has to click Repair. Nothing is added for someone who never connected the hook or removed it, and with the same version a broken registration is left to the user's Repair.
- **Hook ↔ app protocol:** the envelope starts with `"v": 1` (`HookEnvelope.Version`), also in the session journals. It is raised only when a change would make an older app misread a line (a field renamed, or its meaning changed); a new optional field doesn't raise it, because the parser ignores fields it doesn't know and treats missing ones as absent. A line without `v` is version 1 (every journal from before the field, kept as the Phase 0 fixtures and tested as such); a line from a newer version is skipped. During an update an old hook can talk to a new app and the other way round only for a moment, because the app replaces the deployed hook at startup.

### 10.6 Updates in the app
- **Built in step 4, without UI:** an installed copy checks at startup and every 6 hours, downloads in the background, and applies on exit (`WaitExitThenApplyUpdates`, silent, no restart); a version downloaded and not applied is applied by `VelopackApp` at the next start. Development builds and copied folders don't check (`CanUpdate`). The source is the repository's GitHub releases (`GithubSource`, unauthenticated, 60 requests an hour per IP). The repository is public since 2026-12-08, so the check reaches the releases without a token (checked: the releases API answers 200).
- **The update UI (step 6, agreed and built 2026-12-08, checked live with betas the same day, see below):** everything about updates lives on the **About** page; there are **no Windows notifications** for updates (no "update available", no "updated to X"). The signs outside the About page are a **small yellow dot on the ⚙ button** of the session list and the same dot on the **About card** of the settings home, which lead the way there.

  **Settings** (`settings.json`):
  - `updateMode`, three choices, one combo box on About (*When a new version is out*):
    | Value | Label | Checks | Downloads | Installs |
    |---|---|---|---|---|
    | `automatic` (default) | Download and install automatically | at startup and every 6 hours | at once | when Tray Buddy exits, or at its next start (`VelopackApp` auto-apply, so a PC that is only ever shut down still gets it) |
    | `download` | Download, and let me choose when to install | same | at once | only with **Restart to update** on About; never on exit or at startup |
    | `off` | Don't check for updates | never on its own; **Check for updates** on About still works | when a check finds one | only with **Restart to update** |
  - `updateChannel`, `stable` (default) or `beta`, a combo box on About (*Update channel*). Beta also reads GitHub pre-releases (§10.10); changing it checks again at once unless `updateMode` is `off`. **Choosing Beta asks first** (added 2026-12-08): "Get beta versions?" warns that betas are less tested and may be unstable, with **Switch to Beta** and **Cancel** (the default, which puts Stable back). Going back to Stable doesn't ask. Going back to stable keeps the beta until a stable version passes it, and a beta already downloaded still installs (Velopack applies it at startup before our code runs).
  - `Program.Main` reads `updateMode` before `VelopackApp.Run` (`SettingsStore.TryLoad`, read-only) and turns Velopack's install-at-startup off unless it is `automatic`.

  **The yellow dot** on ⚙ shows while a downloaded version **waits for the user**: in `download` and `off` mode. In `automatic` mode it installs by itself, so there is nothing to ask. The button's tooltip and accessible name become "Settings — update ready". On the About card the dot sits before the arrow, and the card's description reads "An update is ready to install" instead of "Version, updates and files", which screen readers also read. Both dots are Windows' yellow (`#FFB900`) in both themes, with a ring in the window's background so they stay clear of what they sit on (`UpdateDotStyle` in `App.xaml`). The rules (`UpdatePolicy`, Core, tested): checks on its own, installs on exit, installs at startup, shows the dot.

  **About** gets an *Updates* section under the version card:
  1. **Status card**, one at a time:
     - *You're up to date* · "Last checked today at 14:02" · **Check for updates**
     - Never checked yet: *Not checked yet* ("Tray Buddy checks at startup and every few hours"), or *Updates are off* ("Tray Buddy only checks when you ask it to")
     - *Checking for updates…* (a progress ring, the button disabled)
     - *Downloading version 0.3.0…* · the percent
     - *Version 0.3.0 is ready* · "It installs when Tray Buddy exits." (automatic) or "Select Restart to update when you're ready." (closing and reopening doesn't install it in these modes) · **Restart to update** (accent) · *What's new* (its GitHub release)
     - *Couldn't check for updates* · "Check your connection and try again." · **Try again** (the details go to the log). A version downloaded earlier stays *ready* instead
     - In a development build or a copied folder: *Updates come with the installed app*, and the update controls disabled.
  2. **When a new version is out** (`updateMode`).
  3. **Update channel** (`updateChannel`): *Stable* or *Beta: new versions first, with rough edges*.

  The version card shows "· Beta" after the version when a beta runs, and links *What's new in this version* to its release when installed.

  **Restart to update:** the app exits as from the tray menu (journals and settings saved), and Velopack installs the version and starts the app again (`WaitExitThenApplyUpdates(…, restart: true)`). The exit runs after the click is over (a queued `RequestExit`: exiting inside the session window's click closed the window under it and crashed beta.1 before anything was installed), and the update is handed to Velopack first, before anything is closed, so it installs however the rest of the exit goes.

  **Checked live (2026-12-08, `0.1.0-beta.1` to `beta.4` from GitHub):**
  - **Deltas:** beta.1 found beta.2 on the Beta channel, downloaded only its delta and rebuilt the full package from it in about 10 s, then deleted the old full package and the delta (`velopack_TrayBuddy.log`). Each later release carried a delta.
  - **Automatic:** the downloaded version installed when the app was quit from the tray, silently and without starting it again.
  - **Download, and let me choose:** the update waited; closing and reopening the app didn't install it, as designed.
  - **Restart to update crashed in beta.1** before anything was installed (*The WinUI Desktop Window object has already been closed*). Fixed for beta.3 as described above. Because the button runs the installed version's code, the fix could only be checked from beta.3 to beta.4; there it closed the app, installed the update and started it again.
  - **From a beta to its stable version** (`0.1.0-beta.4` to `0.1.0`, on the Beta channel): found as newer, downloaded as the **full** package (no delta: the release had none, being the first stable one), applied with *Restart to update*; About then showed `0.1.0` without "· Beta".
  - **Not yet seen live:** an update between two stable versions (the first stable delta), and *Updates are off*.

  **Built as:** `UpdateController` (App) owns the checks, the 6-hour timer, the status and *Restart to update*, and follows the two settings; `IUpdateService` gains the channel, download progress and restarting; `state.json` records `lastUpdateCheck` (§10.4); `UpdatesViewModel` binds About.

### 10.7 Release pipeline (GitHub Actions; built 2026-12-08, first stable release 0.1.0 the same day)
- **Releasing a stable version** (done for 0.1.0, 2026-12-08):
  1. **`develop` into `main`:** a PR from `develop`, merged with a **merge commit**, never squash or rebase. Squashing would lose release-please's per-commit changelog and split the two branches' history.
  2. **The release PR:** release-please then updates its PR (*chore(main): release X.Y.Z*, with `CHANGELOG.md` and the manifest). Read it, then merge it. That tags `vX.Y.Z`, makes the GitHub release with the changelog as its notes, and runs the `release` job (below).
  3. **`main` back into `develop`:** a PR from `main` itself, merged with a merge commit. The default branch then has the changelog, development builds count from the new tag, and `main` stays `develop` plus nothing.
  - The first release ignored the beta tags: release-please only takes a release as its last one if its version is the manifest's, and the manifest was empty, so it started from `initial-version` 0.1.0. Its changelog lists every commit since the start (137 entries); later ones list only what changed since the previous release.
- **`main` is protected** by a ruleset (*main*, 2026-12-08), with no one able to bypass it:
  - **Restrict deletions:** this matters because the repository deletes a PR's head branch after merging, and step 3's head is `main`.
  - **Block force pushes.**
  - **Pull requests required:** 0 approvals, since it's a one-person project; merge commits only; no extra approval for unattributed changes.
  - **No required status checks:** CI doesn't run on release-please's PR, because a PR opened with a workflow's token starts no workflows, so a required check could never pass.
  - `develop` has no rules.
- **Every PR** (`.github/workflows/ci.yml`, `windows-latest`): `dotnet test -c Release`, then `tools/dev/pack.ps1` as a release would, so packing is tried on every change; the portable zip is kept as an artifact for 14 days.
- **A release** (the `release` job in `release-please.yml`, after release-please reports `release_created`, §10.3): check out the new tag with the whole history; test; `vpk download github` fetches the latest release's full package so the pack makes a delta from it (with no release yet it says so and carries on); `pack.ps1`; check that the build is the tag's version; `vpk upload github --merge` adds what the pack made (`Setup.exe`, the portable zip, the full and delta packages) to the release release-please made. Not yet: signing. First run for 0.1.0 (2026-12-08): `Setup.exe` (105 MB), the portable zip and the full package (97 MB each), and a feed listing only 0.1.0.
- **Each release's feed lists only its own packages** (fixed 2026-12-08; the first version of the job uploaded the whole local `releases.win.json`). The app reads the `releases.win.json` of the 10 newest GitHub releases and downloads each file from the release whose feed names it, so a feed naming the previous release's packages would send copies a few versions behind to files that aren't there (they then fall back to the full package). `vpk upload github` writes the feed from this pack's files only; `--merge` adds to the release release-please already published and leaves its notes, the changelog, alone.
- **Betas** are GitHub pre-releases published by their own workflow, `beta.yml` (§10.10).
- **Signing:** unsigned, SmartScreen warns on `Setup.exe` and the app. Azure Trusted Signing (cheap, monthly) or SignPath's free plan for open source.

### 10.8 Size
Reference only the Windows App SDK parts the app uses (WinUI, notifications, app lifecycle) instead of the whole package, and measure the result. Deltas keep updates small either way; this is the first download.

### 10.9 Order (one small PR each)
1. Versioning: tags, MinVer, release-please.
2. Settings `schemaVersion`, migrations, unknown keys kept; `state.json` with `lastRunVersion`.
3. The envelope's `v` field; silent re-registration on a version change.
4. Velopack: check and pin the version, `IUpdateService`, own `Main`, packId, uninstall cleanup.
5. The release workflow: stable (built, used for 0.1.0, §10.7), betas (built and used for 0.1.0-beta.1 to beta.4, §10.10), then signing.
6. Update UI: the update mode and channel on About, and the dot on ⚙ (built and checked live 2026-12-08, §10.6).
7. Size, then winget.

### 10.10 Beta channel (agreed 2026-12-07, publishing reworked and built 2026-12-08, four betas released the same day)
- **Versions:** SemVer prereleases, `v0.4.0-beta.1`, `-beta.2`, … then `v0.4.0`. MinVer reads prerelease tags, and SemVer orders them correctly (`0.4.0-beta.2` < `0.4.0` < `0.4.1-beta.1`).
- **A beta is a GitHub pre-release, not a Velopack channel** (decided 2026-12-08, after reading Velopack 1.2.161's `GithubSource` and `UpdateManager`). Betas are packed like stable versions into the default channel (`win`). The app's GitHub source reads the `releases.win.json` of the 10 newest releases, skipping pre-releases unless told to include them, and takes the highest version. So stable users never see betas, and beta users get the newest of both with nothing uploaded twice. A separate `beta` channel was dropped: every stable release would have had to be packed and uploaded again for it, and the two packs of one version can't share a GitHub release because Velopack's package names carry no channel.
  - Deltas: a beta's delta is made from the newest release, betas included; a stable version's from the newest stable one. Going from a beta to its stable version finds a delta made for another base, which fails to apply, and Velopack falls back to the full package (~100 MB) once.
  - Only the 10 newest releases are read (`GetReleases` asks GitHub for one page of 10, newest first, and drops pre-releases afterwards). With more than 10 betas above the newest stable version, a stable user still on an older stable version doesn't find that newest one until the next stable release. Users already on it lose nothing, and new installs come from `Setup.exe`. Unlikely to matter; a stable release puts it right.
- **Releasing a beta** (built: `.github/workflows/beta.yml`): run by hand from the Actions tab on `develop`, typing the version (`0.4.0-beta.1`). It refuses another branch, a version that isn't `X.Y.Z-beta.N`, or one not newer than every tag. Then it tags `develop`'s head locally (so MinVer gives the build that version), tests, downloads the newest release (`--pre`) for the delta, packs, checks the version, pushes the tag, makes a GitHub pre-release with notes generated from the merged PRs, and adds the packages with `vpk upload github --merge`. release-please on `develop` was dropped: it keeps one version record per branch, so after a stable release from `main` it would go on counting betas of the old version.
- **Stable versions** stay with release-please on `main` (§10.3, §10.7); merging `develop` into `main` and then the release PR gives the stable version (steps in §10.7). A hotfix branched from `main` ships a stable fix without waiting for the beta.
- **Joining** (built in step 6): the *Update channel* box on About (`updateChannel`, §10.6), Stable by default. It only tells `VelopackUpdateService` to create its `GithubSource` with `prerelease: true`; the channel stays the default.
- **Leaving:** turning the switch off keeps the beta until a stable version passes it; no downgrade by default. A "Go back to stable now" (Velopack's `AllowVersionDowngrade`) can come later. Either way the downgrade-safe settings in §10.4 are what make this safe.
- **Visible:** About shows the full version with a "Beta" label; its *What's new* link opens the beta's release; the hook is replaced on every version change, betas included (§5).
