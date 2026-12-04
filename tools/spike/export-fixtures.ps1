<#
.SYNOPSIS
    Exports one session from the spike log as a sanitized test fixture.

.DESCRIPTION
    Writes one JSON object per line, in the shape the real hook will send to the
    tray app: { ts, claudePid, shellPid, payload }. The payload is the hook's stdin
    JSON (already truncated by the logger).

    Sanitizing: the user's home folder and user name (including the 8.3 short
    form) are replaced with neutral placeholders, so fixtures can be committed.

.EXAMPLE
    ./tools/spike/export-fixtures.ps1 -Session 06bf491a -Name interactive-mixed
#>
param(
    [Parameter(Mandatory)] [string]$Session,
    [Parameter(Mandatory)] [string]$Name,
    [string]$LogPath = (Join-Path $env:LOCALAPPDATA 'ClaudeTray\spike\hooks.events.jsonl'),
    [string]$OutDir = (Join-Path (Split-Path (Split-Path $PSScriptRoot)) 'tests\fixtures\hooks')
)

$ErrorActionPreference = 'Stop'

$userName = $env:USERNAME
$shortHome = (New-Object -ComObject Scripting.FileSystemObject).GetFolder($HOME).ShortPath
$replacements = [ordered]@{}
foreach ($homePath in @($HOME, $shortHome) | Select-Object -Unique) {
    $replacements[$homePath] = 'C:\Users\user'
    $replacements[$homePath -replace '\\', '/'] = 'C:/Users/user'
    $replacements[($homePath -replace '\\', '-' -replace ':', '-')] = 'C--Users-user'   # ~/.claude/projects folder names
}
$shortUser = Split-Path $shortHome -Leaf
foreach ($u in @($userName, $shortUser) | Select-Object -Unique) { $replacements[$u] = 'user' }

function Protect-Text([string]$s) {
    foreach ($k in $replacements.Keys) { $s = $s.Replace($k, $replacements[$k]) }
    return $s
}

$records = Get-Content $LogPath | Where-Object { $_.Trim() } | ForEach-Object { $_ | ConvertFrom-Json } |
    Where-Object { $_.session -like "$Session*" }
if (-not $records) { Write-Error "No events for session '$Session'." }

if (-not (Test-Path $OutDir)) { New-Item -ItemType Directory -Path $OutDir -Force | Out-Null }
$out = Join-Path $OutDir "$Name.jsonl"

# Content the state machine never reads (tool output, Claude's replies, summaries).
# Replaced by a placeholder so fixtures stay small and free of third-party text.
$contentFields = 'tool_response', 'last_assistant_message', 'compact_summary', 'custom_instructions'
function Remove-Content($p) {
    foreach ($f in $contentFields) {
        if ($p.PSObject.Properties[$f] -and $null -ne $p.$f) { $p.$f = '<omitted>' }
    }
    if ($p.PSObject.Properties['tool_calls'] -and $p.tool_calls) {
        foreach ($c in @($p.tool_calls)) { if ($c.PSObject.Properties['tool_response']) { $c.tool_response = '<omitted>' } }
    }
}

$lines = foreach ($r in $records) {
    Remove-Content $r.payload
    $claude = $r.ancestry | Where-Object name -eq 'claude.exe' | Select-Object -First 1
    $obj = [ordered]@{
        ts        = ([DateTimeOffset]$r.ts).ToString('o')
        claudePid = $claude.pid
        shellPid  = $claude.ppid
        payload   = $r.payload
    }
    # Serialize first, then sanitize the JSON text. Paths appear JSON-escaped (\\) there.
    $json = $obj | ConvertTo-Json -Depth 30 -Compress
    foreach ($k in $replacements.Keys) {
        $json = $json.Replace(($k -replace '\\', '\\'), ($replacements[$k] -replace '\\', '\\'))
    }
    Protect-Text $json
}
[IO.File]::WriteAllLines($out, [string[]]$lines, [Text.UTF8Encoding]::new($false))

$leaks = Select-String -Path $out -Pattern ([regex]::Escape($userName)), ([regex]::Escape($shortUser)) -SimpleMatch:$false
if ($leaks) { Write-Warning "Possible personal data left in $out (lines $($leaks.LineNumber -join ', '))" }
Write-Host "Wrote $($lines.Count) events to $out"
