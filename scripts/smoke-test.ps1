param(
    [string]$BaseUrl = "http://localhost:5080"
)

$ErrorActionPreference = "Stop"
$script:Failed = 0

function Assert-True {
    param([bool]$Condition, [string]$Name, [string]$Detail = "")
    if ($Condition) {
        Write-Host "[PASS] $Name" -ForegroundColor Green
    } else {
        Write-Host "[FAIL] $Name $Detail" -ForegroundColor Red
        $script:Failed++
    }
}

function Invoke-Api {
    param(
        [string]$Method,
        [string]$Path,
        [object]$Body = $null,
        [string]$Token = ""
    )

    $headers = @{}
    if ($Token) {
        $headers["Authorization"] = "Bearer $Token"
    }

    $uri = if ($Path.StartsWith("http")) { $Path } else { "$BaseUrl$Path" }

    try {
        $params = @{
            Method = $Method
            Uri = $uri
            Headers = $headers
            UseBasicParsing = $true
            TimeoutSec = 20
        }
        if ($null -ne $Body) {
            $params["ContentType"] = "application/json; charset=utf-8"
            $params["Body"] = ($Body | ConvertTo-Json -Depth 10 -Compress)
        }

        $response = Invoke-WebRequest @params
        $content = $response.Content
        $json = $null
        try { $json = $content | ConvertFrom-Json } catch { }
        return [pscustomobject]@{ Status = [int]$response.StatusCode; Json = $json; Content = $content }
    } catch {
        $status = 0
        $content = ""
        if ($_.Exception.Response) {
            $status = [int]$_.Exception.Response.StatusCode
            try {
                $stream = $_.Exception.Response.GetResponseStream()
                if ($stream) {
                    $reader = New-Object System.IO.StreamReader($stream)
                    $content = $reader.ReadToEnd()
                    $reader.Close()
                }
            } catch { }
        }
        $json = $null
        try { $json = $content | ConvertFrom-Json } catch { }
        return [pscustomobject]@{ Status = $status; Json = $json; Content = $content }
    }
}

function Flatten-Menus {
    param($Nodes)
    $result = @()
    foreach ($node in $Nodes) {
        $result += $node
        if ($node.children) {
            $result += Flatten-Menus -Nodes $node.children
        }
    }
    return $result
}

$suffix = Get-Date -Format "yyyyMMddHHmmss"
$roleId = $null
$smokeUserId = $null
$createdUserId = $null
$dictTypeId = $null
$configId = $null

Write-Host "=== LunarXanadu V1 Smoke Test ==="
Write-Host "BaseUrl: $BaseUrl"

$health = Invoke-Api -Method GET -Path "/health"
Assert-True ($health.Status -eq 200 -and $health.Json.status -eq "healthy") "health check"

$unauth = Invoke-Api -Method GET -Path "/api/auth/profile"
Assert-True ($unauth.Status -eq 401) "unauthenticated profile returns 401" "actual=$($unauth.Status)"

$adminLogin = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = "admin"; password = "Admin@123456" }
Assert-True ($adminLogin.Status -eq 200 -and $adminLogin.Json.code -eq 200 -and $adminLogin.Json.data.accessToken) "admin login"
$adminToken = $adminLogin.Json.data.accessToken

$profile = Invoke-Api -Method GET -Path "/api/auth/profile" -Token $adminToken
Assert-True ($profile.Status -eq 200 -and $profile.Json.data.account -eq "admin" -and $profile.Json.data.isSuperAdmin -eq $true) "admin profile"

$menus = Invoke-Api -Method GET -Path "/api/auth/menus" -Token $adminToken
Assert-True ($menus.Status -eq 200 -and $menus.Json.data.Count -gt 0) "admin dynamic menus"

$menuTree = Invoke-Api -Method GET -Path "/api/system/menus/tree" -Token $adminToken
Assert-True ($menuTree.Status -eq 200) "menu tree"
$allMenus = Flatten-Menus -Nodes $menuTree.Json.data
$dashboardMenu = $allMenus | Where-Object { $_.permissionCode -eq "dashboard:view" } | Select-Object -First 1
$userListMenu = $allMenus | Where-Object { $_.permissionCode -eq "system:user:list" } | Select-Object -First 1
$userCreateMenu = $allMenus | Where-Object { $_.permissionCode -eq "system:user:create" } | Select-Object -First 1
Assert-True ($null -ne $dashboardMenu -and $null -ne $userListMenu -and $null -ne $userCreateMenu) "required seed menus exist"

$orgTree = Invoke-Api -Method GET -Path "/api/system/orgs/tree" -Token $adminToken
Assert-True ($orgTree.Status -eq 200 -and $orgTree.Json.data.Count -gt 0) "org tree"

$roleCode = "smoke_role_$suffix"
$roleCreate = Invoke-Api -Method POST -Path "/api/system/roles" -Token $adminToken -Body @{
    code = $roleCode
    name = "Smoke Role"
    sort = 99
    status = 1
    dataScope = 1
    remark = "smoke test role"
}
Assert-True ($roleCreate.Status -eq 200 -and $roleCreate.Json.data -gt 0) "create role"
$roleId = $roleCreate.Json.data

$assign1 = Invoke-Api -Method PUT -Path "/api/system/roles/$roleId/menus" -Token $adminToken -Body @{
    menuIds = @([long]$dashboardMenu.id, [long]$userListMenu.id)
}
Assert-True ($assign1.Status -eq 200) "assign role menus"

$smokeAccount = "smoke_user_$suffix"
$smokePassword = "Smoke@123456"
$userCreate = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = $smokeAccount
    password = $smokePassword
    name = "Smoke User"
    gender = 0
    status = 1
    roleIds = @([long]$roleId)
    remark = "smoke test user"
}
Assert-True ($userCreate.Status -eq 200 -and $userCreate.Json.data -gt 0) "create user"
$smokeUserId = $userCreate.Json.data

$duplicate = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = $smokeAccount
    password = $smokePassword
    name = "Duplicate"
    gender = 0
    status = 1
    roleIds = @()
}
Assert-True ($duplicate.Status -eq 409) "duplicate account rejected" "actual=$($duplicate.Status)"

$smokeLogin = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = $smokeAccount; password = $smokePassword }
Assert-True ($smokeLogin.Status -eq 200) "smoke user login"
$smokeToken = $smokeLogin.Json.data.accessToken
$smokeRefresh = $smokeLogin.Json.data.refreshToken

$smokeProfile = Invoke-Api -Method GET -Path "/api/auth/profile" -Token $smokeToken
Assert-True ($smokeProfile.Status -eq 200 -and $smokeProfile.Json.data.isSuperAdmin -eq $false) "smoke user profile"
Assert-True (($smokeProfile.Json.data.permissions -contains "system:user:list") -and -not ($smokeProfile.Json.data.permissions -contains "system:user:create")) "smoke user permissions"

$smokeList = Invoke-Api -Method GET -Path "/api/system/users?pageIndex=1&pageSize=10" -Token $smokeToken
Assert-True ($smokeList.Status -eq 200) "permitted user list"

$forbiddenCreate = Invoke-Api -Method POST -Path "/api/system/users" -Token $smokeToken -Body @{
    account = "smoke_denied_$suffix"
    password = $smokePassword
    name = "Denied"
    gender = 0
    status = 1
    roleIds = @()
}
Assert-True ($forbiddenCreate.Status -eq 403) "forbidden user create returns 403" "actual=$($forbiddenCreate.Status)"

$refreshResult = Invoke-Api -Method POST -Path "/api/auth/refresh" -Body @{ refreshToken = $smokeRefresh }
Assert-True ($refreshResult.Status -eq 200 -and $refreshResult.Json.data.accessToken) "refresh token works"
$smokeToken2 = $refreshResult.Json.data.accessToken
$smokeRefresh2 = $refreshResult.Json.data.refreshToken

$refreshReuse = Invoke-Api -Method POST -Path "/api/auth/refresh" -Body @{ refreshToken = $smokeRefresh }
Assert-True ($refreshReuse.Status -eq 401) "old refresh token rejected" "actual=$($refreshReuse.Status)"

$assign2 = Invoke-Api -Method PUT -Path "/api/system/roles/$roleId/menus" -Token $adminToken -Body @{
    menuIds = @([long]$dashboardMenu.id, [long]$userListMenu.id, [long]$userCreateMenu.id)
}
Assert-True ($assign2.Status -eq 200) "grant create permission to role"

$createdAccount = "smoke_created_$suffix"
$createdBySmoke = Invoke-Api -Method POST -Path "/api/system/users" -Token $smokeToken2 -Body @{
    account = $createdAccount
    password = $smokePassword
    name = "Created By Smoke"
    gender = 0
    status = 1
    roleIds = @()
}
Assert-True ($createdBySmoke.Status -eq 200 -and $createdBySmoke.Json.data -gt 0) "permission cache invalidated after grant"
$createdUserId = $createdBySmoke.Json.data

$assign3 = Invoke-Api -Method PUT -Path "/api/system/roles/$roleId/menus" -Token $adminToken -Body @{
    menuIds = @([long]$dashboardMenu.id, [long]$userListMenu.id)
}
Assert-True ($assign3.Status -eq 200) "revoke create permission from role"

$forbiddenAgain = Invoke-Api -Method POST -Path "/api/system/users" -Token $smokeToken2 -Body @{
    account = "smoke_denied2_$suffix"
    password = $smokePassword
    name = "Denied Again"
    gender = 0
    status = 1
    roleIds = @()
}
Assert-True ($forbiddenAgain.Status -eq 403) "permission cache invalidated after revoke" "actual=$($forbiddenAgain.Status)"

$logout = Invoke-Api -Method POST -Path "/api/auth/logout" -Token $smokeToken2
Assert-True ($logout.Status -eq 200) "logout"
$refreshAfterLogout = Invoke-Api -Method POST -Path "/api/auth/refresh" -Body @{ refreshToken = $smokeRefresh2 }
Assert-True ($refreshAfterLogout.Status -eq 401) "refresh after logout rejected" "actual=$($refreshAfterLogout.Status)"

$dictCode = "smoke_dict_$suffix"
$dictType = Invoke-Api -Method POST -Path "/api/system/dicts/types" -Token $adminToken -Body @{
    name = "Smoke Dict"
    code = $dictCode
    status = 1
    remark = "smoke"
}
Assert-True ($dictType.Status -eq 200) "create dict type"
$dictTypeId = $dictType.Json.data

$dictData = Invoke-Api -Method POST -Path "/api/system/dicts/data" -Token $adminToken -Body @{
    typeCode = $dictCode
    label = "Smoke Label"
    value = "1"
    sort = 1
    status = 1
    isDefault = $true
    remark = "smoke"
}
Assert-True ($dictData.Status -eq 200) "create dict data"

$dictList = Invoke-Api -Method GET -Path "/api/system/dicts/data?typeCode=$dictCode&onlyEnabled=false" -Token $adminToken
Assert-True ($dictList.Status -eq 200 -and $dictList.Json.data.Count -eq 1) "query dict data"

$dictDelete = Invoke-Api -Method DELETE -Path "/api/system/dicts/types/$dictTypeId" -Token $adminToken
Assert-True ($dictDelete.Status -eq 200) "delete dict type"
$dictTypeId = $null

$configKey = "smoke.config.$suffix"
$configCreate = Invoke-Api -Method POST -Path "/api/system/configs" -Token $adminToken -Body @{
    name = "Smoke Config"
    configKey = $configKey
    configValue = "v1"
    groupName = "smoke"
    remark = "smoke"
}
Assert-True ($configCreate.Status -eq 200) "create config"
$configId = $configCreate.Json.data

$configUpdate = Invoke-Api -Method PUT -Path "/api/system/configs/$configId" -Token $adminToken -Body @{
    name = "Smoke Config"
    configKey = $configKey
    configValue = "v2"
    groupName = "smoke"
    remark = "smoke updated"
}
Assert-True ($configUpdate.Status -eq 200) "update config"

$configGet = Invoke-Api -Method GET -Path "/api/system/configs/$configId" -Token $adminToken
Assert-True ($configGet.Status -eq 200 -and $configGet.Json.data.configValue -eq "v2") "query config"

$configDelete = Invoke-Api -Method DELETE -Path "/api/system/configs/$configId" -Token $adminToken
Assert-True ($configDelete.Status -eq 200) "delete config"
$configId = $null

$loginLogs = Invoke-Api -Method GET -Path "/api/system/logs/login?pageIndex=1&pageSize=20" -Token $adminToken
Assert-True ($loginLogs.Status -eq 200 -and $loginLogs.Json.data.total -gt 0) "login logs"

$operationLogs = Invoke-Api -Method GET -Path "/api/system/logs/operation?pageIndex=1&pageSize=20" -Token $adminToken
Assert-True ($operationLogs.Status -eq 200 -and $operationLogs.Json.data.total -gt 0) "operation logs"

$dashboard = Invoke-Api -Method GET -Path "/api/dashboard/summary" -Token $adminToken
Assert-True ($dashboard.Status -eq 200 -and $dashboard.Json.data.userCount -gt 0) "dashboard summary"

if ($createdUserId) {
    $deleteCreated = Invoke-Api -Method DELETE -Path "/api/system/users/$createdUserId" -Token $adminToken
    Assert-True ($deleteCreated.Status -eq 200) "cleanup created user"
}
if ($smokeUserId) {
    $deleteSmoke = Invoke-Api -Method DELETE -Path "/api/system/users/$smokeUserId" -Token $adminToken
    Assert-True ($deleteSmoke.Status -eq 200) "cleanup smoke user"
}
if ($roleId) {
    $deleteRole = Invoke-Api -Method DELETE -Path "/api/system/roles/$roleId" -Token $adminToken
    Assert-True ($deleteRole.Status -eq 200) "cleanup smoke role"
}

if ($script:Failed -gt 0) {
    Write-Host "Smoke test failed: $($script:Failed) failure(s)" -ForegroundColor Red
    exit 1
}

Write-Host "Smoke test passed." -ForegroundColor Green
exit 0
