# Publishes two versions, serves the second one like GitHub does, and lets the first update itself. Windows only.
# The scenarios do not depend on each other, but the program runs once per user, so on one computer they take turns.
param([ValidateSet('damaged', 'renamed', 'good')][string[]]$Scenario = @('damaged', 'renamed', 'good'))
$ErrorActionPreference = 'Stop'
$root = Join-Path ([IO.Path]::GetTempPath()) "ChargeWidget-update-$PID"
$port = 8765
$project = Join-Path $PSScriptRoot '../ChargeWidget.csproj'
$exe = "$root/app/ChargeWidget.exe"
New-Item -ItemType Directory "$root/feed" | Out-Null

function Publish($version, $to) {
    dotnet publish $project -c Release -o $to -p:Version=$version -p:UpdateFeed=http://localhost:$port/latest.json
    if ($LASTEXITCODE -ne 0) { throw "Publishing $version failed." }
}
function Hash($file) { (Get-FileHash $file).Hash.ToLower() }
function Offer($hash) {
    @{ tag_name = 'v1.0.1'; assets = @(@{ name = 'ChargeWidget.exe'; digest = "sha256:$hash"; browser_download_url = "http://localhost:$port/ChargeWidget.exe" }) } |
        ConvertTo-Json -Depth 5 | Set-Content "$root/feed/latest.json"
}
function Requests($file) { @(Get-Content "$root/requests.txt" | Where-Object { $_ -match "GET /$file" }).Count }
function Running { @(Get-Process ChargeWidget -ErrorAction SilentlyContinue | Where-Object { $_.Path -and (Split-Path $_.Path) -eq (Resolve-Path "$root/app").Path }) }
function Wait-Until($what, [scriptblock]$condition) {
    foreach ($i in 1..90) { if (& $condition) { Write-Host "OK: $what"; return }; Start-Sleep 1 }
    Get-ChildItem "$root/app" | Out-Host
    Get-Content "$root/requests.txt" | Out-Host
    throw "Timed out: $what"
}

$server = $null
try {
    Publish 1.0.0 "$root/app"
    Publish 1.0.1 "$root/feed"
    $old = Hash $exe
    $new = Hash "$root/feed/ChargeWidget.exe"
    $server = Start-Process python -ArgumentList '-m', 'http.server', $port, '--bind', '127.0.0.1', '--directory', "$root/feed" -PassThru -RedirectStandardError "$root/requests.txt" -RedirectStandardOutput "$root/server.txt"

    if ($Scenario -contains 'damaged') {
        # A download that does not match its checksum is not installed.
        Offer ('0' * 64)
        $first = Start-Process $exe -PassThru
        Wait-Until 'the damaged file is downloaded' { (Requests 'ChargeWidget.exe') -eq 1 }
        Start-Sleep 5
        if ($first.HasExited -or (Hash $exe) -ne $old) { throw 'A damaged download was not ignored.' }
        Write-Host 'OK: the damaged file is ignored'
        Stop-Process $first
        $first.WaitForExit()

        # The failure is remembered: the next start asks for the release but does not download it again.
        $asked = Requests 'latest.json'
        $first = Start-Process $exe -PassThru
        Wait-Until 'the next start checks again' { (Requests 'latest.json') -gt $asked }
        Start-Sleep 5
        if ((Requests 'ChargeWidget.exe') -ne 1) { throw 'The failed release was downloaded again.' }
        Write-Host 'OK: the failed release is skipped'
        Stop-Process $first
        $first.WaitForExit()
    }
    if ($Scenario -contains 'renamed') {
        # Renamed while running: nothing is replaced and the program stays.
        Offer $new
        $asked = Requests 'latest.json'
        $first = Start-Process $exe -PassThru
        Start-Sleep 3
        Move-Item $exe "$root/app/Renamed.exe"
        Wait-Until 'the renamed program checks' { (Requests 'latest.json') -gt $asked }
        Start-Sleep 5
        if ($first.HasExited -or (Test-Path $exe)) { throw 'A renamed program did not keep running.' }
        Write-Host 'OK: the renamed program keeps running'
        Stop-Process $first
        $first.WaitForExit()
        Move-Item "$root/app/Renamed.exe" $exe
    }
    if ($Scenario -contains 'good') {
        # A good one replaces the program, which goes on running as the new version.
        Offer $new
        $first = Start-Process $exe -PassThru
        Wait-Until 'the old version exits' { $first.HasExited }
        Wait-Until 'the new version runs in its place' { (Hash $exe) -eq $new -and (Running).Count -eq 1 }
        Wait-Until 'the old file is removed' { -not (Test-Path "$exe.old") }
        if ((Running).Count -ne 1) { throw 'The new version did not keep running.' }
    }
}
finally {
    Running | Stop-Process -Force
    if ($server) { Stop-Process $server }
    Start-Sleep 1
    Remove-Item $root -Recurse -Force -ErrorAction SilentlyContinue
}
