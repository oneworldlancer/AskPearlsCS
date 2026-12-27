param(
    [string]$WidgetKey = 'pk_b73e3f84956d479bb770db4b75d5388a',
    [string]$AllowedOrigin = 'http://oneworldlancer.com:5063',
    [string]$DeniedOrigin = 'http://unassigned.example:5063'
)
$ErrorActionPreference = 'Stop'
$api = 'https://localhost:7014'
$key = [Uri]::EscapeDataString($WidgetKey)
$script:waitSeconds = 0

function Check-Request($Name, $Method, $Path, $Origin, $Expected, $Body) {
    $headers = [IO.Path]::GetTempFileName()
    $response = [IO.Path]::GetTempFileName()
    $payload = [IO.Path]::GetTempFileName()
    try {
        $curlArgs = @('-sS','--max-time','15','-D',$headers,'-o',$response,'-w','%{http_code}','-X',$Method)
        if ($Origin) { $curlArgs += @('-H', ('Origin: ' + $Origin)) }
        if ($null -ne $Body) {
            [IO.File]::WriteAllText($payload,$Body,[Text.UTF8Encoding]::new($false))
            $curlArgs += @('-H','Content-Type: application/json','--data-binary',('@' + $payload))
        }
        if ($Method -eq 'OPTIONS') {
            $curlArgs += @('-H','Access-Control-Request-Method: GET')
        }
        $status = & curl.exe @curlArgs ($api + $Path)
        if ($LASTEXITCODE -ne 0) { throw "curl failed for $Name (check local API and HTTPS certificate)." }
        if ([string]$status -ne [string]$Expected) {
            throw "$Name returned $status; expected $Expected. Use a freshly started QA API with all four limits set to 3."
        }
        if ($Expected -eq 429) {
            $headerText = Get-Content -Raw $headers
            $retry = [regex]::Match($headerText,'(?im)^Retry-After:\s*(\d+)\s*$')
            if (!$retry.Success) { throw "$Name missing Retry-After header." }
            $seconds = [int]$retry.Groups[1].Value
            if ($seconds -lt 1 -or $seconds -gt 60) { throw "$Name invalid Retry-After: $seconds." }
            $data = Get-Content -Raw $response | ConvertFrom-Json
            if ($data.code -ne 'RATE_LIMIT_EXCEEDED' -or $data.success -ne $false -or $data.retryAfterSeconds -ne $seconds) {
                throw "$Name has an unexpected 429 response body."
            }
            if ($headerText -notmatch '(?im)^Access-Control-Expose-Headers:[^\r\n]*Retry-After') {
                throw "$Name does not expose Retry-After through CORS."
            }
            $script:waitSeconds = [Math]::Max($script:waitSeconds,$seconds)
        }
        Write-Host "PASS: $Name -> $status" -ForegroundColor Green
    } finally {
        Remove-Item $headers,$response,$payload -ErrorAction SilentlyContinue
    }
}

$readPath = "/api/widgets/$key"
$sessionBody = @{publicKey=$WidgetKey} | ConvertTo-Json -Compress
$decisionBody = @{widgetKey=$WidgetKey;widgetSessionTokenId='qa-not-a-session';answers=@{qa='qa'}} | ConvertTo-Json -Compress
$eventBody = @{publicKey=$WidgetKey;widgetSessionTokenId='qa-not-a-session';eventType='widget_loaded';payload=@{}} | ConvertTo-Json -Compress
$groups = @(
    @{Name='Session';Path='/api/sessions';Body=$sessionBody}
    @{Name='Evaluation';Path='/api/decisions/evaluate';Body=$decisionBody}
    @{Name='Event';Path='/api/events';Body=$eventBody}
)

Write-Host 'Testing independent 3-request buckets on local API only.'
Check-Request 'Allowed read 1' GET $readPath $AllowedOrigin 200 $null
Check-Request 'Allowed read 2' GET "$readPath/questions" $AllowedOrigin 200 $null
Check-Request 'Denied read 3' GET "$readPath/effective-design" $DeniedOrigin 403 $null
Check-Request 'Read limit exceeded' GET "$readPath/design" $AllowedOrigin 429 $null
Check-Request 'CORS preflight unaffected' OPTIONS $readPath $AllowedOrigin 204 $null
Check-Request 'Protected widget list still requires authentication' GET '/api/widgets' $null 401 $null
foreach ($group in $groups) {
    foreach ($i in 1..3) {
        Check-Request "$($group.Name) denied $i" POST $group.Path $DeniedOrigin 403 $group.Body
    }
    Check-Request "$($group.Name) limit exceeded" POST $group.Path $DeniedOrigin 429 $group.Body
}

Write-Host "Waiting $($script:waitSeconds + 2) seconds for bucket recovery..."
Start-Sleep -Seconds ($script:waitSeconds + 2)
Check-Request 'Read recovered' GET $readPath $AllowedOrigin 200 $null
foreach ($group in $groups) {
    Check-Request "$($group.Name) recovered (domain still denied)" POST $group.Path $DeniedOrigin 403 $group.Body
}
Write-Host 'ALL RATE LIMIT CHECKS PASSED.' -ForegroundColor Green
