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
        return [pscustomobject]@{ Status = [int]$response.StatusCode; Json = $json; Content = $content; Headers = $response.Headers }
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
        return [pscustomobject]@{ Status = $status; Json = $json; Content = $content; Headers = @{} }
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
$positionId = $null
$smokeUserId = $null
$createdUserId = $null
$lockUserId = $null
$pwdUserId = $null
$dictTypeId = $null
$configId = $null

Write-Host "=== LunarXanadu V2 Smoke Test ==="
Write-Host "BaseUrl: $BaseUrl"

$health = Invoke-Api -Method GET -Path "/health"
Assert-True ($health.Status -eq 200 -and $health.Json.status -eq "healthy") "health check"
Assert-True (($health.Headers["X-Content-Type-Options"] -join ",") -eq "nosniff" -and ($health.Headers["X-Frame-Options"] -join ",") -eq "DENY") "security headers"

$captchaDefault = Invoke-Api -Method GET -Path "/api/auth/captcha"
Assert-True ($captchaDefault.Status -eq 200 -and $captchaDefault.Json.data.enabled -eq $false) "captcha disabled by default"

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

$positionCode = "smoke_pos_$suffix"
$positionCreate = Invoke-Api -Method POST -Path "/api/system/positions" -Token $adminToken -Body @{
    name = "Smoke Position"
    code = $positionCode
    sort = 99
    status = 1
    remark = "smoke test position"
}
Assert-True ($positionCreate.Status -eq 200 -and $positionCreate.Json.data -gt 0) "create position"
$positionId = $positionCreate.Json.data

$positionUpdate = Invoke-Api -Method PUT -Path "/api/system/positions/$positionId" -Token $adminToken -Body @{
    name = "Smoke Position Updated"
    code = $positionCode
    sort = 100
    status = 1
    remark = "smoke updated"
}
Assert-True ($positionUpdate.Status -eq 200) "update position"

$positionList = Invoke-Api -Method GET -Path "/api/system/positions?pageIndex=1&pageSize=10&keyword=$positionCode" -Token $adminToken
Assert-True ($positionList.Status -eq 200 -and $positionList.Json.data.total -eq 1 -and $positionList.Json.data.items[0].name -eq "Smoke Position Updated") "query position"

$smokeAccount = "smoke_user_$suffix"
$smokePassword = "Smoke@123456"
$userCreate = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = $smokeAccount
    password = $smokePassword
    name = "Smoke User"
    gender = 0
    status = 1
    roleIds = @([long]$roleId)
    positionIds = @([long]$positionId)
    remark = "smoke test user"
}
Assert-True ($userCreate.Status -eq 200 -and $userCreate.Json.data -gt 0) "create user"
$smokeUserId = $userCreate.Json.data

$userDetail = Invoke-Api -Method GET -Path "/api/system/users/$smokeUserId" -Token $adminToken
$detailPositionIds = @($userDetail.Json.data.positionIds | ForEach-Object { [long]$_ })
Assert-True ($userDetail.Status -eq 200 -and ($detailPositionIds -contains [long]$positionId)) "user position assigned"

$assignedPositionDelete = Invoke-Api -Method DELETE -Path "/api/system/positions/$positionId" -Token $adminToken
Assert-True ($assignedPositionDelete.Status -eq 400) "assigned position cannot be deleted" "actual=$($assignedPositionDelete.Status)"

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

# 登录失败锁定测试
$lockAccount = "lock_user_$suffix"
$lockPassword = "Lock@123456"
$lockCreate = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = $lockAccount
    password = $lockPassword
    name = "Lock User"
    gender = 0
    status = 1
    roleIds = @()
    positionIds = @()
}
Assert-True ($lockCreate.Status -eq 200 -and $lockCreate.Json.data -gt 0) "create lockout test user"
$lockUserId = $lockCreate.Json.data
$lastWrongStatus = 0
for ($i = 1; $i -le 5; $i++) {
    $wrong = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = $lockAccount; password = "Wrong@123456" }
    $lastWrongStatus = $wrong.Status
}
Assert-True ($lastWrongStatus -eq 423) "account locked after max failed attempts" "actual=$lastWrongStatus"
$lockedCorrect = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = $lockAccount; password = $lockPassword }
Assert-True ($lockedCorrect.Status -eq 423) "locked account rejects correct password" "actual=$($lockedCorrect.Status)"

# 修改密码测试
$pwdAccount = "pwd_user_$suffix"
$pwdOld = "Pwd@123456"
$pwdNew = "New@123456"
$pwdCreate = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = $pwdAccount
    password = $pwdOld
    name = "Password User"
    gender = 0
    status = 1
    roleIds = @()
    positionIds = @()
}
Assert-True ($pwdCreate.Status -eq 200 -and $pwdCreate.Json.data -gt 0) "create change-password test user"
$pwdUserId = $pwdCreate.Json.data

$pwdLogin = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = $pwdAccount; password = $pwdOld }
Assert-True ($pwdLogin.Status -eq 200) "change-password user login"
$pwdToken = $pwdLogin.Json.data.accessToken
$pwdRefresh = $pwdLogin.Json.data.refreshToken

$badOldChange = Invoke-Api -Method POST -Path "/api/auth/change-password" -Token $pwdToken -Body @{ oldPassword = "Wrong@123456"; newPassword = $pwdNew }
Assert-True ($badOldChange.Status -eq 400) "change password rejects wrong old password" "actual=$($badOldChange.Status)"
$goodChange = Invoke-Api -Method POST -Path "/api/auth/change-password" -Token $pwdToken -Body @{ oldPassword = $pwdOld; newPassword = $pwdNew }
Assert-True ($goodChange.Status -eq 200) "change password success"
$refreshAfterChange = Invoke-Api -Method POST -Path "/api/auth/refresh" -Body @{ refreshToken = $pwdRefresh }
Assert-True ($refreshAfterChange.Status -eq 401) "refresh token rejected after change password" "actual=$($refreshAfterChange.Status)"
$oldPasswordLogin = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = $pwdAccount; password = $pwdOld }
Assert-True ($oldPasswordLogin.Status -eq 400) "old password rejected after change" "actual=$($oldPasswordLogin.Status)"
$newPasswordLogin = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = $pwdAccount; password = $pwdNew }
Assert-True ($newPasswordLogin.Status -eq 200) "new password login success"

# 图形验证码开关测试
$captchaCfgList = Invoke-RestMethod -Method Get -Uri "$BaseUrl/api/system/configs?pageIndex=1&pageSize=50" -Headers @{ Authorization = "Bearer $adminToken" }
$captchaConfig = @($captchaCfgList.data.items) | Where-Object { $_.configKey -eq "system.login.captcha.enabled" } | Select-Object -First 1
Assert-True ($null -ne $captchaConfig) "captcha config exists"
$captchaOn = Invoke-Api -Method PUT -Path "/api/system/configs/$($captchaConfig.id)" -Token $adminToken -Body @{
    name = $captchaConfig.name
    configKey = $captchaConfig.configKey
    configValue = "true"
    groupName = $captchaConfig.groupName
    remark = $captchaConfig.remark
}
Assert-True ($captchaOn.Status -eq 200) "enable captcha config"
$captchaEnabled = Invoke-Api -Method GET -Path "/api/auth/captcha"
Assert-True ($captchaEnabled.Status -eq 200 -and $captchaEnabled.Json.data.enabled -eq $true -and $captchaEnabled.Json.data.image -like "data:image/svg+xml;base64,*") "captcha enabled returns svg"
$noCaptchaLogin = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = "admin"; password = "Admin@123456" }
Assert-True ($noCaptchaLogin.Status -eq 400) "login without captcha rejected when enabled" "actual=$($noCaptchaLogin.Status)"
$captchaOff = Invoke-Api -Method PUT -Path "/api/system/configs/$($captchaConfig.id)" -Token $adminToken -Body @{
    name = $captchaConfig.name
    configKey = $captchaConfig.configKey
    configValue = "false"
    groupName = $captchaConfig.groupName
    remark = $captchaConfig.remark
}
Assert-True ($captchaOff.Status -eq 200) "restore captcha config"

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
if ($lockUserId) {
    $deleteLock = Invoke-Api -Method DELETE -Path "/api/system/users/$lockUserId" -Token $adminToken
    Assert-True ($deleteLock.Status -eq 200) "cleanup lockout user"
}
if ($pwdUserId) {
    $deletePwd = Invoke-Api -Method DELETE -Path "/api/system/users/$pwdUserId" -Token $adminToken
    Assert-True ($deletePwd.Status -eq 200) "cleanup password user"
}
if ($positionId) {
    $deletePosition = Invoke-Api -Method DELETE -Path "/api/system/positions/$positionId" -Token $adminToken
    Assert-True ($deletePosition.Status -eq 200) "cleanup smoke position"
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
