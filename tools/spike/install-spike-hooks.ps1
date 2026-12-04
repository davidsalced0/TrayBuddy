<#
.SYNOPSIS
    Registers (or removes) the Phase 0 logging hook for every relevant Claude Code event.

.DESCRIPTION
    Merges hook entries into a Claude Code settings file. By default it uses this
    repo's .claude/settings.local.json (git-ignored), so only sessions started in
    this folder are logged. Use -Scope User to log every session on the machine
    (~/.claude/settings.json).

    The merge never touches other hooks: our entries are found by the script path
    in their command. A timestamped backup is written before every change.

.EXAMPLE
    ./tools/spike/install-spike-hooks.ps1                 # project-local, synchronous
    ./tools/spike/install-spike-hooks.ps1 -Async          # don't block Claude (ordering may be less exact)
    ./tools/spike/install-spike-hooks.ps1 -Scope User
    ./tools/spike/install-spike-hooks.ps1 -Uninstall
#>
param(
    [ValidateSet('Project', 'User')]
    [string]$Scope = 'Project',
    [switch]$Async,
    [switch]$Uninstall
)

$ErrorActionPreference = 'Stop'

# Events to log. Deliberately NOT included: WorktreeCreate/WorktreeRemove (a hook
# there replaces Claude's own behavior), and noisy ones (FileChanged,
# InstructionsLoaded, ConfigChange, Task*).
$events = @(
    'SessionStart', 'SessionEnd',
    'UserPromptSubmit',
    'PreToolUse', 'PostToolUse', 'PostToolUseFailure', 'PostToolBatch',
    'PermissionRequest', 'PermissionDenied',
    'Notification',
    'Elicitation', 'ElicitationResult',
    'SubagentStart', 'SubagentStop',
    'PreCompact', 'PostCompact',
    'Stop', 'StopFailure',
    'CwdChanged'
)
# Events whose hook config takes a tool matcher.
$toolEvents = @('PreToolUse', 'PostToolUse', 'PostToolUseFailure', 'PermissionRequest', 'PermissionDenied')

$hookScript = (Resolve-Path (Join-Path $PSScriptRoot 'log-hook.ps1')).Path -replace '\\', '/'
$marker = 'log-hook.ps1'

$settingsPath = if ($Scope -eq 'User') {
    Join-Path $HOME '.claude/settings.json'
} else {
    Join-Path (Split-Path (Split-Path $PSScriptRoot)) '.claude/settings.local.json'
}

$settings = if (Test-Path $settingsPath) {
    $text = Get-Content $settingsPath -Raw
    if ([string]::IsNullOrWhiteSpace($text)) { @{} } else { $text | ConvertFrom-Json -AsHashtable }
} else { @{} }

if (Test-Path $settingsPath) {
    $backup = "$settingsPath.bak-$(Get-Date -Format 'yyyyMMdd-HHmmss')"
    Copy-Item $settingsPath $backup
    Write-Host "Backup: $backup"
}

if (-not $settings.ContainsKey('hooks')) { $settings['hooks'] = @{} }
$hooks = $settings['hooks']

# Remove our previous entries everywhere (makes install idempotent and handles uninstall).
foreach ($evt in @($hooks.Keys)) {
    $kept = @()
    foreach ($group in $hooks[$evt]) {
        $group['hooks'] = @($group['hooks'] | Where-Object { -not ("$($_['command'])" -like "*$marker*") })
        if ($group['hooks'].Count -gt 0) { $kept += $group }
    }
    if ($kept.Count -gt 0) { $hooks[$evt] = $kept } else { $hooks.Remove($evt) }
}

if (-not $Uninstall) {
    foreach ($evt in $events) {
        $entry = [ordered]@{
            type    = 'command'
            command = "pwsh -NoProfile -NonInteractive -ExecutionPolicy Bypass -File `"$hookScript`""
            timeout = 10
        }
        if ($Async) { $entry['async'] = $true }
        $group = [ordered]@{ hooks = @($entry) }
        if ($toolEvents -contains $evt) { $group = [ordered]@{ matcher = '*'; hooks = @($entry) } }
        if (-not $hooks.ContainsKey($evt)) { $hooks[$evt] = @() }
        $hooks[$evt] = @($hooks[$evt]) + $group
    }
}

if ($hooks.Count -eq 0) { $settings.Remove('hooks') }

$dir = Split-Path $settingsPath
if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }
$settings | ConvertTo-Json -Depth 20 | Set-Content -Path $settingsPath -Encoding utf8NoBOM

$action = if ($Uninstall) { 'Removed spike hooks from' } else { "Installed spike hooks ($($events.Count) events, $(if ($Async) { 'async' } else { 'sync' })) in" }
Write-Host "$action $settingsPath"
Write-Host 'Restart Claude Code (or check /hooks) for the change to take effect.'
