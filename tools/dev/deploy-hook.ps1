<#
.SYNOPSIS
    Development helper: publishes the hook to a fixed folder and registers it for every
    Claude Code session on this machine (~/.claude/settings.json).

.DESCRIPTION
    Claude Code stores the hook's absolute path, so it must not point into bin/ or
    artifacts/. This script publishes ClaudeTray.Hook.exe (Native AOT) to
    %LOCALAPPDATA%\Programs\ClaudeTray\hook and runs its own --install, which merges our
    entries into the user settings (with a backup) without touching anything else.

    Re-run it after changing the hook. Claude Code reads hooks when a session starts:
    restart running sessions to pick up a change.

.EXAMPLE
    ./tools/dev/deploy-hook.ps1             # publish + register
    ./tools/dev/deploy-hook.ps1 -Status     # NotInstalled / Installed / NeedsRepair
    ./tools/dev/deploy-hook.ps1 -Uninstall  # remove our entries from the user settings
#>
param(
    [switch]$Uninstall,
    [switch]$Status
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot)
$target = Join-Path $env:LOCALAPPDATA 'Programs\ClaudeTray\hook'
$exe = Join-Path $target 'ClaudeTray.Hook.exe'

if ($Uninstall -or $Status) {
    if (-not (Test-Path $exe)) { Write-Error "The hook isn't deployed at $exe." }
    & $exe ($Uninstall ? '--uninstall' : '--status')
    exit $LASTEXITCODE
}

$staging = Join-Path $repo 'artifacts\hook'
dotnet publish (Join-Path $repo 'src\ClaudeTray.Hook') -c Release -o $staging --nologo -v quiet
if ($LASTEXITCODE -ne 0) { Write-Error 'Publishing the hook failed.' }

# Claude Code may be running the hook right now (it lives ~50 ms); retry briefly if locked.
New-Item -ItemType Directory -Path $target -Force | Out-Null
for ($i = 1; ; $i++) {
    try {
        Copy-Item (Join-Path $staging 'ClaudeTray.Hook.exe') $exe -Force
        break
    }
    catch [System.IO.IOException] {
        if ($i -ge 20) { throw }
        Start-Sleep -Milliseconds 100
    }
}

Write-Host "Deployed $exe"
& $exe --install
exit $LASTEXITCODE
