param(
    [string]$Root = (Split-Path -Parent $PSScriptRoot),
    [int]$ApiPort = 5080,
    [int]$FrontendPort = 5173,
    [string]$NodePath = "",
    [switch]$SkipBuild,
    [switch]$SkipE2E
)

$ErrorActionPreference = "Stop"

function Write-Step {
    param([string]$Message)
    Write-Host ""
    Write-Host "=== $Message ===" -ForegroundColor Cyan
}

function Test-PortInUse {
    param([int]$Port)
    $connection = Get-NetTCPConnection -State Listen -LocalPort $Port -ErrorAction SilentlyContinue
    return [bool]$connection
}

function Resolve-NodeExe {
    if ($NodePath) {
        if (Test-Path $NodePath) {
            return (Resolve-Path $NodePath).Path
        }
        throw "NodePath does not exist: $NodePath"
    }

    $command = Get-Command node -ErrorAction SilentlyContinue
    if ($command) {
        return $command.Source
    }

    $candidates = @(
        "C:\Users\HP\AppData\Local\Temp\opencode\tools\node-v24.24.0-win-x64\node.exe",
        "$env:LOCALAPPDATA\Programs\nodejs\node.exe",
        "$env:ProgramFiles\nodejs\node.exe",
        "D:\Ksoftware\Node\node.exe"
    )
    foreach ($candidate in $candidates) {
        if ($candidate -and (Test-Path $candidate)) {
            return $candidate
        }
    }
    return $null
}

function Wait-Http {
    param(
        [string]$Url,
        [int]$TimeoutSeconds = 40,
        [string]$Description = "service"
    )
    $deadline = (Get-Date).AddSeconds($TimeoutSeconds)
    while ((Get-Date) -lt $deadline) {
        Start-Sleep -Milliseconds 500
        try {
            $response = Invoke-WebRequest -Uri $Url -UseBasicParsing -TimeoutSec 2
            if ($response.StatusCode -ge 200 -and $response.StatusCode -lt 400) {
                return
            }
        } catch { }
    }
    throw "Timed out waiting for $Description at $Url"
}

$apiBase = "http://localhost:$ApiPort"
$frontendBase = "http://127.0.0.1:$FrontendPort"
$backendDir = Join-Path $Root "src\backend"
$solution = Join-Path $backendDir "LunarXanadu.sln"
$frontendDir = Join-Path $Root "src\LunarXanadu.Frontend"
$smokeScript = Join-Path $Root "scripts\smoke-test.ps1"
$e2eScript = Join-Path $Root "scripts\e2e-regression.cjs"
$mobileResponsiveScript = Join-Path $Root "scripts\mobile-responsive.cjs"
$securityScript = Join-Path $Root "scripts\security-scan.ps1"
$mockContactsScript = Join-Path $Root "scripts\mock-contacts-server.cjs"
$mockContactsPort = 19091
$mockLdapScript = Join-Path $Root "scripts\mock-ldap-server.cjs"
$mockLdapPort = 1389
$apiDll = Join-Path $backendDir "LunarXanadu.Api\bin\Release\net10.0\LunarXanadu.Api.dll"
$apiWorkDir = Split-Path $apiDll -Parent

$nodeExe = Resolve-NodeExe
if (-not $nodeExe) {
    throw "Node.js not found. Install Node.js 22.12+/24 LTS or pass -NodePath."
}

if (Test-PortInUse -Port $ApiPort) {
    throw "Port $ApiPort is already in use. Stop the existing backend before running full regression."
}
if (-not $SkipE2E -and (Test-PortInUse -Port $FrontendPort)) {
    throw "Port $FrontendPort is already in use. Stop the existing frontend before running full regression."
}

$nodeDir = Split-Path $nodeExe -Parent
$env:Path = "$nodeDir;$env:Path"

Write-Step "Building backend (Release)"
& dotnet build $solution -c Release -v minimal
if ($LASTEXITCODE -ne 0) {
    throw "Backend Release build failed."
}

Write-Step "Checking migration script dialect compatibility"
Push-Location $apiWorkDir
try {
    & dotnet $apiDll --check-migration-dialects
    if ($LASTEXITCODE -ne 0) {
        throw "Migration script dialect compatibility check failed."
    }
} finally {
    Pop-Location
}

Write-Step "Checking mobile uni-app project"
& $nodeExe (Join-Path $Root "scripts\check-mobile-project.cjs")
if ($LASTEXITCODE -ne 0) {
    throw "Mobile project check failed."
}

Write-Step "Building frontend"
Push-Location $frontendDir
try {
    if (-not (Test-Path (Join-Path $frontendDir "node_modules"))) {
        & npm.cmd install --no-fund --no-audit
        if ($LASTEXITCODE -ne 0) {
            throw "npm install failed."
        }
    }
    & npm.cmd run build
    if ($LASTEXITCODE -ne 0) {
        throw "Frontend build failed."
    }
} finally {
    Pop-Location
}

$dbPath = Join-Path ([System.IO.Path]::GetTempPath()) ("lunarxanadu-regression-" + [Guid]::NewGuid().ToString("N") + ".db")
$uploadRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("lunarxanadu-uploads-" + [Guid]::NewGuid().ToString("N"))
$codegenRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("lunarxanadu-generated-" + [Guid]::NewGuid().ToString("N"))
$archiveRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("lunarxanadu-archives-" + [Guid]::NewGuid().ToString("N"))
$backupRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("lunarxanadu-backups-" + [Guid]::NewGuid().ToString("N"))
$tenantRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("lunarxanadu-tenants-" + [Guid]::NewGuid().ToString("N"))
$pluginsRoot = Join-Path ([System.IO.Path]::GetTempPath()) ("lunarxanadu-plugins-" + [Guid]::NewGuid().ToString("N"))
$apiLog = Join-Path ([System.IO.Path]::GetTempPath()) ("lunarxanadu-api-" + [Guid]::NewGuid().ToString("N") + ".out.log")
$apiErrLog = Join-Path ([System.IO.Path]::GetTempPath()) ("lunarxanadu-api-" + [Guid]::NewGuid().ToString("N") + ".err.log")
$frontLog = Join-Path ([System.IO.Path]::GetTempPath()) ("lunarxanadu-front-" + [Guid]::NewGuid().ToString("N") + ".out.log")
$frontErrLog = Join-Path ([System.IO.Path]::GetTempPath()) ("lunarxanadu-front-" + [Guid]::NewGuid().ToString("N") + ".err.log")

$oldConnectionString = $env:ConnectionStrings__Default
$oldFileStorageRoot = $env:FileStorage__RootPath
$oldCodeGenOutput = $env:CodeGen__OutputPath
$oldLogArchiveOutput = $env:LogArchive__OutputPath
$oldBackupOutput = $env:Backup__OutputPath
$oldRemoteHttpBase = $env:RemoteHttp__BaseAddress
$oldLoginPermitLimit = $env:Security__RateLimit__LoginPermitLimit
$oldSwaggerEnabled = $env:Swagger__Enabled
$oldTenantRoot = $env:TenantDatabase__RootPath
$oldPluginsRoot = $env:Plugins__RootPath
$oldDingTalkEnabled = $env:DingTalk__Enabled
$oldDingTalkAppKey = $env:DingTalk__AppKey
$oldDingTalkAppSecret = $env:DingTalk__AppSecret
$oldDingTalkBaseUrl = $env:DingTalk__BaseUrl
$oldWeComEnabled = $env:WeCom__Enabled
$oldWeComCorpId = $env:WeCom__CorpId
$oldWeComSecret = $env:WeCom__Secret
$oldWeComBaseUrl = $env:WeCom__BaseUrl
$oldLdapEnabled = $env:Ldap__Enabled
$oldLdapHost = $env:Ldap__Host
$oldLdapPort = $env:Ldap__Port
$oldLdapBaseDn = $env:Ldap__BaseDn
$oldLdapBindDn = $env:Ldap__BindDn
$oldLdapBindPassword = $env:Ldap__BindPassword
$oldLdapUserSearchFilter = $env:Ldap__UserSearchFilter
$apiProcess = $null
$frontendProcess = $null
$failed = $false

try {
    Write-Step "Starting backend with temporary database"
    $env:ConnectionStrings__Default = "Data Source=$dbPath"
    $env:FileStorage__RootPath = $uploadRoot
    $env:CodeGen__OutputPath = $codegenRoot
    $env:LogArchive__OutputPath = $archiveRoot
    $env:Backup__OutputPath = $backupRoot
    $env:RemoteHttp__BaseAddress = "$apiBase/"
    # Smoke and E2E run against the same instance; relax login rate limit to avoid interference.
    $env:Security__RateLimit__LoginPermitLimit = "200"
    $env:Swagger__Enabled = "true"
    $env:TenantDatabase__RootPath = $tenantRoot
    $env:Plugins__RootPath = $pluginsRoot
    $env:DingTalk__Enabled = "true"
    $env:DingTalk__AppKey = "test-dingtalk-key"
    $env:DingTalk__AppSecret = "test-dingtalk-secret"
    $env:DingTalk__BaseUrl = "http://127.0.0.1:$mockContactsPort/dingtalk"
    $env:WeCom__Enabled = "true"
    $env:WeCom__CorpId = "test-wecom-corp"
    $env:WeCom__Secret = "test-wecom-secret"
    $env:WeCom__BaseUrl = "http://127.0.0.1:$mockContactsPort/wecom"
    $mockContactsProcess = Start-Process -FilePath $nodeExe -ArgumentList @($mockContactsScript, "--port", "$mockContactsPort") -WorkingDirectory $Root -PassThru -WindowStyle Hidden
    Wait-Http -Url "http://127.0.0.1:$mockContactsPort/health" -Description "mock contacts server"
    $env:Ldap__Enabled = "true"
    $env:Ldap__Host = "127.0.0.1"
    $env:Ldap__Port = "$mockLdapPort"
    $env:Ldap__BaseDn = "dc=example,dc=com"
    $env:Ldap__BindDn = "cn=admin,dc=example,dc=com"
    $env:Ldap__BindPassword = "adminpass"
    $env:Ldap__UserSearchFilter = "(uid={0})"
    $mockLdapProcess = Start-Process -FilePath $nodeExe -ArgumentList @($mockLdapScript, "--port", "$mockLdapPort") -WorkingDirectory $Root -PassThru -WindowStyle Hidden
    Start-Sleep -Milliseconds 600
    $apiProcess = Start-Process -FilePath "dotnet" -ArgumentList @($apiDll, "--urls", $apiBase) -WorkingDirectory $apiWorkDir -PassThru -RedirectStandardOutput $apiLog -RedirectStandardError $apiErrLog -WindowStyle Hidden
    Wait-Http -Url "$apiBase/health" -Description "backend health"

    Write-Step "Starting Vite dev server"
    $viteEntry = Join-Path $frontendDir "node_modules\vite\bin\vite.js"
    if (-not (Test-Path $viteEntry)) {
        throw "Vite entry not found: $viteEntry"
    }
    $frontendProcess = Start-Process -FilePath $nodeExe -ArgumentList @($viteEntry, "--host", "127.0.0.1", "--port", "$FrontendPort") -WorkingDirectory $frontendDir -PassThru -RedirectStandardOutput $frontLog -RedirectStandardError $frontErrLog -WindowStyle Hidden
    Wait-Http -Url "$frontendBase/" -Description "frontend dev server"

    Write-Step "Running API smoke regression"
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $smokeScript -BaseUrl $apiBase
    if ($LASTEXITCODE -ne 0) {
        throw "API smoke regression failed."
    }

    Write-Step "Running security baseline scan"
    & powershell.exe -NoProfile -ExecutionPolicy Bypass -File $securityScript -BaseUrl $apiBase
    if ($LASTEXITCODE -ne 0) {
        throw "Security baseline scan failed."
    }

    if (-not $SkipE2E) {
        Write-Step "Running browser E2E regression"
        & $nodeExe $e2eScript --url $frontendBase --api $apiBase
        if ($LASTEXITCODE -ne 0) {
            throw "Browser E2E regression failed."
        }
        Write-Step "Running mobile responsive regression"
        & $nodeExe $mobileResponsiveScript --url $frontendBase --api $apiBase
        if ($LASTEXITCODE -ne 0) {
            throw "Mobile responsive regression failed."
        }
    } else {
        Write-Host "Skipping browser E2E regression (-SkipE2E)." -ForegroundColor Yellow
    }

    Write-Host ""
    Write-Host "Full regression passed." -ForegroundColor Green
} catch {
    $failed = $true
    Write-Host ""
    Write-Host "Full regression failed: $($_.Exception.Message)" -ForegroundColor Red
    if (Test-Path $apiLog) { Write-Host "--- backend stdout ---"; Get-Content $apiLog -Tail 40 -ErrorAction SilentlyContinue }
    if (Test-Path $apiErrLog) { Write-Host "--- backend stderr ---"; Get-Content $apiErrLog -Tail 40 -ErrorAction SilentlyContinue }
    if (Test-Path $frontLog) { Write-Host "--- frontend stdout ---"; Get-Content $frontLog -Tail 20 -ErrorAction SilentlyContinue }
} finally {
    if ($mockContactsProcess -and -not $mockContactsProcess.HasExited) {
        Stop-Process -Id $mockContactsProcess.Id -Force -ErrorAction SilentlyContinue
    }
    if ($mockLdapProcess -and -not $mockLdapProcess.HasExited) {
        Stop-Process -Id $mockLdapProcess.Id -Force -ErrorAction SilentlyContinue
    }
    if ($frontendProcess -and -not $frontendProcess.HasExited) {
        Stop-Process -Id $frontendProcess.Id -Force -ErrorAction SilentlyContinue
    }
    if ($apiProcess -and -not $apiProcess.HasExited) {
        Stop-Process -Id $apiProcess.Id -Force -ErrorAction SilentlyContinue
    }
    Get-Process -Name "LunarXanadu.Api" -ErrorAction SilentlyContinue |
        Where-Object { $_.Path -and $_.Path.StartsWith($apiWorkDir, [System.StringComparison]::OrdinalIgnoreCase) } |
        Stop-Process -Force -ErrorAction SilentlyContinue
    Start-Sleep -Milliseconds 500
    foreach ($file in @($dbPath, "$dbPath-shm", "$dbPath-wal", $apiLog, $apiErrLog, $frontLog, $frontErrLog)) {
        Remove-Item -Path $file -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path $uploadRoot) {
        Remove-Item -Path $uploadRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path $codegenRoot) {
        Remove-Item -Path $codegenRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path $archiveRoot) {
        Remove-Item -Path $archiveRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path $backupRoot) {
        Remove-Item -Path $backupRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path $tenantRoot) {
        Remove-Item -Path $tenantRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
    if (Test-Path $pluginsRoot) {
        Remove-Item -Path $pluginsRoot -Recurse -Force -ErrorAction SilentlyContinue
    }
    if ($null -eq $oldConnectionString) {
        Remove-Item Env:ConnectionStrings__Default -ErrorAction SilentlyContinue
    } else {
        $env:ConnectionStrings__Default = $oldConnectionString
    }
    if ($null -eq $oldFileStorageRoot) {
        Remove-Item Env:FileStorage__RootPath -ErrorAction SilentlyContinue
    } else {
        $env:FileStorage__RootPath = $oldFileStorageRoot
    }
    if ($null -eq $oldCodeGenOutput) {
        Remove-Item Env:CodeGen__OutputPath -ErrorAction SilentlyContinue
    } else {
        $env:CodeGen__OutputPath = $oldCodeGenOutput
    }
    if ($null -eq $oldLogArchiveOutput) {
        Remove-Item Env:LogArchive__OutputPath -ErrorAction SilentlyContinue
    } else {
        $env:LogArchive__OutputPath = $oldLogArchiveOutput
    }
    if ($null -eq $oldBackupOutput) {
        Remove-Item Env:Backup__OutputPath -ErrorAction SilentlyContinue
    } else {
        $env:Backup__OutputPath = $oldBackupOutput
    }
    if ($null -eq $oldRemoteHttpBase) {
        Remove-Item Env:RemoteHttp__BaseAddress -ErrorAction SilentlyContinue
    } else {
        $env:RemoteHttp__BaseAddress = $oldRemoteHttpBase
    }
    if ($null -eq $oldLoginPermitLimit) {
        Remove-Item Env:Security__RateLimit__LoginPermitLimit -ErrorAction SilentlyContinue
    } else {
        $env:Security__RateLimit__LoginPermitLimit = $oldLoginPermitLimit
    }
    if ($null -eq $oldSwaggerEnabled) {
        Remove-Item Env:Swagger__Enabled -ErrorAction SilentlyContinue
    } else {
        $env:Swagger__Enabled = $oldSwaggerEnabled
    }
    if ($null -eq $oldTenantRoot) {
        Remove-Item Env:TenantDatabase__RootPath -ErrorAction SilentlyContinue
    } else {
        $env:TenantDatabase__RootPath = $oldTenantRoot
    }
    if ($null -eq $oldPluginsRoot) {
        Remove-Item Env:Plugins__RootPath -ErrorAction SilentlyContinue
    } else {
        $env:Plugins__RootPath = $oldPluginsRoot
    }
    foreach ($name in @("DingTalk__Enabled", "DingTalk__AppKey", "DingTalk__AppSecret", "DingTalk__BaseUrl", "WeCom__Enabled", "WeCom__CorpId", "WeCom__Secret", "WeCom__BaseUrl", "Ldap__Enabled", "Ldap__Host", "Ldap__Port", "Ldap__BaseDn", "Ldap__BindDn", "Ldap__BindPassword", "Ldap__UserSearchFilter")) {
        Remove-Item "Env:$name" -ErrorAction SilentlyContinue
    }
    if ($oldDingTalkEnabled) { $env:DingTalk__Enabled = $oldDingTalkEnabled }
    if ($oldDingTalkAppKey) { $env:DingTalk__AppKey = $oldDingTalkAppKey }
    if ($oldDingTalkAppSecret) { $env:DingTalk__AppSecret = $oldDingTalkAppSecret }
    if ($oldDingTalkBaseUrl) { $env:DingTalk__BaseUrl = $oldDingTalkBaseUrl }
    if ($oldWeComEnabled) { $env:WeCom__Enabled = $oldWeComEnabled }
    if ($oldWeComCorpId) { $env:WeCom__CorpId = $oldWeComCorpId }
    if ($oldWeComSecret) { $env:WeCom__Secret = $oldWeComSecret }
    if ($oldWeComBaseUrl) { $env:WeCom__BaseUrl = $oldWeComBaseUrl }
    if ($oldLdapEnabled) { $env:Ldap__Enabled = $oldLdapEnabled }
    if ($oldLdapHost) { $env:Ldap__Host = $oldLdapHost }
    if ($oldLdapPort) { $env:Ldap__Port = $oldLdapPort }
    if ($oldLdapBaseDn) { $env:Ldap__BaseDn = $oldLdapBaseDn }
    if ($oldLdapBindDn) { $env:Ldap__BindDn = $oldLdapBindDn }
    if ($oldLdapBindPassword) { $env:Ldap__BindPassword = $oldLdapBindPassword }
    if ($oldLdapUserSearchFilter) { $env:Ldap__UserSearchFilter = $oldLdapUserSearchFilter }
}

if ($failed) {
    exit 1
}
exit 0
