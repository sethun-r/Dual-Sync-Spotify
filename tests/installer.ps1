# Run on a clean Windows test account. Never take over an existing installation.
param([Parameter(Mandatory)][string] $Compiler)

$ErrorActionPreference = 'Stop'
Set-Location (Split-Path -Parent $PSScriptRoot)
$installDir = Join-Path $env:LOCALAPPDATA 'Programs\DualSyncSpotify'
$app = Join-Path $installDir 'DualSync.exe'
$uninstaller = Join-Path $installDir 'unins000.exe'
$registryKey = 'HKCU:\Software\Microsoft\Windows\CurrentVersion\Uninstall\DualSync.Spotify_is1'
$desktop = Join-Path ([Environment]::GetFolderPath('DesktopDirectory')) 'Dual Sync.lnk'
$startMenu = Join-Path ([Environment]::GetFolderPath('Programs')) 'Dual Sync.lnk'
$startup = Join-Path ([Environment]::GetFolderPath('Startup')) 'Dual Sync.lnk'
foreach ($path in @($installDir, $registryKey, $desktop, $startMenu, $startup)) {
    if (Test-Path -LiteralPath $path) { throw "Use a clean Windows test account. Already exists at $path" }
}
$expectedHash = (Get-FileHash 'publish/DualSync.exe').Hash
$project = [xml](Get-Content src/DualSync/DualSync.csproj -Raw)
$version = $project.SelectSingleNode('/Project/PropertyGroup/Version').InnerText
$setup = (Resolve-Path 'publish/DualSync-Setup-win-x64.exe').Path
$shell = New-Object -ComObject WScript.Shell

function Invoke-DualSyncSetup([string] $File) {
    $process = Start-Process -FilePath $File -ArgumentList '/VERYSILENT','/SUPPRESSMSGBOXES','/NORESTART' -PassThru -Wait
    if ($process.ExitCode -ne 0) { throw "$File returned exit code $($process.ExitCode)" }
}

function Test-DualSyncInstallation([string] $ExpectedVersion) {
    if ((Get-ItemProperty -LiteralPath $registryKey).DisplayVersion -ne $ExpectedVersion) {
        throw 'Installed apps shows the wrong version.'
    }
    if ((Get-FileHash -LiteralPath $app).Hash -ne $expectedHash) { throw 'Installed executable differs from build.' }
    foreach ($link in @($startMenu, $desktop)) {
        if (!(Test-Path -LiteralPath $link -PathType Leaf)) { throw "Missing shortcut at $link" }
        $shortcut = $shell.CreateShortcut($link)
        if ($shortcut.TargetPath -ne $app -or $shortcut.WorkingDirectory.TrimEnd('\') -ne $installDir -or $shortcut.Arguments) {
            throw "Incorrect shortcut at $link"
        }
        Write-Output "Verified $link -> $app"
    }
    if (Test-Path -LiteralPath $startup) { throw 'Unexpected sign-in shortcut.' }
}

function Test-DualSyncRemoval {
    Invoke-DualSyncSetup $uninstaller
    foreach ($path in @($app, $registryKey, $desktop, $startMenu)) {
        if (Test-Path -LiteralPath $path) { throw "Uninstall left $path behind." }
    }
    Write-Output 'Uninstall removed the application, Start menu entry and desktop shortcut.'
}

Invoke-DualSyncSetup $setup
Test-DualSyncInstallation $version
& ./scripts/smoke.ps1 -Executable $app
Test-DualSyncRemoval

# An older installer version around the same payload tests in-place upgrades
# without retrieving code or user settings from an earlier release.
$fixture = Join-Path ([IO.Path]::GetTempPath()) ([Guid]::NewGuid().ToString())
New-Item -ItemType Directory -Path $fixture | Out-Null
try {
    & $Compiler '/Q' '/DAppVersion=0.0.1' "/O$fixture" 'installer\DualSync.iss'
    if ($LASTEXITCODE -ne 0) { throw 'Failed to build the upgrade fixture.' }
    Invoke-DualSyncSetup (Join-Path $fixture 'DualSync-Setup-win-x64.exe')
    Test-DualSyncInstallation '0.0.1'

    Remove-Item -LiteralPath $desktop
    Invoke-DualSyncSetup $setup
    Test-DualSyncInstallation $version
    Write-Output 'In-place upgrade restored the desktop shortcut.'
    & ./scripts/smoke.ps1 -Executable $app
    Test-DualSyncRemoval
} finally {
    Remove-Item -LiteralPath $fixture -Recurse -Force
}
