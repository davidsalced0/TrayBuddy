<#
.SYNOPSIS
    Phase 0 spike: logs every Claude Code hook payload to a JSONL file.

.DESCRIPTION
    Registered as a "command" hook for every event we care about. Reads the hook
    JSON from stdin, adds a timestamp and the process ancestry (so we can learn how
    to find the claude process and the Windows Terminal window), and appends one
    line to the log.

    Rules for a hook that must never get in Claude Code's way:
      * Write NOTHING to stdout. For SessionStart and UserPromptSubmit, stdout is
        added to Claude's context.
      * Always exit 0, even on failure.

    Long string values are truncated so tool output (file contents, etc.) doesn't
    bloat the log. The log stays outside the repo; it can contain prompts.
#>
param(
    [string]$LogPath = (Join-Path $env:LOCALAPPDATA 'ClaudeTray\spike\hooks.events.jsonl'),
    [int]$MaxStringLength = 500
)

$ErrorActionPreference = 'Stop'
$sw = [System.Diagnostics.Stopwatch]::StartNew()

function Limit-Strings($node, [int]$max) {
    if ($null -eq $node) { return $null }
    if ($node -is [string]) {
        if ($node.Length -gt $max) { return $node.Substring(0, $max) + "...[+$($node.Length - $max) chars]" }
        return $node
    }
    if ($node -is [System.Collections.IList]) {
        # The leading comma stops PowerShell from unrolling 0/1-element arrays on return.
        $items = [System.Collections.Generic.List[object]]::new()
        foreach ($item in $node) { $items.Add((Limit-Strings $item $max)) }
        return , $items.ToArray()
    }
    if ($node -is [System.Management.Automation.PSCustomObject]) {
        $copy = [ordered]@{}
        foreach ($p in $node.PSObject.Properties) { $copy[$p.Name] = Limit-Strings $p.Value $max }
        return [pscustomobject]$copy
    }
    return $node
}

try {
    $raw = [Console]::In.ReadToEnd()
    $readMs = $sw.ElapsedMilliseconds

    $payload = $null
    try { $payload = Limit-Strings ($raw | ConvertFrom-Json) $MaxStringLength }
    catch { $payload = [pscustomobject]@{ _unparsed = (Limit-Strings $raw $MaxStringLength) } }

    # Process ancestry: hook -> ... -> claude.exe -> shell -> terminal host
    $procs = @{}
    Get-CimInstance Win32_Process -Property ProcessId, ParentProcessId, Name, CreationDate |
        ForEach-Object { $procs[[int]$_.ProcessId] = $_ }
    $ancestry = @()
    $cur = $PID
    for ($i = 0; $i -lt 12 -and $procs.ContainsKey($cur); $i++) {
        $p = $procs[$cur]
        $ancestry += [pscustomobject]@{
            pid     = [int]$p.ProcessId
            ppid    = [int]$p.ParentProcessId
            name    = $p.Name
            created = $p.CreationDate.ToString('o')
        }
        if ($p.ParentProcessId -eq $cur) { break }
        $cur = [int]$p.ParentProcessId
    }

    $record = [ordered]@{
        ts       = [DateTimeOffset]::Now.ToString('o')
        event    = $payload.hook_event_name
        session  = $payload.session_id
        readMs   = $readMs
        hookMs   = $sw.ElapsedMilliseconds
        ancestry = $ancestry
        payload  = $payload
    }
    $line = ($record | ConvertTo-Json -Depth 30 -Compress) + "`n"

    $dir = Split-Path $LogPath
    if (-not (Test-Path $dir)) { New-Item -ItemType Directory -Path $dir -Force | Out-Null }

    # Hooks can run in parallel (parallel tool calls); serialize appends.
    $mutex = [System.Threading.Mutex]::new($false, 'Local\ClaudeTraySpikeLog')
    $owned = $false
    try {
        try { $owned = $mutex.WaitOne(2000) } catch [System.Threading.AbandonedMutexException] { $owned = $true }
        [System.IO.File]::AppendAllText($LogPath, $line, [System.Text.UTF8Encoding]::new($false))
    }
    finally {
        if ($owned) { $mutex.ReleaseMutex() }
        $mutex.Dispose()
    }
}
catch {
    try {
        $err = Join-Path $env:LOCALAPPDATA 'ClaudeTray\spike\hooks.errors.log'
        Add-Content -Path $err -Value "$([DateTimeOffset]::Now.ToString('o')) $($_.Exception.Message)"
    } catch { }
}
exit 0
