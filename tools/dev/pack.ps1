<#
.SYNOPSIS
    Builds the installer and update packages (PLAN.md §10.2) into artifacts\releases.

.DESCRIPTION
    Publishes the app (self-contained, with its Windows App SDK runtime) and the Native AOT hook
    into the app's hook\ folder, then runs Velopack's vpk (a local tool, pinned in
    dotnet-tools.json) to make TrayBuddy-win-Setup.exe and the full and delta packages.

    The version is the one MinVer gave the build, from the latest vX.Y.Z tag. Packing again into
    the same folder makes a delta package from the previous release there.

    The release workflow runs this script too; locally it is for trying an install:
    run Setup.exe from artifacts\releases.

.EXAMPLE
    ./tools/dev/pack.ps1
    ./tools/dev/pack.ps1 -Channel beta
#>
param(
    # Velopack channel: stable releases use the default (win), betas "beta" (PLAN.md §10.10).
    [string]$Channel = 'win'
)

$ErrorActionPreference = 'Stop'
$repo = Split-Path (Split-Path $PSScriptRoot)
$app = Join-Path $repo 'artifacts\pack\app'
$releases = Join-Path $repo 'artifacts\releases'

if (Test-Path $app) { Remove-Item $app -Recurse -Force }

dotnet publish (Join-Path $repo 'src\TrayBuddy.App') -c Release --self-contained -o $app --nologo -v quiet
if ($LASTEXITCODE -ne 0) { Write-Error 'Publishing the app failed.' }

# The app carries the hook and copies it to %LOCALAPPDATA%\TrayBuddy\hook (PLAN.md §5).
dotnet publish (Join-Path $repo 'src\TrayBuddy.Hook') -c Release -o (Join-Path $app 'hook') --nologo -v quiet
if ($LASTEXITCODE -ne 0) { Write-Error 'Publishing the hook failed.' }

$exe = Join-Path $app 'TrayBuddy.exe'
$version = ((Get-Item $exe).VersionInfo.ProductVersion -split '\+')[0]

Push-Location $repo
try {
    dotnet tool restore | Out-Null
    dotnet vpk pack `
        --packId TrayBuddy `
        --packVersion $version `
        --packDir $app `
        --mainExe TrayBuddy.exe `
        --packTitle 'Tray Buddy' `
        --packAuthors 'Tray Buddy' `
        --icon (Join-Path $repo 'src\TrayBuddy.App\Assets\AppIcon.ico') `
        --shortcuts StartMenuRoot `
        --channel $Channel `
        --outputDir $releases
    if ($LASTEXITCODE -ne 0) { Write-Error 'vpk pack failed.' }
}
finally {
    Pop-Location
}

Write-Host "Packed Tray Buddy $version ($Channel) into $releases"
