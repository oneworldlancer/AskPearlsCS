$ErrorActionPreference = 'Stop'
$chromeCommand = Get-Command chrome.exe -ErrorAction SilentlyContinue
$candidates = @(
    "$env:ProgramFiles\Google\Chrome\Application\chrome.exe",
    "${env:ProgramFiles(x86)}\Google\Chrome\Application\chrome.exe",
    "$env:LOCALAPPDATA\Google\Chrome\Application\chrome.exe"
)
if ($chromeCommand) { $candidates += $chromeCommand.Source }
$chrome = $candidates | Where-Object { $_ -and (Test-Path -LiteralPath $_ -PathType Leaf) } | Select-Object -First 1
if (!$chrome) { throw 'Chrome executable not found.' }
$path = '/_local_qa/widget-test.html'
foreach ($url in @("http://localhost:5063$path", 'http://localhost:5063/app.widgets/widget.js')) {
    $code = & curl.exe -sS --max-time 10 -o NUL -w '%{http_code}' $url
    if ($LASTEXITCODE -ne 0 -or "$code" -ne '200') {
        throw "CDN HTTP check failed ($code): $url. Start the CDN http profile on port 5063; no HTTPS redirect for this local test."
    }
}
if (!(Test-NetConnection -ComputerName localhost -Port 7014 -InformationLevel Quiet -WarningAction SilentlyContinue)) {
    throw 'Start AskPearlsCS_API HTTPS on port 7014 first.'
}
$profile = Join-Path ([IO.Path]::GetTempPath()) ('AskPearls-QA-' + [Guid]::NewGuid().ToString('N'))
$allowed = "http://oneworldlancer.com:5063$path"
$denied = "http://unassigned.example:5063$path"
$argsList = @(
    "--user-data-dir=`"$profile`"",
    '--host-resolver-rules="MAP oneworldlancer.com 127.0.0.1, MAP unassigned.example 127.0.0.1"',
    '--no-first-run',
    '--new-window',
    $allowed
)
Start-Process -FilePath $chrome -ArgumentList $argsList
Write-Host "Authorized test:   $allowed"
Write-Host "Unauthorized test: $denied"
Write-Host 'Use only the separate QA Chrome window. Open the second URL in that window after the authorized test.'
Write-Host 'Normal Chrome profiles, DNS and Windows hosts file are unchanged.'
Write-Host "Temporary QA profile (delete only after closing that window): $profile"
