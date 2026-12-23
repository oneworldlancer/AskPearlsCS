param(
    [Parameter(Mandatory=$true)][string]$WidgetKey,
    [string]$ApiBase = 'https://localhost:7014',
    [string]$AllowedOrigin = 'https://oneworldlancer.com',
    [string]$DeniedOrigin = 'https://unassigned.example',
    [switch]$Before
)
$ErrorActionPreference = 'Stop'
$api = $ApiBase.TrimEnd('/')
$key = [Uri]::EscapeDataString($WidgetKey)
$failed = 0
function Check-Request($Name, $Method, $Path, $Origin, $Expected, $Body) {
    $argsList = @('-sS', '-o', 'NUL', '-w', '%{http_code}', '-X', $Method)
    if ($null -ne $Origin) { $argsList += @('-H', ('Origin: ' + $Origin)) }
    if ($null -ne $Body) {
        $temp = [IO.Path]::GetTempFileName()
        try {
            [IO.File]::WriteAllText($temp, $Body, [Text.UTF8Encoding]::new($false))
            $argsList += @('-H','Content-Type: application/json','--data-binary',('@' + $temp))
            $status = & curl.exe @argsList ($api + $Path)
            if ($LASTEXITCODE -ne 0) { throw "curl failed for $Name" }
        } finally { Remove-Item $temp -ErrorAction SilentlyContinue }
    } else {
        $status = & curl.exe @argsList ($api + $Path)
        if ($LASTEXITCODE -ne 0) { throw "curl failed for $Name" }
    }
    $pass = ($null -eq $Expected) -or ([string]$Expected -eq [string]$status)
    if (!$pass) { $script:failed++ }
    [PSCustomObject]@{ Test=$Name; Status=$status; Expected=$Expected; Passed=$pass }
}
$paths = @("/api/widgets/$key", "/api/widgets/$key/design", "/api/widgets/$key/effective-design", "/api/widgets/$key/questions")
$results = foreach ($path in $paths) {
    Check-Request "Allowed $path" GET $path $AllowedOrigin 200 $null
    if ($Before) {
        Check-Request "Baseline unassigned $path" GET $path $DeniedOrigin $null $null
        Check-Request "Baseline missing origin $path" GET $path $null $null $null
    } else {
        Check-Request "Unassigned $path" GET $path $DeniedOrigin 403 $null
        Check-Request "Missing origin $path" GET $path $null 403 $null
        Check-Request "Opaque origin $path" GET $path 'null' 403 $null
    }
}
if (!$Before) {
    $results += Check-Request 'Denied session creation' POST '/api/sessions' $DeniedOrigin 403 (@{publicKey=$WidgetKey}|ConvertTo-Json -Compress)
    $results += Check-Request 'Denied evaluation' POST '/api/decisions/evaluate' $DeniedOrigin 403 (@{widgetKey=$WidgetKey;widgetSessionTokenId='qa-not-a-session';answers=@{qa='qa'}}|ConvertTo-Json -Compress)
    $results += Check-Request 'Denied event' POST '/api/events' $DeniedOrigin 403 (@{publicKey=$WidgetKey;widgetSessionTokenId='qa-not-a-session';eventType='widget_loaded';payload=@{}}|ConvertTo-Json -Compress)
}
$results | Format-Table -AutoSize
if ($failed -gt 0) { throw "$failed checks failed." }
