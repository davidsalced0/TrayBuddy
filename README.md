<div align="center">

<img src="src/TrayBuddy.App/Assets/AppIcon.png" alt="The Tray Buddy logo: a round blue buddy with two violet leaves on top" width="128" height="128">

# Tray Buddy

**Your Claude Code sessions, at a glance from the Windows tray.**

[![Latest release](https://img.shields.io/github/v/release/davidsalced0/TrayBuddy?label=release&color=4D6DD1)](https://github.com/davidsalced0/TrayBuddy/releases/latest) [![Windows 11](https://img.shields.io/badge/Windows-11-89C3F4)](#install) [![Built with WinUI 3](https://img.shields.io/badge/WinUI-3-9479E0)](https://learn.microsoft.com/windows/apps/winui/winui3/) [![MIT License](https://img.shields.io/badge/license-MIT-C7B5F7)](LICENSE)

[Install](#install) · [What it does](#what-it-does) · [How it works](#how-it-works) · [Building from source](#building-from-source)

</div>

<br>

A Windows tray app that shows the live state of every [Claude Code](https://code.claude.com/docs/en/overview) session running in your terminals, and tells you when one needs you.

Run a few Claude Code sessions side by side, go do something else, and the little buddy in the tray shows how they're doing: busy, waiting for your permission or an answer, done, or stuck.

## What it does

- **A tray icon that follows your sessions.** Its face shows the most urgent one: typing dots while Claude works, wide eyes looking around when a session needs you, happy eyes when a turn is done, a cross on an error.
- **A session list** (left click, or **Ctrl+Alt+Shift+K**), grouped by status: what each session is doing ("Bash: npm test"), its branch, how long it has been at it. Click a session to bring up its terminal.
- **Notifications** when a session asks for permission, asks you a question or has a plan ready, when one fails, and when a long turn finishes. Nothing pops up for a terminal you're already looking at, and *Do not disturb* silences it all for a while.
- **Settings** for what each session shows, light or dark windows, the tray icon's look, notifications, the shortcut and starting with Windows.

## Install

1. Download `TrayBuddy-win-Setup.exe` from the [latest release](https://github.com/davidsalced0/TrayBuddy/releases/latest).
2. Run it. It installs for your Windows user only (no administrator rights needed), adds Tray Buddy to the Start menu and starts it.
3. The first-run setup adds Tray Buddy's hooks to Claude Code's settings and lets you pick the rest. Claude Code sessions that were already open need a restart before they show up.

The installer isn't signed yet, so Windows SmartScreen may say *Windows protected your PC*: choose **More info**, then **Run anyway**.

**Requirements:** Windows 11 on x64 (Windows 10 version 2004 or later may work, but isn't tested), and the Claude Code CLI.

### Updates

Tray Buddy updates itself: it checks GitHub for a new version at startup and every few hours, downloads it in the background, and installs it when you exit the app, so it never interrupts you. Your settings carry over.

### Uninstall

Uninstall it from **Settings → Apps → Installed apps**. That also removes Tray Buddy's entries from Claude Code's settings (backing the file up first), its Start with Windows entry and its notifications. Your Tray Buddy settings stay in `%APPDATA%\TrayBuddy`, in case you install it again; delete that folder to remove them too.

## How it works

Claude Code runs a command at each step of a session (a [hook](https://code.claude.com/docs/en/hooks)). Tray Buddy adds a small helper, `TrayBuddy.Hook.exe`, as a hook for the events it needs; the helper passes each event to the tray app, which works out what every session is doing. It doesn't read your terminal's screen. The helper passes on only what a session is doing, never your prompts or Claude's replies.

What it changes on your PC:

| Where | What |
|---|---|
| `~/.claude/settings.json` | Tray Buddy's hook entries, added next to your own hooks, which it leaves alone. The file is backed up first, to Tray Buddy's own folder (below). You can remove the entries from Settings → Claude Code hooks. |
| `%LOCALAPPDATA%\TrayBuddy\` | The app, the hook helper, session journals and logs. |
| `%APPDATA%\TrayBuddy\` | Your settings (`settings.json`, which you can also edit by hand), and in `backups\` the 5 latest copies of Claude Code's settings from before Tray Buddy changed them. |

Everything stays on your PC. The only connection Tray Buddy makes is to GitHub, to check for updates.

**[How Tray Buddy sees your sessions](docs/privacy.md)** explains exactly what the hooks pass on, what Tray Buddy keeps, and how to check it yourself.

## Building from source

You need Windows, the .NET SDK named in [`global.json`](global.json), and, to publish the hook helper (Native AOT), Visual Studio's C++ build tools (*Desktop development with C++*).

```powershell
dotnet build             # build everything
dotnet test              # run the tests
./tools/dev/pack.ps1     # build the installer into artifacts\releases
```

[`PLAN.md`](PLAN.md) is the design: how sessions are tracked, every state, the UI, and how packaging, versioning and updates work.

## License

The code is released under the [MIT License](LICENSE).

The Tray Buddy name and logo (the buddy icon in all its forms, and the installer's splash) are not covered by that license. If you publish a fork or your own version, please give it a name and icon of its own.

## Trademarks

Tray Buddy is not affiliated with or endorsed by Anthropic. Claude and Claude Code are trademarks of Anthropic, PBC.
