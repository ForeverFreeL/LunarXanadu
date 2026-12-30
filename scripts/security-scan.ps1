param(
    [string]$BaseUrl = "http://localhost:5080"
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Net.Http
$script:Failed = 0

function Check-Security {
    param([bool]$Condition, [string]$Name, [string]$Detail = "")
    if ($Condition) {
        Write-Host "[PASS] $Name" -ForegroundColor Green
    } else {
        Write-Host "[FAIL] $Name $Detail" -ForegroundColor Red
        $script:Failed++
    }
}

function Send-Request {
    param(
        [string]$Method,
        [string]$Path,
        [object]$Body = $null,
        [string]$Token = "",
        [hashtable]$ExtraHeaders = @{}
    )

    $headers = @{}
    if ($Token) { $headers["Authorization"] = "Bearer $Token" }
    foreach ($key in $ExtraHeaders.Keys) { $headers[$key] = $ExtraHeaders[$key] }
    $uri = "$BaseUrl$Path"
    $params = @{
        Method = $Method
        Uri = $uri
        Headers = $headers
        UseBasicParsing = $true
        TimeoutSec = 20
    }
    if ($null -ne $Body) {
        $params["ContentType"] = "application/json; charset=utf-8"
        if ($Body -is [string]) {
            $params["Body"] = $Body
        } else {
            $params["Body"] = ($Body | ConvertTo-Json -Depth 6 -Compress)
        }
    }

    try {
        $response = Invoke-WebRequest @params
        $content = $response.Content
        $json = $null
        try { $json = $content | ConvertFrom-Json } catch { }
        return [pscustomobject]@{ Status = [int]$response.StatusCode; Content = $content; Headers = $response.Headers; Json = $json }
    } catch {
        $status = 0
        $content = ""
        $responseHeaders = @{}
        if ($_.Exception.Response) {
            $status = [int]$_.Exception.Response.StatusCode
            $responseHeaders = $_.Exception.Response.Headers
            try {
                $stream = $_.Exception.Response.GetResponseStream()
                if ($stream) {
                    $reader = New-Object System.IO.StreamReader($stream)
                    $content = $reader.ReadToEnd()
                }
            } catch { }
        }
        $json = $null
        try { $json = $content | ConvertFrom-Json } catch { }
        return [pscustomobject]@{ Status = $status; Content = $content; Headers = $responseHeaders; Json = $json }
    }
}

function Get-HeaderText {
    param([object]$Response, [string]$Name)
    $value = $Response.Headers[$Name]
    if ($null -eq $value) { return "" }
    if ($value -is [array]) { return ($value -join ", ") }
    return [string]$value
}

$health = Send-Request -Method GET -Path "/health"
Check-Security ($health.Status -eq 200) "health endpoint reachable" ("status=$($health.Status)")
Check-Security ((Get-HeaderText $health "X-Content-Type-Options") -eq "nosniff") "security header X-Content-Type-Options"
Check-Security ((Get-HeaderText $health "X-Frame-Options") -eq "DENY") "security header X-Frame-Options"
Check-Security ((Get-HeaderText $health "Referrer-Policy") -eq "no-referrer") "security header Referrer-Policy"
Check-Security ((Get-HeaderText $health "Content-Security-Policy") -match "frame-ancestors 'none'") "security header CSP frame-ancestors"
Check-Security ((Get-HeaderText $health "X-Permitted-Cross-Domain-Policies") -eq "none") "security header X-Permitted-Cross-Domain-Policies"

$unauthUsers = Send-Request -Method GET -Path "/api/system/users?pageIndex=1&pageSize=10"
Check-Security ($unauthUsers.Status -eq 401) "unauthenticated users endpoint returns 401" ("actual=$($unauthUsers.Status)")
Check-Security ((Get-HeaderText $unauthUsers "X-Content-Type-Options") -eq "nosniff") "security headers present on 401 responses"
$corsProbe = Send-Request -Method GET -Path "/health" -ExtraHeaders @{ "Origin" = "https://evil.example" }
$allowOrigin = Get-HeaderText $corsProbe "Access-Control-Allow-Origin"
Check-Security ($allowOrigin -notmatch "evil\.example" -and $allowOrigin -ne "*") "cors does not allow arbitrary origin" ("allow=$allowOrigin")
$unauthApiKeys = Send-Request -Method GET -Path "/api/system/api-keys?pageIndex=1&pageSize=10"
Check-Security ($unauthApiKeys.Status -eq 401) "unauthenticated api key endpoint returns 401" ("actual=$($unauthApiKeys.Status)")
$unauthPay = Send-Request -Method GET -Path "/api/pay/orders?pageIndex=1&pageSize=10"
Check-Security ($unauthPay.Status -eq 401) "unauthenticated pay endpoint returns 401" ("actual=$($unauthPay.Status)")
$unauthOpen = Send-Request -Method GET -Path "/api/open/ping"
Check-Security ($unauthOpen.Status -eq 401) "open api rejects missing api key" ("actual=$($unauthOpen.Status)")
$fakeOpen = Send-Request -Method GET -Path "/api/open/ping" -ExtraHeaders @{
    "X-Api-Key" = "ak_fake"; "X-Timestamp" = "1700000000"; "X-Nonce" = "n1"; "X-Signature" = "bad"
}
Check-Security ($fakeOpen.Status -eq 401) "open api rejects invalid api key" ("actual=$($fakeOpen.Status)")

$login = Send-Request -Method POST -Path "/api/auth/login" -Body @{ account = "admin"; password = "Admin@123456" }
$token = if ($login.Json -and $login.Json.data) { $login.Json.data.accessToken } else { "" }
Check-Security ($login.Status -eq 200 -and $token.Length -gt 20) "admin login for security scan" ("status=$($login.Status)")

if ($token) {
    $parts = $token.Split(".")
    $lastChar = $parts[2].Substring($parts[2].Length - 1, 1)
    $replacement = if ($lastChar -eq "A") { "B" } else { "A" }
    $tampered = $parts[0] + "." + $parts[1] + "." + $parts[2].Substring(0, $parts[2].Length - 1) + $replacement
    $tamperedProfile = Send-Request -Method GET -Path "/api/auth/profile" -Token $tampered
    Check-Security ($tamperedProfile.Status -eq 401) "tampered jwt rejected" ("actual=$($tamperedProfile.Status)")

    $hugePage = Send-Request -Method GET -Path "/api/system/users?pageIndex=1&pageSize=100000" -Token $token
    $hugePageSize = if ($hugePage.Json -and $hugePage.Json.data) { [int]$hugePage.Json.data.pageSize } else { -1 }
    Check-Security ($hugePage.Status -eq 200 -and $hugePageSize -le 200 -and $hugePageSize -ge 1) "oversized page size clamped" ("status=$($hugePage.Status) pageSize=$hugePageSize")

    $injection = Send-Request -Method GET -Path "/api/system/users?pageIndex=1&pageSize=10&keyword=%27%20OR%201%3D1%20--" -Token $token
    $injectionTotal = if ($injection.Json -and $injection.Json.data) { [int]$injection.Json.data.total } else { -1 }
    Check-Security ($injection.Status -eq 200 -and $injectionTotal -eq 0) "sql injection style keyword handled safely" ("status=$($injection.Status) total=$injectionTotal")

    $missing = Send-Request -Method GET -Path "/api/system/users/999999999" -Token $token
    Check-Security ($missing.Status -eq 404 -and $missing.Content -notmatch "Exception|StackTrace|at LunarXanadu") "error response does not expose stack trace" ("status=$($missing.Status)")

    $invalidJson = Send-Request -Method POST -Path "/api/auth/login" -Body "{bad-json"
    Check-Security ($invalidJson.Status -eq 400 -and $invalidJson.Content -notmatch "Exception|StackTrace|at LunarXanadu") "invalid json body returns clean 400" ("status=$($invalidJson.Status)")
}

if ($script:Failed -gt 0) {
    Write-Host "Security baseline scan failed: $($script:Failed) failure(s)." -ForegroundColor Red
    exit 1
}
Write-Host "Security baseline scan passed." -ForegroundColor Green
exit 0
