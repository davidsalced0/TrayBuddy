<#
.SYNOPSIS
    Prints the Phase 0 hook log as a readable timeline, one block per session.

.EXAMPLE
    ./tools/spike/summarize-events.ps1
    ./tools/spike/summarize-events.ps1 -Last 1           # only the most recent session
    ./tools/spike/summarize-events.ps1 -Session 5f3c...  # one session (prefix match)
    ./tools/spike/summarize-events.ps1 -Fields           # also list each event type's payload fields
#>
param(
    [string]$LogPath = (Join-Path $env:LOCALAPPDATA 'ClaudeTray\spike\hooks.events.jsonl'),
    [string]$Session,
    [int]$Last = 0,
    [switch]$Fields
)

$ErrorActionPreference = 'Stop'
if (-not (Test-Path $LogPath)) { Write-Error "No log at $LogPath. Install the spike hooks and run a session first." }

$records = Get-Content $LogPath | Where-Object { $_.Trim() } | ForEach-Object { $_ | ConvertFrom-Json }

function Get-Detail($r) {
    $p = $r.payload
    switch ($r.event) {
        'SessionStart'       { "source=$($p.source) model=$($p.model)" }
        'SessionEnd'         { "reason=$($p.reason)" }
        'UserPromptSubmit'   { $t = "$($p.prompt)" -replace '\s+', ' '; "prompt=""$($t.Substring(0, [Math]::Min(60, $t.Length)))""" }
        { $_ -in 'PreToolUse', 'PostToolUse', 'PostToolUseFailure', 'PermissionRequest', 'PermissionDenied' } {
            $i = $p.tool_input
            $hint = if ($i.command) { $i.command } elseif ($i.file_path) { $i.file_path } elseif ($i.pattern) { $i.pattern } elseif ($i.description) { $i.description } else { '' }
            $hint = "$hint" -replace '\s+', ' '
            $s = "$($p.tool_name): $($hint.Substring(0, [Math]::Min(60, $hint.Length)))"
            if ($p.error) { $s += "  error=$("$($p.error)".Substring(0, [Math]::Min(80, "$($p.error)".Length)))" }
            if ($p.agent_id) { $s += "  [agent $($p.agent_id)]" }
            $s
        }
        'Notification'       { "type=$($p.notification_type) msg=""$($p.message)""" }
        { $_ -in 'SubagentStart', 'SubagentStop' } { "agent=$($p.agent_id) type=$($p.agent_type)" }
        { $_ -in 'PreCompact', 'PostCompact' } { "trigger=$($p.trigger)" }
        'Stop'               { "stop_hook_active=$($p.stop_hook_active)" }
        'StopFailure'        { "error=$($p.error) $($p.error_details)" }
        'CwdChanged'         { "cwd=$($p.cwd)" }
        default              { '' }
    }
}

$groups = $records | Group-Object session | Sort-Object { ($_.Group | Select-Object -First 1).ts }
if ($Session) { $groups = $groups | Where-Object { $_.Name -like "$Session*" } }
if ($Last -gt 0) { $groups = $groups | Select-Object -Last $Last }

foreach ($g in $groups) {
    $first = $g.Group | Select-Object -First 1
    $chain = ($first.ancestry | Select-Object -Skip 1 | ForEach-Object { "$($_.name)($($_.pid))" }) -join ' <- '
    Write-Host ''
    Write-Host "=== Session $($g.Name)" -ForegroundColor Cyan
    Write-Host "    cwd:   $($first.payload.cwd)"
    Write-Host "    procs: $chain"
    $start = [DateTimeOffset]$first.ts
    $prev = $start
    foreach ($r in $g.Group) {
        $ts = [DateTimeOffset]$r.ts
        $line = '{0,8:N1}s {1,7:+0.0;-0.0}s  {2,-20} {3}' -f ($ts - $start).TotalSeconds, ($ts - $prev).TotalSeconds, $r.event, (Get-Detail $r)
        $color = switch ($r.event) {
            { $_ -in 'PermissionRequest', 'Notification', 'Elicitation' } { 'Yellow' }
            { $_ -in 'Stop', 'SessionEnd' } { 'Green' }
            { $_ -in 'StopFailure', 'PostToolUseFailure', 'PermissionDenied' } { 'Red' }
            default { 'Gray' }
        }
        Write-Host $line -ForegroundColor $color
        $prev = $ts
    }
    $ms = $g.Group | Measure-Object hookMs -Average -Maximum
    Write-Host ('    {0} events, hook time avg {1:N0} ms / max {2} ms' -f $g.Count, $ms.Average, $ms.Maximum)
}

if ($Fields) {
    Write-Host ''
    Write-Host '=== Payload fields by event' -ForegroundColor Cyan
    $records | Group-Object event | Sort-Object Name | ForEach-Object {
        $names = $_.Group | ForEach-Object { $_.payload.PSObject.Properties.Name } | Sort-Object -Unique
        Write-Host ('{0,-20} ({1,3}x) {2}' -f $_.Name, $_.Count, ($names -join ', '))
    }
}
