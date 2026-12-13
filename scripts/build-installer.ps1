param([string] $Compiler)

$ErrorActionPreference = 'Stop'
Set-Location (Split-Path -Parent $PSScriptRoot)
if (!$Compiler) {
    $Compiler = @(
        (Get-Command ISCC.exe -ErrorAction SilentlyContinue).Source
        (Join-Path $env:ProgramFiles 'Inno Setup 7\ISCC.exe')
        (Join-Path $env:LOCALAPPDATA 'Programs\Inno Setup 7\ISCC.exe')
    ) | Where-Object { $_ -and (Test-Path -LiteralPath $_) } | Select-Object -First 1
}
if (!$Compiler) { throw 'Install Inno Setup 7 or supply -Compiler with the path to ISCC.exe.' }

$project = [xml](Get-Content src/DualSync/DualSync.csproj -Raw)
$version = $project.SelectSingleNode('/Project/PropertyGroup/Version').InnerText
$exe = Get-Item -LiteralPath 'publish/DualSync.exe'
if ($version -notmatch '^\d+\.\d+\.\d+$' -or $exe.VersionInfo.FileVersion -ne "$version.0") {
    throw 'Run scripts/publish.ps1 first to build the current version of DualSync.exe.'
}
& $Compiler "/DAppVersion=$version" 'installer\DualSync.iss'
if ($LASTEXITCODE -ne 0) { throw 'Could not build the Dual Sync installer.' }
Write-Output "Built publish/DualSync-Setup-win-x64.exe for Dual Sync $version"
