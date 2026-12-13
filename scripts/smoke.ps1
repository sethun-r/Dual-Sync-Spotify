param([string] $Executable = 'publish/DualSync.exe')

$ErrorActionPreference = 'Stop'
Set-Location (Split-Path -Parent $PSScriptRoot)
$base = 'http://127.0.0.1:47911'
$process = Start-Process -FilePath (Resolve-Path -LiteralPath $Executable) -ArgumentList '--no-browser' -PassThru
try {
    for ($n = 0; $n -lt 40; ++$n) {
        if ($process.HasExited) { throw 'Application stopped unexpectedly.' }
        try {
            $html = (Invoke-WebRequest $base -UseBasicParsing -TimeoutSec 2).Content
            if ($html -match 'name="key" content="([A-F0-9]{48})"') { break }
        } catch { Start-Sleep -Milliseconds 500 }
    }
    if (!$Matches -or !$Matches[1]) { throw 'Application did not serve its embedded UI.' }
    $headers = @{ 'X-DualSync' = $Matches[1] }
    $data = Invoke-RestMethod "$base/api/state" -Headers $headers
    if ($data.room.role -ne 'idle') { throw 'Expected a new session to be idle.' }
    foreach ($path in @('styles.css','app.js','library.css','catalog.js','library.js','mark.svg','vinyl.svg','spotify.svg')) {
        if ((Invoke-WebRequest "$base/$path" -UseBasicParsing).StatusCode -ne 200) { throw "Missing $path" }
    }
    Write-Output 'Windows startup, UI assets and local state passed.'
} finally {
    if (!$process.HasExited) { Stop-Process -Id $process.Id }
    if (!$process.WaitForExit(10000)) { throw 'Application did not stop after its launch check.' }
}
