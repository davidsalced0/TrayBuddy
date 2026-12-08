# How Tray Buddy sees your sessions

Tray Buddy shows what each Claude Code session on your computer is doing. This page explains how it finds out, exactly what it gets, what it keeps, and how to check all of it yourself.

**In short:** Tray Buddy never stores or sends your prompts or Claude's replies. Claude Code's hooks pass it only what a session is doing. Everything stays on your computer, and the only thing Tray Buddy fetches from the internet is its own updates.

## How the hooks work

[Hooks](https://code.claude.com/docs/en/hooks) are a Claude Code feature: entries in Claude Code's settings that name a program to run at certain moments of a session, such as when you send a prompt, before and after a tool runs, or when a turn ends.

When you add Tray Buddy's hooks (in the first-run setup, or in **Settings → Claude Code hooks**), Tray Buddy edits one file: your Claude Code settings, `~/.claude/settings.json`. It adds one entry per event, each running Tray Buddy's hook helper, `%LOCALAPPDATA%\TrayBuddy\hook\TrayBuddy.Hook.exe`. Your other settings and hooks are left as they are, and the file is backed up first (see below).

Then, at each of those moments:

1. **Claude Code runs the hook helper** and hands it the event's details, as Claude Code does for every hook.
2. **The hook helper keeps only a short list of fields** and drops everything else (see the next section). It never writes anything back to Claude Code, so it can't change what Claude sees or does.
3. **It passes what's left to Tray Buddy** over a named pipe, `TrayBuddy-<your user name>`. A named pipe is a channel between programs on the same computer, and this one is only for your Windows account.
4. **It notes the event in the session's journal**, so that Tray Buddy can catch up if it starts after the session did.

If Tray Buddy isn't running, the hook helper still writes the journal and gives up on the pipe after a fifth of a second. It always exits quickly and successfully, so it never holds up Claude Code.

## What the hook helper passes on

Claude Code gives a hook everything about the event, including your prompt, the tool's full input and output, and Claude's messages. **The hook helper removes all of that before anything leaves it.** The filter is an allow-list (`PayloadSanitizer`): a field Claude Code adds in the future is dropped unless Tray Buddy is changed to keep it.

What Tray Buddy receives:

| Field | Example | Why |
|---|---|---|
| Session ID and event name | `PreToolUse` | To tell sessions apart and know what happened |
| Working folder | `C:\src\my-app` | The session's name in the list |
| Transcript path | `~\.claude\projects\…\<id>.jsonl` | For the interrupt check (below) |
| Model and permission mode | `plan` | Shown on the row, if you turn that on |
| Tool name | `Bash` | The current step |
| **A short summary of the tool call**, at most 80 characters | `npm test`, `Program.cs`, `docs.github.com` | The current step's label |
| Claude Code's notification text | "Claude needs your permission to use Bash" | Why a session needs you |
| Claude Code's error description, when a turn fails | (Claude Code's own message) | Why a session stopped |
| Running subagents and background tasks: type, status and a short description | `Explore`, "Find the config files" | The subagents shown on the row |
| Which Claude Code process and shell ran it | process IDs | Finding the session's terminal window |

**What the tool summary is,** for the main tools:
- **Shell commands** (Bash, PowerShell): the command's first line, cut to 80 characters.
- **File tools** (Read, Edit, Write): the file's name only, not its folder or contents.
- **Searches:** the search pattern or query.
- **Web fetches:** the site's host name only.
- **Subagents:** their short description.

Everything else is never passed on: the text of your prompts, Claude's replies and thinking, tool input beyond that summary, tool output, file contents, and the summaries Claude Code writes when it compacts.

## The transcript check

Pressing **Esc** to interrupt Claude, or turning down a permission request, doesn't fire any hook, so a session would look busy forever. To catch that, while a session is working or waiting for you, Tray Buddy reads the new lines of its transcript, the file Claude Code keeps the conversation in, about once a second (`TranscriptWatcher`).

It looks for one thing: the line Claude Code itself writes when a turn is interrupted ("[Request interrupted by user", `TranscriptInterruptDetector`). Lines without that text are skipped without being parsed, and nothing from the transcript is kept, shown, logged or sent anywhere. It stops reading as soon as the session is done or idle.

## What Tray Buddy looks at on your computer

To show a session's details, Tray Buddy also checks, locally:
- **The processes Claude Code started:** to find the session's terminal window and tab, and to add up the session's memory if you show it.
- **Git, in the session's working folder:** the branch and the number of changed files, and only if you turned those details on (`git status --porcelain`, which lists file names, not changes). Tray Buddy keeps only the count.

## What Tray Buddy stores, and where

| Where | What | How long |
|---|---|---|
| `%LOCALAPPDATA%\TrayBuddy\sessions\` | One journal per open session: the filtered events above | Started over when a session starts or finishes a turn, deleted when the session ends |
| `%LOCALAPPDATA%\TrayBuddy\app.log` | What Tray Buddy did: sessions changing status (with the tool summary), hooks added, errors | Up to 256 KB, then moved to `app.log.1`, replacing the previous one |
| `%LOCALAPPDATA%\TrayBuddy\hook-errors.log` | The hook helper's own failures | Up to 64 KB |
| `%APPDATA%\TrayBuddy\settings.json` and `state.json` | Your Tray Buddy settings; the first and last version that ran, and when updates were last checked | Until you delete them |
| `%APPDATA%\TrayBuddy\backups\` | Copies of `~/.claude/settings.json` from before Tray Buddy changed it | The 5 latest |

Uninstalling Tray Buddy deletes everything in `%LOCALAPPDATA%\TrayBuddy`. It keeps `%APPDATA%\TrayBuddy`, in case you install it again; delete that folder to remove your settings and the backups too.

## What leaves your computer

Only update checks. Every few hours, and when you select **Check for updates** in About, Tray Buddy asks GitHub for this project's [releases](https://github.com/davidsalced0/TrayBuddy/releases), and downloads a new version from there if there is one. You can turn the checks off in **Settings → About**.

There is no telemetry, no analytics, no account and no other server. Session details, logs and settings are never sent anywhere.

## Checking it yourself

Tray Buddy is open source, so you don't have to take this page's word for it:
- **The filter:** [`PayloadSanitizer.cs`](../src/TrayBuddy.Core/Events/PayloadSanitizer.cs) and [`ToolSummary.cs`](../src/TrayBuddy.Core/Events/ToolSummary.cs) decide what the hook helper passes on.
- **The transcript check:** [`TranscriptInterruptDetector.cs`](../src/TrayBuddy.Core/Transcript/TranscriptInterruptDetector.cs) is the only code that reads transcript lines.
- **The files:** the journals and logs are plain text, so you can open them and see exactly what was kept.
- **The hook helper's output:** run `TrayBuddy.Hook.exe --dry-run` with an event on its input, and it prints what it would pass on.
- **Removing the hooks:** do it in **Settings → Claude Code hooks → Remove the hooks**, or delete the entries that mention `TrayBuddy.Hook.exe` from `~/.claude/settings.json`. Claude Code then stops running the hook helper once its sessions restart.
