param(
    [string]$BaseUrl = "http://localhost:5080"
)

$ErrorActionPreference = "Stop"
Add-Type -AssemblyName System.Net.Http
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
        [string]$Token = "",
        [hashtable]$ExtraHeaders = @{}
    )

    $headers = @{}
    if ($Token) {
        $headers["Authorization"] = "Bearer $Token"
    }
    foreach ($key in $ExtraHeaders.Keys) {
        $headers[$key] = $ExtraHeaders[$key]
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

function Get-TotpCode {
    param([string]$Secret)
    $alphabet = 'ABCDEFGHIJKLMNOPQRSTUVWXYZ234567'
    $bits = 0
    $value = [long]0
    $bytes = New-Object System.Collections.Generic.List[byte]
    foreach ($ch in $Secret.ToUpperInvariant().ToCharArray()) {
        $idx = $alphabet.IndexOf($ch)
        if ($idx -lt 0) { continue }
        $value = (($value -shl 5) -bor $idx) -band 0xFFFF
        $bits += 5
        if ($bits -ge 8) {
            $bits -= 8
            $bytes.Add([byte](($value -shr $bits) -band 0xFF))
            if ($bits -gt 0) { $value = $value -band ((1 -shl $bits) - 1) } else { $value = 0 }
        }
    }
    $counter = [long][math]::Floor([DateTimeOffset]::UtcNow.ToUnixTimeSeconds() / 30)
    $buffer = New-Object byte[] 8
    for ($i = 7; $i -ge 0; $i--) {
        $buffer[$i] = [byte]($counter -band 0xFF)
        $counter = $counter -shr 8
    }
    $hmac = [System.Security.Cryptography.HMACSHA1]::new($bytes.ToArray())
    try {
        $hash = $hmac.ComputeHash($buffer)
    } finally {
        $hmac.Dispose()
    }
    $offset = [int]$hash[19] -band 0x0F
    $b0 = [int]$hash[$offset]
    $b1 = [int]$hash[$offset + 1]
    $b2 = [int]$hash[$offset + 2]
    $b3 = [int]$hash[$offset + 3]
    $binary = (($b0 -band 0x7F) -shl 24) -bor ($b1 -shl 16) -bor ($b2 -shl 8) -bor $b3
    return ($binary % 1000000).ToString('D6')
}

function Get-JwtPayload {
    param([string]$Token)
    if (-not $Token) {
        return $null
    }
    $parts = $Token.Split('.')
    if ($parts.Length -lt 2) {
        return $null
    }
    $payload = $parts[1].Replace('-', '+').Replace('_', '/')
    switch ($payload.Length % 4) {
        2 { $payload += '==' }
        3 { $payload += '=' }
    }
    $bytes = [Convert]::FromBase64String($payload)
    return ([System.Text.Encoding]::UTF8.GetString($bytes) | ConvertFrom-Json)
}

function Invoke-UploadFile {
    param(
        [string]$FilePath,
        [string]$Token,
        [hashtable]$Fields = @{}
    )
    $client = $null
    $form = $null
    try {
        $client = New-Object System.Net.Http.HttpClient
        $client.DefaultRequestHeaders.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue -ArgumentList "Bearer", $Token
        $form = New-Object System.Net.Http.MultipartFormDataContent
        $bytes = [System.IO.File]::ReadAllBytes($FilePath)
        $content = New-Object System.Net.Http.ByteArrayContent -ArgumentList (,$bytes)
        $content.Headers.ContentType = [System.Net.Http.Headers.MediaTypeHeaderValue]::Parse("text/plain")
        $form.Add($content, "file", [System.IO.Path]::GetFileName($FilePath))
        foreach ($fieldKey in $Fields.Keys) {
            $fieldContent = New-Object System.Net.Http.StringContent -ArgumentList ([string]$Fields[$fieldKey])
            $form.Add($fieldContent, [string]$fieldKey)
        }
        $response = $client.PostAsync("$BaseUrl/api/system/files/upload", $form).Result
        $text = $response.Content.ReadAsStringAsync().Result
        $json = $null
        try { $json = $text | ConvertFrom-Json } catch { }
        return [pscustomobject]@{ Status = [int]$response.StatusCode; Json = $json; Content = $text }
    } catch {
        return [pscustomobject]@{ Status = 0; Json = $null; Content = $_.Exception.Message }
    } finally {
        if ($form) { $form.Dispose() }
        if ($client) { $client.Dispose() }
    }
}

function Invoke-MultipartUpload {
    param(
        [string]$Path,
        [string]$FilePath,
        [string]$Token,
        [string]$ContentType = "application/octet-stream"
    )
    $client = $null
    $form = $null
    try {
        $client = New-Object System.Net.Http.HttpClient
        $client.DefaultRequestHeaders.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue -ArgumentList "Bearer", $Token
        $form = New-Object System.Net.Http.MultipartFormDataContent
        $bytes = [System.IO.File]::ReadAllBytes($FilePath)
        $content = New-Object System.Net.Http.ByteArrayContent -ArgumentList (,$bytes)
        $content.Headers.ContentType = [System.Net.Http.Headers.MediaTypeHeaderValue]::Parse($ContentType)
        $form.Add($content, "file", [System.IO.Path]::GetFileName($FilePath))
        $response = $client.PostAsync("$BaseUrl$Path", $form).Result
        $text = $response.Content.ReadAsStringAsync().Result
        $json = $null
        try { $json = $text | ConvertFrom-Json } catch { }
        return [pscustomobject]@{ Status = [int]$response.StatusCode; Json = $json; Content = $text }
    } catch {
        return [pscustomobject]@{ Status = 0; Json = $null; Content = $_.Exception.Message }
    } finally {
        if ($form) { $form.Dispose() }
        if ($client) { $client.Dispose() }
    }
}

function Invoke-DownloadBytes {
    param(
        [string]$Path,
        [string]$Token
    )
    $client = $null
    try {
        $client = New-Object System.Net.Http.HttpClient
        $client.DefaultRequestHeaders.Authorization = New-Object System.Net.Http.Headers.AuthenticationHeaderValue -ArgumentList "Bearer", $Token
        $response = $client.GetAsync("$BaseUrl$Path").Result
        $bytes = $response.Content.ReadAsByteArrayAsync().Result
        $mediaType = ""
        if ($response.Content.Headers.ContentType) {
            $mediaType = $response.Content.Headers.ContentType.MediaType
        }
        return [pscustomobject]@{ Status = [int]$response.StatusCode; Bytes = $bytes; ContentType = $mediaType }
    } finally {
        if ($client) { $client.Dispose() }
    }
}

function New-SmokeXlsx {
    param(
        [string]$Path,
        [object[]]$Rows
    )
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::Open($Path, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        $sheet = New-Object System.Text.StringBuilder
        [void]$sheet.Append('<?xml version="1.0" encoding="UTF-8" standalone="yes"?><worksheet xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main"><sheetData>')
        $rowIndex = 1
        foreach ($row in $Rows) {
            [void]$sheet.Append("<row r=`"$rowIndex`">")
            $colIndex = 0
            foreach ($cell in $row) {
                $colLetter = [char](65 + $colIndex)
                $text = [System.Security.SecurityElement]::Escape([string]$cell)
                [void]$sheet.Append("<c r=`"${colLetter}${rowIndex}`" t=`"inlineStr`"><is><t xml:space=`"preserve`">$text</t></is></c>")
                $colIndex++
            }
            [void]$sheet.Append('</row>')
            $rowIndex++
        }
        [void]$sheet.Append('</sheetData></worksheet>')

        $entries = @{
            '[Content_Types].xml' = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/xl/workbook.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml"/><Override PartName="/xl/worksheets/sheet1.xml" ContentType="application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml"/></Types>'
            '_rels/.rels' = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="xl/workbook.xml"/></Relationships>'
            'xl/workbook.xml' = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><workbook xmlns="http://schemas.openxmlformats.org/spreadsheetml/2006/main" xmlns:r="http://schemas.openxmlformats.org/officeDocument/2006/relationships"><sheets><sheet name="Sheet1" sheetId="1" r:id="rId1"/></sheets></workbook>'
            'xl/_rels/workbook.xml.rels' = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet" Target="worksheets/sheet1.xml"/></Relationships>'
            'xl/worksheets/sheet1.xml' = $sheet.ToString()
        }
        foreach ($name in $entries.Keys) {
            $entry = $zip.CreateEntry($name)
            $stream = $entry.Open()
            $writer = New-Object System.IO.StreamWriter($stream, (New-Object System.Text.UTF8Encoding($false)))
            $writer.Write($entries[$name])
            $writer.Dispose()
            $stream.Dispose()
        }
    } finally {
        $zip.Dispose()
    }
}

function New-SmokeDocx {
    param(
        [string]$Path
    )
    Add-Type -AssemblyName System.IO.Compression
    Add-Type -AssemblyName System.IO.Compression.FileSystem
    $zip = [System.IO.Compression.ZipFile]::Open($Path, [System.IO.Compression.ZipArchiveMode]::Create)
    try {
        $entries = @{
            '[Content_Types].xml' = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Types xmlns="http://schemas.openxmlformats.org/package/2006/content-types"><Default Extension="rels" ContentType="application/vnd.openxmlformats-package.relationships+xml"/><Default Extension="xml" ContentType="application/xml"/><Override PartName="/word/document.xml" ContentType="application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml"/></Types>'
            '_rels/.rels' = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><Relationships xmlns="http://schemas.openxmlformats.org/package/2006/relationships"><Relationship Id="rId1" Type="http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument" Target="word/document.xml"/></Relationships>'
            'word/document.xml' = '<?xml version="1.0" encoding="UTF-8" standalone="yes"?><w:document xmlns:w="http://schemas.openxmlformats.org/wordprocessingml/2006/main"><w:body><w:p><w:pPr><w:pStyle w:val="Heading1"/></w:pPr><w:r><w:t>Smoke 文档标题</w:t></w:r></w:p><w:p><w:r><w:rPr><w:b/></w:rPr><w:t>加粗正文 A &amp; B</w:t></w:r></w:p><w:tbl><w:tr><w:tc><w:p><w:r><w:t>单元格A</w:t></w:r></w:p></w:tc><w:tc><w:p><w:r><w:t>单元格B</w:t></w:r></w:p></w:tc></w:tr></w:tbl></w:body></w:document>'
        }
        foreach ($name in $entries.Keys) {
            $entry = $zip.CreateEntry($name)
            $stream = $entry.Open()
            $writer = New-Object System.IO.StreamWriter($stream, (New-Object System.Text.UTF8Encoding($false)))
            $writer.Write($entries[$name])
            $writer.Dispose()
            $stream.Dispose()
        }
    } finally {
        $zip.Dispose()
    }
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
$scopeOrgAId = $null
$scopeOrgBId = $null
$scopeOrgA1Id = $null
$scopeRoleId = $null
$scopeUserAId = $null
$scopeUserBId = $null
$scopeUserA1Id = $null
$fileId = $null
$smokeFilePath = $null
$dangerFilePath = $null
$importedUserId = $null
$importedToken = $null
$importedRefreshToken = $null
$importXlsxPath = $null
$importTxtPath = $null

Write-Host "=== LunarXanadu V3 Smoke Test ==="
Write-Host "BaseUrl: $BaseUrl"

$health = Invoke-Api -Method GET -Path "/health"
Assert-True ($health.Status -eq 200 -and $health.Json.status -eq "healthy") "health check"
Assert-True (($health.Headers["X-Content-Type-Options"] -join ",") -eq "nosniff" -and ($health.Headers["X-Frame-Options"] -join ",") -eq "DENY") "security headers"

$swaggerUi = Invoke-Api -Method GET -Path "/swagger/index.html"
Assert-True ($swaggerUi.Status -eq 200 -and $swaggerUi.Content -match "Swagger UI") "swagger ui available" "status=$($swaggerUi.Status)"
$swaggerJson = Invoke-Api -Method GET -Path "/swagger/v1/swagger.json"
Assert-True ($swaggerJson.Status -eq 200 -and $swaggerJson.Content -match "/api/auth/login" -and $swaggerJson.Content -match "/api/system/files/upload") "swagger json available" "status=$($swaggerJson.Status)"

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

# V21: 页面内嵌按钮权限（菜单管理主树不返回按钮，按页面加载并随页面事务同步）
$menuTreeNoButtons = Invoke-Api -Method GET -Path "/api/system/menus/tree?includeButtons=false" -Token $adminToken
$flatNoButtons = Flatten-Menus -Nodes $menuTreeNoButtons.Json.data
Assert-True ($menuTreeNoButtons.Status -eq 200 -and @($flatNoButtons | Where-Object { $_.type -eq 3 }).Count -eq 0 -and @($flatNoButtons | Where-Object { $_.type -eq 2 }).Count -gt 0) "menu tree excludes buttons when includeButtons=false" ("status=$($menuTreeNoButtons.Status)")
$systemGroupRoot = $flatNoButtons | Where-Object { $_.path -eq "/system" -and $_.type -eq 1 } | Select-Object -First 1
$menuGroupPaths = @("/system/access", "/system/settings", "/system/notify", "/system/business", "/system/develop")
$groupDirs = @($flatNoButtons | Where-Object { $_.type -eq 1 -and ($menuGroupPaths -contains $_.path) -and [long]$_.parentId -eq [long]$systemGroupRoot.id })
$systemDirectPages = @($flatNoButtons | Where-Object { $_.type -eq 2 -and [long]$_.parentId -eq [long]$systemGroupRoot.id })
Assert-True ($null -ne $systemGroupRoot -and $groupDirs.Count -eq 5 -and $systemDirectPages.Count -eq 0) "system management menus grouped into business sub directories" ("groups=$($groupDirs.Count) directPages=$($systemDirectPages.Count)")
$seedPageButtons = Invoke-Api -Method GET -Path "/api/system/menus/$($userListMenu.id)/buttons" -Token $adminToken
Assert-True ($seedPageButtons.Status -eq 200 -and @($seedPageButtons.Json.data | Where-Object { $_.permissionCode -eq "system:user:create" }).Count -eq 1) "page buttons endpoint returns seed buttons" ("status=$($seedPageButtons.Status) content=$($seedPageButtons.Content)")

$menuPageCreate = Invoke-Api -Method POST -Path "/api/system/menus" -Token $adminToken -Body @{
    name = "Smoke Page Buttons"
    type = 2
    path = "/smoke-buttons-$suffix"
    component = "smoke/buttons/index"
    icon = "AppstoreOutlined"
    sort = 999
    visible = $false
    status = 1
    buttons = @(
        @{ name = "Query"; permissionCode = "smoke:page:query_$suffix"; sort = 1; status = 1; remark = "query button" },
        @{ name = "Create"; permissionCode = "smoke:page:create_$suffix"; sort = 2; status = 1 }
    )
}
Assert-True ($menuPageCreate.Status -eq 200 -and $menuPageCreate.Json.data -gt 0) "create page with embedded buttons" ("status=$($menuPageCreate.Status) content=$($menuPageCreate.Content)")
$menuPageId = $menuPageCreate.Json.data
$menuPageButtons = Invoke-Api -Method GET -Path "/api/system/menus/$menuPageId/buttons" -Token $adminToken
Assert-True ($menuPageButtons.Status -eq 200 -and @($menuPageButtons.Json.data).Count -eq 2) "created page returns embedded buttons" ("status=$($menuPageButtons.Status) content=$($menuPageButtons.Content)")
$queryButton = $menuPageButtons.Json.data | Where-Object { $_.permissionCode -eq "smoke:page:query_$suffix" } | Select-Object -First 1
$menuPageUpdate = Invoke-Api -Method PUT -Path "/api/system/menus/$menuPageId" -Token $adminToken -Body @{
    name = "Smoke Page Buttons"
    type = 2
    path = "/smoke-buttons-$suffix"
    component = "smoke/buttons/index"
    icon = "AppstoreOutlined"
    sort = 999
    visible = $false
    status = 1
    buttons = @(
        @{ id = [long]$queryButton.id; name = "Query Updated"; permissionCode = "smoke:page:query_$suffix"; sort = 3; status = 1 },
        @{ name = "Export"; permissionCode = "smoke:page:export_$suffix"; sort = 4; status = 1 }
    )
}
Assert-True ($menuPageUpdate.Status -eq 200) "update page syncs embedded buttons" ("status=$($menuPageUpdate.Status) content=$($menuPageUpdate.Content)")
$menuPageButtonsAfter = Invoke-Api -Method GET -Path "/api/system/menus/$menuPageId/buttons" -Token $adminToken
$menuPageButtonNames = @($menuPageButtonsAfter.Json.data | ForEach-Object { $_.name })
Assert-True ($menuPageButtonsAfter.Status -eq 200 -and @($menuPageButtonsAfter.Json.data).Count -eq 2 -and ($menuPageButtonNames -contains "Query Updated") -and ($menuPageButtonNames -contains "Export")) "page buttons updated and removed" ("names=" + ($menuPageButtonNames -join ","))
$menuPageDelete = Invoke-Api -Method DELETE -Path "/api/system/menus/$menuPageId" -Token $adminToken
$menuPageAfterDelete = Invoke-Api -Method GET -Path "/api/system/menus/$menuPageId/buttons" -Token $adminToken
Assert-True ($menuPageDelete.Status -eq 200 -and $menuPageAfterDelete.Status -eq 404) "delete page cascades embedded buttons" ("delete=$($menuPageDelete.Status) buttons=$($menuPageAfterDelete.Status)")

# V37: 菜单页面选项“是否软删除”随创建/更新持久化，默认关闭且可切换回关闭状态
$softDeleteMenuCreate = Invoke-Api -Method POST -Path "/api/system/menus" -Token $adminToken -Body @{
    name = "Smoke Soft Delete Option"
    type = 2
    path = "/smoke-soft-delete-$suffix"
    component = "smoke/soft-delete/index"
    sort = 997
    visible = $false
    softDelete = $true
    status = 1
}
Assert-True ($softDeleteMenuCreate.Status -eq 200 -and $softDeleteMenuCreate.Json.data -gt 0) "create page menu with soft delete option" ("status=$($softDeleteMenuCreate.Status) content=$($softDeleteMenuCreate.Content)")
$softDeleteMenuId = $softDeleteMenuCreate.Json.data
$softDeleteMenuDetail = Invoke-Api -Method GET -Path "/api/system/menus/$softDeleteMenuId" -Token $adminToken
Assert-True ($softDeleteMenuDetail.Status -eq 200 -and $softDeleteMenuDetail.Json.data.softDelete -eq $true) "menu soft delete option returned as true" ("status=$($softDeleteMenuDetail.Status) content=$($softDeleteMenuDetail.Content)")
$softDeleteMenuUpdate = Invoke-Api -Method PUT -Path "/api/system/menus/$softDeleteMenuId" -Token $adminToken -Body @{
    name = "Smoke Soft Delete Option"
    type = 2
    path = "/smoke-soft-delete-$suffix"
    component = "smoke/soft-delete/index"
    sort = 997
    visible = $false
    softDelete = $false
    status = 1
}
$softDeleteMenuDetailAfter = Invoke-Api -Method GET -Path "/api/system/menus/$softDeleteMenuId" -Token $adminToken
Assert-True ($softDeleteMenuUpdate.Status -eq 200 -and $softDeleteMenuDetailAfter.Json.data.softDelete -eq $false) "menu soft delete option updated to false" ("status=$($softDeleteMenuUpdate.Status) content=$($softDeleteMenuDetailAfter.Content)")
[void](Invoke-Api -Method DELETE -Path "/api/system/menus/$softDeleteMenuId" -Token $adminToken)

# V25: 菜单数据绑定（数据表/数据库视图）与字段元数据
$menuDataTables = Invoke-Api -Method GET -Path "/api/system/menus/data-sources?type=table" -Token $adminToken
$menuDataTableNames = @($menuDataTables.Json.data | ForEach-Object { $_.name })
Assert-True ($menuDataTables.Status -eq 200 -and ($menuDataTableNames -contains "sys_user")) "menu data source table list includes sys_user" ("status=$($menuDataTables.Status)")
$menuDataFields = Invoke-Api -Method GET -Path "/api/system/menus/data-sources/fields?type=table&name=sys_user" -Token $adminToken
$menuDataFieldNames = @($menuDataFields.Json.data | ForEach-Object { $_.name })
Assert-True ($menuDataFields.Status -eq 200 -and ($menuDataFieldNames -contains "account")) "menu data source fields include account" ("status=$($menuDataFields.Status)")
$printMenuCreate = Invoke-Api -Method POST -Path "/api/system/menus" -Token $adminToken -Body @{
    name = "Smoke 打印数据菜单"
    type = 2
    path = "/smoke-print-$suffix"
    component = "smoke/print/index"
    sort = 998
    visible = $false
    status = 1
    dataSourceType = "table"
    dataSourceName = "sys_user"
}
Assert-True ($printMenuCreate.Status -eq 200 -and $printMenuCreate.Json.data -gt 0) "create page menu with data binding" ("status=$($printMenuCreate.Status) content=$($printMenuCreate.Content)")
$printMenuId = $printMenuCreate.Json.data
$printMenuDetail = Invoke-Api -Method GET -Path "/api/system/menus/$printMenuId" -Token $adminToken
Assert-True ($printMenuDetail.Status -eq 200 -and $printMenuDetail.Json.data.dataSourceType -eq "table" -and $printMenuDetail.Json.data.dataSourceName -eq "sys_user") "menu detail returns data binding" ("content=$($printMenuDetail.Content)")
$printMenuBadBind = Invoke-Api -Method PUT -Path "/api/system/menus/$printMenuId" -Token $adminToken -Body @{
    name = "Smoke 打印数据菜单"; type = 2; path = "/smoke-print-$suffix"; component = "smoke/print/index"; sort = 998; visible = $false; status = 1
    dataSourceType = "table"; dataSourceName = "no_such_table_for_print"
}
Assert-True ($printMenuBadBind.Status -eq 400) "menu rejects nonexistent data source" ("status=$($printMenuBadBind.Status) content=$($printMenuBadBind.Content)")
# V30: 菜单多数据源绑定（主表 + 表体）与关联字段校验
$multiBindingUpdate = Invoke-Api -Method PUT -Path "/api/system/menus/$printMenuId" -Token $adminToken -Body @{
    name = "Smoke 打印数据菜单"; type = 2; path = "/smoke-print-$suffix"; component = "smoke/print/index"; sort = 998; visible = $false; status = 1
    dataSourceType = "table"; dataSourceName = "sys_user"
    dataBindings = @(
        @{ name = "主表"; isMaster = $true; dataSourceType = "table"; dataSourceName = "sys_user"; sort = 0 },
        @{ name = "表体"; isMaster = $false; dataSourceType = "table"; dataSourceName = "sys_user_role"; masterField = "id"; detailField = "user_id"; sort = 1 }
    )
}
Assert-True ($multiBindingUpdate.Status -eq 200) "update menu with master and detail data bindings" ("status=$($multiBindingUpdate.Status) content=$($multiBindingUpdate.Content)")
$multiMenuDetail = Invoke-Api -Method GET -Path "/api/system/menus/$printMenuId" -Token $adminToken
$multiBindingList = @($multiMenuDetail.Json.data.dataBindings)
$detailBindingItem = $multiBindingList | Where-Object { $_.name -eq "表体" } | Select-Object -First 1
Assert-True ($multiMenuDetail.Status -eq 200 -and $multiBindingList.Count -eq 2 -and $null -ne $detailBindingItem -and $detailBindingItem.masterField -eq "id" -and $detailBindingItem.detailField -eq "user_id") "menu detail returns master and detail bindings" ("status=$($multiMenuDetail.Status) content=$($multiMenuDetail.Content)")
$invalidDetailUpdate = Invoke-Api -Method PUT -Path "/api/system/menus/$printMenuId" -Token $adminToken -Body @{
    name = "Smoke 打印数据菜单"; type = 2; path = "/smoke-print-$suffix"; component = "smoke/print/index"; sort = 998; visible = $false; status = 1
    dataBindings = @(
        @{ name = "主表"; isMaster = $true; dataSourceType = "table"; dataSourceName = "sys_user"; sort = 0 },
        @{ name = "表体"; isMaster = $false; dataSourceType = "table"; dataSourceName = "sys_user_role"; sort = 1 }
    )
}
Assert-True ($invalidDetailUpdate.Status -eq 400) "menu rejects detail binding without relation fields" ("status=$($invalidDetailUpdate.Status) content=$($invalidDetailUpdate.Content)")

$v2Permissions = @(
    "system:user:export",
    "system:user:import",
    "system:codegen:list",
    "system:codegen:generate",
    "system:platform:id",
    "system:platform:remote-http"
)
$missingV2Permissions = @()
foreach ($perm in $v2Permissions) {
    $found = $allMenus | Where-Object { $_.permissionCode -eq $perm } | Select-Object -First 1
    if ($null -eq $found) {
        $missingV2Permissions += $perm
    }
}
Assert-True ($missingV2Permissions.Count -eq 0) "V2 remaining permission menus exist" ("missing=" + ($missingV2Permissions -join ","))

$v3Permissions = @(
    "system:notice:list",
    "system:notice:create",
    "system:notice:update",
    "system:notice:delete",
    "system:notice:publish",
    "system:message:list",
    "system:message:send",
    "monitor:online:list",
    "monitor:online:force-logout",
    "monitor:online:blacklist"
)
$missingV3Permissions = @()
foreach ($perm in $v3Permissions) {
    $found = $allMenus | Where-Object { $_.permissionCode -eq $perm } | Select-Object -First 1
    if ($null -eq $found) {
        $missingV3Permissions += $perm
    }
}
Assert-True ($missingV3Permissions.Count -eq 0) "V3 permission menus exist" ("missing=" + ($missingV3Permissions -join ","))

$v4Permissions = @(
    "system:job:list",
    "system:job:create",
    "system:job:update",
    "system:job:delete",
    "system:job:run",
    "system:sensitive:list",
    "system:sensitive:create",
    "system:sensitive:update",
    "system:sensitive:delete",
    "system:sensitive:check",
    "monitor:task:list",
    "monitor:task:create",
    "monitor:task:cancel",
    "monitor:task:retry",
    "monitor:server:view",
    "tools:use"
)
$missingV4Permissions = @()
foreach ($perm in $v4Permissions) {
    $found = $allMenus | Where-Object { $_.permissionCode -eq $perm } | Select-Object -First 1
    if ($null -eq $found) {
        $missingV4Permissions += $perm
    }
}
Assert-True ($missingV4Permissions.Count -eq 0) "V4 permission menus exist" ("missing=" + ($missingV4Permissions -join ","))

$v5Permissions = @(
    "system:email:list",
    "system:email:send",
    "system:log:archive",
    "monitor:event:list"
)
$missingV5Permissions = @()
foreach ($perm in $v5Permissions) {
    $found = $allMenus | Where-Object { $_.permissionCode -eq $perm } | Select-Object -First 1
    if ($null -eq $found) {
        $missingV5Permissions += $perm
    }
}
Assert-True ($missingV5Permissions.Count -eq 0) "V5 permission menus exist" ("missing=" + ($missingV5Permissions -join ","))

$v6Permissions = @(
    "system:email-template:list",
    "system:email-template:create",
    "system:email-template:update",
    "system:email-template:delete",
    "system:ip-location:list",
    "system:ip-location:create",
    "system:ip-location:update",
    "system:ip-location:delete"
)
$missingV6Permissions = @()
foreach ($perm in $v6Permissions) {
    $found = $allMenus | Where-Object { $_.permissionCode -eq $perm } | Select-Object -First 1
    if ($null -eq $found) {
        $missingV6Permissions += $perm
    }
}
Assert-True ($missingV6Permissions.Count -eq 0) "V6 permission menus exist" ("missing=" + ($missingV6Permissions -join ","))

$v7Permissions = @(
    "monitor:backup:list",
    "monitor:backup:create",
    "monitor:backup:restore",
    "monitor:backup:delete"
)
$missingV7Permissions = @()
foreach ($perm in $v7Permissions) {
    $found = $allMenus | Where-Object { $_.permissionCode -eq $perm } | Select-Object -First 1
    if ($null -eq $found) {
        $missingV7Permissions += $perm
    }
}
Assert-True ($missingV7Permissions.Count -eq 0) "V7 permission menus exist" ("missing=" + ($missingV7Permissions -join ","))

$v8Permissions = @(
    "system:tenant:list", "system:tenant:manage", "system:plugin:list", "system:plugin:update",
    "system:integration:list", "system:integration:manage"
)
$missingV8 = @($v8Permissions | Where-Object { $p = $_; -not ($allMenus | Where-Object { $_.permissionCode -eq $p }) })
Assert-True ($missingV8.Count -eq 0) "V8 permission menus exist" ("missing=" + ($missingV8 -join ","))

$orgTree = Invoke-Api -Method GET -Path "/api/system/orgs/tree" -Token $adminToken
Assert-True ($orgTree.Status -eq 200 -and $orgTree.Json.data.Count -gt 0) "org tree"
$hqOrg = $orgTree.Json.data | Where-Object { $_.code -eq "HQ" } | Select-Object -First 1
$hqOrgId = [long]$hqOrg.id

$roleCode = "smoke_role_$suffix"
$roleCreate = Invoke-Api -Method POST -Path "/api/system/roles" -Token $adminToken -Body @{
    code = $roleCode
    name = "Smoke Role"
    orgId = [long]$hqOrgId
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
    orgId = [long]$hqOrgId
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
    orgId = [long]$hqOrgId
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
    orgId = [long]$hqOrgId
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
    orgId = [long]$hqOrgId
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
    orgId = [long]$hqOrgId
    roleIds = @()
}
Assert-True ($forbiddenAgain.Status -eq 403) "permission cache invalidated after revoke" "actual=$($forbiddenAgain.Status)"

$forbiddenNotices = Invoke-Api -Method GET -Path "/api/system/notices?pageIndex=1&pageSize=10" -Token $smokeToken2
Assert-True ($forbiddenNotices.Status -eq 403) "forbidden notice list returns 403" "actual=$($forbiddenNotices.Status)"
$forbiddenOnline = Invoke-Api -Method GET -Path "/api/system/online?pageIndex=1&pageSize=10" -Token $smokeToken2
Assert-True ($forbiddenOnline.Status -eq 403) "forbidden online list returns 403" "actual=$($forbiddenOnline.Status)"
$forbiddenSendMessage = Invoke-Api -Method POST -Path "/api/system/messages/send" -Token $smokeToken2 -Body @{
    receiverIds = @(1)
    title = "Denied"
    content = "Denied"
    type = 1
}
Assert-True ($forbiddenSendMessage.Status -eq 403) "forbidden send message returns 403" "actual=$($forbiddenSendMessage.Status)"
$forbiddenResendMessage = Invoke-Api -Method POST -Path "/api/system/messages/1/resend" -Token $smokeToken2
Assert-True ($forbiddenResendMessage.Status -eq 403) "forbidden resend message returns 403" "actual=$($forbiddenResendMessage.Status)"
$smokeMyMessages = Invoke-Api -Method GET -Path "/api/system/messages/my?pageIndex=1&pageSize=10" -Token $smokeToken2
Assert-True ($smokeMyMessages.Status -eq 200) "personal messages accessible to logged-in user" "actual=$($smokeMyMessages.Status)"
$forbiddenJobs = Invoke-Api -Method GET -Path "/api/system/jobs?pageIndex=1&pageSize=10" -Token $smokeToken2
Assert-True ($forbiddenJobs.Status -eq 403) "forbidden job list returns 403" "actual=$($forbiddenJobs.Status)"
$forbiddenTasks = Invoke-Api -Method GET -Path "/api/monitor/tasks?pageIndex=1&pageSize=10" -Token $smokeToken2
Assert-True ($forbiddenTasks.Status -eq 403) "forbidden task list returns 403" "actual=$($forbiddenTasks.Status)"
$forbiddenServer = Invoke-Api -Method GET -Path "/api/monitor/server" -Token $smokeToken2
Assert-True ($forbiddenServer.Status -eq 403) "forbidden server monitor returns 403" "actual=$($forbiddenServer.Status)"
$forbiddenSensitive = Invoke-Api -Method GET -Path "/api/system/sensitive-words?pageIndex=1&pageSize=10" -Token $smokeToken2
Assert-True ($forbiddenSensitive.Status -eq 403) "forbidden sensitive word list returns 403" "actual=$($forbiddenSensitive.Status)"
$forbiddenTools = Invoke-Api -Method POST -Path "/api/tools/base64/encode" -Token $smokeToken2 -Body @{ text = "hello" }
Assert-True ($forbiddenTools.Status -eq 403) "forbidden tools returns 403" "actual=$($forbiddenTools.Status)"
$forbiddenEmails = Invoke-Api -Method GET -Path "/api/system/emails?pageIndex=1&pageSize=10" -Token $smokeToken2
Assert-True ($forbiddenEmails.Status -eq 403) "forbidden email list returns 403" "actual=$($forbiddenEmails.Status)"
$forbiddenEvents = Invoke-Api -Method GET -Path "/api/monitor/events?pageIndex=1&pageSize=10" -Token $smokeToken2
Assert-True ($forbiddenEvents.Status -eq 403) "forbidden domain events returns 403" "actual=$($forbiddenEvents.Status)"
$forbiddenArchives = Invoke-Api -Method GET -Path "/api/system/logs/archives?pageIndex=1&pageSize=10" -Token $smokeToken2
Assert-True ($forbiddenArchives.Status -eq 403) "forbidden log archives returns 403" "actual=$($forbiddenArchives.Status)"
$forbiddenEmailTemplates = Invoke-Api -Method GET -Path "/api/system/email-templates?pageIndex=1&pageSize=10" -Token $smokeToken2
Assert-True ($forbiddenEmailTemplates.Status -eq 403) "forbidden email templates returns 403" "actual=$($forbiddenEmailTemplates.Status)"
$forbiddenIpLocations = Invoke-Api -Method GET -Path "/api/system/ip-locations?pageIndex=1&pageSize=10" -Token $smokeToken2
Assert-True ($forbiddenIpLocations.Status -eq 403) "forbidden ip locations returns 403" "actual=$($forbiddenIpLocations.Status)"
$forbiddenBackups = Invoke-Api -Method GET -Path "/api/monitor/backups?pageIndex=1&pageSize=10" -Token $smokeToken2
Assert-True ($forbiddenBackups.Status -eq 403) "forbidden database backups returns 403" "actual=$($forbiddenBackups.Status)"
$forbiddenExtensions = Invoke-Api -Method GET -Path "/api/system/extensions/tenants?pageIndex=1&pageSize=10" -Token $smokeToken2
Assert-True ($forbiddenExtensions.Status -eq 403) "forbidden public extensions returns 403" "actual=$($forbiddenExtensions.Status)"
$forbiddenSms = Invoke-Api -Method POST -Path "/api/system/sms/send" -Token $smokeToken2 -Body @{ phone = "13800138000"; content = "denied" }
Assert-True ($forbiddenSms.Status -eq 403) "forbidden sms send returns 403" "actual=$($forbiddenSms.Status)"
$forbiddenApproval = Invoke-Api -Method GET -Path "/api/approval/flows?pageIndex=1&pageSize=10" -Token $smokeToken2
Assert-True ($forbiddenApproval.Status -eq 403) "forbidden approval flow list returns 403" ("actual=$($forbiddenApproval.Status)")
$forbiddenForm = Invoke-Api -Method GET -Path "/api/system/forms?pageIndex=1&pageSize=10" -Token $smokeToken2
Assert-True ($forbiddenForm.Status -eq 403) "forbidden online form list returns 403" ("actual=$($forbiddenForm.Status)")
$forbiddenPay = Invoke-Api -Method GET -Path "/api/pay/orders?pageIndex=1&pageSize=10" -Token $smokeToken2
Assert-True ($forbiddenPay.Status -eq 403) "forbidden pay orders returns 403" ("actual=$($forbiddenPay.Status)")
$forbiddenPrint = Invoke-Api -Method GET -Path "/api/system/print-templates?pageIndex=1&pageSize=10" -Token $smokeToken2
Assert-True ($forbiddenPrint.Status -eq 403) "forbidden print templates returns 403" ("actual=$($forbiddenPrint.Status)")
$forbiddenScreen = Invoke-Api -Method GET -Path "/api/screen/overview" -Token $smokeToken2
Assert-True ($forbiddenScreen.Status -eq 403) "forbidden screen overview returns 403" ("actual=$($forbiddenScreen.Status)")
$forbiddenMqtt = Invoke-Api -Method GET -Path "/api/system/mqtt/status" -Token $smokeToken2
Assert-True ($forbiddenMqtt.Status -eq 403) "forbidden mqtt status returns 403" ("actual=$($forbiddenMqtt.Status)")
$forbiddenApiKeys = Invoke-Api -Method GET -Path "/api/system/api-keys?pageIndex=1&pageSize=10" -Token $smokeToken2
Assert-True ($forbiddenApiKeys.Status -eq 403) "forbidden api key list returns 403" ("actual=$($forbiddenApiKeys.Status)")
$forbiddenMarket = Invoke-Api -Method GET -Path "/api/system/plugin-market?pageIndex=1&pageSize=10" -Token $smokeToken2
Assert-True ($forbiddenMarket.Status -eq 403) "forbidden plugin market list returns 403" ("actual=$($forbiddenMarket.Status)")
$forbiddenTenantDb = Invoke-Api -Method POST -Path "/api/system/extensions/tenants/1/database/init" -Token $smokeToken2
Assert-True ($forbiddenTenantDb.Status -eq 403) "forbidden tenant database init returns 403" ("actual=$($forbiddenTenantDb.Status)")

$logout = Invoke-Api -Method POST -Path "/api/auth/logout" -Token $smokeToken2
Assert-True ($logout.Status -eq 200) "logout"
$refreshAfterLogout = Invoke-Api -Method POST -Path "/api/auth/refresh" -Body @{ refreshToken = $smokeRefresh2 }
Assert-True ($refreshAfterLogout.Status -eq 401) "refresh after logout rejected" "actual=$($refreshAfterLogout.Status)"

# 数据权限测试
$scopeOrgA = Invoke-Api -Method POST -Path "/api/system/orgs" -Token $adminToken -Body @{
    parentId = $hqOrgId
    name = "Scope Org A"
    code = "scope_a_$suffix"
    sort = 90
    status = 1
    remark = "scope test"
}
Assert-True ($scopeOrgA.Status -eq 200 -and $scopeOrgA.Json.data -gt 0) "create data-scope org A"
$scopeOrgAId = $scopeOrgA.Json.data

$scopeOrgB = Invoke-Api -Method POST -Path "/api/system/orgs" -Token $adminToken -Body @{
    parentId = $hqOrgId
    name = "Scope Org B"
    code = "scope_b_$suffix"
    sort = 91
    status = 1
    remark = "scope test"
}
Assert-True ($scopeOrgB.Status -eq 200 -and $scopeOrgB.Json.data -gt 0) "create data-scope org B"
$scopeOrgBId = $scopeOrgB.Json.data

$scopeOrgA1 = Invoke-Api -Method POST -Path "/api/system/orgs" -Token $adminToken -Body @{
    parentId = $scopeOrgAId
    name = "Scope Org A1"
    code = "scope_a1_$suffix"
    sort = 92
    status = 1
    remark = "scope test child"
}
Assert-True ($scopeOrgA1.Status -eq 200 -and $scopeOrgA1.Json.data -gt 0) "create data-scope child org A1"
$scopeOrgA1Id = $scopeOrgA1.Json.data

$scopeRoleCode = "scope_role_$suffix"
$scopeRoleCreate = Invoke-Api -Method POST -Path "/api/system/roles" -Token $adminToken -Body @{
    code = $scopeRoleCode
    name = "Scope Role"
    orgId = [long]$hqOrgId
    sort = 98
    status = 1
    dataScope = 3
    dataScopeOrgIds = @()
    remark = "scope test role"
}
Assert-True ($scopeRoleCreate.Status -eq 200 -and $scopeRoleCreate.Json.data -gt 0) "create data-scope role"
$scopeRoleId = $scopeRoleCreate.Json.data

$scopeAssign = Invoke-Api -Method PUT -Path "/api/system/roles/$scopeRoleId/menus" -Token $adminToken -Body @{
    menuIds = @([long]$dashboardMenu.id, [long]$userListMenu.id)
}
Assert-True ($scopeAssign.Status -eq 200) "assign data-scope role menus"

$scopeAccountA = "scope_user_a_$suffix"
$scopeAccountB = "scope_user_b_$suffix"
$scopeAccountA1 = "scope_user_a1_$suffix"
$scopePassword = "Scope@123456"

$scopeUserA = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = $scopeAccountA
    password = $scopePassword
    name = "Scope User A"
    gender = 0
    status = 1
    orgId = [long]$scopeOrgAId
    roleIds = @([long]$scopeRoleId)
    positionIds = @()
    remark = "scope test"
}
Assert-True ($scopeUserA.Status -eq 200 -and $scopeUserA.Json.data -gt 0) "create data-scope user A"
$scopeUserAId = $scopeUserA.Json.data

$scopeUserB = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = $scopeAccountB
    password = $scopePassword
    name = "Scope User B"
    gender = 0
    status = 1
    orgId = [long]$scopeOrgBId
    roleIds = @()
    positionIds = @()
    remark = "scope test"
}
Assert-True ($scopeUserB.Status -eq 200 -and $scopeUserB.Json.data -gt 0) "create data-scope user B"
$scopeUserBId = $scopeUserB.Json.data

$scopeUserA1 = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = $scopeAccountA1
    password = $scopePassword
    name = "Scope User A1"
    gender = 0
    status = 1
    orgId = [long]$scopeOrgA1Id
    roleIds = @()
    positionIds = @()
    remark = "scope test"
}
Assert-True ($scopeUserA1.Status -eq 200 -and $scopeUserA1.Json.data -gt 0) "create data-scope user A1"
$scopeUserA1Id = $scopeUserA1.Json.data

$scopeLogin = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = $scopeAccountA; password = $scopePassword }
Assert-True ($scopeLogin.Status -eq 200) "data-scope user login"
$scopeToken = $scopeLogin.Json.data.accessToken

$scopeListOwnOrg = Invoke-Api -Method GET -Path "/api/system/users?pageIndex=1&pageSize=50&keyword=scope_user_" -Token $scopeToken
Assert-True ($scopeListOwnOrg.Status -eq 200 -and $scopeListOwnOrg.Json.data.total -eq 1 -and $scopeListOwnOrg.Json.data.items[0].account -eq $scopeAccountA) "data scope own org" "status=$($scopeListOwnOrg.Status) total=$($scopeListOwnOrg.Json.data.total) content=$($scopeListOwnOrg.Content)"

$scopeRoleUpdate = Invoke-Api -Method PUT -Path "/api/system/roles/$scopeRoleId" -Token $adminToken -Body @{
    code = $scopeRoleCode
    name = "Scope Role"
    orgId = [long]$hqOrgId
    sort = 98
    status = 1
    dataScope = 1
    dataScopeOrgIds = @()
    remark = "scope all"
}
Assert-True ($scopeRoleUpdate.Status -eq 200) "update role data scope to all"
$scopeListAll = Invoke-Api -Method GET -Path "/api/system/users?pageIndex=1&pageSize=50&keyword=scope_user_" -Token $scopeToken
Assert-True ($scopeListAll.Status -eq 200 -and $scopeListAll.Json.data.total -eq 3) "data scope all" "status=$($scopeListAll.Status) total=$($scopeListAll.Json.data.total) content=$($scopeListAll.Content)"

$scopeRoleUpdateCustom = Invoke-Api -Method PUT -Path "/api/system/roles/$scopeRoleId" -Token $adminToken -Body @{
    code = $scopeRoleCode
    name = "Scope Role"
    orgId = [long]$hqOrgId
    sort = 98
    status = 1
    dataScope = 5
    dataScopeOrgIds = @([long]$scopeOrgBId)
    remark = "scope custom org B"
}
Assert-True ($scopeRoleUpdateCustom.Status -eq 200) "update role data scope to custom org"
$scopeListCustom = Invoke-Api -Method GET -Path "/api/system/users?pageIndex=1&pageSize=50&keyword=scope_user_" -Token $scopeToken
Assert-True ($scopeListCustom.Status -eq 200 -and $scopeListCustom.Json.data.total -eq 1 -and $scopeListCustom.Json.data.items[0].account -eq $scopeAccountB) "data scope custom org filter" "status=$($scopeListCustom.Status) total=$($scopeListCustom.Json.data.total) content=$($scopeListCustom.Content)"

$scopeRoleUpdateTree = Invoke-Api -Method PUT -Path "/api/system/roles/$scopeRoleId" -Token $adminToken -Body @{
    code = $scopeRoleCode
    name = "Scope Role"
    orgId = [long]$hqOrgId
    sort = 98
    status = 1
    dataScope = 2
    dataScopeOrgIds = @()
    remark = "scope own org and children"
}
Assert-True ($scopeRoleUpdateTree.Status -eq 200) "update role data scope to org tree"
$scopeListTree = Invoke-Api -Method GET -Path "/api/system/users?pageIndex=1&pageSize=50&keyword=scope_user_" -Token $scopeToken
$scopeTreeAccounts = @($scopeListTree.Json.data.items | ForEach-Object { $_.account })
Assert-True ($scopeListTree.Status -eq 200 -and $scopeListTree.Json.data.total -eq 2 -and ($scopeTreeAccounts -contains $scopeAccountA) -and ($scopeTreeAccounts -contains $scopeAccountA1) -and -not ($scopeTreeAccounts -contains $scopeAccountB)) "data scope own org and descendants" "status=$($scopeListTree.Status) total=$($scopeListTree.Json.data.total) content=$($scopeListTree.Content)"

$scopeRoleUpdateSelf = Invoke-Api -Method PUT -Path "/api/system/roles/$scopeRoleId" -Token $adminToken -Body @{
    code = $scopeRoleCode
    name = "Scope Role"
    orgId = [long]$hqOrgId
    sort = 98
    status = 1
    dataScope = 4
    dataScopeOrgIds = @()
    remark = "scope self only"
}
Assert-True ($scopeRoleUpdateSelf.Status -eq 200) "update role data scope to self only"
$scopeListSelf = Invoke-Api -Method GET -Path "/api/system/users?pageIndex=1&pageSize=50&keyword=scope_user_" -Token $scopeToken
Assert-True ($scopeListSelf.Status -eq 200 -and $scopeListSelf.Json.data.total -eq 1 -and $scopeListSelf.Json.data.items[0].account -eq $scopeAccountA) "data scope self only" "status=$($scopeListSelf.Status) total=$($scopeListSelf.Json.data.total) content=$($scopeListSelf.Content)"
$scopeDeniedDetail = Invoke-Api -Method GET -Path "/api/system/users/$scopeUserBId" -Token $scopeToken
Assert-True ($scopeDeniedDetail.Status -eq 403) "data scope rejects out-of-scope user detail" "actual=$($scopeDeniedDetail.Status)"

# 登录失败锁定测试
$lockAccount = "lock_user_$suffix"
$lockPassword = "Lock@123456"
$lockCreate = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = $lockAccount
    password = $lockPassword
    name = "Lock User"
    gender = 0
    status = 1
    orgId = [long]$hqOrgId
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
    orgId = [long]$hqOrgId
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
# 解码验证码 SVG 中的字符并在下一个独立登录请求中提交（小写输入验证忽略大小写），确保验证码存储跨请求共享
$captchaEnabledData = $captchaEnabled.Json.data
$captchaSvgBase64 = ($captchaEnabledData.image -replace '^data:image/svg\+xml;base64,', '')
$captchaSvgText = [System.Text.Encoding]::UTF8.GetString([Convert]::FromBase64String($captchaSvgBase64))
$captchaChars = [regex]::Matches($captchaSvgText, '<text[^>]*>([^<])</text>') | ForEach-Object { $_.Groups[1].Value }
$captchaCodeValue = (-join $captchaChars).ToLowerInvariant()
$captchaLogin = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{
    account = "admin"; password = "Admin@123456"; captchaId = $captchaEnabledData.captchaId; captchaCode = $captchaCodeValue
}
Assert-True ($captchaLogin.Status -eq 200 -and $captchaLogin.Json.data.accessToken) "captcha login succeeds across requests" ("status=$($captchaLogin.Status) code=$captchaCodeValue content=$($captchaLogin.Content)")
# 本次验证码登录会按同设备单会话策略撤销之前 admin 在线会话，后续请求改用最新签发的令牌
$adminToken = $captchaLogin.Json.data.accessToken
$captchaReplay = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{
    account = "admin"; password = "Admin@123456"; captchaId = $captchaEnabledData.captchaId; captchaCode = $captchaCodeValue
}
Assert-True ($captchaReplay.Status -eq 400) "captcha is consumed after successful login" "actual=$($captchaReplay.Status)"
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
# 菜单软删除开关验证：默认（无头）走逻辑删除；带 X-Menu-Soft-Delete=false 走物理删除；true 走逻辑删除
$softConfigKey = "smoke.softdelete.$suffix"
$softConfigCreate = Invoke-Api -Method POST -Path "/api/system/configs" -Token $adminToken -Body @{ name = "Soft Delete Config"; configKey = $softConfigKey; configValue = "v1"; groupName = "smoke"; remark = "soft" }
Assert-True ($softConfigCreate.Status -eq 200) "create config for delete mode test"
$softConfigId = $softConfigCreate.Json.data
$hardDeleteConfig = Invoke-Api -Method DELETE -Path "/api/system/configs/$softConfigId" -Token $adminToken -ExtraHeaders @{ "X-Menu-Soft-Delete" = "false" }
Assert-True ($hardDeleteConfig.Status -eq 200) "config hard delete returns 200" ("actual=$($hardDeleteConfig.Status)")
$recreateAfterHard = Invoke-Api -Method POST -Path "/api/system/configs" -Token $adminToken -Body @{ name = "Soft Delete Config 2"; configKey = $softConfigKey; configValue = "v2"; groupName = "smoke"; remark = "recreate" }
Assert-True ($recreateAfterHard.Status -eq 200) "config key can be recreated after hard delete" ("actual=$($recreateAfterHard.Status) content=$($recreateAfterHard.Content)")
$softConfigId2 = $recreateAfterHard.Json.data
$softDeleteConfig = Invoke-Api -Method DELETE -Path "/api/system/configs/$softConfigId2" -Token $adminToken -ExtraHeaders @{ "X-Menu-Soft-Delete" = "true" }
Assert-True ($softDeleteConfig.Status -eq 200) "config soft delete returns 200" ("actual=$($softDeleteConfig.Status)")
$recreateAfterSoft = Invoke-Api -Method POST -Path "/api/system/configs" -Token $adminToken -Body @{ name = "Soft Delete Config 3"; configKey = $softConfigKey; configValue = "v3"; groupName = "smoke"; remark = "blocked" }
Assert-True ($recreateAfterSoft.Status -eq 409) "soft deleted config key remains reserved" ("actual=$($recreateAfterSoft.Status) content=$($recreateAfterSoft.Content)")
# 运行配置中心：读取配置节元数据、保存热更新、敏感项脱敏、恢复部署默认值
$runtimeSchema = Invoke-Api -Method GET -Path "/api/system/runtime-config/schema" -Token $adminToken
$emailSchemaSection = $runtimeSchema.Json.data | Where-Object { $_.key -eq "Email" } | Select-Object -First 1
$emailPasswordField = $emailSchemaSection.fields | Where-Object { $_.key -eq "Password" } | Select-Object -First 1
Assert-True ($runtimeSchema.Status -eq 200 -and @($runtimeSchema.Json.data).Count -ge 15 -and $null -ne $emailSchemaSection -and $null -ne $emailPasswordField -and $emailPasswordField.value -eq "") "runtime config schema returns sections and masks secrets" ("status=$($runtimeSchema.Status) count=$(@($runtimeSchema.Json.data).Count)")
$runtimeSave = Invoke-Api -Method PUT -Path "/api/system/runtime-config/Email" -Token $adminToken -Body @{ values = @{ FromName = "Runtime Smoke"; Password = "smoke-secret" } }
$runtimeEmailConfig = Invoke-Api -Method GET -Path "/api/system/emails/config" -Token $adminToken
Assert-True ($runtimeSave.Status -eq 200 -and $runtimeEmailConfig.Status -eq 200 -and $runtimeEmailConfig.Json.data.fromName -eq "Runtime Smoke") "runtime config save hot applies email setting" ("save=$($runtimeSave.Status) config=$($runtimeEmailConfig.Content)")
$runtimeSchemaAfter = Invoke-Api -Method GET -Path "/api/system/runtime-config/schema" -Token $adminToken
$emailAfterSection = $runtimeSchemaAfter.Json.data | Where-Object { $_.key -eq "Email" } | Select-Object -First 1
$passwordAfter = $emailAfterSection.fields | Where-Object { $_.key -eq "Password" } | Select-Object -First 1
Assert-True ($passwordAfter.value -eq "" -and $passwordAfter.configured -eq $true) "runtime config keeps saved secret masked" ("value=$($passwordAfter.value) configured=$($passwordAfter.configured)")
$runtimeReset = Invoke-Api -Method POST -Path "/api/system/runtime-config/Email/reset" -Token $adminToken
$runtimeEmailConfigAfter = Invoke-Api -Method GET -Path "/api/system/emails/config" -Token $adminToken
Assert-True ($runtimeReset.Status -eq 200 -and $runtimeEmailConfigAfter.Json.data.fromName -ne "Runtime Smoke") "runtime config reset restores deployment default" ("reset=$($runtimeReset.Status) config=$($runtimeEmailConfigAfter.Content)")

# 文件管理测试
$smokeFilePath = Join-Path ([System.IO.Path]::GetTempPath()) "smoke-file-$suffix.txt"
$dangerFilePath = Join-Path ([System.IO.Path]::GetTempPath()) "smoke-danger-$suffix.exe"
Set-Content -Path $smokeFilePath -Value "LunarXanadu smoke file content $suffix" -Encoding UTF8
Set-Content -Path $dangerFilePath -Value "danger" -Encoding UTF8

$uploadFile = Invoke-UploadFile -FilePath $smokeFilePath -Token $adminToken
Assert-True ($uploadFile.Status -eq 200 -and $uploadFile.Json.data.id -gt 0 -and $uploadFile.Json.data.originalName -eq [System.IO.Path]::GetFileName($smokeFilePath)) "upload file"
$fileId = $uploadFile.Json.data.id

$fileList = Invoke-Api -Method GET -Path "/api/system/files?pageIndex=1&pageSize=10&keyword=smoke-file-$suffix" -Token $adminToken
Assert-True ($fileList.Status -eq 200 -and $fileList.Json.data.total -eq 1 -and $fileList.Json.data.items[0].id -eq $fileId) "query file list"

$downloadFilePath = Join-Path ([System.IO.Path]::GetTempPath()) "smoke-download-$suffix.txt"
Invoke-WebRequest -Uri "$BaseUrl/api/system/files/$fileId/download" -Headers @{ Authorization = "Bearer $adminToken" } -UseBasicParsing -OutFile $downloadFilePath
$downloadedContent = Get-Content -Path $downloadFilePath -Raw -Encoding UTF8
Assert-True ((Test-Path $downloadFilePath) -and $downloadedContent -match "LunarXanadu smoke file content") "download file"
Remove-Item $downloadFilePath -Force -ErrorAction SilentlyContinue

# Markdown 文件上传与内容读取（前端文件预览依赖下载接口返回原始 Markdown 文本）
$markdownFilePath = Join-Path ([System.IO.Path]::GetTempPath()) "smoke-doc-$suffix.md"
Set-Content -Path $markdownFilePath -Value "# Smoke Markdown $suffix`n`n- item one`n`n**bold**" -Encoding UTF8
$markdownUpload = Invoke-UploadFile -FilePath $markdownFilePath -Token $adminToken
Assert-True ($markdownUpload.Status -eq 200 -and $markdownUpload.Json.data.extension -eq ".md" -and $markdownUpload.Json.data.contentType -like "text/markdown*") "upload markdown file" ("status=$($markdownUpload.Status) content=$($markdownUpload.Content)")
$markdownFileId = $markdownUpload.Json.data.id
$markdownDownload = Invoke-DownloadBytes -Path "/api/system/files/$markdownFileId/download" -Token $adminToken
$markdownContent = [System.Text.Encoding]::UTF8.GetString($markdownDownload.Bytes)
Assert-True ($markdownDownload.Status -eq 200 -and $markdownContent -match "# Smoke Markdown $suffix") "download markdown file content for preview" ("status=$($markdownDownload.Status)")
$markdownDelete = Invoke-Api -Method DELETE -Path "/api/system/files/$markdownFileId" -Token $adminToken
Assert-True ($markdownDelete.Status -eq 200) "delete markdown file" ("actual=$($markdownDelete.Status)")
Remove-Item $markdownFilePath -Force -ErrorAction SilentlyContinue

# 文件夹上传元数据：相对目录随文件保存并可按目录关键字检索
$folderFilePath = Join-Path ([System.IO.Path]::GetTempPath()) "smoke-folder-$suffix.txt"
Set-Content -Path $folderFilePath -Value "folder metadata $suffix" -Encoding UTF8
$folderUpload = Invoke-UploadFile -FilePath $folderFilePath -Token $adminToken -Fields @{ relativePath = "制度文件/财务" }
Assert-True ($folderUpload.Status -eq 200 -and $folderUpload.Json.data.relativePath -eq "制度文件/财务") "upload file with relative folder path" ("status=$($folderUpload.Status) content=$($folderUpload.Content)")
$folderFileId = $folderUpload.Json.data.id
$folderKeyword = [System.Uri]::EscapeDataString("制度文件")
$folderList = Invoke-Api -Method GET -Path "/api/system/files?pageIndex=1&pageSize=10&keyword=$folderKeyword" -Token $adminToken
Assert-True ($folderList.Status -eq 200 -and $folderList.Json.data.total -eq 1 -and $folderList.Json.data.items[0].id -eq $folderFileId) "query file list by relative folder path"

# 多级目录：再上传一份更深层级文件并验证目录树聚合与按目录（含子目录）筛选
$folderNestedPath = Join-Path ([System.IO.Path]::GetTempPath()) "smoke-folder-nested-$suffix.txt"
Set-Content -Path $folderNestedPath -Value "folder nested metadata $suffix" -Encoding UTF8
$folderNestedUpload = Invoke-UploadFile -FilePath $folderNestedPath -Token $adminToken -Fields @{ relativePath = "制度文件/财务/报销" }
Assert-True ($folderNestedUpload.Status -eq 200 -and $folderNestedUpload.Json.data.relativePath -eq "制度文件/财务/报销") "upload file into nested relative folder" ("status=$($folderNestedUpload.Status) content=$($folderNestedUpload.Content)")
$folderNestedFileId = $folderNestedUpload.Json.data.id

$directoryOverview = Invoke-Api -Method GET -Path "/api/system/files/directories" -Token $adminToken
$topDepartment = @($directoryOverview.Json.data.directories | Where-Object { $_.path -eq "制度文件" }) | Select-Object -First 1
$secondDepartment = @($topDepartment.children | Where-Object { $_.path -eq "制度文件/财务" }) | Select-Object -First 1
$thirdDepartment = @($secondDepartment.children | Where-Object { $_.path -eq "制度文件/财务/报销" }) | Select-Object -First 1
Assert-True ($directoryOverview.Status -eq 200 -and $directoryOverview.Json.data.totalFileCount -ge 2 -and $topDepartment.totalFileCount -ge 2 -and $secondDepartment.totalFileCount -ge 2 -and $thirdDepartment.directFileCount -eq 1) "file directory tree aggregates hierarchy" ("status=$($directoryOverview.Status) content=$($directoryOverview.Content)")

$folderSubtreeKeyword = [System.Uri]::EscapeDataString("制度文件/财务")
$folderSubtreeList = Invoke-Api -Method GET -Path "/api/system/files?pageIndex=1&pageSize=10&directoryPath=$folderSubtreeKeyword" -Token $adminToken
Assert-True ($folderSubtreeList.Status -eq 200 -and $folderSubtreeList.Json.data.total -eq 2) "filter files by directory includes subdirectories" ("status=$($folderSubtreeList.Status) content=$($folderSubtreeList.Content)")

$folderDeepKeyword = [System.Uri]::EscapeDataString("制度文件/财务/报销")
$folderDeepList = Invoke-Api -Method GET -Path "/api/system/files?pageIndex=1&pageSize=10&directoryPath=$folderDeepKeyword" -Token $adminToken
Assert-True ($folderDeepList.Status -eq 200 -and $folderDeepList.Json.data.total -eq 1 -and $folderDeepList.Json.data.items[0].id -eq $folderNestedFileId) "filter files by nested directory" ("status=$($folderDeepList.Status) content=$($folderDeepList.Content)")

[void](Invoke-Api -Method DELETE -Path "/api/system/files/$folderFileId" -Token $adminToken)
[void](Invoke-Api -Method DELETE -Path "/api/system/files/$folderNestedFileId" -Token $adminToken)
Remove-Item $folderFilePath, $folderNestedPath -Force -ErrorAction SilentlyContinue

# 结构化在线预览：docx 解析标题/加粗/表格并转义文本
$docxPreviewPath = Join-Path ([System.IO.Path]::GetTempPath()) "smoke-preview-$suffix.docx"
New-SmokeDocx -Path $docxPreviewPath
$docxUpload = Invoke-UploadFile -FilePath $docxPreviewPath -Token $adminToken
$docxPreview = Invoke-Api -Method GET -Path "/api/system/files/$($docxUpload.Json.data.id)/preview" -Token $adminToken
Assert-True ($docxUpload.Status -eq 200 -and $docxPreview.Status -eq 200 -and $docxPreview.Json.data.kind -eq "html" -and $docxPreview.Json.data.html -match "<h1>Smoke 文档标题</h1>" -and $docxPreview.Json.data.html -match "<strong>加粗正文 A &amp; B</strong>" -and $docxPreview.Json.data.html -match "单元格A") "preview docx document structure and escaped text" ("status=$($docxPreview.Status) content=$($docxPreview.Content)")
[void](Invoke-Api -Method DELETE -Path "/api/system/files/$($docxUpload.Json.data.id)" -Token $adminToken)
Remove-Item $docxPreviewPath -Force -ErrorAction SilentlyContinue

# 结构化在线预览：xlsx 返回工作表二维数据
$xlsxPreviewPath = Join-Path ([System.IO.Path]::GetTempPath()) "smoke-preview-$suffix.xlsx"
New-SmokeXlsx -Path $xlsxPreviewPath -Rows @(@("名称", "数量"), @("预览测试", "42"))
$xlsxUpload = Invoke-UploadFile -FilePath $xlsxPreviewPath -Token $adminToken
$xlsxPreview = Invoke-Api -Method GET -Path "/api/system/files/$($xlsxUpload.Json.data.id)/preview" -Token $adminToken
Assert-True ($xlsxUpload.Status -eq 200 -and $xlsxPreview.Status -eq 200 -and $xlsxPreview.Json.data.kind -eq "sheets" -and $xlsxPreview.Json.data.sheets[0].name -eq "Sheet1" -and $xlsxPreview.Json.data.sheets[0].rows[1][0] -eq "预览测试" -and $xlsxPreview.Json.data.sheets[0].rows[1][1] -eq "42") "preview xlsx workbook sheets" ("status=$($xlsxPreview.Status) content=$($xlsxPreview.Content)")
[void](Invoke-Api -Method DELETE -Path "/api/system/files/$($xlsxUpload.Json.data.id)" -Token $adminToken)
Remove-Item $xlsxPreviewPath -Force -ErrorAction SilentlyContinue

# 结构化在线预览：zip 返回压缩包内部目录列表
$zipPreviewPath = Join-Path ([System.IO.Path]::GetTempPath()) "smoke-preview-$suffix.zip"
Add-Type -AssemblyName System.IO.Compression
Add-Type -AssemblyName System.IO.Compression.FileSystem
$zipPreviewArchive = [System.IO.Compression.ZipFile]::Open($zipPreviewPath, [System.IO.Compression.ZipArchiveMode]::Create)
try {
    $zipEntry = $zipPreviewArchive.CreateEntry("docs/readme.txt")
    $zipEntryStream = $zipEntry.Open()
    $zipEntryWriter = New-Object System.IO.StreamWriter($zipEntryStream, (New-Object System.Text.UTF8Encoding($false)))
    $zipEntryWriter.Write("archive preview content")
    $zipEntryWriter.Dispose()
    $zipEntryStream.Dispose()
} finally {
    $zipPreviewArchive.Dispose()
}
$zipUpload = Invoke-UploadFile -FilePath $zipPreviewPath -Token $adminToken
$zipPreview = Invoke-Api -Method GET -Path "/api/system/files/$($zipUpload.Json.data.id)/preview" -Token $adminToken
Assert-True ($zipUpload.Status -eq 200 -and $zipPreview.Status -eq 200 -and $zipPreview.Json.data.kind -eq "archive" -and @($zipPreview.Json.data.entries).Count -eq 1 -and $zipPreview.Json.data.entries[0].name -eq "docs/readme.txt") "preview zip archive entries" ("status=$($zipPreview.Status) content=$($zipPreview.Content)")
[void](Invoke-Api -Method DELETE -Path "/api/system/files/$($zipUpload.Json.data.id)" -Token $adminToken)
Remove-Item $zipPreviewPath -Force -ErrorAction SilentlyContinue

# 结构化在线预览：旧版 doc / xls / rar 测试夹具（解析旧格式 Word 文本、Excel 工作表与 RAR 条目）
$fixturesPath = Join-Path $PSScriptRoot "fixtures"
$docFixturePath = Join-Path $fixturesPath "preview-sample.doc"
$docFixtureUpload = Invoke-UploadFile -FilePath $docFixturePath -Token $adminToken
$docFixturePreview = Invoke-Api -Method GET -Path "/api/system/files/$($docFixtureUpload.Json.data.id)/preview" -Token $adminToken
Assert-True ($docFixtureUpload.Status -eq 200 -and $docFixturePreview.Status -eq 200 -and $docFixturePreview.Json.data.kind -eq "text" -and $docFixturePreview.Json.data.text -match "quick brown fox") "preview legacy doc text" ("status=$($docFixturePreview.Status) content=$($docFixturePreview.Content)")
[void](Invoke-Api -Method DELETE -Path "/api/system/files/$($docFixtureUpload.Json.data.id)" -Token $adminToken)

$xlsFixturePath = Join-Path $fixturesPath "preview-sample.xls"
$xlsFixtureUpload = Invoke-UploadFile -FilePath $xlsFixturePath -Token $adminToken
$xlsFixturePreview = Invoke-Api -Method GET -Path "/api/system/files/$($xlsFixtureUpload.Json.data.id)/preview" -Token $adminToken
Assert-True ($xlsFixtureUpload.Status -eq 200 -and $xlsFixturePreview.Status -eq 200 -and $xlsFixturePreview.Json.data.kind -eq "sheets" -and $xlsFixturePreview.Json.data.sheets[0].name -eq "provinces" -and $xlsFixturePreview.Json.data.sheets[0].rows[0][0] -eq "Provinces in China") "preview legacy xls workbook" ("status=$($xlsFixturePreview.Status) content=$($xlsFixturePreview.Content)")
[void](Invoke-Api -Method DELETE -Path "/api/system/files/$($xlsFixtureUpload.Json.data.id)" -Token $adminToken)

$rarFixturePath = Join-Path $fixturesPath "preview-sample.rar"
$rarFixtureUpload = Invoke-UploadFile -FilePath $rarFixturePath -Token $adminToken
$rarFixturePreview = Invoke-Api -Method GET -Path "/api/system/files/$($rarFixtureUpload.Json.data.id)/preview" -Token $adminToken
Assert-True ($rarFixtureUpload.Status -eq 200 -and $rarFixturePreview.Status -eq 200 -and $rarFixturePreview.Json.data.kind -eq "archive" -and @($rarFixturePreview.Json.data.entries).Count -ge 1 -and $rarFixturePreview.Json.data.entries[0].name -eq "large.bin") "preview rar archive entries" ("status=$($rarFixturePreview.Status) content=$($rarFixturePreview.Content)")
[void](Invoke-Api -Method DELETE -Path "/api/system/files/$($rarFixtureUpload.Json.data.id)" -Token $adminToken)

$dangerUpload = Invoke-UploadFile -FilePath $dangerFilePath -Token $adminToken
Assert-True ($dangerUpload.Status -eq 400) "disallowed file extension rejected" "actual=$($dangerUpload.Status)"

$fileDelete = Invoke-Api -Method DELETE -Path "/api/system/files/$fileId" -Token $adminToken
Assert-True ($fileDelete.Status -eq 200) "delete file"
$fileId = $null

$fileListAfter = Invoke-Api -Method GET -Path "/api/system/files?pageIndex=1&pageSize=10&keyword=smoke-file-$suffix" -Token $adminToken
Assert-True ($fileListAfter.Status -eq 200 -and $fileListAfter.Json.data.total -eq 0) "deleted file hidden from list"

Remove-Item $smokeFilePath, $dangerFilePath -Force -ErrorAction SilentlyContinue
$smokeFilePath = $null
$dangerFilePath = $null

# 用户 Excel 导出导入测试
$exportResult = Invoke-DownloadBytes -Path "/api/system/users/export" -Token $adminToken
$exportMagic = ""
if ($exportResult.Bytes.Length -ge 2) {
    $exportMagic = "{0:X2}{1:X2}" -f $exportResult.Bytes[0], $exportResult.Bytes[1]
}
Assert-True ($exportResult.Status -eq 200 -and $exportResult.Bytes.Length -gt 1000 -and $exportMagic -eq "504B" -and $exportResult.ContentType -like "*spreadsheetml*") "export users excel" ("status=$($exportResult.Status) bytes=$($exportResult.Bytes.Length) magic=$exportMagic type=$($exportResult.ContentType)")

$importAccount = "smoke_import_$suffix"
$importPassword = "Import@123456"
$importXlsxPath = Join-Path ([System.IO.Path]::GetTempPath()) "smoke-import-$suffix.xlsx"
$importRows = New-Object System.Collections.Generic.List[object]
$importRows.Add([string[]]@("账号", "密码", "姓名", "邮箱", "手机", "性别", "状态", "机构编码", "角色编码", "职位编码", "备注"))
$importRows.Add([string[]]@($importAccount, $importPassword, "Imported User", "", "", "男", "启用", "HQ", $roleCode, $positionCode, "smoke import"))
$importRows.Add([string[]]@($importAccount, $importPassword, "Duplicate User", "", "", "男", "启用", "HQ", "", "", "duplicate"))
New-SmokeXlsx -Path $importXlsxPath -Rows $importRows.ToArray()
$importResult = Invoke-MultipartUpload -Path "/api/system/users/import" -FilePath $importXlsxPath -Token $adminToken -ContentType "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet"
Assert-True ($importResult.Status -eq 200 -and $importResult.Json.data.total -eq 2 -and $importResult.Json.data.successCount -eq 1 -and $importResult.Json.data.failedCount -eq 1) "import users excel partial success" ("status=$($importResult.Status) content=$($importResult.Content)")
$importErrors = @($importResult.Json.data.errors)
Assert-True ($importErrors.Count -eq 1 -and [int]$importErrors[0].rowNumber -eq 3 -and $importErrors[0].account -eq $importAccount) "import users error detail"

$importedList = Invoke-Api -Method GET -Path "/api/system/users?pageIndex=1&pageSize=10&keyword=$importAccount" -Token $adminToken
$importedUser = $importedList.Json.data.items | Where-Object { $_.account -eq $importAccount } | Select-Object -First 1
Assert-True ($importedList.Status -eq 200 -and $null -ne $importedUser) "imported user visible"
if ($importedUser) {
    $importedUserId = [long]$importedUser.id
}

$importLogin = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = $importAccount; password = $importPassword }
Assert-True ($importLogin.Status -eq 200 -and $importLogin.Json.data.accessToken) "imported user can login"
if ($importLogin.Status -eq 200) {
    $importedToken = $importLogin.Json.data.accessToken
    $importedRefreshToken = $importLogin.Json.data.refreshToken
    $importedExport = Invoke-Api -Method GET -Path "/api/system/users/export" -Token $importedToken
    Assert-True ($importedExport.Status -eq 403) "user export requires permission" ("actual=$($importedExport.Status)")
    $importedCodegen = Invoke-Api -Method GET -Path "/api/codegen/tables" -Token $importedToken
    Assert-True ($importedCodegen.Status -eq 403) "codegen requires permission" ("actual=$($importedCodegen.Status)")
    $importedNotices = Invoke-Api -Method GET -Path "/api/system/notices?pageIndex=1&pageSize=10" -Token $importedToken
    Assert-True ($importedNotices.Status -eq 403) "notices require permission" ("actual=$($importedNotices.Status)")
    $importedOnline = Invoke-Api -Method GET -Path "/api/system/online?pageIndex=1&pageSize=10" -Token $importedToken
    Assert-True ($importedOnline.Status -eq 403) "online users require permission" ("actual=$($importedOnline.Status)")
}

$importTxtPath = Join-Path ([System.IO.Path]::GetTempPath()) "smoke-import-$suffix.txt"
Set-Content -Path $importTxtPath -Value "not excel" -Encoding UTF8
$importBad = Invoke-MultipartUpload -Path "/api/system/users/import" -FilePath $importTxtPath -Token $adminToken -ContentType "text/plain"
Assert-True ($importBad.Status -eq 400) "import rejects non-xlsx file" ("actual=$($importBad.Status)")

# 代码生成器测试
$codegenTables = Invoke-Api -Method GET -Path "/api/codegen/tables" -Token $adminToken
$configTable = $codegenTables.Json.data | Where-Object { $_.tableName -eq "sys_config" } | Select-Object -First 1
Assert-True ($codegenTables.Status -eq 200 -and $null -ne $configTable -and $configTable.columnCount -gt 5) "codegen list tables"
$codegenColumns = Invoke-Api -Method GET -Path "/api/codegen/tables/sys_config/columns" -Token $adminToken
$idColumn = $codegenColumns.Json.data | Where-Object { $_.columnName -eq "id" } | Select-Object -First 1
Assert-True ($codegenColumns.Status -eq 200 -and $null -ne $idColumn -and $idColumn.isPrimaryKey -eq $true) "codegen table columns"
$codegenMissing = Invoke-Api -Method GET -Path "/api/codegen/tables/not_exists_table/columns" -Token $adminToken
Assert-True ($codegenMissing.Status -eq 404) "codegen missing table returns 404" ("actual=$($codegenMissing.Status)")
$codegenEntity = "SmokeGen$suffix"
$codegenModule = "smoke_gen_$suffix"
$codegenGenerate = Invoke-Api -Method POST -Path "/api/codegen/generate" -Token $adminToken -Body @{
    tableName = "sys_config"
    entityName = $codegenEntity
    moduleName = $codegenModule
    menuName = "Smoke CodeGen $suffix"
    parentMenuId = $null
}
Assert-True ($codegenGenerate.Status -eq 200 -and $codegenGenerate.Json.data.files.Count -ge 7 -and $codegenGenerate.Json.data.menuSql -match "INSERT INTO sys_menu" -and $codegenGenerate.Json.data.historyId -gt 0 -and $codegenGenerate.Json.data.menuId -gt 0 -and $codegenGenerate.Json.data.menuCreated -eq $true) "codegen generate files menu sql and menu record" ("status=$($codegenGenerate.Status) content=$($codegenGenerate.Content)")
$codegenMenuId = $codegenGenerate.Json.data.menuId
$codegenMenuDetail = Invoke-Api -Method GET -Path "/api/system/menus/$codegenMenuId" -Token $adminToken
$codegenMenuButtons = Invoke-Api -Method GET -Path "/api/system/menus/$codegenMenuId/buttons" -Token $adminToken
Assert-True ($codegenMenuDetail.Status -eq 200 -and $codegenMenuDetail.Json.data.path -eq "/$codegenModule/smoke-gen$suffix" -and @($codegenMenuButtons.Json.data).Count -eq 3) "codegen auto creates menu and buttons" ("menu=$($codegenMenuDetail.Status) buttons=$(@($codegenMenuButtons.Json.data).Count) content=$($codegenMenuDetail.Content)")
$entityPath = "src/backend/LunarXanadu.Core/Entities/Generated/$codegenEntity.cs"
$entityFile = $codegenGenerate.Json.data.files | Where-Object { $_.path -eq $entityPath } | Select-Object -First 1
Assert-True ($null -ne $entityFile -and $entityFile.content -match "public class $codegenEntity" -and $entityFile.content -match "sys_config") "codegen entity content"
if ($env:CodeGen__OutputPath) {
    $writtenFile = Join-Path $env:CodeGen__OutputPath ($entityPath -replace "/", "\")
    Assert-True (Test-Path $writtenFile) "codegen writes files to output path"
    Assert-True ($codegenGenerate.Json.data.filesWritten -eq $true -and $codegenGenerate.Json.data.outputRoot -eq $env:CodeGen__OutputPath) "codegen reports real output path" ("written=$($codegenGenerate.Json.data.filesWritten) root=$($codegenGenerate.Json.data.outputRoot)")
}
$codegenInvalid = Invoke-Api -Method POST -Path "/api/codegen/generate" -Token $adminToken -Body @{
    tableName = "sys_config"
    entityName = "bad_name"
    moduleName = "ok_mod"
    menuName = "Bad"
}
Assert-True ($codegenInvalid.Status -eq 400) "codegen rejects invalid entity name" ("actual=$($codegenInvalid.Status)")
$codegenHistory = Invoke-Api -Method GET -Path "/api/codegen/history" -Token $adminToken
$historyItem = $codegenHistory.Json.data | Where-Object { $_.entityName -eq $codegenEntity } | Select-Object -First 1
Assert-True ($codegenHistory.Status -eq 200 -and $null -ne $historyItem -and $historyItem.fileCount -ge 7) "codegen history recorded"
$codegenHistoryBeforeBadParent = @($codegenHistory.Json.data).Count
$codegenBadParentEntity = "BadParent$suffix"
$codegenBadParent = Invoke-Api -Method POST -Path "/api/codegen/generate" -Token $adminToken -Body @{
    tableName = "sys_config"
    entityName = $codegenBadParentEntity
    moduleName = "bad_parent"
    menuName = "Bad Parent"
    parentMenuId = 999999
}
Assert-True ($codegenBadParent.Status -eq 400) "codegen rejects nonexistent parent menu" ("actual=$($codegenBadParent.Status)")
$codegenHistoryAfterBadParent = Invoke-Api -Method GET -Path "/api/codegen/history" -Token $adminToken
Assert-True (@($codegenHistoryAfterBadParent.Json.data).Count -eq $codegenHistoryBeforeBadParent) "codegen invalid parent does not record history" ("before=$codegenHistoryBeforeBadParent after=$(@($codegenHistoryAfterBadParent.Json.data).Count)")
if ($env:CodeGen__OutputPath) {
    $badParentFile = Join-Path $env:CodeGen__OutputPath ("src/backend/LunarXanadu.Core/Entities/Generated/$codegenBadParentEntity.cs" -replace "/", "\")
    Assert-True (-not (Test-Path $badParentFile)) "codegen invalid parent does not write files"
}

# 平台工具测试：雪花 ID 与远程 HTTP
$idResult = Invoke-Api -Method GET -Path "/api/system/platform/id?count=5" -Token $adminToken
$ids = @($idResult.Json.data.ids)
$idNumeric = $true
$idUnique = $true
for ($i = 0; $i -lt $ids.Count; $i++) {
    $parsed = [decimal]0
    if (-not [decimal]::TryParse([string]$ids[$i], [ref]$parsed) -or $parsed -le 0) {
        $idNumeric = $false
    }
    if ($i -gt 0 -and [string]$ids[$i] -eq [string]$ids[$i - 1]) {
        $idUnique = $false
    }
}
Assert-True ($idResult.Status -eq 200 -and $ids.Count -eq 5 -and $idNumeric -and $idUnique -and $idResult.Json.data.workerId -eq "1" -and $idResult.Json.data.datacenterId -eq "1") "snowflake ids generated"
$idBad = Invoke-Api -Method GET -Path "/api/system/platform/id?count=0" -Token $adminToken
Assert-True ($idBad.Status -eq 400) "snowflake id count validated" ("actual=$($idBad.Status)")
$remoteResult = Invoke-Api -Method POST -Path "/api/system/platform/remote-http/test" -Token $adminToken -Body @{ path = "health"; method = "GET" }
Assert-True ($remoteResult.Status -eq 200 -and $remoteResult.Json.data.success -eq $true -and $remoteResult.Json.data.statusCode -eq 200 -and $remoteResult.Json.data.body -match "healthy") "remote http get health" ("status=$($remoteResult.Status) content=$($remoteResult.Content)")
$remoteBad = Invoke-Api -Method POST -Path "/api/system/platform/remote-http/test" -Token $adminToken -Body @{ path = "http://example.com/"; method = "GET" }
Assert-True ($remoteBad.Status -eq 400) "remote http rejects absolute url" ("actual=$($remoteBad.Status)")

# V3：公告管理、站内消息与在线用户
$noticeTitle = "Smoke Notice $suffix"
$noticeCreate = Invoke-Api -Method POST -Path "/api/system/notices" -Token $adminToken -Body @{
    title = $noticeTitle
    type = 2
    content = "V3 smoke notice content"
    isPinned = $true
}
Assert-True ($noticeCreate.Status -eq 200 -and $noticeCreate.Json.data -gt 0) "create notice" ("status=$($noticeCreate.Status) content=$($noticeCreate.Content)")
$noticeId = $noticeCreate.Json.data

$noticeList = Invoke-Api -Method GET -Path "/api/system/notices?pageIndex=1&pageSize=10&keyword=$([uri]::EscapeDataString($noticeTitle))" -Token $adminToken
Assert-True ($noticeList.Status -eq 200 -and $noticeList.Json.data.total -eq 1 -and $noticeList.Json.data.items[0].status -eq 0 -and $noticeList.Json.data.items[0].isPinned -eq $true) "query notice draft" ("status=$($noticeList.Status) content=$($noticeList.Content)")

$noticeUpdate = Invoke-Api -Method PUT -Path "/api/system/notices/$noticeId" -Token $adminToken -Body @{
    title = $noticeTitle
    type = 2
    content = "V3 smoke notice content updated"
    isPinned = $true
}
Assert-True ($noticeUpdate.Status -eq 200) "update notice" ("status=$($noticeUpdate.Status) content=$($noticeUpdate.Content)")

$unreadBeforePublish = Invoke-Api -Method GET -Path "/api/system/messages/unread-count" -Token $adminToken
$noticePublish = Invoke-Api -Method POST -Path "/api/system/notices/$noticeId/publish" -Token $adminToken
Assert-True ($noticePublish.Status -eq 200 -and $noticePublish.Json.data.status -eq 1 -and $noticePublish.Json.data.publishTime) "publish notice" ("status=$($noticePublish.Status) content=$($noticePublish.Content)")

$unreadAfterPublish = Invoke-Api -Method GET -Path "/api/system/messages/unread-count" -Token $adminToken
Assert-True ($unreadAfterPublish.Status -eq 200 -and $unreadAfterPublish.Json.data -eq ($unreadBeforePublish.Json.data + 1)) "notice publish creates unread message" ("before=$($unreadBeforePublish.Json.data) after=$($unreadAfterPublish.Json.data)")

$noticePublishAgain = Invoke-Api -Method POST -Path "/api/system/notices/$noticeId/publish" -Token $adminToken
Assert-True ($noticePublishAgain.Status -eq 400) "published notice cannot publish again" ("actual=$($noticePublishAgain.Status)")

$noticeUpdatePublished = Invoke-Api -Method PUT -Path "/api/system/notices/$noticeId" -Token $adminToken -Body @{
    title = $noticeTitle
    type = 2
    content = "should fail"
    isPinned = $false
}
Assert-True ($noticeUpdatePublished.Status -eq 400) "published notice cannot edit" ("actual=$($noticeUpdatePublished.Status)")

$noticeMessages = Invoke-Api -Method GET -Path "/api/system/messages/my?pageIndex=1&pageSize=10&keyword=$([uri]::EscapeDataString($noticeTitle))" -Token $adminToken
$noticeMessageItem = $noticeMessages.Json.data.items | Where-Object { $_.sourceType -eq "notice" -and [long]$_.sourceId -eq [long]$noticeId } | Select-Object -First 1
Assert-True ($noticeMessages.Status -eq 200 -and $null -ne $noticeMessageItem -and $noticeMessageItem.isRead -eq $false -and $noticeMessageItem.type -eq 2) "notice message delivered to inbox" ("status=$($noticeMessages.Status) content=$($noticeMessages.Content)")

$markRead = Invoke-Api -Method POST -Path "/api/system/messages/$($noticeMessageItem.id)/read" -Token $adminToken
Assert-True ($markRead.Status -eq 200 -and $markRead.Json.data.isRead -eq $true) "mark message read"
$markReadAgain = Invoke-Api -Method POST -Path "/api/system/messages/$($noticeMessageItem.id)/read" -Token $adminToken
Assert-True ($markReadAgain.Status -eq 200 -and $markReadAgain.Json.data.isRead -eq $true) "mark message read idempotent"

$sendMessageTitle = "Smoke Direct $suffix"
$sendMessage = Invoke-Api -Method POST -Path "/api/system/messages/send" -Token $adminToken -Body @{
    receiverIds = @(1)
    title = $sendMessageTitle
    content = "V3 direct message"
    type = 1
}
Assert-True ($sendMessage.Status -eq 200 -and $sendMessage.Json.data -eq 1) "send direct message" ("status=$($sendMessage.Status) content=$($sendMessage.Content)")

$directList = Invoke-Api -Method GET -Path "/api/system/messages/my?pageIndex=1&pageSize=10&keyword=$([uri]::EscapeDataString($sendMessageTitle))" -Token $adminToken
$directItem = $directList.Json.data.items | Select-Object -First 1
Assert-True ($directList.Status -eq 200 -and $directList.Json.data.total -eq 1 -and $null -ne $directItem -and $directItem.sourceType -eq "direct" -and $directItem.isRead -eq $false) "direct message in my inbox" ("status=$($directList.Status) content=$($directList.Content)")

$unreadCount = Invoke-Api -Method GET -Path "/api/system/messages/unread-count" -Token $adminToken
Assert-True ($unreadCount.Status -eq 200 -and $unreadCount.Json.data -ge 1) "unread count after direct message" ("actual=$($unreadCount.Json.data)")

$resendDirect = Invoke-Api -Method POST -Path "/api/system/messages/$($directItem.id)/resend" -Token $adminToken
Assert-True ($resendDirect.Status -eq 200 -and $resendDirect.Json.data.id -gt 0 -and [long]$resendDirect.Json.data.id -ne [long]$directItem.id -and $resendDirect.Json.data.title -eq $sendMessageTitle -and $resendDirect.Json.data.isRead -eq $false -and $resendDirect.Json.data.sourceType -eq "resend" -and [long]$resendDirect.Json.data.sourceId -eq [long]$directItem.id) "resend message creates new unread message" ("status=$($resendDirect.Status) content=$($resendDirect.Content)")
$resendId = $resendDirect.Json.data.id
$resendList = Invoke-Api -Method GET -Path "/api/system/messages/my?pageIndex=1&pageSize=10&keyword=$([uri]::EscapeDataString($sendMessageTitle))" -Token $adminToken
Assert-True ($resendList.Status -eq 200 -and $resendList.Json.data.total -eq 2) "resend message appears in history" ("total=$($resendList.Json.data.total)")
$resendMissing = Invoke-Api -Method POST -Path "/api/system/messages/99999999/resend" -Token $adminToken
Assert-True ($resendMissing.Status -eq 404) "resend missing message returns 404" ("actual=$($resendMissing.Status)")
$deleteResent = Invoke-Api -Method DELETE -Path "/api/system/messages/$resendId" -Token $adminToken
Assert-True ($deleteResent.Status -eq 200) "delete resent message" ("status=$($deleteResent.Status)")

$deleteDirect = Invoke-Api -Method DELETE -Path "/api/system/messages/$($directItem.id)" -Token $adminToken
Assert-True ($deleteDirect.Status -eq 200) "delete my message" ("status=$($deleteDirect.Status) content=$($deleteDirect.Content)")
$directListAfter = Invoke-Api -Method GET -Path "/api/system/messages/my?pageIndex=1&pageSize=10&keyword=$([uri]::EscapeDataString($sendMessageTitle))" -Token $adminToken
Assert-True ($directListAfter.Status -eq 200 -and $directListAfter.Json.data.total -eq 0) "deleted message hidden" ("total=$($directListAfter.Json.data.total)")

$markAll = Invoke-Api -Method POST -Path "/api/system/messages/read-all" -Token $adminToken
Assert-True ($markAll.Status -eq 200) "mark all messages read" ("status=$($markAll.Status)")
$unreadAfterAll = Invoke-Api -Method GET -Path "/api/system/messages/unread-count" -Token $adminToken
Assert-True ($unreadAfterAll.Status -eq 200 -and $unreadAfterAll.Json.data -eq 0) "unread count zero after read all" ("actual=$($unreadAfterAll.Json.data)")

$noticeClose = Invoke-Api -Method POST -Path "/api/system/notices/$noticeId/close" -Token $adminToken
Assert-True ($noticeClose.Status -eq 200 -and $noticeClose.Json.data.status -eq 2) "close notice" ("status=$($noticeClose.Status) content=$($noticeClose.Content)")

$noticeDelete = Invoke-Api -Method DELETE -Path "/api/system/notices/$noticeId" -Token $adminToken
Assert-True ($noticeDelete.Status -eq 200) "delete notice" ("status=$($noticeDelete.Status) content=$($noticeDelete.Content)")
$noticeDetailAfterDelete = Invoke-Api -Method GET -Path "/api/system/notices/$noticeId" -Token $adminToken
Assert-True ($noticeDetailAfterDelete.Status -eq 404) "deleted notice returns 404" ("actual=$($noticeDetailAfterDelete.Status)")

$onlineUnauth = Invoke-Api -Method GET -Path "/api/system/online"
Assert-True ($onlineUnauth.Status -eq 401) "online list requires login" ("actual=$($onlineUnauth.Status)")

$importedSessionId = ""
if ($importedToken) {
    $importedPayload = Get-JwtPayload -Token $importedToken
    $importedSessionId = [string]$importedPayload.sid
}
$onlineBefore = Invoke-Api -Method GET -Path "/api/system/online?pageIndex=1&pageSize=50&keyword=$([uri]::EscapeDataString($importAccount))" -Token $adminToken
$importedSession = $onlineBefore.Json.data.items | Where-Object { $_.sessionId -eq $importedSessionId } | Select-Object -First 1
Assert-True ($onlineBefore.Status -eq 200 -and $importedSessionId -and $null -ne $importedSession -and $importedSession.account -eq $importAccount -and $importedSession.status -eq 1) "online list shows imported session" ("status=$($onlineBefore.Status) sid=$importedSessionId content=$($onlineBefore.Content)")

# V21: 在线状态字典与当前在线/离线/全部筛选
$onlineStatusDict = Invoke-Api -Method GET -Path "/api/system/dicts/data?typeCode=online_status&onlyEnabled=true" -Token $adminToken
$onlineStatusValues = @($onlineStatusDict.Json.data | ForEach-Object { $_.value })
Assert-True ($onlineStatusDict.Status -eq 200 -and ($onlineStatusValues -contains "1") -and ($onlineStatusValues -contains "0") -and ($onlineStatusValues -contains "-1")) "online status dictionary exists" ("status=$($onlineStatusDict.Status) content=$($onlineStatusDict.Content)")
$onlineAll = Invoke-Api -Method GET -Path "/api/system/online?pageIndex=1&pageSize=50&status=-1" -Token $adminToken
$onlineOffline = Invoke-Api -Method GET -Path "/api/system/online?pageIndex=1&pageSize=50&status=0" -Token $adminToken
Assert-True ($onlineAll.Status -eq 200 -and $onlineOffline.Status -eq 200 -and @($onlineAll.Json.data.items).Count -ge 1) "online list supports status filters" ("all=$($onlineAll.Status) offline=$($onlineOffline.Status)")
Assert-True (@($onlineOffline.Json.data.items | Where-Object { $_.status -ne 0 }).Count -eq 0) "offline filter returns only offline sessions" ("content=$($onlineOffline.Content)")

$importedProfileBefore = Invoke-Api -Method GET -Path "/api/auth/profile" -Token $importedToken
Assert-True ($importedProfileBefore.Status -eq 200) "imported token valid before force logout" ("actual=$($importedProfileBefore.Status)")

$forceLogout = Invoke-Api -Method DELETE -Path "/api/system/online/$importedSessionId" -Token $adminToken
Assert-True ($forceLogout.Status -eq 200) "force logout online session" ("status=$($forceLogout.Status) content=$($forceLogout.Content)")

$importedProfileAfter = Invoke-Api -Method GET -Path "/api/auth/profile" -Token $importedToken
Assert-True ($importedProfileAfter.Status -eq 401) "access token rejected after force logout" ("actual=$($importedProfileAfter.Status)")

$importedRefreshAfter = Invoke-Api -Method POST -Path "/api/auth/refresh" -Body @{ refreshToken = $importedRefreshToken }
Assert-True ($importedRefreshAfter.Status -eq 401) "refresh token rejected after force logout" ("actual=$($importedRefreshAfter.Status)")

$onlineAfter = Invoke-Api -Method GET -Path "/api/system/online?pageIndex=1&pageSize=50&keyword=$([uri]::EscapeDataString($importAccount))" -Token $adminToken
$importedSessionAfter = $onlineAfter.Json.data.items | Where-Object { $_.sessionId -eq $importedSessionId } | Select-Object -First 1
Assert-True ($onlineAfter.Status -eq 200 -and $null -eq $importedSessionAfter) "force logged out session removed from online list" ("status=$($onlineAfter.Status)")

$forceLogoutAgain = Invoke-Api -Method DELETE -Path "/api/system/online/$importedSessionId" -Token $adminToken
Assert-True ($forceLogoutAgain.Status -eq 404) "force logout missing session returns 404" ("actual=$($forceLogoutAgain.Status)")

# V29: 在线用户 IP 黑名单：拉黑后禁止登录并撤销现有会话，取消拉黑后可重新登录
$blockedIp = "198.51.100.23"
$blockedIpHeaders = @{ "X-Forwarded-For" = $blockedIp }
$preBlockLogin = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = "admin"; password = "Admin@123456" } -ExtraHeaders $blockedIpHeaders
Assert-True ($preBlockLogin.Status -eq 200 -and $preBlockLogin.Json.data.accessToken) "login from ip before blacklist succeeds" ("status=$($preBlockLogin.Status) content=$($preBlockLogin.Content)")
$preBlockToken = $preBlockLogin.Json.data.accessToken
$blocklistAdd = Invoke-Api -Method POST -Path "/api/system/online/blacklist" -Token $adminToken -Body @{ ip = $blockedIp; reason = "smoke block ip" }
Assert-True ($blocklistAdd.Status -eq 200 -and $blocklistAdd.Json.data -gt 0) "blacklist ip succeeds" ("status=$($blocklistAdd.Status) content=$($blocklistAdd.Content)")
$preBlockProfile = Invoke-Api -Method GET -Path "/api/auth/profile" -Token $preBlockToken
Assert-True ($preBlockProfile.Status -eq 401) "blacklist revokes existing session of ip" ("actual=$($preBlockProfile.Status)")
$blockedLogin = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = "admin"; password = "Admin@123456" } -ExtraHeaders $blockedIpHeaders
Assert-True ($blockedLogin.Status -eq 403 -and $blockedLogin.Json.message -match "禁止登录") "blacklisted ip login rejected" ("status=$($blockedLogin.Status) content=$($blockedLogin.Content)")
$blacklistList = Invoke-Api -Method GET -Path "/api/system/online/blacklist?keyword=$([uri]::EscapeDataString($blockedIp))" -Token $adminToken
$blacklistHit = @($blacklistList.Json.data | Where-Object { $_.ip -eq $blockedIp }).Count
Assert-True ($blacklistList.Status -eq 200 -and $blacklistHit -eq 1) "blacklist list shows blocked ip" ("status=$($blacklistList.Status) content=$($blacklistList.Content)")
$blacklistSelf = Invoke-Api -Method POST -Path "/api/system/online/blacklist" -Token $adminToken -Body @{ ip = "127.0.0.1" }
Assert-True ($blacklistSelf.Status -eq 400) "cannot blacklist current operator ip" ("status=$($blacklistSelf.Status) content=$($blacklistSelf.Content)")
$blacklistInvalid = Invoke-Api -Method POST -Path "/api/system/online/blacklist" -Token $adminToken -Body @{ ip = "not-an-ip" }
Assert-True ($blacklistInvalid.Status -eq 400) "blacklist rejects invalid ip" ("status=$($blacklistInvalid.Status)")
$blacklistRemove = Invoke-Api -Method DELETE -Path "/api/system/online/blacklist?ip=$([uri]::EscapeDataString($blockedIp))" -Token $adminToken
Assert-True ($blacklistRemove.Status -eq 200) "remove ip from blacklist" ("status=$($blacklistRemove.Status) content=$($blacklistRemove.Content)")
$unblockedLogin = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = "admin"; password = "Admin@123456" } -ExtraHeaders $blockedIpHeaders
Assert-True ($unblockedLogin.Status -eq 200 -and $unblockedLogin.Json.data.accessToken) "login succeeds after unblacklist" ("status=$($unblockedLogin.Status) content=$($unblockedLogin.Content)")
if ($unblockedLogin.Status -eq 200 -and $unblockedLogin.Json.data.accessToken) {
    $unblockedPayload = Get-JwtPayload -Token $unblockedLogin.Json.data.accessToken
    $unblockedSessionId = [string]$unblockedPayload.sid
    if ($unblockedSessionId) {
        Invoke-Api -Method DELETE -Path "/api/system/online/$unblockedSessionId" -Token $adminToken | Out-Null
    }
}

# V4: jobs, background tasks, server monitor, sensitive words, tools
$jobHandlers = Invoke-Api -Method GET -Path "/api/system/jobs/handlers" -Token $adminToken
Assert-True ($jobHandlers.Status -eq 200 -and ($jobHandlers.Json.data | Where-Object { $_.name -eq "noop" })) "job handlers available" ("status=$($jobHandlers.Status)")
$cronPreview = Invoke-Api -Method POST -Path "/api/system/jobs/cron/preview" -Token $adminToken -Body @{ cron = "*/5 * * * *" }
Assert-True ($cronPreview.Status -eq 200 -and $cronPreview.Json.data.nextRuns.Count -eq 5) "cron preview returns 5 next runs" ("status=$($cronPreview.Status)")
$cronBad = Invoke-Api -Method POST -Path "/api/system/jobs/cron/preview" -Token $adminToken -Body @{ cron = "bad" }
Assert-True ($cronBad.Status -eq 400) "invalid cron rejected" ("actual=$($cronBad.Status)")

$jobCreate = Invoke-Api -Method POST -Path "/api/system/jobs" -Token $adminToken -Body @{
    name = "Smoke Job $suffix"
    cron = "0 0 1 * *"
    handler = "noop"
    payload = "smoke-job"
    status = 1
    remark = "smoke"
}
Assert-True ($jobCreate.Status -eq 200 -and $jobCreate.Json.data -gt 0) "create job" ("status=$($jobCreate.Status) content=$($jobCreate.Content)")
$jobId = $jobCreate.Json.data
$jobList = Invoke-Api -Method GET -Path "/api/system/jobs?pageIndex=1&pageSize=10&keyword=$([uri]::EscapeDataString("Smoke Job $suffix"))" -Token $adminToken
Assert-True ($jobList.Status -eq 200 -and $jobList.Json.data.total -eq 1 -and $jobList.Json.data.items[0].nextRunTime -ne $null -and $jobList.Json.data.items[0].runCount -eq 0) "query job" ("status=$($jobList.Status)")
$jobPause = Invoke-Api -Method POST -Path "/api/system/jobs/$jobId/pause" -Token $adminToken
$jobPaused = Invoke-Api -Method GET -Path "/api/system/jobs/$jobId" -Token $adminToken
Assert-True ($jobPause.Status -eq 200 -and $jobPaused.Json.data.status -eq 0 -and $null -eq $jobPaused.Json.data.nextRunTime) "pause job clears next run time" ("pause=$($jobPause.Status) status=$($jobPaused.Json.data.status)")
$jobResume = Invoke-Api -Method POST -Path "/api/system/jobs/$jobId/resume" -Token $adminToken
$jobResumed = Invoke-Api -Method GET -Path "/api/system/jobs/$jobId" -Token $adminToken
Assert-True ($jobResume.Status -eq 200 -and $jobResumed.Json.data.status -eq 1 -and $jobResumed.Json.data.nextRunTime -ne $null) "resume job restores next run time" ("resume=$($jobResume.Status) status=$($jobResumed.Json.data.status)")
$jobRun = Invoke-Api -Method POST -Path "/api/system/jobs/$jobId/run" -Token $adminToken
Assert-True ($jobRun.Status -eq 200 -and $jobRun.Json.data.status -eq 1 -and $jobRun.Json.data.result -like "*smoke-job*") "run job immediately" ("status=$($jobRun.Status) content=$($jobRun.Content)")
$jobDetailAfterRun = Invoke-Api -Method GET -Path "/api/system/jobs/$jobId" -Token $adminToken
Assert-True ($jobDetailAfterRun.Status -eq 200 -and $jobDetailAfterRun.Json.data.runCount -ge 1) "job run count updated" ("runCount=$($jobDetailAfterRun.Json.data.runCount)")
$jobLogs = Invoke-Api -Method GET -Path "/api/system/jobs/logs?jobId=$jobId&pageIndex=1&pageSize=10" -Token $adminToken
Assert-True ($jobLogs.Status -eq 200 -and $jobLogs.Json.data.total -ge 1 -and $jobLogs.Json.data.items[0].status -eq 1) "job log recorded" ("status=$($jobLogs.Status) total=$($jobLogs.Json.data.total)")
$jobDelete = Invoke-Api -Method DELETE -Path "/api/system/jobs/$jobId" -Token $adminToken
$jobDeleted = Invoke-Api -Method GET -Path "/api/system/jobs/$jobId" -Token $adminToken
Assert-True ($jobDelete.Status -eq 200 -and $jobDeleted.Status -eq 404) "delete job" ("delete=$($jobDelete.Status) get=$($jobDeleted.Status)")

# V22: configurable job handlers (schema metadata, SQL, HTTP, workflow, security switches and advanced permission)
$jobHandlersConfig = Invoke-Api -Method GET -Path "/api/system/jobs/handlers" -Token $adminToken
$httpHandlerMeta = $jobHandlersConfig.Json.data | Where-Object { $_.name -eq "http-request" } | Select-Object -First 1
$sqlHandlerMeta = $jobHandlersConfig.Json.data | Where-Object { $_.name -eq "sql" } | Select-Object -First 1
$workflowHandlerMeta = $jobHandlersConfig.Json.data | Where-Object { $_.name -eq "workflow" } | Select-Object -First 1
$pluginHandlerMeta = $jobHandlersConfig.Json.data | Where-Object { $_.name -eq "plugin" } | Select-Object -First 1
$shellHandlerMeta = $jobHandlersConfig.Json.data | Where-Object { $_.name -eq "shell-command" } | Select-Object -First 1
Assert-True ($jobHandlersConfig.Status -eq 200 -and $null -ne $httpHandlerMeta -and $httpHandlerMeta.riskLevel -eq "high" -and @($httpHandlerMeta.fields).Count -ge 6 -and $httpHandlerMeta.payloadExample -like "*}*" -and $null -ne $sqlHandlerMeta -and @($sqlHandlerMeta.fields).Count -ge 4 -and $null -ne $workflowHandlerMeta -and $null -ne $pluginHandlerMeta -and $null -ne $shellHandlerMeta -and $shellHandlerMeta.riskLevel -eq "high" -and @($shellHandlerMeta.fields).Count -ge 4) "job handlers expose configurable schema metadata" ("status=$($jobHandlersConfig.Status)")
$workflowStepsField = @($workflowHandlerMeta.fields) | Where-Object { $_.key -eq "steps" } | Select-Object -First 1
$workflowStepOptions = @($workflowStepsField.options)
Assert-True ($null -ne $workflowStepsField -and $workflowStepsField.type -eq "json" -and ($workflowStepOptions -contains "sql") -and ($workflowStepOptions -contains "http-request") -and ($workflowStepOptions -notcontains "workflow")) "workflow steps field exposes handler options for structured editor" ("options=$($workflowStepOptions -join ',')")

$sqlReadPayload = @{
    sql = "SELECT @token AS value"
    parameters = @{ token = "s3cr3t" }
    timeoutSeconds = 10
    allowWrite = $false
    allowDdl = $false
} | ConvertTo-Json -Depth 10 -Compress
$sqlReadJobResp = Invoke-Api -Method POST -Path "/api/system/jobs" -Token $adminToken -Body @{
    name = "Smoke SQL Read $suffix"; cron = "0 0 1 * *"; handler = "sql"; payload = $sqlReadPayload; status = 0; remark = "smoke sql read"
}
$sqlReadJobId = $sqlReadJobResp.Json.data
$sqlReadRun = Invoke-Api -Method POST -Path "/api/system/jobs/$sqlReadJobId/run" -Token $adminToken
Assert-True ($sqlReadJobResp.Status -eq 200 -and $sqlReadRun.Status -eq 200 -and $sqlReadRun.Json.data.status -eq 1 -and $sqlReadRun.Json.data.result -like "*查询成功*" -and $sqlReadRun.Json.data.result -like "*s3cr3t*") "run sql readonly job" ("status=$($sqlReadRun.Json.data.status) error=$($sqlReadRun.Json.data.error) result=$($sqlReadRun.Json.data.result)")
$sqlReadLogs = Invoke-Api -Method GET -Path "/api/system/jobs/logs?jobId=$sqlReadJobId&pageIndex=1&pageSize=10" -Token $adminToken
$sqlLogSummary = $sqlReadLogs.Json.data.items[0].requestSummary
Assert-True ($sqlReadLogs.Status -eq 200 -and $sqlLogSummary -like '*"token":"***"*' -and $sqlLogSummary -notlike "*s3cr3t*") "sql job log masks sensitive parameters" ("summary=$sqlLogSummary")

$sqlWritePayloadDenied = @{
    sql = "UPDATE sys_config SET config_value = @value WHERE config_key = @key AND is_deleted = 0"
    parameters = @{ value = "5.6.0"; key = "system.version" }
    timeoutSeconds = 10
    allowWrite = $false
    allowDdl = $false
} | ConvertTo-Json -Depth 10 -Compress
$sqlWriteJobResp = Invoke-Api -Method POST -Path "/api/system/jobs" -Token $adminToken -Body @{
    name = "Smoke SQL Write $suffix"; cron = "0 0 1 * *"; handler = "sql"; payload = $sqlWritePayloadDenied; status = 1; remark = "smoke sql write"
}
$sqlWriteJobId = $sqlWriteJobResp.Json.data
$sqlWriteDeniedRun = Invoke-Api -Method POST -Path "/api/system/jobs/$sqlWriteJobId/run" -Token $adminToken
Assert-True ($sqlWriteDeniedRun.Status -eq 200 -and $sqlWriteDeniedRun.Json.data.status -eq 0 -and $sqlWriteDeniedRun.Json.data.error -like "*allowWrite*") "sql write requires allowWrite" ("status=$($sqlWriteDeniedRun.Json.data.status) error=$($sqlWriteDeniedRun.Json.data.error)")

$sqlWritePayloadAllowed = @{
    sql = "UPDATE sys_config SET config_value = @value WHERE config_key = @key AND is_deleted = 0"
    parameters = @{ value = "5.6.0"; key = "system.version" }
    timeoutSeconds = 10
    allowWrite = $true
    allowDdl = $false
} | ConvertTo-Json -Depth 10 -Compress
$sqlWriteAllowedUpdate = Invoke-Api -Method PUT -Path "/api/system/jobs/$sqlWriteJobId" -Token $adminToken -Body @{
    name = "Smoke SQL Write $suffix"; cron = "0 0 1 * *"; handler = "sql"; payload = $sqlWritePayloadAllowed; status = 1; remark = "smoke sql write"
}
$sqlWriteAllowedRun = Invoke-Api -Method POST -Path "/api/system/jobs/$sqlWriteJobId/run" -Token $adminToken
Assert-True ($sqlWriteAllowedUpdate.Status -eq 200 -and $sqlWriteAllowedRun.Status -eq 200 -and $sqlWriteAllowedRun.Json.data.status -eq 1 -and $sqlWriteAllowedRun.Json.data.result -like "*执行成功*") "sql write executes with allowWrite" ("status=$($sqlWriteAllowedRun.Json.data.status) error=$($sqlWriteAllowedRun.Json.data.error)")

$safeSuffix = ($suffix -replace "[^0-9A-Za-z]", "")
$tmpTable = "smoke_job_tmp_$safeSuffix"
$sqlDdlPayloadDenied = @{
    sql = "CREATE TABLE IF NOT EXISTS $tmpTable (id INTEGER)"
    parameters = @{}
    timeoutSeconds = 10
    allowWrite = $false
    allowDdl = $false
} | ConvertTo-Json -Depth 10 -Compress
$sqlDdlJobResp = Invoke-Api -Method POST -Path "/api/system/jobs" -Token $adminToken -Body @{
    name = "Smoke SQL DDL $suffix"; cron = "0 0 1 * *"; handler = "sql"; payload = $sqlDdlPayloadDenied; status = 1; remark = "smoke sql ddl"
}
$sqlDdlJobId = $sqlDdlJobResp.Json.data
$sqlDdlDeniedRun = Invoke-Api -Method POST -Path "/api/system/jobs/$sqlDdlJobId/run" -Token $adminToken
Assert-True ($sqlDdlDeniedRun.Status -eq 200 -and $sqlDdlDeniedRun.Json.data.status -eq 0 -and $sqlDdlDeniedRun.Json.data.error -like "*allowDdl*") "sql ddl requires allowDdl" ("status=$($sqlDdlDeniedRun.Json.data.status) error=$($sqlDdlDeniedRun.Json.data.error)")
$sqlDdlPayloadAllowed = @{
    sql = "CREATE TABLE IF NOT EXISTS $tmpTable (id INTEGER)"
    parameters = @{}
    timeoutSeconds = 10
    allowWrite = $false
    allowDdl = $true
} | ConvertTo-Json -Depth 10 -Compress
$sqlDdlUpdate = Invoke-Api -Method PUT -Path "/api/system/jobs/$sqlDdlJobId" -Token $adminToken -Body @{
    name = "Smoke SQL DDL $suffix"; cron = "0 0 1 * *"; handler = "sql"; payload = $sqlDdlPayloadAllowed; status = 1; remark = "smoke sql ddl"
}
$sqlDdlRun = Invoke-Api -Method POST -Path "/api/system/jobs/$sqlDdlJobId/run" -Token $adminToken
$sqlDropPayload = @{
    sql = "DROP TABLE IF EXISTS $tmpTable"
    parameters = @{}
    timeoutSeconds = 10
    allowWrite = $false
    allowDdl = $true
} | ConvertTo-Json -Depth 10 -Compress
$sqlDropUpdate = Invoke-Api -Method PUT -Path "/api/system/jobs/$sqlDdlJobId" -Token $adminToken -Body @{
    name = "Smoke SQL DDL $suffix"; cron = "0 0 1 * *"; handler = "sql"; payload = $sqlDropPayload; status = 1; remark = "smoke sql ddl"
}
$sqlDropRun = Invoke-Api -Method POST -Path "/api/system/jobs/$sqlDdlJobId/run" -Token $adminToken
Assert-True ($sqlDdlUpdate.Status -eq 200 -and $sqlDdlRun.Json.data.status -eq 1 -and $sqlDropUpdate.Status -eq 200 -and $sqlDropRun.Json.data.status -eq 1) "sql ddl executes with allowDdl" ("create=$($sqlDdlRun.Json.data.status) drop=$($sqlDropRun.Json.data.status)")

$sqlMultiPayload = @{
    sql = "SELECT 1; SELECT 2"
    parameters = @{}
    timeoutSeconds = 10
    allowWrite = $false
    allowDdl = $false
} | ConvertTo-Json -Depth 10 -Compress
$sqlMultiJobResp = Invoke-Api -Method POST -Path "/api/system/jobs" -Token $adminToken -Body @{
    name = "Smoke SQL Multi $suffix"; cron = "0 0 1 * *"; handler = "sql"; payload = $sqlMultiPayload; status = 1; remark = "smoke sql multi"
}
$sqlMultiRun = Invoke-Api -Method POST -Path "/api/system/jobs/$($sqlMultiJobResp.Json.data)/run" -Token $adminToken
Assert-True ($sqlMultiRun.Status -eq 200 -and $sqlMultiRun.Json.data.status -eq 0 -and $sqlMultiRun.Json.data.error -like "*一次只能执行一条*") "sql multiple statements rejected" ("status=$($sqlMultiRun.Json.data.status) error=$($sqlMultiRun.Json.data.error)")

$httpProbeUrl = $BaseUrl.TrimEnd("/") + "/api/auth/captcha"
$httpJobPayload = @{
    method = "GET"
    url = $httpProbeUrl
    headers = @{}
    query = @{}
    body = ""
    contentType = "application/json"
    timeoutSeconds = 10
    expectStatus = "200"
} | ConvertTo-Json -Depth 10 -Compress
$httpJobResp = Invoke-Api -Method POST -Path "/api/system/jobs" -Token $adminToken -Body @{
    name = "Smoke HTTP Job $suffix"; cron = "0 0 1 * *"; handler = "http-request"; payload = $httpJobPayload; status = 1; remark = "smoke http"
}
$httpJobId = $httpJobResp.Json.data
$httpRun = Invoke-Api -Method POST -Path "/api/system/jobs/$httpJobId/run" -Token $adminToken
Assert-True ($httpJobResp.Status -eq 200 -and $httpRun.Status -eq 200 -and $httpRun.Json.data.status -eq 1 -and $httpRun.Json.data.result -like "HTTP 200*") "http request job executes" ("status=$($httpRun.Json.data.status) error=$($httpRun.Json.data.error) result=$($httpRun.Json.data.result)")

$shellJobPayload = @{
    executable = "powershell"
    arguments = '-NoProfile -Command "Write-Output shell-ok"'
    workingDirectory = ""
    timeoutSeconds = 30
} | ConvertTo-Json -Compress
$shellJobResp = Invoke-Api -Method POST -Path "/api/system/jobs" -Token $adminToken -Body @{
    name = "Smoke Shell Job $suffix"; cron = "0 0 1 * *"; handler = "shell-command"; payload = $shellJobPayload; status = 1; remark = "smoke shell"
}
$shellJobId = $shellJobResp.Json.data
$shellRun = Invoke-Api -Method POST -Path "/api/system/jobs/$shellJobId/run" -Token $adminToken
Assert-True ($shellJobResp.Status -eq 200 -and $shellRun.Status -eq 200 -and $shellRun.Json.data.status -eq 1 -and $shellRun.Json.data.result -like "*shell-ok*") "shell command job executes" ("status=$($shellRun.Json.data.status) error=$($shellRun.Json.data.error) result=$($shellRun.Json.data.result)")

$jobSecurityConfigs = Invoke-RestMethod -Method Get -Uri "$BaseUrl/api/system/configs?pageIndex=1&pageSize=50" -Headers @{ Authorization = "Bearer $adminToken" }
$privateNetworkConfig = @($jobSecurityConfigs.data.items) | Where-Object { $_.configKey -eq "job.security.allow-private-network" } | Select-Object -First 1
$sqlWriteConfig = @($jobSecurityConfigs.data.items) | Where-Object { $_.configKey -eq "job.security.allow-sql-write" } | Select-Object -First 1
$shellCommandConfig = @($jobSecurityConfigs.data.items) | Where-Object { $_.configKey -eq "job.security.allow-shell-command" } | Select-Object -First 1
Assert-True ($null -ne $privateNetworkConfig -and $null -ne $sqlWriteConfig -and $null -ne $shellCommandConfig) "job security configs seeded"
if ($null -ne $privateNetworkConfig) {
    $privateOff = Invoke-Api -Method PUT -Path "/api/system/configs/$($privateNetworkConfig.id)" -Token $adminToken -Body @{
        name = $privateNetworkConfig.name; configKey = $privateNetworkConfig.configKey; configValue = "false"; groupName = $privateNetworkConfig.groupName; remark = $privateNetworkConfig.remark
    }
    $httpBlockedRun = Invoke-Api -Method POST -Path "/api/system/jobs/$httpJobId/run" -Token $adminToken
    $privateOn = Invoke-Api -Method PUT -Path "/api/system/configs/$($privateNetworkConfig.id)" -Token $adminToken -Body @{
        name = $privateNetworkConfig.name; configKey = $privateNetworkConfig.configKey; configValue = "true"; groupName = $privateNetworkConfig.groupName; remark = $privateNetworkConfig.remark
    }
    Assert-True ($privateOff.Status -eq 200 -and $httpBlockedRun.Json.data.status -eq 0 -and $httpBlockedRun.Json.data.error -like "*禁止访问*" -and $privateOn.Status -eq 200) "http private network blocked by config" ("status=$($httpBlockedRun.Json.data.status) error=$($httpBlockedRun.Json.data.error)")
}
if ($null -ne $sqlWriteConfig) {
    $writeOff = Invoke-Api -Method PUT -Path "/api/system/configs/$($sqlWriteConfig.id)" -Token $adminToken -Body @{
        name = $sqlWriteConfig.name; configKey = $sqlWriteConfig.configKey; configValue = "false"; groupName = $sqlWriteConfig.groupName; remark = $sqlWriteConfig.remark
    }
    $sqlWriteBlockedRun = Invoke-Api -Method POST -Path "/api/system/jobs/$sqlWriteJobId/run" -Token $adminToken
    $writeOn = Invoke-Api -Method PUT -Path "/api/system/configs/$($sqlWriteConfig.id)" -Token $adminToken -Body @{
        name = $sqlWriteConfig.name; configKey = $sqlWriteConfig.configKey; configValue = "true"; groupName = $sqlWriteConfig.groupName; remark = $sqlWriteConfig.remark
    }
    Assert-True ($writeOff.Status -eq 200 -and $sqlWriteBlockedRun.Json.data.status -eq 0 -and $sqlWriteBlockedRun.Json.data.error -like "*已禁止 SQL 写操作*" -and $writeOn.Status -eq 200) "sql write blocked by system config" ("status=$($sqlWriteBlockedRun.Json.data.status) error=$($sqlWriteBlockedRun.Json.data.error)")
}
if ($null -ne $shellCommandConfig) {
    $shellOff = Invoke-Api -Method PUT -Path "/api/system/configs/$($shellCommandConfig.id)" -Token $adminToken -Body @{
        name = $shellCommandConfig.name; configKey = $shellCommandConfig.configKey; configValue = "false"; groupName = $shellCommandConfig.groupName; remark = $shellCommandConfig.remark
    }
    $shellBlockedRun = Invoke-Api -Method POST -Path "/api/system/jobs/$shellJobId/run" -Token $adminToken
    $shellOn = Invoke-Api -Method PUT -Path "/api/system/configs/$($shellCommandConfig.id)" -Token $adminToken -Body @{
        name = $shellCommandConfig.name; configKey = $shellCommandConfig.configKey; configValue = "true"; groupName = $shellCommandConfig.groupName; remark = $shellCommandConfig.remark
    }
    Assert-True ($shellOff.Status -eq 200 -and $shellBlockedRun.Json.data.status -eq 0 -and $shellBlockedRun.Json.data.error -like "*已禁止执行本地命令*" -and $shellOn.Status -eq 200) "shell command blocked by system config" ("status=$($shellBlockedRun.Json.data.status) error=$($shellBlockedRun.Json.data.error)")
}

$workflowPayload = @{
    steps = @(
        @{ name = "echo"; handler = "noop"; payload = "wf-step" },
        @{ name = "query"; handler = "sql"; payload = @{ sql = "SELECT 2 AS value"; parameters = @{}; timeoutSeconds = 10; allowWrite = $false; allowDdl = $false }; when = @{ contains = "wf-step" } },
        @{ name = "skip"; handler = "noop"; payload = "never"; when = @{ contains = "not-exists" } }
    )
    stopOnError = $true
} | ConvertTo-Json -Depth 12 -Compress
$workflowJobResp = Invoke-Api -Method POST -Path "/api/system/jobs" -Token $adminToken -Body @{
    name = "Smoke Workflow $suffix"; cron = "0 0 1 * *"; handler = "workflow"; payload = $workflowPayload; status = 1; remark = "smoke workflow"
}
$workflowRun = Invoke-Api -Method POST -Path "/api/system/jobs/$($workflowJobResp.Json.data)/run" -Token $adminToken
Assert-True ($workflowJobResp.Status -eq 200 -and $workflowRun.Status -eq 200 -and $workflowRun.Json.data.status -eq 1 -and $workflowRun.Json.data.result -like "*查询成功*" -and $workflowRun.Json.data.result -like "*[跳过]*") "workflow executes steps and conditions" ("status=$($workflowRun.Json.data.status) error=$($workflowRun.Json.data.error) result=$($workflowRun.Json.data.result)")

# Limited role with job permissions but without system:job:advanced cannot create high-risk handlers
$jobLimitedRoleResp = Invoke-Api -Method POST -Path "/api/system/roles" -Token $adminToken -Body @{
    code = "smoke_job_role_$suffix"; name = "Smoke Job Role"; orgId = [long]$hqOrgId; sort = 97; status = 1; dataScope = 1; remark = "smoke limited job role"
}
$jobLimitedRoleId = $jobLimitedRoleResp.Json.data
$jobListMenu = $allMenus | Where-Object { $_.permissionCode -eq "system:job:list" } | Select-Object -First 1
$jobCreateMenu = $allMenus | Where-Object { $_.permissionCode -eq "system:job:create" } | Select-Object -First 1
$jobUpdateMenu = $allMenus | Where-Object { $_.permissionCode -eq "system:job:update" } | Select-Object -First 1
$jobRunMenu = $allMenus | Where-Object { $_.permissionCode -eq "system:job:run" } | Select-Object -First 1
$jobRoleMenus = Invoke-Api -Method PUT -Path "/api/system/roles/$jobLimitedRoleId/menus" -Token $adminToken -Body @{
    menuIds = @([long]$jobListMenu.id, [long]$jobCreateMenu.id, [long]$jobUpdateMenu.id, [long]$jobRunMenu.id)
}
$jobLimitedAccount = "smoke_job_user_$suffix"
$jobLimitedUserResp = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = $jobLimitedAccount; password = "Smoke@123456"; name = "Smoke Job User"; gender = 0; status = 1; orgId = [long]$hqOrgId; roleIds = @([long]$jobLimitedRoleId); positionIds = @(); remark = "smoke limited job user"
}
$jobLimitedLogin = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = $jobLimitedAccount; password = "Smoke@123456" }
$jobLimitedToken = $jobLimitedLogin.Json.data.accessToken
$limitedHighCreate = Invoke-Api -Method POST -Path "/api/system/jobs" -Token $jobLimitedToken -Body @{
    name = "Smoke Limited High $suffix"; cron = "0 0 1 * *"; handler = "sql"; payload = $sqlReadPayload; status = 0; remark = "limited high"
}
Assert-True ($jobLimitedRoleResp.Status -eq 200 -and $jobRoleMenus.Status -eq 200 -and $jobLimitedUserResp.Status -eq 200 -and $jobLimitedLogin.Status -eq 200 -and $limitedHighCreate.Status -eq 403) "limited user cannot create high risk job" ("role=$($jobLimitedRoleResp.Status) menu=$($jobRoleMenus.Status) user=$($jobLimitedUserResp.Status) login=$($jobLimitedLogin.Status) high=$($limitedHighCreate.Status)")
$limitedLowCreate = Invoke-Api -Method POST -Path "/api/system/jobs" -Token $jobLimitedToken -Body @{
    name = "Smoke Limited Low $suffix"; cron = "0 0 1 * *"; handler = "noop"; payload = "limited-noop"; status = 0; remark = "limited low"
}
Assert-True ($limitedLowCreate.Status -eq 200 -and $limitedLowCreate.Json.data -gt 0) "limited user can create noop job" ("status=$($limitedLowCreate.Status) content=$($limitedLowCreate.Content)")

# V23: custom configurable job handlers (sys_job_handler) and template rendering
$customCode = "smoke-custom-$suffix"
$customTemplate = '{"sql":"SELECT @id AS id, @name AS name","parameters":{"id":"{{id}}","name":"{{name}}"},"timeoutSeconds":10,"allowWrite":false,"allowDdl":false}'
$customFields = @(
    @{ key = "id"; label = "编号"; type = "number"; required = $true },
    @{ key = "name"; label = "名称"; type = "string"; required = $true; placeholder = "hello" }
)
$customCreate = Invoke-Api -Method POST -Path "/api/system/jobs/custom-handlers" -Token $adminToken -Body @{
    code = $customCode; name = "冒烟自定义处理器"; description = "smoke custom"; category = "冒烟"; baseHandler = "sql"; payloadTemplate = $customTemplate; fields = $customFields; status = 1; sort = 5; remark = "smoke"
}
$customId = $customCreate.Json.data
Assert-True ($customCreate.Status -eq 200 -and $customId -gt 0) "create custom job handler" ("status=$($customCreate.Status) content=$($customCreate.Content)")
$customList = Invoke-Api -Method GET -Path "/api/system/jobs/custom-handlers?keyword=$customCode" -Token $adminToken
$customRow = $customList.Json.data | Where-Object { $_.code -eq $customCode } | Select-Object -First 1
$customHandlersList = Invoke-Api -Method GET -Path "/api/system/jobs/handlers" -Token $adminToken
$customHandlerMeta = $customHandlersList.Json.data | Where-Object { $_.name -eq $customCode } | Select-Object -First 1
Assert-True ($customList.Status -eq 200 -and $null -ne $customRow -and $customRow.baseHandler -eq "sql" -and $customRow.riskLevel -eq "high" -and @($customRow.fields).Count -eq 2 -and $null -ne $customHandlerMeta -and $customHandlerMeta.isCustom -eq $true -and @($customHandlerMeta.fields).Count -eq 2) "custom handler listed with schema metadata" ("list=$($customList.Status) meta=$($null -ne $customHandlerMeta)")
$customParams = @{ id = 7; name = "custom-ok" } | ConvertTo-Json -Compress
$customJobCreate = Invoke-Api -Method POST -Path "/api/system/jobs" -Token $adminToken -Body @{
    name = "Smoke Custom Job $suffix"; cron = "0 0 1 * *"; handler = $customCode; payload = $customParams; status = 1; remark = "smoke custom job"
}
$customJobRun = Invoke-Api -Method POST -Path "/api/system/jobs/$($customJobCreate.Json.data)/run" -Token $adminToken
Assert-True ($customJobCreate.Status -eq 200 -and $customJobRun.Status -eq 200 -and $customJobRun.Json.data.status -eq 1 -and $customJobRun.Json.data.result -like "*custom-ok*") "custom handler renders template and executes job" ("create=$($customJobCreate.Status) run=$($customJobRun.Json.data.status) error=$($customJobRun.Json.data.error) result=$($customJobRun.Json.data.result)")
$customTaskCreate = Invoke-Api -Method POST -Path "/api/monitor/tasks" -Token $adminToken -Body @{ taskType = $customCode; payload = $customParams }
$customTaskId = $customTaskCreate.Json.data
$customTaskData = $null
for ($i = 0; $i -lt 20; $i++) {
    Start-Sleep -Milliseconds 200
    $customTaskGet = Invoke-Api -Method GET -Path "/api/monitor/tasks/$customTaskId" -Token $adminToken
    $customTaskData = $customTaskGet.Json.data
    if ($customTaskData.status -eq 2 -or $customTaskData.status -eq 3) { break }
}
Assert-True ($customTaskCreate.Status -eq 200 -and $null -ne $customTaskData -and $customTaskData.status -eq 2 -and $customTaskData.result -like "*custom-ok*") "custom handler executes background task" ("status=$($customTaskData.status) result=$($customTaskData.result) error=$($customTaskData.error)")
$customBadBase = Invoke-Api -Method POST -Path "/api/system/jobs/custom-handlers" -Token $adminToken -Body @{
    code = "smoke-custom-bad-$suffix"; name = "Bad Base"; baseHandler = "not-exists"; fields = @(); status = 1
}
Assert-True ($customBadBase.Status -eq 400) "custom handler rejects unknown base handler" ("actual=$($customBadBase.Status)")
$limitedCustomCreate = Invoke-Api -Method POST -Path "/api/system/jobs" -Token $jobLimitedToken -Body @{
    name = "Smoke Limited Custom $suffix"; cron = "0 0 1 * *"; handler = $customCode; payload = $customParams; status = 0; remark = "limited custom"
}
Assert-True ($limitedCustomCreate.Status -eq 403) "limited user cannot create high risk custom job" ("actual=$($limitedCustomCreate.Status) content=$($limitedCustomCreate.Content)")
$customDisable = Invoke-Api -Method PUT -Path "/api/system/jobs/custom-handlers/$customId" -Token $adminToken -Body @{
    code = $customCode; name = "冒烟自定义处理器"; description = "smoke custom"; category = "冒烟"; baseHandler = "sql"; payloadTemplate = $customTemplate; fields = $customFields; status = 0; sort = 5; remark = "smoke"
}
$handlersAfterDisable = Invoke-Api -Method GET -Path "/api/system/jobs/handlers" -Token $adminToken
$customEnable = Invoke-Api -Method PUT -Path "/api/system/jobs/custom-handlers/$customId" -Token $adminToken -Body @{
    code = $customCode; name = "冒烟自定义处理器"; description = "smoke custom"; category = "冒烟"; baseHandler = "sql"; payloadTemplate = $customTemplate; fields = $customFields; status = 1; sort = 5; remark = "smoke"
}
$handlersAfterEnable = Invoke-Api -Method GET -Path "/api/system/jobs/handlers" -Token $adminToken
Assert-True ($customDisable.Status -eq 200 -and $customEnable.Status -eq 200 -and $null -eq ($handlersAfterDisable.Json.data | Where-Object { $_.name -eq $customCode }) -and $null -ne ($handlersAfterEnable.Json.data | Where-Object { $_.name -eq $customCode })) "custom handler update toggles availability" ("disable=$($customDisable.Status) enable=$($customEnable.Status)")
$customDelete = Invoke-Api -Method DELETE -Path "/api/system/jobs/custom-handlers/$customId" -Token $adminToken
$customListAfterDelete = Invoke-Api -Method GET -Path "/api/system/jobs/custom-handlers?keyword=$customCode" -Token $adminToken
Assert-True ($customDelete.Status -eq 200 -and $null -eq ($customListAfterDelete.Json.data | Where-Object { $_.code -eq $customCode })) "delete custom handler" ("delete=$($customDelete.Status)")

$taskHandlers = Invoke-Api -Method GET -Path "/api/monitor/tasks/handlers" -Token $adminToken
Assert-True ($taskHandlers.Status -eq 200 -and ($taskHandlers.Json.data | Where-Object { $_.name -eq "cleanup-online-sessions" })) "task handlers available" ("status=$($taskHandlers.Status)")
$unknownTask = Invoke-Api -Method POST -Path "/api/monitor/tasks" -Token $adminToken -Body @{ taskType = "not-exists"; payload = "x" }
Assert-True ($unknownTask.Status -eq 400) "unknown task type rejected" ("actual=$($unknownTask.Status)")
$taskCreate = Invoke-Api -Method POST -Path "/api/monitor/tasks" -Token $adminToken -Body @{ taskType = "noop"; payload = "smoke-task" }
Assert-True ($taskCreate.Status -eq 200 -and $taskCreate.Json.data -gt 0) "create background task" ("status=$($taskCreate.Status) content=$($taskCreate.Content)")
$taskId = $taskCreate.Json.data
$taskData = $null
for ($i = 0; $i -lt 20; $i++) {
    Start-Sleep -Milliseconds 200
    $taskGet = Invoke-Api -Method GET -Path "/api/monitor/tasks/$taskId" -Token $adminToken
    $taskData = $taskGet.Json.data
    if ($taskData.status -eq 2 -or $taskData.status -eq 3) { break }
}
Assert-True ($null -ne $taskData -and $taskData.status -eq 2 -and $taskData.result -like "*smoke-task*") "background task succeeded" ("status=$($taskData.status) result=$($taskData.result)")
$failTaskCreate = Invoke-Api -Method POST -Path "/api/monitor/tasks" -Token $adminToken -Body @{ taskType = "simulate-error"; payload = "boom" }
$failTaskId = $failTaskCreate.Json.data
$failTaskData = $null
for ($i = 0; $i -lt 20; $i++) {
    Start-Sleep -Milliseconds 200
    $failTaskGet = Invoke-Api -Method GET -Path "/api/monitor/tasks/$failTaskId" -Token $adminToken
    $failTaskData = $failTaskGet.Json.data
    if ($failTaskData.status -eq 2 -or $failTaskData.status -eq 3) { break }
}
Assert-True ($null -ne $failTaskData -and $failTaskData.status -eq 3 -and $failTaskData.error -like "*simulated task failure*") "background task failure recorded" ("status=$($failTaskData.status) error=$($failTaskData.error)")
$failTaskRetry = Invoke-Api -Method POST -Path "/api/monitor/tasks/$failTaskId/retry" -Token $adminToken
Assert-True ($failTaskRetry.Status -eq 200) "retry failed background task" ("actual=$($failTaskRetry.Status)")

$serverMonitor = Invoke-Api -Method GET -Path "/api/monitor/server" -Token $adminToken
Assert-True ($serverMonitor.Status -eq 200 -and $serverMonitor.Json.data.processorCount -gt 0 -and $serverMonitor.Json.data.workingSetMb -gt 0 -and $null -ne $serverMonitor.Json.data.disks) "server monitor data" ("status=$($serverMonitor.Status)")

$sensitiveWord = "SmokeSensitive$suffix"
$swCreate = Invoke-Api -Method POST -Path "/api/system/sensitive-words" -Token $adminToken -Body @{
    word = $sensitiveWord
    category = "smoke"
    status = 1
    remark = "smoke"
}
Assert-True ($swCreate.Status -eq 200 -and $swCreate.Json.data -gt 0) "create sensitive word" ("status=$($swCreate.Status) content=$($swCreate.Content)")
$swId = $swCreate.Json.data
$swDuplicate = Invoke-Api -Method POST -Path "/api/system/sensitive-words" -Token $adminToken -Body @{ word = $sensitiveWord; category = "smoke"; status = 1 }
Assert-True ($swDuplicate.Status -eq 400) "duplicate sensitive word rejected" ("actual=$($swDuplicate.Status)")
$swList = Invoke-Api -Method GET -Path "/api/system/sensitive-words?pageIndex=1&pageSize=10&keyword=$sensitiveWord" -Token $adminToken
Assert-True ($swList.Status -eq 200 -and $swList.Json.data.total -eq 1) "query sensitive word" ("status=$($swList.Status)")
$swCheck = Invoke-Api -Method POST -Path "/api/system/sensitive-words/check" -Token $adminToken -Body @{ text = "prefix $sensitiveWord suffix" }
Assert-True ($swCheck.Status -eq 200 -and $swCheck.Json.data.hit -eq $true -and ($swCheck.Json.data.matchedWords -contains $sensitiveWord)) "sensitive word check hit" ("status=$($swCheck.Status)")
$sensitiveNotice = Invoke-Api -Method POST -Path "/api/system/notices" -Token $adminToken -Body @{
    title = "Sensitive Blocked"
    type = 1
    content = "contains $sensitiveWord"
    isPinned = $false
}
Assert-True ($sensitiveNotice.Status -eq 400) "notice rejects sensitive word" ("actual=$($sensitiveNotice.Status)")
$sensitiveMessage = Invoke-Api -Method POST -Path "/api/system/messages/send" -Token $adminToken -Body @{
    receiverIds = @(1)
    title = "Sensitive Blocked"
    content = "contains $sensitiveWord"
    type = 1
}
Assert-True ($sensitiveMessage.Status -eq 400) "message rejects sensitive word" ("actual=$($sensitiveMessage.Status)")
$swDelete = Invoke-Api -Method DELETE -Path "/api/system/sensitive-words/$swId" -Token $adminToken
$swCheckAfter = Invoke-Api -Method POST -Path "/api/system/sensitive-words/check" -Token $adminToken -Body @{ text = "contains $sensitiveWord" }
Assert-True ($swDelete.Status -eq 200 -and $swCheckAfter.Json.data.hit -eq $false) "delete sensitive word restores content" ("delete=$($swDelete.Status)")

$b64Encode = Invoke-Api -Method POST -Path "/api/tools/base64/encode" -Token $adminToken -Body @{ text = "hello" }
Assert-True ($b64Encode.Status -eq 200 -and $b64Encode.Json.data.result -eq "aGVsbG8=") "base64 encode" ("result=$($b64Encode.Json.data.result)")
$b64Decode = Invoke-Api -Method POST -Path "/api/tools/base64/decode" -Token $adminToken -Body @{ text = "aGVsbG8=" }
Assert-True ($b64Decode.Status -eq 200 -and $b64Decode.Json.data.result -eq "hello") "base64 decode" ("result=$($b64Decode.Json.data.result)")
$b64BadDecode = Invoke-Api -Method POST -Path "/api/tools/base64/decode" -Token $adminToken -Body @{ text = "!!!invalid!!!" }
Assert-True ($b64BadDecode.Status -eq 400) "invalid base64 rejected" ("actual=$($b64BadDecode.Status)")
$urlEncode = Invoke-Api -Method POST -Path "/api/tools/url/encode" -Token $adminToken -Body @{ text = "a b&c" }
$urlDecode = Invoke-Api -Method POST -Path "/api/tools/url/decode" -Token $adminToken -Body @{ text = $urlEncode.Json.data.result }
Assert-True ($urlEncode.Status -eq 200 -and $urlEncode.Json.data.result -eq "a%20b%26c" -and $urlDecode.Json.data.result -eq "a b&c") "url encode and decode" ("encoded=$($urlEncode.Json.data.result)")
$hashMd5 = Invoke-Api -Method POST -Path "/api/tools/hash" -Token $adminToken -Body @{ text = "abc"; algorithm = "MD5" }
$hashSha256 = Invoke-Api -Method POST -Path "/api/tools/hash" -Token $adminToken -Body @{ text = "abc"; algorithm = "SHA256" }
Assert-True ($hashMd5.Json.data.result -eq "900150983cd24fb0d6963f7d28e17f72" -and $hashSha256.Json.data.result -eq "ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad") "hash algorithms" ("md5=$($hashMd5.Json.data.result)")
$uuidResult = Invoke-Api -Method GET -Path "/api/tools/uuid?count=3" -Token $adminToken
Assert-True ($uuidResult.Status -eq 200 -and $uuidResult.Json.data.Count -eq 3 -and ($uuidResult.Json.data | Select-Object -Unique).Count -eq 3) "uuid generation" ("count=$($uuidResult.Json.data.Count)")
$snowflakeResult = Invoke-Api -Method GET -Path "/api/tools/snowflake?count=2" -Token $adminToken
Assert-True ($snowflakeResult.Status -eq 200 -and $snowflakeResult.Json.data.Count -eq 2 -and ($snowflakeResult.Json.data[0] -match '^\d+$')) "snowflake id tool" ("count=$($snowflakeResult.Json.data.Count)")

$loginLogs = Invoke-Api -Method GET -Path "/api/system/logs/login?pageIndex=1&pageSize=20" -Token $adminToken
Assert-True ($loginLogs.Status -eq 200 -and $loginLogs.Json.data.total -gt 0) "login logs"

$operationLogs = Invoke-Api -Method GET -Path "/api/system/logs/operation?pageIndex=1&pageSize=20" -Token $adminToken
Assert-True ($operationLogs.Status -eq 200 -and $operationLogs.Json.data.total -gt 0) "operation logs"

$dashboard = Invoke-Api -Method GET -Path "/api/dashboard/summary" -Token $adminToken
Assert-True ($dashboard.Status -eq 200 -and $dashboard.Json.data.userCount -gt 0) "dashboard summary"

# V5: domain events, email, page watermark, log archive
$emailConfig = Invoke-Api -Method GET -Path "/api/system/emails/config" -Token $adminToken
Assert-True ($emailConfig.Status -eq 200 -and $emailConfig.Json.data.mode -eq "Log") "email config available" ("status=$($emailConfig.Status)")
$emailSubject = "Smoke Email $suffix"
$emailSend = Invoke-Api -Method POST -Path "/api/system/emails/send" -Token $adminToken -Body @{
    to = "smoke@example.com"
    subject = $emailSubject
    body = "hello from smoke"
    isHtml = $false
}
Assert-True ($emailSend.Status -eq 200 -and $emailSend.Json.data.status -eq 1 -and $emailSend.Json.data.mode -eq "Log") "send email in log mode" ("status=$($emailSend.Status) content=$($emailSend.Content)")
$emailBad = Invoke-Api -Method POST -Path "/api/system/emails/send" -Token $adminToken -Body @{
    to = "not-an-email"
    subject = "bad"
    body = "bad"
    isHtml = $false
}
Assert-True ($emailBad.Status -eq 400) "invalid email recipient rejected" ("actual=$($emailBad.Status)")
$emailList = Invoke-Api -Method GET -Path "/api/system/emails?pageIndex=1&pageSize=10&keyword=$([uri]::EscapeDataString($emailSubject))" -Token $adminToken
Assert-True ($emailList.Status -eq 200 -and $emailList.Json.data.total -eq 1 -and $emailList.Json.data.items[0].status -eq 1) "query email log" ("status=$($emailList.Status) total=$($emailList.Json.data.total)")

$events = Invoke-Api -Method GET -Path "/api/monitor/events?pageIndex=1&pageSize=100" -Token $adminToken
$eventNames = @($events.Json.data.items | ForEach-Object { $_.eventName })
Assert-True ($events.Status -eq 200 -and ($eventNames -contains "LoginSucceededEvent") -and ($eventNames -contains "NoticePublishedEvent") -and ($eventNames -contains "MessageSentEvent") -and ($eventNames -contains "BackgroundTaskFinishedEvent") -and ($eventNames -contains "EmailSentEvent")) "domain events logged and dispatched" ("status=$($events.Status) events=" + (($eventNames | Select-Object -Unique) -join ","))

# V035: 租户品牌配置（每个租户唯一一条，合并系统名称/Logo/水印配置）
$brandingDefault = Invoke-Api -Method GET -Path "/api/auth/branding"
Assert-True ($brandingDefault.Status -eq 200 -and $brandingDefault.Json.data.brandName -eq "LunarXanadu" -and $brandingDefault.Json.data.logoMark -eq "L" -and $brandingDefault.Json.data.watermarkEnabled -eq $false) "public branding returns default single record" ("status=$($brandingDefault.Status) content=$($brandingDefault.Content)")
$brandingGet = Invoke-Api -Method GET -Path "/api/system/branding" -Token $adminToken
$brandingId = $brandingGet.Json.data.id
Assert-True ($brandingGet.Status -eq 200 -and $brandingId -gt 0) "admin gets tenant branding record" ("status=$($brandingGet.Status) content=$($brandingGet.Content)")
$brandingSave = Invoke-Api -Method PUT -Path "/api/system/branding" -Token $adminToken -Body @{
    brandName = "Smoke Brand $suffix"
    brandSubtitle = "Smoke Subtitle"
    logoUrl = "data:image/png;base64,iVBORw0KGgo="
    logoMark = "S"
    watermarkEnabled = $true
    watermarkText = "Smoke Watermark"
}
Assert-True ($brandingSave.Status -eq 200 -and [long]$brandingSave.Json.data.id -eq [long]$brandingId -and $brandingSave.Json.data.brandName -eq "Smoke Brand $suffix" -and $brandingSave.Json.data.logoMark -eq "S" -and $brandingSave.Json.data.logoUrl -like "data:image/png;base64,*") "save tenant branding merges logo and text in one record" ("status=$($brandingSave.Status) content=$($brandingSave.Content)")
$brandingPublicAfter = Invoke-Api -Method GET -Path "/api/auth/branding"
Assert-True ($brandingPublicAfter.Status -eq 200 -and $brandingPublicAfter.Json.data.brandName -eq "Smoke Brand $suffix" -and $brandingPublicAfter.Json.data.brandSubtitle -eq "Smoke Subtitle" -and $brandingPublicAfter.Json.data.watermarkText -eq "Smoke Watermark") "public branding reflects saved settings" ("status=$($brandingPublicAfter.Status) content=$($brandingPublicAfter.Content)")
$profileWatermarkOn = Invoke-Api -Method GET -Path "/api/auth/profile" -Token $adminToken
Assert-True ($profileWatermarkOn.Status -eq 200 -and $profileWatermarkOn.Json.data.watermarkEnabled -eq $true -and $profileWatermarkOn.Json.data.watermarkText -eq "Smoke Watermark") "branding watermark enabled in profile" ("enabled=$($profileWatermarkOn.Json.data.watermarkEnabled) text=$($profileWatermarkOn.Json.data.watermarkText)")
$brandingBadLogo = Invoke-Api -Method PUT -Path "/api/system/branding" -Token $adminToken -Body @{
    brandName = "Smoke Brand $suffix"; brandSubtitle = ""; logoUrl = "javascript:alert(1)"; logoMark = "S"; watermarkEnabled = $false; watermarkText = ""
}
Assert-True ($brandingBadLogo.Status -eq 400) "branding rejects unsafe logo url" ("actual=$($brandingBadLogo.Status)")
$brandingWatermarkOff = Invoke-Api -Method PUT -Path "/api/system/branding" -Token $adminToken -Body @{
    brandName = "Smoke Brand $suffix"; brandSubtitle = "Smoke Subtitle"; logoUrl = ""; logoMark = "S"; watermarkEnabled = $false; watermarkText = "Smoke Watermark"
}
$profileWatermarkOff = Invoke-Api -Method GET -Path "/api/auth/profile" -Token $adminToken
Assert-True ($brandingWatermarkOff.Status -eq 200 -and [long]$brandingWatermarkOff.Json.data.id -eq [long]$brandingId -and $profileWatermarkOff.Json.data.watermarkEnabled -eq $false) "branding watermark disabled in profile with single record" ("status=$($brandingWatermarkOff.Status) enabled=$($profileWatermarkOff.Json.data.watermarkEnabled)")
$brandingRestore = Invoke-Api -Method PUT -Path "/api/system/branding" -Token $adminToken -Body @{
    brandName = "LunarXanadu"; brandSubtitle = ""; logoUrl = ""; logoMark = "L"; watermarkEnabled = $false; watermarkText = "LunarXanadu"
}
$brandingRestoredPublic = Invoke-Api -Method GET -Path "/api/auth/branding"
Assert-True ($brandingRestore.Status -eq 200 -and $brandingRestoredPublic.Json.data.brandName -eq "LunarXanadu" -and $brandingRestoredPublic.Json.data.logoMark -eq "L") "restore default tenant branding" ("status=$($brandingRestore.Status) content=$($brandingRestoredPublic.Content)")

$archiveLogs = Invoke-Api -Method POST -Path "/api/system/logs/archive" -Token $adminToken -Body @{ logType = "operation"; beforeDays = 0 }
Assert-True ($archiveLogs.Status -eq 200 -and $archiveLogs.Json.data.recordCount -gt 0 -and $archiveLogs.Json.data.fileName -like "*.json") "archive operation logs" ("status=$($archiveLogs.Status) content=$($archiveLogs.Content)")
$archiveId = $archiveLogs.Json.data.id
$archiveList = Invoke-Api -Method GET -Path "/api/system/logs/archives?pageIndex=1&pageSize=10&logType=operation" -Token $adminToken
Assert-True ($archiveList.Status -eq 200 -and $archiveList.Json.data.total -ge 1) "query log archives" ("status=$($archiveList.Status) total=$($archiveList.Json.data.total)")
$archiveDownload = Invoke-Api -Method GET -Path "/api/system/logs/archives/$archiveId/download" -Token $adminToken
Assert-True ($archiveDownload.Status -eq 200 -and $archiveDownload.Content -match '"module"' -and $archiveDownload.Content -match '"httpMethod"') "download archived log file" ("status=$($archiveDownload.Status) length=$($archiveDownload.Content.Length)")

# V6: email templates and IP location
$templateCode = "smoke_tpl_$suffix"
$templateCreate = Invoke-Api -Method POST -Path "/api/system/email-templates" -Token $adminToken -Body @{
    code = $templateCode
    name = "Smoke Template"
    subject = "Hello {{name}}"
    body = "Welcome {{name}}, this is smoke template"
    isHtml = $false
    status = 1
    remark = "smoke"
}
Assert-True ($templateCreate.Status -eq 200 -and $templateCreate.Json.data -gt 0) "create email template" ("status=$($templateCreate.Status) content=$($templateCreate.Content)")
$templateId = $templateCreate.Json.data
$templateDuplicate = Invoke-Api -Method POST -Path "/api/system/email-templates" -Token $adminToken -Body @{
    code = $templateCode; name = "Dup"; subject = "Hi"; body = "Body"; isHtml = $false; status = 1
}
Assert-True ($templateDuplicate.Status -eq 400) "duplicate template code rejected" ("actual=$($templateDuplicate.Status)")
$templateList = Invoke-Api -Method GET -Path "/api/system/email-templates?pageIndex=1&pageSize=10&keyword=$templateCode" -Token $adminToken
Assert-True ($templateList.Status -eq 200 -and $templateList.Json.data.total -eq 1) "query email template" ("status=$($templateList.Status) total=$($templateList.Json.data.total)")
$templatePreview = Invoke-Api -Method POST -Path "/api/system/email-templates/preview" -Token $adminToken -Body @{
    subject = "Hello {{name}}"
    body = "Welcome {{name}}"
    variables = @{ name = "Smoke" }
}
Assert-True ($templatePreview.Status -eq 200 -and $templatePreview.Json.data.subject -eq "Hello Smoke" -and $templatePreview.Json.data.body -eq "Welcome Smoke") "preview email template variables" ("status=$($templatePreview.Status) content=$($templatePreview.Content)")
$templateSend = Invoke-Api -Method POST -Path "/api/system/emails/send-template" -Token $adminToken -Body @{
    templateCode = $templateCode
    to = "smoke@example.com"
    variables = @{ name = "Smoke" }
}
Assert-True ($templateSend.Status -eq 200 -and $templateSend.Json.data.status -eq 1 -and $templateSend.Json.data.subject -eq "Hello Smoke") "send email by template" ("status=$($templateSend.Status) content=$($templateSend.Content)")
$templateEmailLogs = Invoke-Api -Method GET -Path "/api/system/emails?pageIndex=1&pageSize=10&keyword=$([uri]::EscapeDataString("Hello Smoke"))" -Token $adminToken
Assert-True ($templateEmailLogs.Status -eq 200 -and $templateEmailLogs.Json.data.total -ge 1) "template email log recorded" ("status=$($templateEmailLogs.Status) total=$($templateEmailLogs.Json.data.total)")
$templateDelete = Invoke-Api -Method DELETE -Path "/api/system/email-templates/$templateId" -Token $adminToken
$templateDeleted = Invoke-Api -Method GET -Path "/api/system/email-templates/$templateId" -Token $adminToken
Assert-True ($templateDelete.Status -eq 200 -and $templateDeleted.Status -eq 404) "delete email template" ("delete=$($templateDelete.Status) get=$($templateDeleted.Status)")

$defaultLookup = Invoke-Api -Method GET -Path "/api/system/ip-locations/lookup?ip=127.0.0.1" -Token $adminToken
Assert-True ($defaultLookup.Status -eq 200 -and $defaultLookup.Json.data.found -eq $true -and $defaultLookup.Json.data.location -eq "本机回环") "builtin loopback ip location" ("status=$($defaultLookup.Status) content=$($defaultLookup.Content)")
$invalidIpLocation = Invoke-Api -Method POST -Path "/api/system/ip-locations" -Token $adminToken -Body @{ cidr = "999.1.1.1/24"; location = "invalid"; status = 1 }
Assert-True ($invalidIpLocation.Status -eq 400) "invalid CIDR rejected" ("actual=$($invalidIpLocation.Status)")
$ipLocationCreate = Invoke-Api -Method POST -Path "/api/system/ip-locations" -Token $adminToken -Body @{
    cidr = "203.0.113.0/24"
    location = "Smoke机房"
    isp = "SmokeISP"
    status = 1
    remark = "smoke"
}
Assert-True ($ipLocationCreate.Status -eq 200 -and $ipLocationCreate.Json.data -gt 0) "create ip location range" ("status=$($ipLocationCreate.Status) content=$($ipLocationCreate.Content)")
$ipLocationId = $ipLocationCreate.Json.data
$ipLocationDuplicate = Invoke-Api -Method POST -Path "/api/system/ip-locations" -Token $adminToken -Body @{ cidr = "203.0.113.0/24"; location = "dup"; status = 1 }
Assert-True ($ipLocationDuplicate.Status -eq 400) "duplicate CIDR rejected" ("actual=$($ipLocationDuplicate.Status)")
$ipLookup = Invoke-Api -Method GET -Path "/api/system/ip-locations/lookup?ip=203.0.113.88" -Token $adminToken
Assert-True ($ipLookup.Status -eq 200 -and $ipLookup.Json.data.found -eq $true -and $ipLookup.Json.data.location -eq "Smoke机房" -and $ipLookup.Json.data.cidr -eq "203.0.113.0/24") "lookup custom ip location" ("status=$($ipLookup.Status) content=$($ipLookup.Content)")
$ipLocationList = Invoke-Api -Method GET -Path "/api/system/ip-locations?pageIndex=1&pageSize=10&keyword=203.0.113" -Token $adminToken
Assert-True ($ipLocationList.Status -eq 200 -and $ipLocationList.Json.data.total -eq 1) "query ip location range" ("status=$($ipLocationList.Status) total=$($ipLocationList.Json.data.total)")
$onlineWithLocation = Invoke-Api -Method GET -Path "/api/system/online?pageIndex=1&pageSize=20&keyword=admin" -Token $adminToken
$locatedSession = $onlineWithLocation.Json.data.items | Where-Object { $_.ipLocation -eq "本机回环" } | Select-Object -First 1
Assert-True ($onlineWithLocation.Status -eq 200 -and $null -ne $locatedSession) "online session shows ip location" ("status=$($onlineWithLocation.Status) content=$($onlineWithLocation.Content)")
$ipLocationUpdate = Invoke-Api -Method PUT -Path "/api/system/ip-locations/$ipLocationId" -Token $adminToken -Body @{
    cidr = "203.0.113.0/25"
    location = "Smoke机房二期"
    isp = "SmokeISP"
    status = 1
    remark = "updated"
}
$ipLookupAfterUpdate = Invoke-Api -Method GET -Path "/api/system/ip-locations/lookup?ip=203.0.113.10" -Token $adminToken
Assert-True ($ipLocationUpdate.Status -eq 200 -and $ipLookupAfterUpdate.Json.data.location -eq "Smoke机房二期") "update ip location range" ("update=$($ipLocationUpdate.Status)")
$ipLocationDelete = Invoke-Api -Method DELETE -Path "/api/system/ip-locations/$ipLocationId" -Token $adminToken
$ipLookupAfterDelete = Invoke-Api -Method GET -Path "/api/system/ip-locations/lookup?ip=203.0.113.10" -Token $adminToken
Assert-True ($ipLocationDelete.Status -eq 200 -and $ipLookupAfterDelete.Json.data.found -eq $false) "delete ip location range" ("delete=$($ipLocationDelete.Status)")

# V7: database backup and restore
$markerKey = "smoke.backup.marker.$suffix"
$markerCreate = Invoke-Api -Method POST -Path "/api/system/configs" -Token $adminToken -Body @{
    name = "Backup Marker"
    configKey = $markerKey
    configValue = "v1"
    groupName = "smoke"
    remark = "backup marker"
}
Assert-True ($markerCreate.Status -eq 200 -and $markerCreate.Json.data -gt 0) "create backup marker config" ("status=$($markerCreate.Status) content=$($markerCreate.Content)")
$markerId = $markerCreate.Json.data

$backupRemark = "smoke-backup-$suffix"
$backupCreate = Invoke-Api -Method POST -Path "/api/monitor/backups" -Token $adminToken -Body @{ remark = $backupRemark }
Assert-True ($backupCreate.Status -eq 200 -and $backupCreate.Json.data.id -gt 0 -and $backupCreate.Json.data.sizeBytes -gt 0 -and $backupCreate.Json.data.fileName -like "*.db3") "create database backup" ("status=$($backupCreate.Status) content=$($backupCreate.Content)")
$backupId = $backupCreate.Json.data.id
$backupList = Invoke-Api -Method GET -Path "/api/monitor/backups?pageIndex=1&pageSize=10&keyword=$([uri]::EscapeDataString($backupRemark))" -Token $adminToken
Assert-True ($backupList.Status -eq 200 -and $backupList.Json.data.total -eq 1) "query database backup list" ("status=$($backupList.Status) total=$($backupList.Json.data.total)")
$backupDownload = Invoke-Api -Method GET -Path "/api/monitor/backups/$backupId/download" -Token $adminToken
Assert-True ($backupDownload.Status -eq 200 -and $backupDownload.Content.Length -gt 0) "download database backup" ("status=$($backupDownload.Status)")

$markerDelete = Invoke-Api -Method DELETE -Path "/api/system/configs/$markerId" -Token $adminToken
$markerBeforeRestore = Invoke-Api -Method GET -Path "/api/system/configs?pageIndex=1&pageSize=50&keyword=$([uri]::EscapeDataString($markerKey))" -Token $adminToken
Assert-True ($markerDelete.Status -eq 200 -and $markerBeforeRestore.Json.data.total -eq 0) "marker config deleted before restore" ("delete=$($markerDelete.Status) total=$($markerBeforeRestore.Json.data.total)")

$backupRestore = Invoke-Api -Method POST -Path "/api/monitor/backups/$backupId/restore" -Token $adminToken
Assert-True ($backupRestore.Status -eq 200) "restore database backup" ("status=$($backupRestore.Status) content=$($backupRestore.Content)")
$markerAfterRestore = Invoke-Api -Method GET -Path "/api/system/configs?pageIndex=1&pageSize=50&keyword=$([uri]::EscapeDataString($markerKey))" -Token $adminToken
Assert-True ($markerAfterRestore.Status -eq 200 -and $markerAfterRestore.Json.data.total -eq 1) "backup restore recovers deleted config" ("status=$($markerAfterRestore.Status) total=$($markerAfterRestore.Json.data.total)")
$restoredMarkerId = $markerAfterRestore.Json.data.items[0].id
$markerDelete2 = Invoke-Api -Method DELETE -Path "/api/system/configs/$restoredMarkerId" -Token $adminToken
$backupDelete = Invoke-Api -Method DELETE -Path "/api/monitor/backups/$backupId" -Token $adminToken
$backupListAfter = Invoke-Api -Method GET -Path "/api/monitor/backups?pageIndex=1&pageSize=10&keyword=$([uri]::EscapeDataString($backupRemark))" -Token $adminToken
Assert-True ($markerDelete2.Status -eq 200 -and $backupDelete.Status -eq 200 -and $backupListAfter.Json.data.total -eq 0) "delete backup and marker config" ("delete=$($backupDelete.Status) total=$($backupListAfter.Json.data.total)")
$backupDownloadAfter = Invoke-Api -Method GET -Path "/api/monitor/backups/$backupId/download" -Token $adminToken
Assert-True ($backupDownloadAfter.Status -eq 404) "deleted backup download returns 404" ("actual=$($backupDownloadAfter.Status)")

# V8: tenants, packages, plugins, integrations
$pkgCreate = Invoke-Api -Method POST -Path "/api/system/extensions/packages" -Token $adminToken -Body @{ name = "Smoke Package"; code = "smoke_pkg_$suffix"; description = "smoke"; status = 1 }
Assert-True ($pkgCreate.Status -eq 200 -and $pkgCreate.Json.data -gt 0) "create tenant package" ("status=$($pkgCreate.Status) content=$($pkgCreate.Content)")
$pkgId = $pkgCreate.Json.data
$packages = Invoke-Api -Method GET -Path "/api/system/extensions/packages" -Token $adminToken
Assert-True ($packages.Status -eq 200 -and ($packages.Json.data | Where-Object { $_.code -eq "smoke_pkg_$suffix" })) "query tenant packages" ("status=$($packages.Status)")
$tenantCreate = Invoke-Api -Method POST -Path "/api/system/extensions/tenants" -Token $adminToken -Body @{ name = "Smoke Tenant"; code = "smoke_tenant_$suffix"; packageId = $pkgId; status = 1; remark = "smoke" }
Assert-True ($tenantCreate.Status -eq 200 -and $tenantCreate.Json.data -gt 0) "create tenant" ("status=$($tenantCreate.Status) content=$($tenantCreate.Content)")
$tenantId = $tenantCreate.Json.data
$tenantList = Invoke-Api -Method GET -Path "/api/system/extensions/tenants?pageIndex=1&pageSize=10&keyword=smoke_tenant_$suffix" -Token $adminToken
Assert-True ($tenantList.Status -eq 200 -and $tenantList.Json.data.total -eq 1 -and $tenantList.Json.data.items[0].packageName -eq "Smoke Package") "query tenant" ("status=$($tenantList.Status)")
# 每个租户独立一条品牌配置：新租户默认品牌与默认租户隔离，保存后互不影响
$tenantBrandHeaders = @{ "X-Tenant-Id" = "$tenantId" }
$tenantBrandDefault = Invoke-Api -Method GET -Path "/api/system/branding" -Token $adminToken -ExtraHeaders $tenantBrandHeaders
Assert-True ($tenantBrandDefault.Status -eq 200 -and $tenantBrandDefault.Json.data.brandName -eq "LunarXanadu" -and [long]$tenantBrandDefault.Json.data.tenantId -eq [long]$tenantId -and [long]$tenantBrandDefault.Json.data.id -ne [long]$brandingId) "new tenant has isolated default branding" ("status=$($tenantBrandDefault.Status) content=$($tenantBrandDefault.Content)")
$tenantBrandSave = Invoke-Api -Method PUT -Path "/api/system/branding" -Token $adminToken -ExtraHeaders $tenantBrandHeaders -Body @{
    brandName = "Tenant Brand $suffix"; brandSubtitle = "Tenant Sub"; logoUrl = ""; logoMark = "T"; watermarkEnabled = $false; watermarkText = "Tenant Watermark"
}
$tenantBrandAfter = Invoke-Api -Method GET -Path "/api/system/branding" -Token $adminToken -ExtraHeaders $tenantBrandHeaders
$defaultBrandAfter = Invoke-Api -Method GET -Path "/api/system/branding" -Token $adminToken
Assert-True ($tenantBrandSave.Status -eq 200 -and $tenantBrandAfter.Json.data.brandName -eq "Tenant Brand $suffix" -and $defaultBrandAfter.Json.data.brandName -eq "LunarXanadu") "tenant branding saved independently from default tenant" ("save=$($tenantBrandSave.Status) tenant=$($tenantBrandAfter.Json.data.brandName) default=$($defaultBrandAfter.Json.data.brandName)")
$tenantDelete = Invoke-Api -Method DELETE -Path "/api/system/extensions/tenants/$tenantId" -Token $adminToken
$pkgDelete = Invoke-Api -Method DELETE -Path "/api/system/extensions/packages/$pkgId" -Token $adminToken
Assert-True ($tenantDelete.Status -eq 200 -and $pkgDelete.Status -eq 200) "delete tenant and package" ("tenant=$($tenantDelete.Status) package=$($pkgDelete.Status)")

$pluginList = Invoke-Api -Method GET -Path "/api/system/extensions/plugins" -Token $adminToken
$realtimePlugin = $pluginList.Json.data.items | Where-Object { $_.code -eq "realtime" } | Select-Object -First 1
Assert-True ($pluginList.Status -eq 200 -and $null -ne $realtimePlugin) "builtin plugins discovered" ("status=$($pluginList.Status)")
$pluginToggle = Invoke-Api -Method POST -Path "/api/system/extensions/plugins/$($realtimePlugin.id)/toggle" -Token $adminToken -Body @{ enabled = $false }
$pluginList2 = Invoke-Api -Method GET -Path "/api/system/extensions/plugins" -Token $adminToken
$realtimeAfter = $pluginList2.Json.data.items | Where-Object { $_.code -eq "realtime" } | Select-Object -First 1
Assert-True ($pluginToggle.Status -eq 200 -and $realtimeAfter.enabled -eq $false) "toggle plugin" ("status=$($pluginToggle.Status)")
$pluginToggleBack = Invoke-Api -Method POST -Path "/api/system/extensions/plugins/$($realtimePlugin.id)/toggle" -Token $adminToken -Body @{ enabled = $true }
Assert-True ($pluginToggleBack.Status -eq 200) "restore plugin enabled"

$invalidIntegration = Invoke-Api -Method POST -Path "/api/system/extensions/integrations" -Token $adminToken -Body @{ name = "Bad"; category = "storage"; provider = "minio"; configJson = "not-json"; status = 1 }
Assert-True ($invalidIntegration.Status -eq 400) "invalid integration json rejected" ("actual=$($invalidIntegration.Status)")
$integrationCreate = Invoke-Api -Method POST -Path "/api/system/extensions/integrations" -Token $adminToken -Body @{ name = "Smoke MinIO"; category = "storage"; provider = "minio"; configJson = '{"endpoint":"localhost:9000"}'; status = 1; remark = "smoke" }
Assert-True ($integrationCreate.Status -eq 200 -and $integrationCreate.Json.data -gt 0) "create integration config" ("status=$($integrationCreate.Status) content=$($integrationCreate.Content)")
$integrationId = $integrationCreate.Json.data
$integrationList = Invoke-Api -Method GET -Path "/api/system/extensions/integrations?pageIndex=1&pageSize=10&keyword=Smoke%20MinIO" -Token $adminToken
Assert-True ($integrationList.Status -eq 200 -and $integrationList.Json.data.total -eq 1) "query integration config" ("status=$($integrationList.Status)")
$integrationDelete = Invoke-Api -Method DELETE -Path "/api/system/extensions/integrations/$integrationId" -Token $adminToken
Assert-True ($integrationDelete.Status -eq 200) "delete integration config"

# V9/V24: dynamic API catalog (real business services), permission check and audit IP location
$dynamicCatalog = Invoke-Api -Method GET -Path "/api/dynamic/catalog" -Token $adminToken
$dynamicDashboardService = $dynamicCatalog.Json.data | Where-Object { $_.service -eq "dashboard" } | Select-Object -First 1
Assert-True ($dynamicCatalog.Status -eq 200 -and $null -ne $dynamicDashboardService -and ($dynamicDashboardService.actions -contains "GetSummaryAsync") -and ($dynamicCatalog.Json.data | Where-Object { $_.service -eq "screen" })) "dynamic api catalog discovers real services" ("status=$($dynamicCatalog.Status) content=$($dynamicCatalog.Content)")
$dynamicSummary = Invoke-Api -Method POST -Path "/api/dynamic/dashboard/GetSummaryAsync" -Token $adminToken -Body @{}
Assert-True ($dynamicSummary.Status -eq 200 -and $null -ne $dynamicSummary.Json.data -and $dynamicSummary.Json.data.userCount -ge 1) "dynamic api invoke real service method" ("status=$($dynamicSummary.Status) content=$($dynamicSummary.Content)")
$dynamicDenied = Invoke-Api -Method POST -Path "/api/dynamic/dashboard/GetSummaryAsync" -Token $jobLimitedToken -Body @{}
Assert-True ($dynamicDenied.Status -eq 403) "dynamic api enforces method permission" ("actual=$($dynamicDenied.Status) content=$($dynamicDenied.Content)")
$loginLogsWithLocation = Invoke-Api -Method GET -Path "/api/system/logs/login?pageIndex=1&pageSize=20" -Token $adminToken
Assert-True ($loginLogsWithLocation.Status -eq 200 -and ($loginLogsWithLocation.Json.data.items | Where-Object { $_.ipLocation -eq "本机回环" })) "login logs include ip location"
$esStatus = Invoke-Api -Method GET -Path "/api/monitor/elasticsearch/status" -Token $adminToken
Assert-True ($esStatus.Status -eq 200 -and $esStatus.Json.data.enabled -eq $false) "elasticsearch adapter configured and disabled by default"

# V12: SMS and TOTP 2FA
$smsConfig = Invoke-Api -Method GET -Path "/api/system/sms/config" -Token $adminToken
Assert-True ($smsConfig.Status -eq 200 -and $smsConfig.Json.data.mode -eq "Log") "sms config available"
$smsSend = Invoke-Api -Method POST -Path "/api/system/sms/send" -Token $adminToken -Body @{ phone = "13800138000"; templateCode = "smoke"; content = "smoke sms code" }
Assert-True ($smsSend.Status -eq 200 -and $smsSend.Json.data.status -eq 1 -and $smsSend.Json.data.provider -eq "log") "send sms in log mode" ("status=$($smsSend.Status) content=$($smsSend.Content)")
$smsList = Invoke-Api -Method GET -Path "/api/system/sms?pageIndex=1&pageSize=10&keyword=smoke%20sms%20code" -Token $adminToken
Assert-True ($smsList.Status -eq 200 -and $smsList.Json.data.total -ge 1) "query sms logs"
$smsBad = Invoke-Api -Method POST -Path "/api/system/sms/send" -Token $adminToken -Body @{ phone = "abc"; content = "bad" }
Assert-True ($smsBad.Status -eq 400) "invalid sms phone rejected" ("actual=$($smsBad.Status)")
$totpSetup = Invoke-Api -Method POST -Path "/api/auth/totp/setup" -Token $adminToken
Assert-True ($totpSetup.Status -eq 200 -and $totpSetup.Json.data.secret -and $totpSetup.Json.data.otpauthUri -like "otpauth://totp/*") "totp setup returns secret and uri"
$totpEnableBad = Invoke-Api -Method POST -Path "/api/auth/totp/enable" -Token $adminToken -Body @{ code = "000000" }
Assert-True ($totpEnableBad.Status -eq 400) "totp invalid code rejected" ("actual=$($totpEnableBad.Status)")
$totpStatusBefore = Invoke-Api -Method GET -Path "/api/auth/totp/status" -Token $adminToken
Assert-True ($totpStatusBefore.Status -eq 200 -and $totpStatusBefore.Json.data.enabled -eq $false) "totp status disabled before enable" ("actual=$($totpStatusBefore.Status) content=$($totpStatusBefore.Content)")
$totpCode1 = Get-TotpCode -Secret $totpSetup.Json.data.secret
$totpEnable = Invoke-Api -Method POST -Path "/api/auth/totp/enable" -Token $adminToken -Body @{ code = $totpCode1 }
Assert-True ($totpEnable.Status -eq 200) "totp enable with valid code" ("actual=$($totpEnable.Status) content=$($totpEnable.Content)")
$totpStatusOn = Invoke-Api -Method GET -Path "/api/auth/totp/status" -Token $adminToken
Assert-True ($totpStatusOn.Status -eq 200 -and $totpStatusOn.Json.data.enabled -eq $true) "totp status enabled after enable" ("actual=$($totpStatusOn.Status) content=$($totpStatusOn.Content)")
$totpCode2 = Get-TotpCode -Secret $totpSetup.Json.data.secret
$totpDisable = Invoke-Api -Method POST -Path "/api/auth/totp/disable" -Token $adminToken -Body @{ code = $totpCode2 }
Assert-True ($totpDisable.Status -eq 200) "totp disable with valid code" ("actual=$($totpDisable.Status) content=$($totpDisable.Content)")
$totpStatusOff = Invoke-Api -Method GET -Path "/api/auth/totp/status" -Token $adminToken
Assert-True ($totpStatusOff.Status -eq 200 -and $totpStatusOff.Json.Data.enabled -eq $false) "totp status disabled after disable" ("actual=$($totpStatusOff.Status) content=$($totpStatusOff.Content)")
$oauthProviders = Invoke-Api -Method GET -Path "/api/auth/oauth/providers"
Assert-True ($oauthProviders.Status -eq 200 -and ($oauthProviders.Json.data | Where-Object { $_.name -eq "github" })) "oauth providers listed"
$oauthDisabled = Invoke-Api -Method GET -Path "/api/auth/oauth/github/authorize-url"
Assert-True ($oauthDisabled.Status -eq 400) "disabled oauth provider rejected" ("actual=$($oauthDisabled.Status)")

$loginExport = Invoke-Api -Method GET -Path "/api/system/logs/login/export" -Token $adminToken
Assert-True ($loginExport.Status -eq 200 -and $loginExport.Content -match "账号") "export login logs csv" ("status=$($loginExport.Status)")
$operationExport = Invoke-Api -Method GET -Path "/api/system/logs/operation/export" -Token $adminToken
Assert-True ($operationExport.Status -eq 200 -and $operationExport.Content -match "模块") "export operation logs csv" ("status=$($operationExport.Status)")
$emailTaskPayload2 = @{ to = "async@example.com"; subject = "Async Email Task"; body = "async body"; isHtml = $false } | ConvertTo-Json -Compress
$emailTaskCreate2 = Invoke-Api -Method POST -Path "/api/monitor/tasks" -Token $adminToken -Body @{ taskType = "send-email"; payload = $emailTaskPayload2 }
$emailTaskId2 = $emailTaskCreate2.Json.data
$emailTaskData2 = $null
for ($i = 0; $i -lt 20; $i++) {
    Start-Sleep -Milliseconds 200
    $emailTaskGet2 = Invoke-Api -Method GET -Path "/api/monitor/tasks/$emailTaskId2" -Token $adminToken
    $emailTaskData2 = $emailTaskGet2.Json.data
    if ($emailTaskData2.status -eq 2 -or $emailTaskData2.status -eq 3) { break }
}
Assert-True ($emailTaskCreate2.Status -eq 200 -and $emailTaskData2.status -eq 2 -and $emailTaskData2.result -like "email sent*") "async email task succeeds" ("status=$($emailTaskData2.status) result=$($emailTaskData2.result)")
$asyncTemplateCode = "smoke_tpl_async_$suffix"
$asyncTemplateCreate = Invoke-Api -Method POST -Path "/api/system/email-templates" -Token $adminToken -Body @{ code = $asyncTemplateCode; name = "Async Template"; subject = "Hi {{name}}"; body = "Async {{name}} body"; isHtml = $false; status = 1 }
Assert-True ($asyncTemplateCreate.Status -eq 200) "create async email template"
$templateTaskPayload = @{ to = "template@example.com"; templateCode = $asyncTemplateCode; variables = @{ name = "Async Template User" }; account = "task-queue" } | ConvertTo-Json -Compress -Depth 5
$templateTaskCreate = Invoke-Api -Method POST -Path "/api/monitor/tasks" -Token $adminToken -Body @{ taskType = "send-email-template"; payload = $templateTaskPayload }
$templateTaskId = $templateTaskCreate.Json.data
$templateTaskData = $null
for ($i = 0; $i -lt 20; $i++) {
    Start-Sleep -Milliseconds 200
    $templateTaskGet = Invoke-Api -Method GET -Path "/api/monitor/tasks/$templateTaskId" -Token $adminToken
    $templateTaskData = $templateTaskGet.Json.data
    if ($templateTaskData.status -eq 2 -or $templateTaskData.status -eq 3) { break }
}
Assert-True ($templateTaskCreate.Status -eq 200 -and $templateTaskData.status -eq 2 -and $templateTaskData.result -like "template email sent*") "async template email task succeeds" ("status=$($templateTaskData.status) result=$($templateTaskData.result) error=$($templateTaskData.error)")

$robotConfig = Invoke-Api -Method GET -Path "/api/system/robots/config" -Token $adminToken
Assert-True ($robotConfig.Status -eq 200 -and $robotConfig.Json.data.mode -eq "Log") "robot config available"
$robotTest = Invoke-Api -Method POST -Path "/api/system/robots/test" -Token $adminToken -Body @{ channel = "dingtalk"; content = "smoke robot message" }
Assert-True ($robotTest.Status -eq 200 -and $robotTest.Json.data.mode -eq "Log") "robot notify log mode"
$robotBad = Invoke-Api -Method POST -Path "/api/system/robots/test" -Token $adminToken -Body @{ channel = "unknown"; content = "bad" }
Assert-True ($robotBad.Status -eq 400) "robot unknown channel rejected"

# V14: Guomi SM3 / SM4
$sm3 = Invoke-Api -Method POST -Path "/api/tools/sm3" -Token $adminToken -Body @{ text = "abc" }
Assert-True ($sm3.Status -eq 200 -and $sm3.Json.data.result -eq "66c7f0f462eeedd9d1f2d46bdc10e4e24167c4875cf2f7a2297da02b8f4ba8e0") "sm3 standard vector" ("status=$($sm3.Status) result=$($sm3.Json.data.result)")
$sm4Key = "0123456789abcdeffedcba9876543210"
$sm4Iv = "00000000000000000000000000000000"
$sm4Enc = Invoke-Api -Method POST -Path "/api/tools/sm4/encrypt" -Token $adminToken -Body @{ text = "LunarXanadu SM4 test"; key = $sm4Key; mode = "CBC"; iv = $sm4Iv }
Assert-True ($sm4Enc.Status -eq 200 -and $sm4Enc.Json.data.result.Length -eq 64) "sm4 cbc encrypt" ("status=$($sm4Enc.Status) result=$($sm4Enc.Json.data.result)")
$sm4Dec = Invoke-Api -Method POST -Path "/api/tools/sm4/decrypt" -Token $adminToken -Body @{ text = $sm4Enc.Json.data.result; key = $sm4Key; mode = "CBC"; iv = $sm4Iv }
Assert-True ($sm4Dec.Status -eq 200 -and $sm4Dec.Json.data.result -eq "LunarXanadu SM4 test") "sm4 cbc decrypt roundtrip" ("status=$($sm4Dec.Status) result=$($sm4Dec.Json.data.result)")
$sm4Ecb = Invoke-Api -Method POST -Path "/api/tools/sm4/encrypt" -Token $adminToken -Body @{ text = "ECB mode"; key = $sm4Key; mode = "ECB" }
Assert-True ($sm4Ecb.Status -eq 200 -and $sm4Ecb.Json.data.mode -eq "ECB") "sm4 ecb encrypt"
$sm4BadKey = Invoke-Api -Method POST -Path "/api/tools/sm4/encrypt" -Token $adminToken -Body @{ text = "bad"; key = "short"; mode = "ECB" }
Assert-True ($sm4BadKey.Status -eq 400) "sm4 invalid key rejected" ("actual=$($sm4BadKey.Status)")

# V13: approval workflow and online forms
$approvalBadFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{ name = "Bad Flow"; code = "smoke_bad_$suffix"; nodesJson = "not-json"; status = 1 }
Assert-True ($approvalBadFlow.Status -eq 400) "invalid approval nodes rejected" ("actual=$($approvalBadFlow.Status)")
$approvalNodes = '[{"name":"部门审批","mode":"all","approvers":[1],"cc":[]}]'
$approvalFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{ name = "Smoke 请假流程"; code = "smoke_leave_$suffix"; description = "smoke"; nodesJson = $approvalNodes; status = 1 }
Assert-True ($approvalFlow.Status -eq 200 -and $approvalFlow.Json.data -gt 0) "create approval flow" ("status=$($approvalFlow.Status) content=$($approvalFlow.Content)")
$approvalFlowId = $approvalFlow.Json.data
$approvalFlowList = Invoke-Api -Method GET -Path "/api/approval/flows?pageIndex=1&pageSize=10&keyword=smoke_leave" -Token $adminToken
Assert-True ($approvalFlowList.Status -eq 200 -and $approvalFlowList.Json.data.total -ge 1) "query approval flows"
$approvalStart = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $approvalFlowId; title = "Smoke 审批申请"; content = "smoke content" }
Assert-True ($approvalStart.Status -eq 200 -and $approvalStart.Json.data.status -eq 0) "start approval instance" ("status=$($approvalStart.Status) content=$($approvalStart.Content)")
$approvalInstanceId = $approvalStart.Json.data.id
$approvalTasks = Invoke-Api -Method GET -Path "/api/approval/tasks/mine?pageIndex=1&pageSize=50" -Token $adminToken
$approvalTask = $approvalTasks.Json.data.items | Where-Object { $_.instanceId -eq $approvalInstanceId } | Select-Object -First 1
Assert-True ($approvalTasks.Status -eq 200 -and $null -ne $approvalTask) "approval task assigned"
$approvalHandle = Invoke-Api -Method POST -Path "/api/approval/tasks/$($approvalTask.id)/handle" -Token $adminToken -Body @{ approved = $true; comment = "同意" }
Assert-True ($approvalHandle.Status -eq 200 -and $approvalHandle.Json.data.instance.status -eq 1) "approve task completes instance" ("status=$($approvalHandle.Status) content=$($approvalHandle.Content)")
$approvalDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$approvalInstanceId" -Token $adminToken
Assert-True ($approvalDetail.Status -eq 200 -and $approvalDetail.Json.data.records.Count -ge 2) "approval detail records"
$approvalMine = Invoke-Api -Method GET -Path "/api/approval/instances/mine?pageIndex=1&pageSize=10" -Token $adminToken
Assert-True ($approvalMine.Status -eq 200 -and $approvalMine.Json.data.total -ge 1) "my approvals listed"
$approvalStart2 = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $approvalFlowId; title = "Smoke 撤回申请"; content = "to withdraw" }
$approvalWithdraw = Invoke-Api -Method POST -Path "/api/approval/instances/$($approvalStart2.Json.data.id)/withdraw" -Token $adminToken
Assert-True ($approvalWithdraw.Status -eq 200) "withdraw approval instance"
$formSchema = '[{"key":"userName","label":"姓名","type":"text","required":true,"options":[]},{"key":"age","label":"年龄","type":"number","required":false,"options":[]},{"key":"level","label":"级别","type":"select","required":false,"options":["A","B"]}]'
$formCreate = Invoke-Api -Method POST -Path "/api/system/forms" -Token $adminToken -Body @{ name = "Smoke 登记表"; code = "smoke_form_$suffix"; description = "smoke"; schemaJson = $formSchema; status = 1 }
Assert-True ($formCreate.Status -eq 200 -and $formCreate.Json.data -gt 0) "create online form" ("status=$($formCreate.Status) content=$($formCreate.Content)")
$formId = $formCreate.Json.data
$formList = Invoke-Api -Method GET -Path "/api/system/forms?pageIndex=1&pageSize=10&keyword=smoke_form" -Token $adminToken
Assert-True ($formList.Status -eq 200 -and $formList.Json.data.total -ge 1) "query online forms"
$formSubmitBad = Invoke-Api -Method POST -Path "/api/system/forms/$formId/data" -Token $adminToken -Body @{ data = @{ age = 18 } }
Assert-True ($formSubmitBad.Status -eq 400) "required form field validated" ("actual=$($formSubmitBad.Status)")
$formSubmit = Invoke-Api -Method POST -Path "/api/system/forms/$formId/data" -Token $adminToken -Body @{ data = @{ userName = "Smoke User"; age = 18; level = "A" } }
Assert-True ($formSubmit.Status -eq 200 -and $formSubmit.Json.data.dataJson -match "Smoke User") "submit online form data" ("status=$($formSubmit.Status) content=$($formSubmit.Content)")
$formDataList = Invoke-Api -Method GET -Path "/api/system/forms/data?pageIndex=1&pageSize=10&formId=$formId" -Token $adminToken
Assert-True ($formDataList.Status -eq 200 -and $formDataList.Json.data.total -ge 1) "query online form data"

# V14: approval conditions, ratio, transfer/add-sign and form data edit/export/delete
$formDataId = $formSubmit.Json.data.id
$formUpdate = Invoke-Api -Method PUT -Path "/api/system/forms/data/$formDataId" -Token $adminToken -Body @{ data = @{ userName = "Smoke Updated"; age = 20; level = "B" } }
Assert-True ($formUpdate.Status -eq 200 -and $formUpdate.Json.data.dataJson -match "Smoke Updated") "update online form data" ("status=$($formUpdate.Status) content=$($formUpdate.Content)")
$formExport = Invoke-Api -Method GET -Path "/api/system/forms/data/export?formId=$formId" -Token $adminToken
Assert-True ($formExport.Status -eq 200 -and $formExport.Content -match "姓名" -and $formExport.Content -match "Smoke Updated") "export online form data csv" ("status=$($formExport.Status)")
$formDeleteData = Invoke-Api -Method DELETE -Path "/api/system/forms/data/$formDataId" -Token $adminToken
$formDataAfterDelete = Invoke-Api -Method GET -Path "/api/system/forms/data?pageIndex=1&pageSize=10&formId=$formId" -Token $adminToken
Assert-True ($formDeleteData.Status -eq 200 -and $formDataAfterDelete.Json.data.total -eq 0) "delete online form data"

$badRatioNodes = '[{"name":"比例","mode":"ratio","approveRatio":1.5,"approvers":[1]}]'
$badRatioFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{ name = "Bad Ratio Flow"; code = "smoke_bad_ratio_$suffix"; nodesJson = $badRatioNodes; status = 1 }
Assert-True ($badRatioFlow.Status -eq 400) "invalid approval ratio rejected" ("actual=$($badRatioFlow.Status)")
$badConditionNodes = '[{"name":"条件","mode":"any","approvers":[1],"condition":{"field":"days","operator":"unknown","value":1}}]'
$badConditionFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{ name = "Bad Condition Flow"; code = "smoke_bad_cond_$suffix"; nodesJson = $badConditionNodes; status = 1 }
Assert-True ($badConditionFlow.Status -eq 400) "invalid approval condition rejected" ("actual=$($badConditionFlow.Status)")

$enhancedNodeList = @(
    @{ name = "大额审批"; mode = "any"; approvers = @(1); cc = @(); condition = @{ field = "days"; operator = "gt"; value = 3 } },
    @{ name = "比例会签"; mode = "ratio"; approveRatio = 0.6; approvers = @(1, [long]$smokeUserId); cc = @(); condition = @{ field = "days"; operator = "gte"; value = 3 } },
    @{ name = "普通审批"; mode = "any"; approvers = @(1); cc = @(); condition = @{ field = "days"; operator = "lt"; value = 3 } }
)
$enhancedNodesJson = "[" + (($enhancedNodeList | ForEach-Object { $_ | ConvertTo-Json -Depth 6 -Compress }) -join ",") + "]"
$enhancedFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{ name = "Smoke 增强审批"; code = "smoke_adv_$suffix"; nodesJson = $enhancedNodesJson; status = 1 }
Assert-True ($enhancedFlow.Status -eq 200 -and $enhancedFlow.Json.data -gt 0) "create advanced approval flow" ("status=$($enhancedFlow.Status) content=$($enhancedFlow.Content)")
$enhancedFlowId = $enhancedFlow.Json.data

$startLarge = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $enhancedFlowId; title = "Smoke 大额申请"; content = "days 5"; variablesJson = '{"days":5}' }
Assert-True ($startLarge.Status -eq 200 -and $startLarge.Json.data.status -eq 0 -and $startLarge.Json.data.currentNode -eq 0) "start conditional approval" ("status=$($startLarge.Status) content=$($startLarge.Content)")
$largeInstanceId = $startLarge.Json.data.id
$largeTasks1 = Invoke-Api -Method GET -Path "/api/approval/tasks/mine?pageIndex=1&pageSize=50" -Token $adminToken
$largeTask1 = $largeTasks1.Json.data.items | Where-Object { $_.instanceId -eq $largeInstanceId } | Select-Object -First 1
$largeHandle1 = Invoke-Api -Method POST -Path "/api/approval/tasks/$($largeTask1.id)/handle" -Token $adminToken -Body @{ approved = $true; comment = "一级通过" }
Assert-True ($largeHandle1.Status -eq 200 -and $largeHandle1.Json.data.instance.status -eq 0 -and $largeHandle1.Json.data.instance.currentNode -eq 1) "conditional approval advances to ratio node" ("status=$($largeHandle1.Status) content=$($largeHandle1.Content)")
$largeTasks2 = Invoke-Api -Method GET -Path "/api/approval/tasks/mine?pageIndex=1&pageSize=50" -Token $adminToken
$largeTask2 = $largeTasks2.Json.data.items | Where-Object { $_.instanceId -eq $largeInstanceId -and $_.nodeIndex -eq 1 } | Select-Object -First 1
$largeHandle2 = Invoke-Api -Method POST -Path "/api/approval/tasks/$($largeTask2.id)/handle" -Token $adminToken -Body @{ approved = $true; comment = "比例一票" }
Assert-True ($largeHandle2.Status -eq 200 -and $largeHandle2.Json.data.instance.status -eq 0 -and $largeHandle2.Json.data.instance.currentNode -eq 1) "ratio node waits for threshold" ("status=$($largeHandle2.Status) content=$($largeHandle2.Content)")
$largeWithdraw = Invoke-Api -Method POST -Path "/api/approval/instances/$largeInstanceId/withdraw" -Token $adminToken
Assert-True ($largeWithdraw.Status -eq 200) "withdraw ratio approval"

$startSmall = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $enhancedFlowId; title = "Smoke 小额申请"; variablesJson = '{"days":1}' }
Assert-True ($startSmall.Status -eq 200 -and $startSmall.Json.data.currentNode -eq 2) "conditional approval skips non-matching nodes" ("status=$($startSmall.Status) content=$($startSmall.Content)")
$smallInstanceId = $startSmall.Json.data.id
$smallDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$smallInstanceId" -Token $adminToken
$skipCount = @($smallDetail.Json.data.records | Where-Object { $_.action -eq "skip" }).Count
Assert-True ($smallDetail.Status -eq 200 -and $skipCount -eq 2) "skipped nodes recorded" ("skips=$skipCount")
$smallTasks = Invoke-Api -Method GET -Path "/api/approval/tasks/mine?pageIndex=1&pageSize=50" -Token $adminToken
$smallTask = $smallTasks.Json.data.items | Where-Object { $_.instanceId -eq $smallInstanceId } | Select-Object -First 1
$smallAddSign = Invoke-Api -Method POST -Path "/api/approval/tasks/$($smallTask.id)/add-sign" -Token $adminToken -Body @{ userId = [long]$smokeUserId }
Assert-True ($smallAddSign.Status -eq 200) "add-sign approval task" ("status=$($smallAddSign.Status) content=$($smallAddSign.Content)")
$smallHandle = Invoke-Api -Method POST -Path "/api/approval/tasks/$($smallTask.id)/handle" -Token $adminToken -Body @{ approved = $true; comment = "通过" }
Assert-True ($smallHandle.Status -eq 200 -and $smallHandle.Json.data.instance.status -eq 1) "or-sign approval completes and closes extra task" ("status=$($smallHandle.Status) content=$($smallHandle.Content)")

$startTransfer = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $enhancedFlowId; title = "Smoke 转交申请"; variablesJson = '{"days":1}' }
$transferInstanceId = $startTransfer.Json.data.id
$transferTasks = Invoke-Api -Method GET -Path "/api/approval/tasks/mine?pageIndex=1&pageSize=50" -Token $adminToken
$transferTask = $transferTasks.Json.data.items | Where-Object { $_.instanceId -eq $transferInstanceId } | Select-Object -First 1
$transferResult = Invoke-Api -Method POST -Path "/api/approval/tasks/$($transferTask.id)/transfer" -Token $adminToken -Body @{ userId = [long]$smokeUserId; comment = "请协助处理" }
Assert-True ($transferResult.Status -eq 200) "transfer approval task" ("status=$($transferResult.Status) content=$($transferResult.Content)")
$afterTransferTasks = Invoke-Api -Method GET -Path "/api/approval/tasks/mine?pageIndex=1&pageSize=50" -Token $adminToken
$stillOwned = @($afterTransferTasks.Json.data.items | Where-Object { $_.id -eq $transferTask.id }).Count
Assert-True ($stillOwned -eq 0) "transferred task removed from my todo"
$transferWithdraw = Invoke-Api -Method POST -Path "/api/approval/instances/$transferInstanceId/withdraw" -Token $adminToken
Assert-True ($transferWithdraw.Status -eq 200) "withdraw transferred approval"

# V15: SM2 sign/verify/encrypt/decrypt
$sm2Key = Invoke-Api -Method POST -Path "/api/tools/sm2/keypair" -Token $adminToken
Assert-True ($sm2Key.Status -eq 200 -and $sm2Key.Json.data.privateKey.Length -eq 64 -and $sm2Key.Json.data.publicKey.Length -eq 128) "sm2 generate keypair" ("status=$($sm2Key.Status)")
$sm2Private = $sm2Key.Json.data.privateKey
$sm2Public = $sm2Key.Json.data.publicKey
$sm2Sign = Invoke-Api -Method POST -Path "/api/tools/sm2/sign" -Token $adminToken -Body @{ text = "LunarXanadu SM2"; privateKey = $sm2Private }
Assert-True ($sm2Sign.Status -eq 200 -and $sm2Sign.Json.data.result.Length -eq 128) "sm2 sign" ("status=$($sm2Sign.Status) content=$($sm2Sign.Content)")
$sm2Signature = $sm2Sign.Json.data.result
$sm2Verify = Invoke-Api -Method POST -Path "/api/tools/sm2/verify" -Token $adminToken -Body @{ text = "LunarXanadu SM2"; publicKey = $sm2Public; signature = $sm2Signature }
Assert-True ($sm2Verify.Status -eq 200 -and $sm2Verify.Json.data -eq $true) "sm2 verify" ("status=$($sm2Verify.Status) content=$($sm2Verify.Content)")
$sm2VerifyBad = Invoke-Api -Method POST -Path "/api/tools/sm2/verify" -Token $adminToken -Body @{ text = "LunarXanadu SM2 tampered"; publicKey = $sm2Public; signature = $sm2Signature }
Assert-True ($sm2VerifyBad.Status -eq 200 -and $sm2VerifyBad.Json.data -eq $false) "sm2 verify tampered text fails"
$sm2StdVerify = Invoke-Api -Method POST -Path "/api/tools/sm2/verify" -Token $adminToken -Body @{
    text = "message digest"
    publicKey = "09F9DF311E5421A150DD7D161E4BC5C672179FAD1833FC076BB08FF356F35020CCEA490CE26775A52DC6EA718CC1AA600AED05FBF35E084A6632F6072DA9AD13"
    signature = "F5A03B0648D2C4630EEAC513E1BB81A15944DA3827D5B74143AC7EACEEE720B3B1B6AA29DF212FD8763182BC0D421CA1BB9038FD1F7F42D4840B69C485BBC1AA"
}
Assert-True ($sm2StdVerify.Status -eq 200 -and $sm2StdVerify.Json.data -eq $true) "sm2 standard signature vector" ("status=$($sm2StdVerify.Status) content=$($sm2StdVerify.Content)")
$sm2Encrypt = Invoke-Api -Method POST -Path "/api/tools/sm2/encrypt" -Token $adminToken -Body @{ text = "LunarXanadu SM2 加解密"; publicKey = $sm2Public }
Assert-True ($sm2Encrypt.Status -eq 200 -and $sm2Encrypt.Json.data.result.Length -ge 128) "sm2 encrypt" ("status=$($sm2Encrypt.Status) content=$($sm2Encrypt.Content)")
$sm2Decrypt = Invoke-Api -Method POST -Path "/api/tools/sm2/decrypt" -Token $adminToken -Body @{ cipher = $sm2Encrypt.Json.data.result; privateKey = $sm2Private }
Assert-True ($sm2Decrypt.Status -eq 200 -and $sm2Decrypt.Json.data.result -eq "LunarXanadu SM2 加解密") "sm2 decrypt roundtrip" ("status=$($sm2Decrypt.Status) content=$($sm2Decrypt.Content)")
$sm2WrongKey = Invoke-Api -Method POST -Path "/api/tools/sm2/keypair" -Token $adminToken
$sm2DecryptBad = Invoke-Api -Method POST -Path "/api/tools/sm2/decrypt" -Token $adminToken -Body @{ cipher = $sm2Encrypt.Json.data.result; privateKey = $sm2WrongKey.Json.data.privateKey }
Assert-True ($sm2DecryptBad.Status -eq 400) "sm2 decrypt wrong key rejected" ("actual=$($sm2DecryptBad.Status)")
$sm2BadPrivate = Invoke-Api -Method POST -Path "/api/tools/sm2/sign" -Token $adminToken -Body @{ text = "bad"; privateKey = "short" }
Assert-True ($sm2BadPrivate.Status -eq 400) "sm2 invalid private key rejected" ("actual=$($sm2BadPrivate.Status)")

# V16: payment (WeChat Pay / Alipay)
$payConfig = Invoke-Api -Method GET -Path "/api/pay/config" -Token $adminToken
Assert-True ($payConfig.Status -eq 200 -and @($payConfig.Json.data.channels).Count -eq 2 -and ($payConfig.Json.data.channels | Where-Object { $_.channel -eq "wechat" }).mode -eq "Mock") "pay config channels available"
$payOrder = Invoke-Api -Method POST -Path "/api/pay/orders" -Token $adminToken -Body @{ channel = "wechat"; subject = "Smoke 商品"; amount = 12.34; remark = "smoke" }
Assert-True ($payOrder.Status -eq 200 -and $payOrder.Json.data.status -eq 0 -and $payOrder.Json.data.payParams -match "mockpay") "create wechat pay order" ("status=$($payOrder.Status) content=$($payOrder.Content)")
$payOrderId = $payOrder.Json.data.id
$payOrderNo = $payOrder.Json.data.outTradeNo
$payMock = Invoke-Api -Method POST -Path "/api/pay/orders/$payOrderId/mock-pay" -Token $adminToken
Assert-True ($payMock.Status -eq 200 -and $payMock.Json.data.status -eq 1 -and $payMock.Json.data.transactionId -like "MOCK*") "mock pay wechat order" ("status=$($payMock.Status) content=$($payMock.Content)")
$payRefund = Invoke-Api -Method POST -Path "/api/pay/orders/$payOrderId/refund" -Token $adminToken
Assert-True ($payRefund.Status -eq 200 -and $payRefund.Json.data.status -eq 2) "refund pay order" ("status=$($payRefund.Status) content=$($payRefund.Content)")
$payOrderList = Invoke-Api -Method GET -Path "/api/pay/orders?pageIndex=1&pageSize=10&keyword=Smoke%20%E5%95%86%E5%93%81" -Token $adminToken
Assert-True ($payOrderList.Status -eq 200 -and $payOrderList.Json.data.total -ge 1) "query pay orders"
$aliOrder = Invoke-Api -Method POST -Path "/api/pay/orders" -Token $adminToken -Body @{ channel = "alipay"; subject = "Smoke 支付宝商品"; amount = 8.8 }
Assert-True ($aliOrder.Status -eq 200 -and $aliOrder.Json.data.channel -eq "alipay") "create alipay order"
$aliNotify = Invoke-Api -Method POST -Path "/api/pay/notify/alipay?outTradeNo=$($aliOrder.Json.data.outTradeNo)&trade_no=ALI_SMOKE_001"
$aliOrderAfter = Invoke-Api -Method GET -Path "/api/pay/orders/$($aliOrder.Json.data.id)" -Token $adminToken
Assert-True ($aliNotify.Status -eq 200 -and $aliOrderAfter.Json.data.status -eq 1 -and $aliOrderAfter.Json.data.transactionId -eq "ALI_SMOKE_001") "alipay mock notify marks paid"
$wxNotifyOrder = Invoke-Api -Method POST -Path "/api/pay/orders" -Token $adminToken -Body @{ channel = "wechat"; subject = "Smoke 回调订单"; amount = 1.23 }
$wxNotify = Invoke-Api -Method POST -Path "/api/pay/notify/wechat" -Body @{ outTradeNo = $wxNotifyOrder.Json.data.outTradeNo; transactionId = "WX_SMOKE_001" }
$wxNotifyAfter = Invoke-Api -Method GET -Path "/api/pay/orders/$($wxNotifyOrder.Json.data.id)" -Token $adminToken
Assert-True ($wxNotify.Status -eq 200 -and $wxNotifyAfter.Json.data.status -eq 1 -and $wxNotifyAfter.Json.data.transactionId -eq "WX_SMOKE_001") "wechat mock notify marks paid"
$payBadAmount = Invoke-Api -Method POST -Path "/api/pay/orders" -Token $adminToken -Body @{ channel = "wechat"; subject = "Bad"; amount = 0 }
Assert-True ($payBadAmount.Status -eq 400) "pay invalid amount rejected" ("actual=$($payBadAmount.Status)")

# V16: WeChat login and official account signature verify
$wxConfig = Invoke-Api -Method GET -Path "/api/auth/wechat/config"
Assert-True ($wxConfig.Status -eq 200 -and $wxConfig.Json.data.enabled -eq $true -and $wxConfig.Json.data.mode -eq "Mock") "wechat config available"
$wxLogin = Invoke-Api -Method POST -Path "/api/auth/wechat/login" -Body @{ code = "smoke_wx_code"; nickname = "微信测试用户" }
Assert-True ($wxLogin.Status -eq 200 -and $wxLogin.Json.data.accessToken) "wechat mock login returns token" ("status=$($wxLogin.Status) content=$($wxLogin.Content)")
$wxTs = "1700000000"
$wxNonce = "smoke123"
$wxRaw = "1700000000`nlunarxanadu`nsmoke123"
$wxSha1 = [System.Security.Cryptography.SHA1]::Create()
$wxSig = -join ($wxSha1.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($wxRaw)) | ForEach-Object { $_.ToString("x2") })
$wxVerify = Invoke-Api -Method GET -Path "/api/auth/wechat/verify?signature=$wxSig&timestamp=$wxTs&nonce=$wxNonce&echostr=hello_wx"
Assert-True ($wxVerify.Status -eq 200 -and $wxVerify.Content -eq "hello_wx") "wechat server signature verified" ("status=$($wxVerify.Status) content=$($wxVerify.Content)")
$wxVerifyBad = Invoke-Api -Method GET -Path "/api/auth/wechat/verify?signature=bad&timestamp=$wxTs&nonce=$wxNonce&echostr=hello_wx"
Assert-True ($wxVerifyBad.Status -eq 400) "wechat invalid signature rejected" ("actual=$($wxVerifyBad.Status)")

# V16: print templates
$printTemplate = Invoke-Api -Method POST -Path "/api/system/print-templates" -Token $adminToken -Body @{ name = "Smoke 打印模板"; code = "smoke_print_$suffix"; content = "<h1>{{title}}</h1><p>{{name}}</p>"; remark = "smoke"; status = 1 }
Assert-True ($printTemplate.Status -eq 200 -and $printTemplate.Json.data -gt 0) "create print template" ("status=$($printTemplate.Status) content=$($printTemplate.Content)")
$printId = $printTemplate.Json.data
$printRender = Invoke-Api -Method POST -Path "/api/system/print-templates/render" -Token $adminToken -Body @{ templateId = $printId; variables = @{ title = "打印通知"; name = "<b>张三</b>" } }
Assert-True ($printRender.Status -eq 200 -and $printRender.Json.data.html -match "打印通知" -and $printRender.Json.data.html -match "&lt;b&gt;张三&lt;/b&gt;") "render print template and escape variables" ("status=$($printRender.Status) content=$($printRender.Content)")
$printUpdate = Invoke-Api -Method PUT -Path "/api/system/print-templates/$printId" -Token $adminToken -Body @{ name = "Smoke 打印模板更新"; code = "smoke_print_$suffix"; content = "<h2>{{title}}</h2>"; status = 1 }
$printList = Invoke-Api -Method GET -Path "/api/system/print-templates?pageIndex=1&pageSize=10&keyword=smoke_print" -Token $adminToken
Assert-True ($printUpdate.Status -eq 200 -and $printList.Json.data.total -ge 1) "update and query print template"
$printDelete = Invoke-Api -Method DELETE -Path "/api/system/print-templates/$printId" -Token $adminToken
$printDeleted = Invoke-Api -Method GET -Path "/api/system/print-templates/$printId" -Token $adminToken
Assert-True ($printDelete.Status -eq 200 -and $printDeleted.Status -eq 404) "delete print template"

# V25: 打印模板绑定菜单数据源、结构化布局渲染与 PDF 输出
$printableMenus = Invoke-Api -Method GET -Path "/api/system/print-templates/printable-menus" -Token $adminToken
$printableMenuIds = @($printableMenus.Json.data | ForEach-Object { $_.id })
Assert-True ($printableMenus.Status -eq 200 -and ($printableMenuIds -contains $printMenuId)) "printable menus include bound menu" ("status=$($printableMenus.Status)")
$printMenuSource = Invoke-Api -Method GET -Path "/api/system/print-templates/menu-source/$printMenuId" -Token $adminToken
$printSourceFieldNames = @($printMenuSource.Json.data.fields | ForEach-Object { $_.name })
Assert-True ($printMenuSource.Status -eq 200 -and ($printSourceFieldNames -contains "account") -and @($printMenuSource.Json.data.sampleRows).Count -ge 1) "menu source returns fields and sample rows" ("status=$($printMenuSource.Status) content=$($printMenuSource.Content)")
$printSourceBindings = @($printMenuSource.Json.data.bindings)
$printDetailSource = $printSourceBindings | Where-Object { $_.name -eq "表体" } | Select-Object -First 1
Assert-True ($printSourceBindings.Count -eq 2 -and $printSourceBindings[0].isMaster -eq $true -and $null -ne $printDetailSource -and @($printDetailSource.fields | ForEach-Object { $_.name }) -contains "role_id") "menu source returns master and detail bindings" ("bindings=$($printSourceBindings.Count) content=$($printMenuSource.Content)")
$printSampleAccount = [string]$printMenuSource.Json.data.sampleRows[0].account
$printSampleId = [long]$printMenuSource.Json.data.sampleRows[0].id
$structuredLayout = @{
    paperSize = "A4"; orientation = "portrait"; marginMm = 12; title = "Smoke 用户打印"
    infoFields = @(@{ field = "account"; label = "账号" })
    tableColumns = @(
        @{ field = "account"; label = "账号"; width = 30; align = "left" },
        @{ field = "name"; label = "姓名"; width = 40; align = "left" }
    )
    footerText = "内部单据"; showPrintTime = $true; showPageNumber = $true
}
$designPreview = Invoke-Api -Method POST -Path "/api/system/print-templates/design-preview" -Token $adminToken -Body @{ menuId = $printMenuId; layoutConfig = $structuredLayout }
Assert-True ($designPreview.Status -eq 200 -and $designPreview.Json.data.html -match "printer-table" -and $designPreview.Json.data.html -match [regex]::Escape($printSampleAccount)) "print design preview renders structured html" ("status=$($designPreview.Status) content=$($designPreview.Content)")
$structuredTemplate = Invoke-Api -Method POST -Path "/api/system/print-templates" -Token $adminToken -Body @{
    name = "Smoke 结构化打印"; code = "smoke_structured_$suffix"; content = ""; menuId = $printMenuId; layoutConfig = $structuredLayout; status = 1
}
Assert-True ($structuredTemplate.Status -eq 200 -and $structuredTemplate.Json.data -gt 0) "create structured print template" ("status=$($structuredTemplate.Status) content=$($structuredTemplate.Content)")
$structuredTemplateId = $structuredTemplate.Json.data
$structuredRender = Invoke-Api -Method POST -Path "/api/system/print-templates/render" -Token $adminToken -Body @{ templateId = $structuredTemplateId; recordId = $printSampleId }
Assert-True ($structuredRender.Status -eq 200 -and $structuredRender.Json.data.html -match "printer-title" -and $structuredRender.Json.data.html -match [regex]::Escape($printSampleAccount)) "render structured template by record id" ("status=$($structuredRender.Status) content=$($structuredRender.Content)")
$badLayout = @{ paperSize = "A4"; orientation = "portrait"; marginMm = 12; tableColumns = @(@{ field = "not_exists_field"; label = "坏字段"; width = 20; align = "left" }) }
$badStructured = Invoke-Api -Method POST -Path "/api/system/print-templates" -Token $adminToken -Body @{ name = "Smoke 非法字段"; code = "smoke_bad_layout_$suffix"; menuId = $printMenuId; layoutConfig = $badLayout; status = 1 }
Assert-True ($badStructured.Status -eq 400) "structured template rejects unknown field" ("status=$($badStructured.Status) content=$($badStructured.Content)")
# V30: 打印模板绑定表体数据源，按主表记录关联查询表体明细行并渲染
$detailLayout = @{
    paperSize = "A4"; orientation = "portrait"; marginMm = 12; title = "Smoke 表体打印"
    infoFields = @(@{ field = "account"; label = "账号" })
    tableBinding = "表体"
    tableColumns = @(@{ field = "role_id"; label = "角色ID"; width = 40; align = "left" })
    footerText = ""; showPrintTime = $true; showPageNumber = $true
}
$detailDesignPreview = Invoke-Api -Method POST -Path "/api/system/print-templates/design-preview" -Token $adminToken -Body @{ menuId = $printMenuId; layoutConfig = $detailLayout; recordId = $printSampleId }
Assert-True ($detailDesignPreview.Status -eq 200 -and $detailDesignPreview.Json.data.html -match "角色ID" -and $detailDesignPreview.Json.data.html -match "printer-table" -and $detailDesignPreview.Json.data.html -notmatch "暂无数据") "print design preview renders detail binding rows" ("status=$($detailDesignPreview.Status) content=$($detailDesignPreview.Content)")
$detailTemplate = Invoke-Api -Method POST -Path "/api/system/print-templates" -Token $adminToken -Body @{
    name = "Smoke 表体打印模板"; code = "smoke_detail_$suffix"; content = ""; menuId = $printMenuId; layoutConfig = $detailLayout; status = 1
}
Assert-True ($detailTemplate.Status -eq 200 -and $detailTemplate.Json.data -gt 0) "create detail table print template" ("status=$($detailTemplate.Status) content=$($detailTemplate.Content)")
$detailTemplateId = $detailTemplate.Json.data
$detailRender = Invoke-Api -Method POST -Path "/api/system/print-templates/render" -Token $adminToken -Body @{ templateId = $detailTemplateId; recordId = $printSampleId }
Assert-True ($detailRender.Status -eq 200 -and $detailRender.Json.data.html -match "角色ID" -and $detailRender.Json.data.html -notmatch "暂无数据") "render template with detail table binding" ("status=$($detailRender.Status) content=$($detailRender.Content)")
Invoke-Api -Method DELETE -Path "/api/system/print-templates/$detailTemplateId" -Token $adminToken | Out-Null
$structuredPdfPath = Join-Path $env:TEMP ("smoke-structured-pdf-" + $suffix + ".pdf")
$structuredPdfBody = @{ templateId = $structuredTemplateId; recordId = $printSampleId } | ConvertTo-Json -Compress
$structuredPdfBase = $BaseUrl.TrimEnd("/")
Invoke-WebRequest -Uri "$structuredPdfBase/api/system/print-templates/render-pdf" -Method POST -Headers @{ Authorization = "Bearer $adminToken" } -ContentType "application/json; charset=utf-8" -Body $structuredPdfBody -OutFile $structuredPdfPath -UseBasicParsing | Out-Null
$structuredPdfBytes = [System.IO.File]::ReadAllBytes($structuredPdfPath)
$structuredPdfHeader = [System.Text.Encoding]::ASCII.GetString($structuredPdfBytes[0..4])
Assert-True ($structuredPdfHeader -eq "%PDF-" -and $structuredPdfBytes.Length -gt 1000) "render structured template to server-side pdf" ("header=$structuredPdfHeader length=$($structuredPdfBytes.Length)")
Remove-Item -Path $structuredPdfPath -Force -ErrorAction SilentlyContinue
Invoke-Api -Method DELETE -Path "/api/system/print-templates/$structuredTemplateId" -Token $adminToken | Out-Null
Invoke-Api -Method DELETE -Path "/api/system/menus/$printMenuId" -Token $adminToken | Out-Null

# V16: MQTT adapter
$mqttStatus = Invoke-Api -Method GET -Path "/api/system/mqtt/status" -Token $adminToken
Assert-True ($mqttStatus.Status -eq 200 -and $mqttStatus.Json.data.enabled -eq $true -and $mqttStatus.Json.data.mode -eq "Log") "mqtt status available" ("status=$($mqttStatus.Status)")
$mqttPublish = Invoke-Api -Method POST -Path "/api/system/mqtt/publish" -Token $adminToken -Body @{ payload = "smoke mqtt payload"; eventName = "SmokeMqttEvent" }
Assert-True ($mqttPublish.Status -eq 200 -and $mqttPublish.Json.data.mode -eq "Log" -and $mqttPublish.Json.data.topic -eq "lunarxanadu/events") "mqtt publish in log mode" ("status=$($mqttPublish.Status) content=$($mqttPublish.Content)")
$mqttEvents = Invoke-Api -Method GET -Path "/api/monitor/events?pageIndex=1&pageSize=10&keyword=SmokeMqttEvent" -Token $adminToken
Assert-True ($mqttEvents.Status -eq 200 -and $mqttEvents.Json.data.total -ge 1) "mqtt publish writes domain event" ("status=$($mqttEvents.Status) content=$($mqttEvents.Content)")

# V16: K3Cloud and ReZero adapters
$k3Status = Invoke-Api -Method GET -Path "/api/system/k3cloud/status" -Token $adminToken
Assert-True ($k3Status.Status -eq 200 -and $k3Status.Json.data.mode -eq "Mock") "k3cloud status available"
$k3Test = Invoke-Api -Method POST -Path "/api/system/k3cloud/test" -Token $adminToken
Assert-True ($k3Test.Status -eq 200 -and $k3Test.Json.data.success -eq $true -and $k3Test.Json.data.mode -eq "Mock") "k3cloud mock connection test" ("status=$($k3Test.Status) content=$($k3Test.Content)")
$k3Execute = Invoke-Api -Method POST -Path "/api/system/k3cloud/execute" -Token $adminToken -Body @{ serviceName = "Kingdee.BOS.WebApi.ServicesStub.DynamicFormService.ExecuteBillQuery"; parametersJson = '{"FormId":"BD_MATERIAL"}' }
Assert-True ($k3Execute.Status -eq 200 -and $k3Execute.Json.data.success -eq $true -and $k3Execute.Json.data.raw -match "BD_MATERIAL") "k3cloud mock execute service" ("status=$($k3Execute.Status) content=$($k3Execute.Content)")
$k3Bad = Invoke-Api -Method POST -Path "/api/system/k3cloud/execute" -Token $adminToken -Body @{ serviceName = "bad;drop" }
Assert-True ($k3Bad.Status -eq 400) "k3cloud invalid service name rejected" ("actual=$($k3Bad.Status)")
$reportStatus = Invoke-Api -Method GET -Path "/api/system/reports/status" -Token $adminToken
Assert-True ($reportStatus.Status -eq 200 -and $reportStatus.Json.data.mode -eq "Mock") "rezero status available"
$reportList = Invoke-Api -Method GET -Path "/api/system/reports/list" -Token $adminToken
Assert-True ($reportList.Status -eq 200 -and @($reportList.Json.data.reports).Count -ge 3) "rezero mock report list" ("status=$($reportList.Status)")
$reportRender = Invoke-Api -Method POST -Path "/api/system/reports/render" -Token $adminToken -Body @{ code = "user_stats" }
Assert-True ($reportRender.Status -eq 200 -and @($reportRender.Json.data.rows).Count -ge 1 -and ($reportRender.Json.data.columns -contains "账号")) "rezero render mock report" ("status=$($reportRender.Status) content=$($reportRender.Content)")
$reportTrend = Invoke-Api -Method POST -Path "/api/system/reports/render" -Token $adminToken -Body @{ code = "login_trend" }
Assert-True ($reportTrend.Status -eq 200 -and @($reportTrend.Json.data.rows).Count -eq 7) "rezero render login trend mock report"
$reportBad = Invoke-Api -Method POST -Path "/api/system/reports/render" -Token $adminToken -Body @{ code = "not_exists" }
Assert-True ($reportBad.Status -eq 404) "rezero unknown report rejected" ("actual=$($reportBad.Status)")

# V16: data screen
$screenData = Invoke-Api -Method GET -Path "/api/screen/overview" -Token $adminToken
Assert-True ($screenData.Status -eq 200 -and $screenData.Json.data.userCount -ge 1 -and @($screenData.Json.data.loginTrend).Count -eq 7) "screen overview stats and login trend" ("status=$($screenData.Status) content=$($screenData.Content)")

# V17: Open platform API Key and HMAC signature
function Get-OpenApiHeaders {
    param([string]$Method, [string]$Path, [string]$Body, [string]$AccessKey, [string]$Secret)
    $ts = [string][DateTimeOffset]::UtcNow.ToUnixTimeSeconds()
    $nonce = "smoke" + [Guid]::NewGuid().ToString("N").Substring(0, 10)
    $sha = [System.Security.Cryptography.SHA256]::Create()
    $bodyHash = -join ($sha.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($Body)) | ForEach-Object { $_.ToString("x2") })
    $canonical = "$Method`n$Path`n$ts`n$nonce`n$bodyHash"
    $hmac = New-Object System.Security.Cryptography.HMACSHA256
    $hmac.Key = [System.Text.Encoding]::UTF8.GetBytes($Secret)
    $sig = -join ($hmac.ComputeHash([System.Text.Encoding]::UTF8.GetBytes($canonical)) | ForEach-Object { $_.ToString("x2") })
    return @{
        "X-Api-Key" = $AccessKey
        "X-Timestamp" = $ts
        "X-Nonce" = $nonce
        "X-Signature" = $sig
    }
}
$apiKeyCreate = Invoke-Api -Method POST -Path "/api/system/api-keys" -Token $adminToken -Body @{ name = "Smoke Open Key"; remark = "smoke" }
Assert-True ($apiKeyCreate.Status -eq 200 -and $apiKeyCreate.Json.data.accessKey -like "ak_*" -and $apiKeyCreate.Json.data.secretKey -like "sk_*") "create open api key" ("status=$($apiKeyCreate.Status) content=$($apiKeyCreate.Content)")
$apiKeyId = $apiKeyCreate.Json.data.id
$apiKeyAccess = $apiKeyCreate.Json.data.accessKey
$apiKeySecret = $apiKeyCreate.Json.data.secretKey
$apiKeyList = Invoke-Api -Method GET -Path "/api/system/api-keys?pageIndex=1&pageSize=10&keyword=Smoke%20Open%20Key" -Token $adminToken
$apiKeyRow = $apiKeyList.Json.data.items | Where-Object { $_.id -eq $apiKeyId } | Select-Object -First 1
Assert-True ($apiKeyList.Status -eq 200 -and $null -ne $apiKeyRow -and $apiKeyRow.secretKeyMasked -like "sk_*****") "query open api keys with masked secret"
$openPingHeaders = Get-OpenApiHeaders -Method "GET" -Path "/api/open/ping" -Body "" -AccessKey $apiKeyAccess -Secret $apiKeySecret
$openPing = Invoke-Api -Method GET -Path "/api/open/ping" -ExtraHeaders $openPingHeaders
Assert-True ($openPing.Status -eq 200 -and $openPing.Json.data.message -eq "pong" -and $openPing.Json.data.apiKey -eq "Smoke Open Key") "open api ping with valid signature" ("status=$($openPing.Status) content=$($openPing.Content)")
$openReplay = Invoke-Api -Method GET -Path "/api/open/ping" -ExtraHeaders $openPingHeaders
Assert-True ($openReplay.Status -eq 401) "open api rejects replayed nonce" ("actual=$($openReplay.Status)")
$openBadSig = Invoke-Api -Method GET -Path "/api/open/ping" -ExtraHeaders @{
    "X-Api-Key" = $apiKeyAccess
    "X-Timestamp" = $openPingHeaders["X-Timestamp"]
    "X-Nonce" = ("smoke" + [Guid]::NewGuid().ToString("N").Substring(0, 10))
    "X-Signature" = "bad"
}
Assert-True ($openBadSig.Status -eq 401) "open api rejects bad signature" ("actual=$($openBadSig.Status)")
$openSummaryHeaders = Get-OpenApiHeaders -Method "GET" -Path "/api/open/summary" -Body "" -AccessKey $apiKeyAccess -Secret $apiKeySecret
$openSummary = Invoke-Api -Method GET -Path "/api/open/summary" -ExtraHeaders $openSummaryHeaders
Assert-True ($openSummary.Status -eq 200 -and $openSummary.Json.data.userCount -ge 1) "open api summary" ("status=$($openSummary.Status) content=$($openSummary.Content)")
$openNoticesHeaders = Get-OpenApiHeaders -Method "GET" -Path "/api/open/notices" -Body "" -AccessKey $apiKeyAccess -Secret $apiKeySecret
$openNotices = Invoke-Api -Method GET -Path "/api/open/notices" -ExtraHeaders $openNoticesHeaders
Assert-True ($openNotices.Status -eq 200) "open api notices" ("status=$($openNotices.Status) content=$($openNotices.Content)")
$apiKeyDisable = Invoke-Api -Method PUT -Path "/api/system/api-keys/$apiKeyId" -Token $adminToken -Body @{ name = "Smoke Open Key"; status = 0; remark = "smoke" }
$openDisabledHeaders = Get-OpenApiHeaders -Method "GET" -Path "/api/open/ping" -Body "" -AccessKey $apiKeyAccess -Secret $apiKeySecret
$openDisabled = Invoke-Api -Method GET -Path "/api/open/ping" -ExtraHeaders $openDisabledHeaders
Assert-True ($apiKeyDisable.Status -eq 200 -and $openDisabled.Status -eq 401) "disabled api key rejected" ("disable=$($apiKeyDisable.Status) ping=$($openDisabled.Status)")
$apiKeyReset = Invoke-Api -Method POST -Path "/api/system/api-keys/$apiKeyId/reset-secret" -Token $adminToken
Assert-True ($apiKeyReset.Status -eq 200 -and $apiKeyReset.Json.data.secretKey -ne $apiKeySecret) "reset api key secret"
$apiKeyDelete = Invoke-Api -Method DELETE -Path "/api/system/api-keys/$apiKeyId" -Token $adminToken
Assert-True ($apiKeyDelete.Status -eq 200) "delete api key"

# V17: Plugin market and version management
$marketList = Invoke-Api -Method GET -Path "/api/system/plugin-market?pageIndex=1&pageSize=20" -Token $adminToken
Assert-True ($marketList.Status -eq 200 -and $marketList.Json.data.total -ge 6) "plugin market list" ("status=$($marketList.Status) total=$($marketList.Json.data.total)")
$installPlugin = Invoke-Api -Method POST -Path "/api/system/plugin-market/approval-suite/install" -Token $adminToken
Assert-True ($installPlugin.Status -eq 200 -and $installPlugin.Json.data.installed -eq $true -and $installPlugin.Json.data.installedVersion -eq "1.0.0" -and $installPlugin.Json.data.updateAvailable -eq $true) "install plugin from market" ("status=$($installPlugin.Status) content=$($installPlugin.Content)")
$installAgain = Invoke-Api -Method POST -Path "/api/system/plugin-market/approval-suite/install" -Token $adminToken
Assert-True ($installAgain.Status -eq 400) "duplicate plugin install rejected" ("actual=$($installAgain.Status)")
$upgradePlugin = Invoke-Api -Method POST -Path "/api/system/plugin-market/approval-suite/upgrade" -Token $adminToken
Assert-True ($upgradePlugin.Status -eq 200 -and $upgradePlugin.Json.data.installedVersion -eq "1.2.0" -and $upgradePlugin.Json.data.updateAvailable -eq $false) "upgrade plugin from market" ("status=$($upgradePlugin.Status) content=$($upgradePlugin.Content)")
$pluginVersions = Invoke-Api -Method GET -Path "/api/system/plugin-market/approval-suite/versions" -Token $adminToken
Assert-True ($pluginVersions.Status -eq 200 -and @($pluginVersions.Json.data).Count -ge 2 -and $pluginVersions.Json.data[0].isCurrent -eq $true) "plugin version history"
$pluginMarketFiltered = Invoke-Api -Method GET -Path "/api/system/plugin-market?pageIndex=1&pageSize=10&category=%E5%8D%8F%E5%90%8C%E5%8A%9E%E5%85%AC" -Token $adminToken
Assert-True ($pluginMarketFiltered.Status -eq 200 -and $pluginMarketFiltered.Json.data.total -ge 1) "filter plugin market by category"
$pluginListAfter = Invoke-Api -Method GET -Path "/api/system/extensions/plugins?pageIndex=1&pageSize=100" -Token $adminToken
$installedPlugin = $pluginListAfter.Json.data.items | Where-Object { $_.code -eq "approval-suite" -and $_.version -eq "1.2.0" } | Select-Object -First 1
Assert-True ($pluginListAfter.Status -eq 200 -and $null -ne $installedPlugin) "installed plugin appears in plugin list"
$uninstallPlugin = Invoke-Api -Method DELETE -Path "/api/system/plugin-market/approval-suite" -Token $adminToken
Assert-True ($uninstallPlugin.Status -eq 200) "uninstall market plugin"
$marketAfterUninstall = Invoke-Api -Method GET -Path "/api/system/plugin-market?pageIndex=1&pageSize=20" -Token $adminToken
$approvalMarket = $marketAfterUninstall.Json.data.items | Where-Object { $_.code -eq "approval-suite" } | Select-Object -First 1
Assert-True ($marketAfterUninstall.Status -eq 200 -and $approvalMarket.installed -eq $false) "uninstalled plugin marked not installed"

# V18: Independent tenant database (SQLite file per tenant)
$indepTenant = Invoke-Api -Method POST -Path "/api/system/extensions/tenants" -Token $adminToken -Body @{ name = "Smoke 独立库租户"; code = "smoke_indep_$suffix"; status = 1 }
Assert-True ($indepTenant.Status -eq 200 -and $indepTenant.Json.data -gt 0) "create independent-db tenant" ("status=$($indepTenant.Status) content=$($indepTenant.Content)")
$indepTenantId = [long]$indepTenant.Json.data
# 常见数据库配置校验：不支持的小众数据库（Oracle）拒绝；SQLite 连接测试成功
$tenantDbBad = Invoke-Api -Method POST -Path "/api/system/extensions/tenants/$indepTenantId/database/test" -Token $adminToken -Body @{ databaseType = "Oracle" }
Assert-True ($tenantDbBad.Status -eq 400) "tenant database rejects unsupported database type" ("actual=$($tenantDbBad.Status)")
$tenantDbTest = Invoke-Api -Method POST -Path "/api/system/extensions/tenants/$indepTenantId/database/test" -Token $adminToken -Body @{ databaseType = "Sqlite" }
Assert-True ($tenantDbTest.Status -eq 200 -and $tenantDbTest.Json.data.success -eq $true) "tenant database test connection succeeds for sqlite" ("status=$($tenantDbTest.Status) content=$($tenantDbTest.Content)")
# 租户缓存配置：shared 共享缓存测试与保存；非法模式拒绝；dedicated 缺少连接串拒绝
$tenantRedisTest = Invoke-Api -Method POST -Path "/api/system/extensions/tenants/$indepTenantId/redis/test" -Token $adminToken -Body @{ redisMode = "shared" }
Assert-True ($tenantRedisTest.Status -eq 200 -and $tenantRedisTest.Json.data.success -eq $true -and $tenantRedisTest.Json.data.redisMode -eq "shared") "tenant redis shared mode test succeeds" ("status=$($tenantRedisTest.Status) content=$($tenantRedisTest.Content)")
$tenantRedisSave = Invoke-Api -Method PUT -Path "/api/system/extensions/tenants/$indepTenantId/redis" -Token $adminToken -Body @{ redisMode = "shared" }
Assert-True ($tenantRedisSave.Status -eq 200) "tenant redis shared mode saved" ("status=$($tenantRedisSave.Status) content=$($tenantRedisSave.Content)")
$tenantRedisBadMode = Invoke-Api -Method POST -Path "/api/system/extensions/tenants/$indepTenantId/redis/test" -Token $adminToken -Body @{ redisMode = "invalid" }
Assert-True ($tenantRedisBadMode.Status -eq 400) "tenant redis rejects invalid mode" ("actual=$($tenantRedisBadMode.Status)")
$tenantRedisNoConn = Invoke-Api -Method PUT -Path "/api/system/extensions/tenants/$indepTenantId/redis" -Token $adminToken -Body @{ redisMode = "dedicated"; redisConfiguration = "" }
Assert-True ($tenantRedisNoConn.Status -eq 400) "tenant redis dedicated requires connection string" ("actual=$($tenantRedisNoConn.Status)")
$initDb = Invoke-Api -Method POST -Path "/api/system/extensions/tenants/$indepTenantId/database/init" -Token $adminToken -Body @{ databaseType = "Sqlite" }
Assert-True ($initDb.Status -eq 200 -and $initDb.Json.data.initialized -eq $true -and $initDb.Json.data.databasePath -like "Data/tenants/*") "initialize independent tenant database" ("status=$($initDb.Status) content=$($initDb.Content)")
# 独立库租户管理员初始密码按租户编号唯一生成，登录请求不带 X-Tenant-Id，由后端按账号+密码自动解析所属租户
$indepAdminPassword = $initDb.Json.data.initialAdminPassword
$tenantListAfterInit = Invoke-Api -Method GET -Path "/api/system/extensions/tenants?pageIndex=1&pageSize=50&keyword=smoke_indep" -Token $adminToken
$indepRow = $tenantListAfterInit.Json.data.items | Where-Object { $_.id -eq $indepTenantId } | Select-Object -First 1
Assert-True ($tenantListAfterInit.Status -eq 200 -and $indepRow.independentDatabase -eq $true) "tenant list shows independent database"
$indepLogin = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = "admin"; password = $indepAdminPassword }
Assert-True ($indepLogin.Status -eq 200 -and $indepLogin.Json.data.accessToken -and $indepLogin.Json.data.tenantId -eq $indepTenantId) "login independent tenant database by account password resolution" ("status=$($indepLogin.Status) content=$($indepLogin.Content)")
$indepToken = $indepLogin.Json.data.accessToken
$indepRefresh = $indepLogin.Json.data.refreshToken
$indepProfile = Invoke-Api -Method GET -Path "/api/auth/profile" -Token $indepToken
Assert-True ($indepProfile.Status -eq 200 -and $indepProfile.Json.data.account -eq "admin") "independent tenant profile works" ("status=$($indepProfile.Status) content=$($indepProfile.Content)")
$indepNoticeTitle = "Independent DB Notice $suffix"
$indepNotice = Invoke-Api -Method POST -Path "/api/system/notices" -Token $indepToken -Body @{ title = $indepNoticeTitle; type = 1; content = "created in independent tenant database" }
Assert-True ($indepNotice.Status -eq 200 -and $indepNotice.Json.data -gt 0) "create notice in independent tenant database" ("status=$($indepNotice.Status) content=$($indepNotice.Content)")
$indepNotices = Invoke-Api -Method GET -Path "/api/system/notices?pageIndex=1&pageSize=10&keyword=$([uri]::EscapeDataString($indepNoticeTitle))" -Token $indepToken
Assert-True ($indepNotices.Status -eq 200 -and $indepNotices.Json.data.total -ge 1) "independent tenant sees its notice"
$sharedNotices = Invoke-Api -Method GET -Path "/api/system/notices?pageIndex=1&pageSize=10&keyword=$([uri]::EscapeDataString($indepNoticeTitle))" -Token $adminToken
Assert-True ($sharedNotices.Status -eq 200 -and $sharedNotices.Json.data.total -eq 0) "shared tenant cannot see independent database notice" ("total=$($sharedNotices.Json.data.total)")
$indepRefreshResult = Invoke-Api -Method POST -Path "/api/auth/refresh" -Body @{ refreshToken = $indepRefresh } -ExtraHeaders @{ "X-Tenant-Id" = [string]$indepTenantId }
Assert-True ($indepRefreshResult.Status -eq 200 -and $indepRefreshResult.Json.data.accessToken) "refresh independent tenant token with tenant header" ("status=$($indepRefreshResult.Status) content=$($indepRefreshResult.Content)")
$disableDb = Invoke-Api -Method DELETE -Path "/api/system/extensions/tenants/$indepTenantId/database" -Token $adminToken
Assert-True ($disableDb.Status -eq 200) "disable independent tenant database"
$deleteIndepTenant = Invoke-Api -Method DELETE -Path "/api/system/extensions/tenants/$indepTenantId" -Token $adminToken
Assert-True ($deleteIndepTenant.Status -eq 200) "delete independent tenant"

# V19: Domain event monthly horizontal sharding
$shardingStatus = Invoke-Api -Method GET -Path "/api/monitor/events/sharding" -Token $adminToken
$expectedShard = "sys_domain_event_" + (Get-Date -Format "yyyyMM")
Assert-True ($shardingStatus.Status -eq 200 -and $shardingStatus.Json.data.enabled -eq $true -and ($shardingStatus.Json.data.tables -contains $expectedShard)) "domain event monthly sharding enabled with current shard table" ("status=$($shardingStatus.Status) content=$($shardingStatus.Content)")
$shardedEvents = Invoke-Api -Method GET -Path "/api/monitor/events?pageIndex=1&pageSize=10" -Token $adminToken
Assert-True ($shardedEvents.Status -eq 200 -and $shardedEvents.Json.data.total -ge 1) "query events across sharded tables" ("status=$($shardedEvents.Status) content=$($shardedEvents.Content)")

# V20: QR login, PII masking and tenant package menu permission
$qrCreate = Invoke-Api -Method POST -Path "/api/auth/qr"
Assert-True ($qrCreate.Status -eq 200 -and $qrCreate.Json.data.ticket -and $qrCreate.Json.data.content -like "*/qr-confirm?ticket=*") "create qr login ticket" ("status=$($qrCreate.Status) content=$($qrCreate.Content)")
$qrTicket = $qrCreate.Json.data.ticket
$qrPending = Invoke-Api -Method GET -Path "/api/auth/qr/$qrTicket/status" -ExtraHeaders @{ "User-Agent" = "LunarXanadu-Smoke-QR-Poll/1.0" }
Assert-True ($qrPending.Status -eq 200 -and $qrPending.Json.data.status -eq "pending") "qr login pending status"
$qrConfirm = Invoke-Api -Method POST -Path "/api/auth/qr/$qrTicket/confirm" -Token $adminToken
Assert-True ($qrConfirm.Status -eq 200) "confirm qr login with logged-in user" ("status=$($qrConfirm.Status) content=$($qrConfirm.Content)")
$qrStatus = Invoke-Api -Method GET -Path "/api/auth/qr/$qrTicket/status" -ExtraHeaders @{ "User-Agent" = "LunarXanadu-Smoke-QR-Poll/1.0" }
Assert-True ($qrStatus.Status -eq 200 -and $qrStatus.Json.data.status -eq "confirmed" -and $qrStatus.Json.data.tokens.accessToken -and $qrStatus.Json.data.tokens.passwordExpired -eq $false) "qr login confirmed returns tokens" ("status=$($qrStatus.Status) content=$($qrStatus.Content)")
$qrConsumed = Invoke-Api -Method GET -Path "/api/auth/qr/$qrTicket/status" -ExtraHeaders @{ "User-Agent" = "LunarXanadu-Smoke-QR-Poll/1.0" }
Assert-True ($qrConsumed.Status -eq 200 -and $qrConsumed.Json.data.status -eq "expired") "qr login ticket consumed once" ("content=$($qrConsumed.Content)")
$qrConfirmBad = Invoke-Api -Method POST -Path "/api/auth/qr/notexists/confirm" -Token $adminToken
Assert-True ($qrConfirmBad.Status -eq 400) "qr confirm unknown ticket rejected" ("actual=$($qrConfirmBad.Status)")
$qrConfirmNoAuth = Invoke-Api -Method POST -Path "/api/auth/qr/notexists/confirm"
Assert-True ($qrConfirmNoAuth.Status -eq 401) "qr confirm requires login" ("actual=$($qrConfirmNoAuth.Status)")

$maskAccount = "mask_$suffix"
$maskUser = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{ account = $maskAccount; password = "Mask@123456"; name = "Mask User"; email = "maskuser@example.com"; phone = "13812345678"; gender = 0; status = 1; orgId = [long]$hqOrgId; roleIds = @(); positionIds = @() }
Assert-True ($maskUser.Status -eq 200 -and $maskUser.Json.data -gt 0) "create user for masking test" ("status=$($maskUser.Status) content=$($maskUser.Content)")
$maskUserId = $maskUser.Json.data
$maskList = Invoke-Api -Method GET -Path "/api/system/users?pageIndex=1&pageSize=10&keyword=$maskAccount" -Token $adminToken
$maskRow = $maskList.Json.data.items | Where-Object { $_.id -eq $maskUserId } | Select-Object -First 1
Assert-True ($maskList.Status -eq 200 -and $maskRow.phone -eq "138****5678" -and $maskRow.email -eq "m***@example.com") "user list masks phone and email" ("phone=$($maskRow.phone) email=$($maskRow.email)")
$maskDetail = Invoke-Api -Method GET -Path "/api/system/users/$maskUserId" -Token $adminToken
Assert-True ($maskDetail.Status -eq 200 -and $maskDetail.Json.data.phone -eq "13812345678" -and $maskDetail.Json.data.email -eq "maskuser@example.com") "user detail returns full contact for edit" ("phone=$($maskDetail.Json.data.phone) email=$($maskDetail.Json.data.email)")
$smsListMasked = Invoke-Api -Method GET -Path "/api/system/sms?pageIndex=1&pageSize=10&keyword=smoke%20sms%20code" -Token $adminToken
$smsMaskedRow = $smsListMasked.Json.data.items | Select-Object -First 1
Assert-True ($smsListMasked.Status -eq 200 -and $smsMaskedRow.phone -eq "138****8000") "sms log list masks phone" ("phone=$($smsMaskedRow.phone)")
$maskDelete = Invoke-Api -Method DELETE -Path "/api/system/users/$maskUserId" -Token $adminToken
Assert-True ($maskDelete.Status -eq 200) "cleanup masking test user"

function Flatten-Menus {
    param([object[]]$Nodes)
    $result = @()
    foreach ($node in $Nodes) {
        $result += $node
        if ($node.children) { $result += Flatten-Menus -Nodes $node.children }
    }
    return $result
}
$allMenusResp = Invoke-Api -Method GET -Path "/api/system/menus/tree" -Token $adminToken
$allMenus = Flatten-Menus -Nodes $allMenusResp.Json.data
$dashMenu = $allMenus | Where-Object { $_.path -eq "/dashboard" } | Select-Object -First 1
$noticeMenu = $allMenus | Where-Object { $_.path -eq "/system/notice" } | Select-Object -First 1
$userMenu = $allMenus | Where-Object { $_.path -eq "/system/user" } | Select-Object -First 1
$pkgCreate = Invoke-Api -Method POST -Path "/api/system/extensions/packages" -Token $adminToken -Body @{ name = "Smoke 菜单套餐"; code = "smoke_pkg_$suffix"; menuIds = @([long]$dashMenu.id, [long]$noticeMenu.id); status = 1 }
Assert-True ($pkgCreate.Status -eq 200 -and $pkgCreate.Json.data -gt 0) "create package with menu scope" ("status=$($pkgCreate.Status) content=$($pkgCreate.Content)")
$pkgId = [long]$pkgCreate.Json.data
$pkgTenant = Invoke-Api -Method POST -Path "/api/system/extensions/tenants" -Token $adminToken -Body @{ name = "Smoke 套餐租户"; code = "smoke_pkg_tenant_$suffix"; packageId = $pkgId; status = 1 }
Assert-True ($pkgTenant.Status -eq 200 -and $pkgTenant.Json.data -gt 0) "create tenant bound to package" ("status=$($pkgTenant.Status) content=$($pkgTenant.Content)")
$pkgTenantId = [long]$pkgTenant.Json.data
$tenantHeaders = @{ "X-Tenant-Id" = [string]$pkgTenantId }
# 租户套餐租户下创建根机构：根机构必须选择/绑定所属租户，用户必须归属机构才能创建
$pkgOrg = Invoke-Api -Method POST -Path "/api/system/orgs" -Token $adminToken -Body @{ parentId = 0; tenantId = $pkgTenantId; name = "Package Root Org"; code = "pkg_org_$suffix"; sort = 1; status = 1 } -ExtraHeaders $tenantHeaders
$pkgOrgId = [long]$pkgOrg.Json.data
$pkgRole = Invoke-Api -Method POST -Path "/api/system/roles" -Token $adminToken -Body @{ code = "pkg_role_$suffix"; name = "Package Role"; orgId = [long]$pkgOrgId; sort = 1; status = 1; dataScope = 1; dataScopeOrgIds = @(); remark = "smoke" } -ExtraHeaders $tenantHeaders
Assert-True ($pkgRole.Status -eq 200 -and $pkgRole.Json.data -gt 0) "create role in package tenant" ("status=$($pkgRole.Status) content=$($pkgRole.Content)")
$pkgRoleId = [long]$pkgRole.Json.data
$roleMenusRejected = Invoke-Api -Method PUT -Path "/api/system/roles/$pkgRoleId/menus" -Token $adminToken -Body @{ menuIds = @([long]$dashMenu.id, [long]$noticeMenu.id, [long]$userMenu.id) } -ExtraHeaders $tenantHeaders
Assert-True ($roleMenusRejected.Status -eq 400) "tenant package rejects out-of-scope role menu" ("status=$($roleMenusRejected.Status) content=$($roleMenusRejected.Content)")
$roleMenus = Invoke-Api -Method PUT -Path "/api/system/roles/$pkgRoleId/menus" -Token $adminToken -Body @{ menuIds = @([long]$dashMenu.id, [long]$noticeMenu.id) } -ExtraHeaders $tenantHeaders
Assert-True ($roleMenus.Status -eq 200) "assign menus to package tenant role" ("status=$($roleMenus.Status) content=$($roleMenus.Content)")
$pkgAccount = "pkguser_$suffix"
$pkgUser = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{ account = $pkgAccount; password = "Pkg@123456"; name = "Package User"; gender = 0; status = 1; orgId = $pkgOrgId; roleIds = @($pkgRoleId); positionIds = @() } -ExtraHeaders $tenantHeaders
Assert-True ($pkgOrg.Status -eq 200 -and $pkgUser.Status -eq 200 -and $pkgUser.Json.data -gt 0) "create user in package tenant" ("orgStatus=$($pkgOrg.Status) status=$($pkgUser.Status) content=$($pkgUser.Content)")
$pkgLogin = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = $pkgAccount; password = "Pkg@123456" } -ExtraHeaders $tenantHeaders
Assert-True ($pkgLogin.Status -eq 200 -and $pkgLogin.Json.data.accessToken) "login package tenant user" ("status=$($pkgLogin.Status) content=$($pkgLogin.Content)")
$pkgToken = $pkgLogin.Json.data.accessToken
$pkgMenusResp = Invoke-Api -Method GET -Path "/api/auth/menus" -Token $pkgToken
$pkgMenuPaths = (Flatten-Menus -Nodes $pkgMenusResp.Json.data) | ForEach-Object { $_.path }
Assert-True ($pkgMenusResp.Status -eq 200 -and ($pkgMenuPaths -contains "/dashboard") -and ($pkgMenuPaths -contains "/system/notice") -and -not ($pkgMenuPaths -contains "/system/user")) "tenant package restricts menus" ("paths=$($pkgMenuPaths -join ',')")
$pkgProfile = Invoke-Api -Method GET -Path "/api/auth/profile" -Token $pkgToken
Assert-True ($pkgProfile.Status -eq 200 -and ($pkgProfile.Json.data.permissions -contains "system:notice:list") -and -not ($pkgProfile.Json.data.permissions -contains "system:user:list")) "tenant package restricts permissions" ("permissions=$($pkgProfile.Json.data.permissions -join ',')")
Invoke-Api -Method DELETE -Path "/api/system/extensions/tenants/$pkgTenantId" -Token $adminToken | Out-Null
Invoke-Api -Method DELETE -Path "/api/system/extensions/packages/$pkgId" -Token $adminToken | Out-Null

# V21: LDAP, contacts, QR tool, DB view, APIJSON, PDF and real plugin package
$ldapConfig = Invoke-Api -Method GET -Path "/api/auth/ldap/config"
Assert-True ($ldapConfig.Status -eq 200) "ldap config endpoint available" ("status=$($ldapConfig.Status)")
if ($ldapConfig.Json.data.enabled) {
    $ldapLogin = Invoke-Api -Method POST -Path "/api/auth/ldap/login" -Body @{ username = "ldapuser"; password = "Ldap@123456" }
    Assert-True ($ldapLogin.Status -eq 200 -and $ldapLogin.Json.data.accessToken) "ldap real login succeeds" ("status=$($ldapLogin.Status) content=$($ldapLogin.Content)")
    $ldapProfile = Invoke-Api -Method GET -Path "/api/auth/profile" -Token $ldapLogin.Json.data.accessToken
    Assert-True ($ldapProfile.Status -eq 200 -and $ldapProfile.Json.data.account -eq "ldapuser" -and $ldapProfile.Json.data.name -eq "LDAP 测试用户") "ldap auto-created local user profile" ("status=$($ldapProfile.Status) content=$($ldapProfile.Content)")
    $ldapBad = Invoke-Api -Method POST -Path "/api/auth/ldap/login" -Body @{ username = "ldapuser"; password = "wrong-pass" }
    Assert-True ($ldapBad.Status -eq 400) "ldap wrong password rejected" ("actual=$($ldapBad.Status)")
} else {
    $ldapDisabled = Invoke-Api -Method POST -Path "/api/auth/ldap/login" -Body @{ username = "ldap_smoke"; password = "Ldap@123456" }
    Assert-True ($ldapDisabled.Status -eq 400) "ldap login rejected when disabled" ("actual=$($ldapDisabled.Status)")
}

$contactsStatus = Invoke-Api -Method GET -Path "/api/system/contacts/status" -Token $adminToken
Assert-True ($contactsStatus.Status -eq 200) "contacts status available" ("status=$($contactsStatus.Status)")
if ($contactsStatus.Json.data.dingTalkConfigured) {
    $dingContacts = Invoke-Api -Method GET -Path "/api/system/contacts/dingtalk" -Token $adminToken
    $dingDeptCount = @($dingContacts.Json.data.departments).Count
    $dingUserCount = @($dingContacts.Json.data.users).Count
    $dingUser = $dingContacts.Json.data.users | Where-Object { $_.userId -eq "dd_u001" } | Select-Object -First 1
    Assert-True ($dingContacts.Status -eq 200 -and $dingDeptCount -ge 1 -and $dingUserCount -ge 1 -and $null -ne $dingUser) "fetch dingtalk contacts" ("status=$($dingContacts.Status) content=$($dingContacts.Content)")
    $dingSync = Invoke-Api -Method POST -Path "/api/system/contacts/dingtalk/sync" -Token $adminToken
    Assert-True ($dingSync.Status -eq 200 -and $dingSync.Json.data.provider -eq "dingtalk" -and $dingSync.Json.data.userCount -ge 1) "sync dingtalk contacts" ("status=$($dingSync.Status) content=$($dingSync.Content)")
    $dingLocal = Invoke-Api -Method GET -Path "/api/system/users?pageIndex=1&pageSize=10&keyword=dd_dd_u001" -Token $adminToken
    Assert-True ($dingLocal.Status -eq 200 -and $dingLocal.Json.data.total -ge 1) "synced dingtalk user created locally" ("total=$($dingLocal.Json.data.total)")
    $weComContacts = Invoke-Api -Method GET -Path "/api/system/contacts/wecom" -Token $adminToken
    $weComUser = $weComContacts.Json.data.users | Where-Object { $_.userId -eq "wc_u001" } | Select-Object -First 1
    Assert-True ($weComContacts.Status -eq 200 -and $null -ne $weComUser) "fetch wecom contacts" ("status=$($weComContacts.Status) content=$($weComContacts.Content)")
    $weComSync = Invoke-Api -Method POST -Path "/api/system/contacts/wecom/sync" -Token $adminToken
    Assert-True ($weComSync.Status -eq 200 -and $weComSync.Json.data.provider -eq "wecom" -and $weComSync.Json.data.userCount -ge 1) "sync wecom contacts" ("status=$($weComSync.Status) content=$($weComSync.Content)")
} else {
    $contactsUnconfigured = Invoke-Api -Method GET -Path "/api/system/contacts/dingtalk" -Token $adminToken
    Assert-True ($contactsUnconfigured.Status -eq 400) "unconfigured contacts provider rejected" ("actual=$($contactsUnconfigured.Status)")
}

$qrTool = Invoke-Api -Method GET -Path "/api/tools/qrcode?text=hello-smoke&size=160" -Token $adminToken
Assert-True ($qrTool.Status -eq 200 -and $qrTool.Json.data.svg -match "<svg") "qrcode tool generates svg" ("status=$($qrTool.Status)")

$dbView = Invoke-Api -Method POST -Path "/api/system/db-views" -Token $adminToken -Body @{ name = "Smoke 用户视图"; code = "smoke_view_$suffix"; sqlDefinition = "SELECT id, account, name FROM sys_user WHERE is_deleted = 0"; description = "smoke"; status = 1 }
Assert-True ($dbView.Status -eq 200 -and $dbView.Json.data -gt 0) "create database view" ("status=$($dbView.Status) content=$($dbView.Content)")
$dbViewId = $dbView.Json.data
$dbViewPreview = Invoke-Api -Method POST -Path "/api/system/db-views/$dbViewId/preview" -Token $adminToken
Assert-True ($dbViewPreview.Status -eq 200 -and (@($dbViewPreview.Json.data.columns) -contains "account") -and @($dbViewPreview.Json.data.rows).Count -ge 1) "preview database view" ("status=$($dbViewPreview.Status) content=$($dbViewPreview.Content)")
$dbViewBad = Invoke-Api -Method POST -Path "/api/system/db-views" -Token $adminToken -Body @{ name = "Bad View"; code = "bad_view_$suffix"; sqlDefinition = "DELETE FROM sys_user"; status = 1 }
Assert-True ($dbViewBad.Status -eq 400) "database view rejects non-select sql" ("actual=$($dbViewBad.Status)")
$dbViewList = Invoke-Api -Method GET -Path "/api/system/db-views?pageIndex=1&pageSize=10&keyword=smoke_view" -Token $adminToken
Assert-True ($dbViewList.Status -eq 200 -and $dbViewList.Json.data.total -ge 1) "query database views"
$dbViewDelete = Invoke-Api -Method DELETE -Path "/api/system/db-views/$dbViewId" -Token $adminToken
$dbViewAfterDelete = Invoke-Api -Method GET -Path "/api/system/db-views/$dbViewId" -Token $adminToken
Assert-True ($dbViewDelete.Status -eq 200 -and $dbViewAfterDelete.Status -eq 404) "delete database view"

$apiJsonSchema = Invoke-Api -Method GET -Path "/api/apijson/schema" -Token $adminToken
$apiJsonNoticeTable = @($apiJsonSchema.Json.data.tables) | Where-Object { $_.name -eq "sys_notice" } | Select-Object -First 1
$apiJsonNoticeColumns = @($apiJsonNoticeTable.columns | ForEach-Object { $_.name })
$apiJsonTitleColumn = @($apiJsonNoticeTable.columns) | Where-Object { $_.name -eq "title" } | Select-Object -First 1
Assert-True ($apiJsonSchema.Status -eq 200 -and $null -ne $apiJsonNoticeTable -and $apiJsonNoticeTable.label -eq "系统公告" -and ($apiJsonNoticeColumns -contains "id") -and ($apiJsonNoticeColumns -contains "title") -and $null -ne $apiJsonTitleColumn -and $apiJsonTitleColumn.label -eq "公告标题") "apijson schema exposes whitelist tables and columns" ("status=$($apiJsonSchema.Status) content=$($apiJsonSchema.Content)")
$apiJsonList = Invoke-Api -Method POST -Path "/api/apijson" -Token $adminToken -Body @{ "[]" = @{ count = 5; page = 0; sys_notice = @{ "@column" = "id,title,status"; "@order" = "id-" } } }
Assert-True ($apiJsonList.Status -eq 200 -and $null -ne $apiJsonList.Json.data.'[]') "apijson list query" ("status=$($apiJsonList.Status) content=$($apiJsonList.Content)")
$apiJsonSingle = Invoke-Api -Method POST -Path "/api/apijson" -Token $adminToken -Body @{ sys_user = @{ account = "admin"; "@column" = "id,account,name" } }
Assert-True ($apiJsonSingle.Status -eq 200 -and $apiJsonSingle.Json.data.sys_user.account -eq "admin") "apijson single query" ("status=$($apiJsonSingle.Status) content=$($apiJsonSingle.Content)")
$apiJsonBadTable = Invoke-Api -Method POST -Path "/api/apijson" -Token $adminToken -Body @{ sys_user_secret = @{ id = 1 } }
Assert-True ($apiJsonBadTable.Status -eq 400) "apijson rejects unknown table" ("actual=$($apiJsonBadTable.Status)")
$apiJsonBadColumn = Invoke-Api -Method POST -Path "/api/apijson" -Token $adminToken -Body @{ sys_user = @{ account = "admin"; "@column" = "password_hash" } }
Assert-True ($apiJsonBadColumn.Status -eq 400) "apijson rejects sensitive column" ("actual=$($apiJsonBadColumn.Status)")
$apiJsonMultiTable = Invoke-Api -Method POST -Path "/api/apijson" -Token $adminToken -Body @{ "[]" = @{ count = 5; page = 0; sys_notice = @{ "@column" = "id,title" }; sys_user = @{ "@column" = "id,account" } } }
Assert-True ($apiJsonMultiTable.Status -eq 400) "apijson restricted query rejects multiple tables" ("actual=$($apiJsonMultiTable.Status) content=$($apiJsonMultiTable.Content)")

$pdfTemplate = Invoke-Api -Method POST -Path "/api/system/print-templates" -Token $adminToken -Body @{ name = "Smoke PDF 模板"; code = "smoke_pdf_$suffix"; content = "<h1>PDF 标题</h1><p>姓名：{{name}}</p>"; status = 1 }
Assert-True ($pdfTemplate.Status -eq 200 -and $pdfTemplate.Json.data -gt 0) "create pdf template" ("status=$($pdfTemplate.Status) content=$($pdfTemplate.Content)")
$pdfTemplateId = $pdfTemplate.Json.data
$pdfPath = Join-Path $env:TEMP ("smoke-pdf-" + $suffix + ".pdf")
$pdfBody = @{ templateId = $pdfTemplateId; variables = @{ name = "张三" } } | ConvertTo-Json -Compress
$pdfBase = $BaseUrl.TrimEnd("/")
Invoke-WebRequest -Uri "$pdfBase/api/system/print-templates/render-pdf" -Method POST -Headers @{ Authorization = "Bearer $adminToken" } -ContentType "application/json; charset=utf-8" -Body $pdfBody -OutFile $pdfPath -UseBasicParsing
$pdfBytes = [System.IO.File]::ReadAllBytes($pdfPath)
$pdfHeader = [System.Text.Encoding]::ASCII.GetString($pdfBytes[0..4])
Assert-True ($pdfHeader -eq "%PDF-" -and $pdfBytes.Length -gt 1000) "render print template to server-side pdf" ("header=$pdfHeader length=$($pdfBytes.Length)")
Remove-Item -Path $pdfPath -Force -ErrorAction SilentlyContinue
Invoke-Api -Method DELETE -Path "/api/system/print-templates/$pdfTemplateId" -Token $adminToken | Out-Null

$sampleDll = Join-Path (Split-Path -Parent $PSScriptRoot) "src\backend\LunarXanadu.SamplePlugin\bin\Release\net10.0\LunarXanadu.SamplePlugin.dll"
Assert-True (Test-Path $sampleDll) "sample plugin assembly built" ("path=$sampleDll")
$pluginCode = "sample-hello-$suffix"
$pkgDirPath = Join-Path $env:TEMP ("smoke-plugin-" + $suffix)
$pkgZipPath = Join-Path $env:TEMP ("smoke-plugin-" + $suffix + ".zip")
New-Item -ItemType Directory -Path $pkgDirPath -Force | Out-Null
Copy-Item -Path $sampleDll -Destination (Join-Path $pkgDirPath "LunarXanadu.SamplePlugin.dll") -Force
@{
    code = $pluginCode; name = "Smoke 外部插件"; version = "1.0.0";
    description = "real plugin package smoke"; entryType = "LunarXanadu.SamplePlugin.HelloPlugin";
    assembly = "LunarXanadu.SamplePlugin"; changelog = "smoke install"
} | ConvertTo-Json | Set-Content -Path (Join-Path $pkgDirPath "plugin.json") -Encoding UTF8
Add-Type -AssemblyName System.IO.Compression.FileSystem
if (Test-Path $pkgZipPath) { Remove-Item $pkgZipPath -Force }
[System.IO.Compression.ZipFile]::CreateFromDirectory($pkgDirPath, $pkgZipPath)
$pkgBase64 = [Convert]::ToBase64String([System.IO.File]::ReadAllBytes($pkgZipPath))
$pkgInstall = Invoke-Api -Method POST -Path "/api/system/plugin-packages/install" -Token $adminToken -Body @{ packageBase64 = $pkgBase64 }
Assert-True ($pkgInstall.Status -eq 200 -and $pkgInstall.Json.data.loaded -eq $true -and $pkgInstall.Json.data.code -eq $pluginCode) "install external plugin package" ("status=$($pkgInstall.Status) content=$($pkgInstall.Content)")
$pkgInvoke = Invoke-Api -Method POST -Path "/api/system/plugin-packages/$pluginCode/invoke" -Token $adminToken -Body @{ action = "echo"; payload = "hello-plugin" }
Assert-True ($pkgInvoke.Status -eq 200 -and $pkgInvoke.Json.data.message -eq "sample-plugin echo: hello-plugin") "invoke loaded plugin action" ("status=$($pkgInvoke.Status) content=$($pkgInvoke.Content)")
# Plugin assembly scans ITaskHandler implementations and registers them as plugin-{code}-{name}
$pluginTaskHandlerName = "plugin-$pluginCode-echo"
$pluginTaskHandlers = Invoke-Api -Method GET -Path "/api/system/jobs/handlers" -Token $adminToken
$pluginTaskHandlerMeta = $pluginTaskHandlers.Json.data | Where-Object { $_.name -eq $pluginTaskHandlerName } | Select-Object -First 1
Assert-True ($pluginTaskHandlers.Status -eq 200 -and $null -ne $pluginTaskHandlerMeta -and $pluginTaskHandlerMeta.riskLevel -eq "medium" -and @($pluginTaskHandlerMeta.fields).Count -ge 1) "plugin task handler discovered" ("name=$pluginTaskHandlerName status=$($pluginTaskHandlers.Status)")
$pluginTaskPayload = @{ message = "plugin-task-hi" } | ConvertTo-Json -Compress
$pluginTaskCreate = Invoke-Api -Method POST -Path "/api/monitor/tasks" -Token $adminToken -Body @{ taskType = $pluginTaskHandlerName; payload = $pluginTaskPayload }
$pluginTaskId = $pluginTaskCreate.Json.data
$pluginTaskData = $null
for ($i = 0; $i -lt 20; $i++) {
    Start-Sleep -Milliseconds 200
    $pluginTaskGet = Invoke-Api -Method GET -Path "/api/monitor/tasks/$pluginTaskId" -Token $adminToken
    $pluginTaskData = $pluginTaskGet.Json.data
    if ($pluginTaskData.status -eq 2 -or $pluginTaskData.status -eq 3) { break }
}
Assert-True ($pluginTaskCreate.Status -eq 200 -and $null -ne $pluginTaskData -and $pluginTaskData.status -eq 2 -and $pluginTaskData.result -like "*sample plugin task echo: plugin-task-hi*") "plugin task handler executes background task" ("status=$($pluginTaskData.status) result=$($pluginTaskData.result) error=$($pluginTaskData.error)")
$pluginGenericPayload = @{ code = $pluginCode; action = "echo"; payload = "hello-plugin" } | ConvertTo-Json -Compress
$pluginJobResp = Invoke-Api -Method POST -Path "/api/system/jobs" -Token $adminToken -Body @{
    name = "Smoke Plugin Job $suffix"; cron = "0 0 1 * *"; handler = "plugin"; payload = $pluginGenericPayload; status = 1; remark = "smoke plugin job"
}
$pluginJobRun = Invoke-Api -Method POST -Path "/api/system/jobs/$($pluginJobResp.Json.data)/run" -Token $adminToken
Assert-True ($pluginJobResp.Status -eq 200 -and $pluginJobRun.Status -eq 200 -and $pluginJobRun.Json.data.status -eq 1 -and $pluginJobRun.Json.data.result -like "*sample-plugin echo: hello-plugin*") "plugin handler invokes plugin action" ("status=$($pluginJobRun.Json.data.status) error=$($pluginJobRun.Json.data.error) result=$($pluginJobRun.Json.data.result)")
$pkgLoad = Invoke-Api -Method GET -Path "/api/system/plugin-packages/loaded" -Token $adminToken
$loadedPlugin = $pkgLoad.Json.data | Where-Object { $_.code -eq $pluginCode } | Select-Object -First 1
Assert-True ($pkgLoad.Status -eq 200 -and $null -ne $loadedPlugin) "loaded plugin listed"
$pluginList = Invoke-Api -Method GET -Path "/api/system/extensions/plugins?pageIndex=1&pageSize=100" -Token $adminToken
$pluginRow = $pluginList.Json.data.items | Where-Object { $_.code -eq $pluginCode } | Select-Object -First 1
$toggleOff = Invoke-Api -Method POST -Path "/api/system/extensions/plugins/$($pluginRow.id)/toggle" -Token $adminToken -Body @{ enabled = $false }
$invokeOff = Invoke-Api -Method POST -Path "/api/system/plugin-packages/$pluginCode/invoke" -Token $adminToken -Body @{ action = "echo"; payload = "x" }
Assert-True ($toggleOff.Status -eq 200 -and $invokeOff.Status -eq 404) "disable plugin unloads runtime" ("toggle=$($toggleOff.Status) invoke=$($invokeOff.Status)")
$pluginHandlersDisabled = Invoke-Api -Method GET -Path "/api/system/jobs/handlers" -Token $adminToken
Assert-True ($pluginHandlersDisabled.Status -eq 200 -and $null -eq ($pluginHandlersDisabled.Json.data | Where-Object { $_.name -eq $pluginTaskHandlerName })) "plugin task handler removed on disable" ("name=$pluginTaskHandlerName")
$toggleOn = Invoke-Api -Method POST -Path "/api/system/extensions/plugins/$($pluginRow.id)/toggle" -Token $adminToken -Body @{ enabled = $true }
$invokeOn = Invoke-Api -Method POST -Path "/api/system/plugin-packages/$pluginCode/invoke" -Token $adminToken -Body @{ action = "info" }
Assert-True ($toggleOn.Status -eq 200 -and $invokeOn.Status -eq 200 -and $invokeOn.Json.data.message -like "LunarXanadu Sample Plugin*") "enable plugin reloads runtime" ("toggle=$($toggleOn.Status) invoke=$($invokeOn.Status) content=$($invokeOn.Content)")
$pluginHandlersEnabled = Invoke-Api -Method GET -Path "/api/system/jobs/handlers" -Token $adminToken
Assert-True ($pluginHandlersEnabled.Status -eq 200 -and $null -ne ($pluginHandlersEnabled.Json.data | Where-Object { $_.name -eq $pluginTaskHandlerName })) "plugin task handler reloaded on enable" ("name=$pluginTaskHandlerName")
$pkgUninstall = Invoke-Api -Method DELETE -Path "/api/system/plugin-packages/$pluginCode" -Token $adminToken
$invokeAfterUninstall = Invoke-Api -Method POST -Path "/api/system/plugin-packages/$pluginCode/invoke" -Token $adminToken -Body @{ action = "echo"; payload = "x" }
Assert-True ($pkgUninstall.Status -eq 200 -and $invokeAfterUninstall.Status -eq 404) "uninstall external plugin package" ("uninstall=$($pkgUninstall.Status) invoke=$($invokeAfterUninstall.Status)")
$pluginHandlersUninstalled = Invoke-Api -Method GET -Path "/api/system/jobs/handlers" -Token $adminToken
Assert-True ($pluginHandlersUninstalled.Status -eq 200 -and $null -eq ($pluginHandlersUninstalled.Json.data | Where-Object { $_.name -eq $pluginTaskHandlerName })) "plugin task handler removed after uninstall" ("name=$pluginTaskHandlerName")
Remove-Item -Path $pkgDirPath -Recurse -Force -ErrorAction SilentlyContinue
Remove-Item -Path $pkgZipPath -Force -ErrorAction SilentlyContinue

# V24: interval scheduling, running background task cancellation and role API-level data scope
$intervalJobResp = Invoke-Api -Method POST -Path "/api/system/jobs" -Token $adminToken -Body @{
    name = "Smoke Interval Job $suffix"; scheduleType = "interval"; intervalSeconds = 2; cron = ""; handler = "noop"; payload = "interval-tick"; status = 1; remark = "smoke interval"
}
$intervalJobId = $intervalJobResp.Json.data
$intervalInitial = Invoke-Api -Method GET -Path "/api/system/jobs/$intervalJobId" -Token $adminToken
Assert-True ($intervalJobResp.Status -eq 200 -and $intervalInitial.Json.data.scheduleType -eq "interval" -and $intervalInitial.Json.data.intervalSeconds -eq 2 -and $intervalInitial.Json.data.cron -eq "" -and $null -ne $intervalInitial.Json.data.nextRunTime) "create fixed interval job" ("create=$($intervalJobResp.Status) content=$($intervalJobResp.Content)")
$badIntervalResp = Invoke-Api -Method POST -Path "/api/system/jobs" -Token $adminToken -Body @{
    name = "Smoke Bad Interval $suffix"; scheduleType = "interval"; intervalSeconds = 0; cron = ""; handler = "noop"; payload = "x"; status = 0; remark = "bad interval"
}
Assert-True ($badIntervalResp.Status -eq 400) "interval job rejects invalid seconds" ("actual=$($badIntervalResp.Status)")
$intervalRan = $false
for ($i = 0; $i -lt 24; $i++) {
    Start-Sleep -Milliseconds 500
    $intervalCheck = Invoke-Api -Method GET -Path "/api/system/jobs/$intervalJobId" -Token $adminToken
    if ($intervalCheck.Json.data.runCount -ge 1) { $intervalRan = $true; break }
}
$intervalPause = Invoke-Api -Method POST -Path "/api/system/jobs/$intervalJobId/pause" -Token $adminToken
Assert-True ($intervalRan -and $intervalPause.Status -eq 200) "interval job triggers automatically by scheduler" ("ran=$intervalRan pause=$($intervalPause.Status)")

$sleepTaskPayload = @{ executable = "powershell"; arguments = '-NoProfile -Command "Start-Sleep -Seconds 20"'; workingDirectory = ""; timeoutSeconds = 30 } | ConvertTo-Json -Compress
$sleepTaskCreate = Invoke-Api -Method POST -Path "/api/monitor/tasks" -Token $adminToken -Body @{ taskType = "shell-command"; payload = $sleepTaskPayload }
$sleepTaskId = $sleepTaskCreate.Json.data
$sleepTaskRunning = $false
for ($i = 0; $i -lt 50; $i++) {
    Start-Sleep -Milliseconds 100
    $sleepTaskGet = Invoke-Api -Method GET -Path "/api/monitor/tasks/$sleepTaskId" -Token $adminToken
    if ($sleepTaskGet.Json.data.status -eq 1) { $sleepTaskRunning = $true; break }
}
$sleepCancelResp = Invoke-Api -Method POST -Path "/api/monitor/tasks/$sleepTaskId/cancel" -Token $adminToken
$sleepCancelled = $false
for ($i = 0; $i -lt 30; $i++) {
    Start-Sleep -Milliseconds 200
    $sleepAfterCancel = Invoke-Api -Method GET -Path "/api/monitor/tasks/$sleepTaskId" -Token $adminToken
    if ($sleepAfterCancel.Json.data.status -eq 4) { $sleepCancelled = $true; break }
}
Assert-True ($sleepTaskCreate.Status -eq 200 -and $sleepTaskRunning -and $sleepCancelResp.Status -eq 200 -and $sleepCancelled) "cancel running background task interrupts execution" ("create=$($sleepTaskCreate.Status) running=$sleepTaskRunning cancel=$($sleepCancelResp.Status) cancelled=$sleepCancelled error=$($sleepCancelResp.Content)")

$apiScopeRoleResp = Invoke-Api -Method POST -Path "/api/system/roles" -Token $adminToken -Body @{
    code = "smoke_api_scope_$suffix"; name = "Smoke Api Scope Role"; orgId = [long]$hqOrgId; sort = 96; status = 1; dataScope = 1; remark = "smoke api scope"
}
$apiScopeRoleId = $apiScopeRoleResp.Json.data
$userListMenu = $allMenus | Where-Object { $_.permissionCode -eq "system:user:list" } | Select-Object -First 1
$apiScopeRoleMenus = Invoke-Api -Method PUT -Path "/api/system/roles/$apiScopeRoleId/menus" -Token $adminToken -Body @{ menuIds = @([long]$userListMenu.id) }
$apiScopeListResp = Invoke-Api -Method GET -Path "/api/system/roles/$apiScopeRoleId/api-scopes" -Token $adminToken
$apiScopeSaveResp = Invoke-Api -Method PUT -Path "/api/system/roles/$apiScopeRoleId/api-scopes" -Token $adminToken -Body @{
    scopes = @(@{ apiCode = "system:user:list"; dataScope = 4; orgIds = @() })
}
$apiScopeUserAccount = "smoke_scope_user_$suffix"
$apiScopeUserResp = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = $apiScopeUserAccount; password = "Smoke@123456"; name = "Smoke Scope User"; gender = 0; status = 1; orgId = [long]$hqOrgId; roleIds = @([long]$apiScopeRoleId); positionIds = @(); remark = "smoke scope user"
}
$apiScopeLoginResp = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = $apiScopeUserAccount; password = "Smoke@123456" }
$apiScopeToken = $apiScopeLoginResp.Json.data.accessToken
$apiScopeUserList = Invoke-Api -Method GET -Path "/api/system/users?pageIndex=1&pageSize=50" -Token $apiScopeToken
Assert-True ($apiScopeRoleResp.Status -eq 200 -and $apiScopeRoleMenus.Status -eq 200 -and $apiScopeListResp.Status -eq 200 -and @($apiScopeListResp.Json.data).Count -ge 2 -and $apiScopeSaveResp.Status -eq 200 -and $apiScopeUserResp.Status -eq 200 -and $apiScopeLoginResp.Status -eq 200 -and $apiScopeUserList.Status -eq 200 -and $apiScopeUserList.Json.data.total -eq 1 -and $apiScopeUserList.Json.data.items[0].account -eq $apiScopeUserAccount) "interface data scope restricts user list" ("scopeList=$($apiScopeListResp.Status) save=$($apiScopeSaveResp.Status) userListStatus=$($apiScopeUserList.Status) total=$($apiScopeUserList.Json.data.total) content=$($apiScopeUserList.Content)")
$apiScopeBadResp = Invoke-Api -Method PUT -Path "/api/system/roles/$apiScopeRoleId/api-scopes" -Token $adminToken -Body @{
    scopes = @(@{ apiCode = "not:supported"; dataScope = 1 })
}
Assert-True ($apiScopeBadResp.Status -eq 400) "invalid api scope rejected" ("actual=$($apiScopeBadResp.Status)")

# V17: 业务审计快照、通用行级数据权限与多态业务关联底座
# 创建具备表单与支付权限的机构数据范围角色（dataScope=3 仅本机构），用于验证业务单据行级数据权限
$bizRoleResp = Invoke-Api -Method POST -Path "/api/system/roles" -Token $adminToken -Body @{
    code = "smoke_biz_scope_$suffix"
    name = "Smoke Biz Scope Role"
    orgId = [long]$hqOrgId
    sort = 95
    status = 1
    dataScope = 3
    dataScopeOrgIds = @()
    remark = "smoke biz scope role"
}
$bizRoleId = $bizRoleResp.Json.data
$bizPermCodes = @(
    "system:form:list", "system:form:create", "system:form:submit", "system:form:data", "system:form:update", "system:form:delete",
    "pay:order:list", "pay:order:manage", "system:file:upload", "system:file:list", "system:file:delete",
    "approval:instance:create", "approval:instance:list", "approval:approve", "system:message:send", "system:print:render"
)
$bizMenuIds = @()
foreach ($bizPermCode in $bizPermCodes) {
    $bizPermMenu = $allMenus | Where-Object { $_.permissionCode -eq $bizPermCode } | Select-Object -First 1
    if ($null -ne $bizPermMenu) {
        $bizMenuIds += [long]$bizPermMenu.id
    }
}
$bizRoleMenus = Invoke-Api -Method PUT -Path "/api/system/roles/$bizRoleId/menus" -Token $adminToken -Body @{ menuIds = $bizMenuIds }
Assert-True ($bizRoleResp.Status -eq 200 -and $bizRoleId -gt 0 -and $bizRoleMenus.Status -eq 200 -and $bizMenuIds.Count -eq 16) "create biz scope role with form and pay permissions" ("status=$($bizRoleResp.Status) menus=$($bizMenuIds.Count) content=$($bizRoleMenus.Content)")

# 在机构 A、机构 B 各创建一名业务用户并登录，用于验证创建人机构快照与跨机构越权
$bizPassword = "Biz@123456"
$bizAccountA = "biz_scope_a_$suffix"
$bizAccountB = "biz_scope_b_$suffix"
$bizUserAResp = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = $bizAccountA
    password = $bizPassword
    name = "Biz Scope User A"
    gender = 0
    status = 1
    orgId = [long]$scopeOrgAId
    roleIds = @([long]$bizRoleId)
    positionIds = @()
    remark = "smoke biz scope user a"
}
$bizUserIdA = $bizUserAResp.Json.data
$bizUserBResp = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = $bizAccountB
    password = $bizPassword
    name = "Biz Scope User B"
    gender = 0
    status = 1
    orgId = [long]$scopeOrgBId
    roleIds = @([long]$bizRoleId)
    positionIds = @()
    remark = "smoke biz scope user b"
}
$bizUserIdB = $bizUserBResp.Json.data
Assert-True ($bizUserAResp.Status -eq 200 -and $bizUserIdA -gt 0 -and $bizUserBResp.Status -eq 200 -and $bizUserIdB -gt 0) "create biz scope users in different orgs"
$bizLoginA = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = $bizAccountA; password = $bizPassword }
$bizLoginB = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = $bizAccountB; password = $bizPassword }
$bizTokenA = $bizLoginA.Json.data.accessToken
$bizTokenB = $bizLoginB.Json.data.accessToken
$bizPayloadA = Get-JwtPayload $bizTokenA
Assert-True ($bizLoginA.Status -eq 200 -and $bizLoginB.Status -eq 200 -and [long]$bizPayloadA.org -eq [long]$scopeOrgAId) "jwt contains org claim for audit snapshot" ("org=$($bizPayloadA.org)")

# 表单定义绑定审批流程：不存在的流程应被拒绝，有效流程应持久化并可通过详情读取
$bizFormSchema = '[{"key":"applyReason","label":"Reason","type":"text","required":true,"options":[]},{"key":"days","label":"Days","type":"number","required":false,"options":[]}]'
$bizFormBadFlow = Invoke-Api -Method POST -Path "/api/system/forms" -Token $adminToken -Body @{
    name = "Biz Form Bad Flow"
    code = "smoke_biz_badform_$suffix"
    description = "smoke"
    schemaJson = $bizFormSchema
    status = 1
    approvalFlowId = 99999999
}
Assert-True ($bizFormBadFlow.Status -eq 400) "form rejects nonexistent approval flow" ("actual=$($bizFormBadFlow.Status)")
$bizFormCreate = Invoke-Api -Method POST -Path "/api/system/forms" -Token $adminToken -Body @{
    name = "Biz Form With Flow"
    code = "smoke_biz_form_$suffix"
    description = "smoke"
    schemaJson = $bizFormSchema
    status = 1
    approvalFlowId = [long]$approvalFlowId
}
$bizFormId = $bizFormCreate.Json.data
$bizFormDetail = Invoke-Api -Method GET -Path "/api/system/forms/$bizFormId" -Token $adminToken
Assert-True ($bizFormCreate.Status -eq 200 -and $bizFormId -gt 0 -and $bizFormDetail.Status -eq 200 -and [long]$bizFormDetail.Json.data.approvalFlowId -eq [long]$approvalFlowId) "form stores approval flow binding" ("status=$($bizFormCreate.Status) display=$($bizFormDetail.Content)")

# 机构 A 用户提交表单：自动发起审批并回写 approvalInstanceId，审批实例带 biz_type/biz_id 与表单变量
$bizSubmitA = Invoke-Api -Method POST -Path "/api/system/forms/$bizFormId/data" -Token $bizTokenA -Body @{
    data = @{ applyReason = "biz-A-reason"; days = 2 }
}
$bizFormDataId = $bizSubmitA.Json.data.id
$bizApprovalId = $bizSubmitA.Json.data.approvalInstanceId
Assert-True ($bizSubmitA.Status -eq 200 -and $bizFormDataId -gt 0 -and $bizApprovalId -gt 0) "form submit auto starts linked approval" ("status=$($bizSubmitA.Status) content=$($bizSubmitA.Content)")
$bizApprovalDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$bizApprovalId" -Token $adminToken
Assert-True ($bizApprovalDetail.Status -eq 200 -and $bizApprovalDetail.Json.data.instance.bizType -eq "form_data" -and [long]$bizApprovalDetail.Json.data.instance.bizId -eq [long]$bizFormDataId -and ($bizApprovalDetail.Json.data.instance.variablesJson -match "biz-A-reason")) "auto approval carries biz link and form data variables" ("status=$($bizApprovalDetail.Status) content=$($bizApprovalDetail.Content)")

# 通用关联聚合：申请人 A 与超级管理员可访问并看到创建人/机构快照，机构 B 用户越权返回 403
$bizAssocA = Invoke-Api -Method GET -Path "/api/system/biz-associations/form_data/$bizFormDataId" -Token $bizTokenA
Assert-True ($bizAssocA.Status -eq 200 -and @($bizAssocA.Json.data.approvals).Count -ge 1 -and [long]$bizAssocA.Json.data.approvals[0].id -eq [long]$bizApprovalId -and [long]$bizAssocA.Json.data.creatorId -eq [long]$bizUserIdA -and [long]$bizAssocA.Json.data.creatorOrgId -eq [long]$scopeOrgAId) "form data association aggregates approval and audit snapshot" ("status=$($bizAssocA.Status) content=$($bizAssocA.Content)")
$bizAssocB = Invoke-Api -Method GET -Path "/api/system/biz-associations/form_data/$bizFormDataId" -Token $bizTokenB
Assert-True ($bizAssocB.Status -eq 403) "association query denies out-of-org user" ("actual=$($bizAssocB.Status)")

# 表单数据行级数据权限：机构 A 列表可见、机构 B 列表为空，B 修改/删除 A 的数据均返回 403
$bizFormDataListA = Invoke-Api -Method GET -Path "/api/system/forms/data?pageIndex=1&pageSize=10&formId=$bizFormId" -Token $bizTokenA
Assert-True ($bizFormDataListA.Status -eq 200 -and $bizFormDataListA.Json.data.total -eq 1 -and [long]$bizFormDataListA.Json.data.items[0].approvalInstanceId -eq [long]$bizApprovalId) "form data list visible to creator org with approval link" ("status=$($bizFormDataListA.Status) content=$($bizFormDataListA.Content)")
$bizFormDataListB = Invoke-Api -Method GET -Path "/api/system/forms/data?pageIndex=1&pageSize=10&formId=$bizFormId" -Token $bizTokenB
Assert-True ($bizFormDataListB.Status -eq 200 -and $bizFormDataListB.Json.data.total -eq 0) "form data list hidden from other org" ("status=$($bizFormDataListB.Status) total=$($bizFormDataListB.Json.data.total)")
$bizFormDataUpdateB = Invoke-Api -Method PUT -Path "/api/system/forms/data/$bizFormDataId" -Token $bizTokenB -Body @{ data = @{ applyReason = "hacked"; days = 9 } }
Assert-True ($bizFormDataUpdateB.Status -eq 403) "form data update denied across org" ("actual=$($bizFormDataUpdateB.Status)")
$bizFormDataDeleteB = Invoke-Api -Method DELETE -Path "/api/system/forms/data/$bizFormDataId" -Token $bizTokenB
Assert-True ($bizFormDataDeleteB.Status -eq 403) "form data delete denied across org" ("actual=$($bizFormDataDeleteB.Status)")

# 手工发起审批关联业务对象：跨机构引用返回 403，非法关联参数返回 400
$bizStartDenied = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $bizTokenB -Body @{
    flowId = [long]$approvalFlowId
    title = "Biz Link Denied"
    bizType = "form_data"
    bizId = [long]$bizFormDataId
}
Assert-True ($bizStartDenied.Status -eq 403) "approval start denies inaccessible biz link" ("actual=$($bizStartDenied.Status)")
$bizStartHalfLink = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{
    flowId = [long]$approvalFlowId
    title = "Biz Half Link"
    bizType = "form_data"
}
Assert-True ($bizStartHalfLink.Status -eq 400) "approval start rejects half biz link" ("actual=$($bizStartHalfLink.Status)")
$bizStartBadType = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{
    flowId = [long]$approvalFlowId
    title = "Biz Bad Type"
    bizType = "unknown_type"
    bizId = 1
}
Assert-True ($bizStartBadType.Status -eq 400) "approval start rejects unsupported biz type" ("actual=$($bizStartBadType.Status)")

# 支付订单关联业务对象并应用行级数据权限：A 可下单/查看/模拟支付，B 关联或访问均被拒绝
$bizPayA = Invoke-Api -Method POST -Path "/api/pay/orders" -Token $bizTokenA -Body @{
    channel = "wechat"
    subject = "bizpay A"
    amount = 3.21
    bizType = "form_data"
    bizId = [long]$bizFormDataId
}
Assert-True ($bizPayA.Status -eq 200 -and $bizPayA.Json.data.bizType -eq "form_data" -and [long]$bizPayA.Json.data.bizId -eq [long]$bizFormDataId) "pay order links accessible biz object" ("status=$($bizPayA.Status) content=$($bizPayA.Content)")
$bizPayId = $bizPayA.Json.data.id
$bizPayDenied = Invoke-Api -Method POST -Path "/api/pay/orders" -Token $bizTokenB -Body @{
    channel = "wechat"
    subject = "bizpay B"
    amount = 1.23
    bizType = "form_data"
    bizId = [long]$bizFormDataId
}
Assert-True ($bizPayDenied.Status -eq 403) "pay order denies inaccessible biz link" ("actual=$($bizPayDenied.Status)")
$bizPayListA = Invoke-Api -Method GET -Path "/api/pay/orders?pageIndex=1&pageSize=20&keyword=bizpay" -Token $bizTokenA
Assert-True ($bizPayListA.Status -eq 200 -and $bizPayListA.Json.data.total -ge 1 -and @($bizPayListA.Json.data.items | Where-Object { $_.id -eq $bizPayId }).Count -eq 1) "pay order list visible to creator org" ("status=$($bizPayListA.Status) total=$($bizPayListA.Json.data.total)")
$bizPayListB = Invoke-Api -Method GET -Path "/api/pay/orders?pageIndex=1&pageSize=20&keyword=bizpay" -Token $bizTokenB
Assert-True ($bizPayListB.Status -eq 200 -and $bizPayListB.Json.data.total -eq 0) "pay order list hidden from other org" ("status=$($bizPayListB.Status) total=$($bizPayListB.Json.data.total)")
$bizPayDetailB = Invoke-Api -Method GET -Path "/api/pay/orders/$bizPayId" -Token $bizTokenB
Assert-True ($bizPayDetailB.Status -eq 403) "pay order detail denied across org" ("actual=$($bizPayDetailB.Status)")
$bizPayMockB = Invoke-Api -Method POST -Path "/api/pay/orders/$bizPayId/mock-pay" -Token $bizTokenB
Assert-True ($bizPayMockB.Status -eq 403) "pay order operation denied across org" ("actual=$($bizPayMockB.Status)")
$bizPayMockA = Invoke-Api -Method POST -Path "/api/pay/orders/$bizPayId/mock-pay" -Token $bizTokenA
Assert-True ($bizPayMockA.Status -eq 200 -and $bizPayMockA.Json.data.status -eq 1) "pay order operation allowed for creator org" ("status=$($bizPayMockA.Status) content=$($bizPayMockA.Content)")

# 文件按 biz_type/biz_id 挂接业务对象：A 上传成功、B 关联上传返回 403、按业务对象筛选可查询
$bizFilePath = Join-Path ([System.IO.Path]::GetTempPath()) ("smoke-biz-$suffix.txt")
Set-Content -Path $bizFilePath -Value "biz file content" -Encoding UTF8
$bizUploadA = Invoke-UploadFile -FilePath $bizFilePath -Token $bizTokenA -Fields @{ bizType = "form_data"; bizId = [long]$bizFormDataId }
Assert-True ($bizUploadA.Status -eq 200 -and $bizUploadA.Json.data.bizType -eq "form_data" -and [long]$bizUploadA.Json.data.bizId -eq [long]$bizFormDataId) "file upload links accessible biz object" ("status=$($bizUploadA.Status) content=$($bizUploadA.Content)")
$bizFileId = $bizUploadA.Json.data.id
$bizUploadB = Invoke-UploadFile -FilePath $bizFilePath -Token $bizTokenB -Fields @{ bizType = "form_data"; bizId = [long]$bizFormDataId }
Assert-True ($bizUploadB.Status -eq 403) "file upload denies inaccessible biz link" ("actual=$($bizUploadB.Status)")
$bizFileList = Invoke-Api -Method GET -Path "/api/system/files?pageIndex=1&pageSize=10&bizType=form_data&bizId=$bizFormDataId&keyword=smoke-biz-$suffix" -Token $adminToken
Assert-True ($bizFileList.Status -eq 200 -and $bizFileList.Json.data.total -eq 1 -and [long]$bizFileList.Json.data.items[0].id -eq [long]$bizFileId) "file list filters by biz link" ("status=$($bizFileList.Status) total=$($bizFileList.Json.data.total)")

# 关联聚合最终应同时返回审批实例、附件与支付订单，证明多模块通过 biz_type/biz_id 串联
$bizAssocFinal = Invoke-Api -Method GET -Path "/api/system/biz-associations/form_data/$bizFormDataId" -Token $adminToken
Assert-True ($bizAssocFinal.Status -eq 200 -and @($bizAssocFinal.Json.data.approvals).Count -ge 1 -and @($bizAssocFinal.Json.data.files).Count -eq 1 -and @($bizAssocFinal.Json.data.payOrders).Count -eq 1 -and [long]$bizAssocFinal.Json.data.payOrders[0].id -eq [long]$bizPayId) "association aggregates approval file and pay order" ("status=$($bizAssocFinal.Status) content=$($bizAssocFinal.Content)")

# 审批流程停用后表单提交失败应补偿删除已插入的表单数据，不留下孤儿提交记录
$bizFlowDisable = Invoke-Api -Method PUT -Path "/api/approval/flows/$approvalFlowId" -Token $adminToken -Body @{
    name = "Smoke Leave Flow"
    code = "smoke_leave_$suffix"
    description = "smoke"
    nodesJson = $approvalNodes
    status = 0
}
$bizSubmitDisabled = Invoke-Api -Method POST -Path "/api/system/forms/$bizFormId/data" -Token $bizTokenA -Body @{
    data = @{ applyReason = "biz-rollback"; days = 1 }
}
$bizListAfterRollback = Invoke-Api -Method GET -Path "/api/system/forms/data?pageIndex=1&pageSize=10&formId=$bizFormId" -Token $adminToken
Assert-True ($bizFlowDisable.Status -eq 200 -and $bizSubmitDisabled.Status -eq 400 -and $bizListAfterRollback.Status -eq 200 -and $bizListAfterRollback.Json.data.total -eq 1) "failed auto approval rolls back form data insert" ("disable=$($bizFlowDisable.Status) submit=$($bizSubmitDisabled.Status) total=$($bizListAfterRollback.Json.data.total) content=$($bizSubmitDisabled.Content)")
$bizFlowRestore = Invoke-Api -Method PUT -Path "/api/approval/flows/$approvalFlowId" -Token $adminToken -Body @{
    name = "Smoke Leave Flow"
    code = "smoke_leave_$suffix"
    description = "smoke"
    nodesJson = $approvalNodes
    status = 1
}
Assert-True ($bizFlowRestore.Status -eq 200) "restore approval flow status"

# V032: 可扩展业务对象解析器、消息业务关联、公告业务对象与表单审批状态回显
# 表单数据列表与关联聚合应实时反映关联审批状态，审批任务列表携带所属业务对象关联
$bizFormDataPending = Invoke-Api -Method GET -Path "/api/system/forms/data?pageIndex=1&pageSize=10&formId=$bizFormId" -Token $bizTokenA
Assert-True ($bizFormDataPending.Status -eq 200 -and $bizFormDataPending.Json.data.total -eq 1 -and $bizFormDataPending.Json.data.items[0].approvalStatus -eq 0 -and $bizFormDataPending.Json.data.items[0].approvalStatusText -eq "审批中") "form data exposes pending approval status" ("status=$($bizFormDataPending.Status) content=$($bizFormDataPending.Content)")
$bizTaskList = Invoke-Api -Method GET -Path "/api/approval/tasks/mine?pageIndex=1&pageSize=50" -Token $adminToken
$bizTask = $bizTaskList.Json.data.items | Where-Object { $_.instanceId -eq $bizApprovalId -and $_.status -eq 0 } | Select-Object -First 1
Assert-True ($bizTaskList.Status -eq 200 -and $null -ne $bizTask -and $bizTask.bizType -eq "form_data" -and [long]$bizTask.bizId -eq [long]$bizFormDataId) "approval task carries biz link" ("status=$($bizTaskList.Status) content=$($bizTaskList.Content)")
$bizTaskHandle = Invoke-Api -Method POST -Path "/api/approval/tasks/$($bizTask.id)/handle" -Token $adminToken -Body @{ approved = $true; comment = "biz approve" }
Assert-True ($bizTaskHandle.Status -eq 200 -and $bizTaskHandle.Json.data.instance.status -eq 1) "approval linked to form data approved" ("status=$($bizTaskHandle.Status) content=$($bizTaskHandle.Content)")
$bizFormDataApproved = Invoke-Api -Method GET -Path "/api/system/forms/data?pageIndex=1&pageSize=10&formId=$bizFormId" -Token $bizTokenA
Assert-True ($bizFormDataApproved.Status -eq 200 -and $bizFormDataApproved.Json.data.items[0].approvalStatus -eq 1 -and $bizFormDataApproved.Json.data.items[0].approvalStatusText -eq "已通过") "form data reflects approved status" ("status=$($bizFormDataApproved.Status) content=$($bizFormDataApproved.Content)")
$bizAssocApproved = Invoke-Api -Method GET -Path "/api/system/biz-associations/form_data/$bizFormDataId" -Token $bizTokenA
Assert-True ($bizAssocApproved.Status -eq 200 -and $bizAssocApproved.Json.data.status -eq 1 -and $bizAssocApproved.Json.data.statusText -eq "已通过") "association reflects latest approval status" ("status=$($bizAssocApproved.Status) content=$($bizAssocApproved.Content)")

# 站内消息支持关联业务对象并按来源对象校验权限：管理员与创建人可关联，跨机构用户被拒绝，非法类型返回 400
$bizMsgAdmin = Invoke-Api -Method POST -Path "/api/system/messages/send" -Token $adminToken -Body @{
    receiverIds = @([long]$bizUserIdA)
    title = "biz-msg-admin"
    content = "linked to form data"
    type = 1
    bizType = "form_data"
    bizId = [long]$bizFormDataId
}
Assert-True ($bizMsgAdmin.Status -eq 200 -and $bizMsgAdmin.Json.data -eq 1) "admin sends message linked to form data" ("status=$($bizMsgAdmin.Status) content=$($bizMsgAdmin.Content)")
$bizMsgA = Invoke-Api -Method POST -Path "/api/system/messages/send" -Token $bizTokenA -Body @{
    receiverIds = @([long]1)
    title = "biz-msg-A"
    content = "from creator"
    type = 1
    bizType = "form_data"
    bizId = [long]$bizFormDataId
}
Assert-True ($bizMsgA.Status -eq 200 -and $bizMsgA.Json.data -eq 1) "creator sends message linked to own form data" ("status=$($bizMsgA.Status) content=$($bizMsgA.Content)")
$bizMsgB = Invoke-Api -Method POST -Path "/api/system/messages/send" -Token $bizTokenB -Body @{
    receiverIds = @([long]1)
    title = "biz-msg-B"
    content = "denied"
    type = 1
    bizType = "form_data"
    bizId = [long]$bizFormDataId
}
Assert-True ($bizMsgB.Status -eq 403) "message send denies inaccessible biz link" ("actual=$($bizMsgB.Status)")
$bizMsgBad = Invoke-Api -Method POST -Path "/api/system/messages/send" -Token $adminToken -Body @{
    receiverIds = @([long]$bizUserIdA)
    title = "biz-msg-bad"
    content = "bad type"
    type = 1
    bizType = "not_supported_biz"
    bizId = 1
}
Assert-True ($bizMsgBad.Status -eq 400) "message send rejects unsupported biz type" ("actual=$($bizMsgBad.Status)")
$bizMyMsg = Invoke-Api -Method GET -Path "/api/system/messages/my?pageIndex=1&pageSize=20&bizType=form_data&bizId=$bizFormDataId&keyword=biz-msg-admin" -Token $bizTokenA
Assert-True ($bizMyMsg.Status -eq 200 -and $bizMyMsg.Json.data.total -eq 1 -and $bizMyMsg.Json.data.items[0].bizType -eq "form_data" -and [long]$bizMyMsg.Json.data.items[0].bizId -eq [long]$bizFormDataId) "my messages filter by biz link" ("status=$($bizMyMsg.Status) content=$($bizMyMsg.Content)")
$bizAssocMsg = Invoke-Api -Method GET -Path "/api/system/biz-associations/form_data/$bizFormDataId" -Token $adminToken
$bizAssocMsgTitles = @($bizAssocMsg.Json.data.messages | ForEach-Object { $_.title })
Assert-True ($bizAssocMsg.Status -eq 200 -and ($bizAssocMsgTitles -contains "biz-msg-admin") -and ($bizAssocMsgTitles -contains "biz-msg-A")) "association aggregates linked messages" ("status=$($bizAssocMsg.Status) titles=$($bizAssocMsgTitles -join ',')")
$bizApprovalMsgs = Invoke-Api -Method GET -Path "/api/system/messages/my?pageIndex=1&pageSize=50&bizType=form_data&bizId=$bizFormDataId" -Token $bizTokenA
$bizApprovalNoticeCount = @($bizApprovalMsgs.Json.data.items | Where-Object { $_.sourceType -eq "approval" -and $_.bizType -eq "form_data" -and [long]$_.bizId -eq [long]$bizFormDataId }).Count
Assert-True ($bizApprovalMsgs.Status -eq 200 -and $bizApprovalNoticeCount -ge 1) "approval notification message inherits biz link" ("status=$($bizApprovalMsgs.Status) count=$bizApprovalNoticeCount")

# 系统公告作为业务对象接入关联体系：草稿仅创建人/超管可见，发布后普通用户可访问并聚合发布消息与附件
$bizNoticeCreate = Invoke-Api -Method POST -Path "/api/system/notices" -Token $adminToken -Body @{
    title = "Biz Notice $suffix"
    type = 1
    content = "notice linked biz content"
    isPinned = $false
}
$bizNoticeId = $bizNoticeCreate.Json.data
Assert-True ($bizNoticeCreate.Status -eq 200 -and $bizNoticeId -gt 0) "create notice for biz association" ("status=$($bizNoticeCreate.Status) content=$($bizNoticeCreate.Content)")
$bizNoticeDraftAdmin = Invoke-Api -Method GET -Path "/api/system/biz-associations/notice/$bizNoticeId" -Token $adminToken
Assert-True ($bizNoticeDraftAdmin.Status -eq 200 -and $bizNoticeDraftAdmin.Json.data.status -eq 0 -and $bizNoticeDraftAdmin.Json.data.statusText -eq "草稿" -and [long]$bizNoticeDraftAdmin.Json.data.creatorId -eq 1) "draft notice association visible to admin with creator snapshot" ("status=$($bizNoticeDraftAdmin.Status) content=$($bizNoticeDraftAdmin.Content)")
$bizNoticeDraftA = Invoke-Api -Method GET -Path "/api/system/biz-associations/notice/$bizNoticeId" -Token $bizTokenA
Assert-True ($bizNoticeDraftA.Status -eq 403) "draft notice association denied to non-creator" ("actual=$($bizNoticeDraftA.Status)")
$bizNoticePublish = Invoke-Api -Method POST -Path "/api/system/notices/$bizNoticeId/publish" -Token $adminToken
Assert-True ($bizNoticePublish.Status -eq 200 -and $bizNoticePublish.Json.data.status -eq 1) "publish notice for biz association" ("status=$($bizNoticePublish.Status) content=$($bizNoticePublish.Content)")
$bizNoticeAssocA = Invoke-Api -Method GET -Path "/api/system/biz-associations/notice/$bizNoticeId" -Token $bizTokenA
Assert-True ($bizNoticeAssocA.Status -eq 200 -and $bizNoticeAssocA.Json.data.status -eq 1 -and $bizNoticeAssocA.Json.data.statusText -eq "已发布" -and @($bizNoticeAssocA.Json.data.messages).Count -ge 1) "published notice association visible with publish messages" ("status=$($bizNoticeAssocA.Status) content=$($bizNoticeAssocA.Content)")
$bizNoticeUpload = Invoke-UploadFile -FilePath $bizFilePath -Token $bizTokenA -Fields @{ bizType = "notice"; bizId = [long]$bizNoticeId }
Assert-True ($bizNoticeUpload.Status -eq 200 -and $bizNoticeUpload.Json.data.bizType -eq "notice" -and [long]$bizNoticeUpload.Json.data.bizId -eq [long]$bizNoticeId) "creator uploads file linked to published notice" ("status=$($bizNoticeUpload.Status) content=$($bizNoticeUpload.Content)")
$bizNoticeFileId = $bizNoticeUpload.Json.data.id
$bizNoticeAssocFinal = Invoke-Api -Method GET -Path "/api/system/biz-associations/notice/$bizNoticeId" -Token $adminToken
Assert-True ($bizNoticeAssocFinal.Status -eq 200 -and @($bizNoticeAssocFinal.Json.data.files).Count -eq 1 -and @($bizNoticeAssocFinal.Json.data.messages).Count -ge 1) "notice association aggregates file and messages" ("status=$($bizNoticeAssocFinal.Status) content=$($bizNoticeAssocFinal.Content)")

# 其余业务对象解析器同样生效：支付订单按机构数据范围校验，审批实例按申请人/审批人参与关系校验
$bizPayAssocA = Invoke-Api -Method GET -Path "/api/system/biz-associations/pay_order/$bizPayId" -Token $bizTokenA
$bizPayAssocB = Invoke-Api -Method GET -Path "/api/system/biz-associations/pay_order/$bizPayId" -Token $bizTokenB
Assert-True ($bizPayAssocA.Status -eq 200 -and $bizPayAssocA.Json.data.bizType -eq "pay_order" -and $bizPayAssocB.Status -eq 403) "pay order resolver enforces org scope" ("a=$($bizPayAssocA.Status) b=$($bizPayAssocB.Status)")
$bizApprovalAssocAdmin = Invoke-Api -Method GET -Path "/api/system/biz-associations/approval_instance/$bizApprovalId" -Token $adminToken
$bizApprovalAssocB = Invoke-Api -Method GET -Path "/api/system/biz-associations/approval_instance/$bizApprovalId" -Token $bizTokenB
Assert-True ($bizApprovalAssocAdmin.Status -eq 200 -and $bizApprovalAssocAdmin.Json.data.bizType -eq "approval_instance" -and $bizApprovalAssocB.Status -eq 403) "approval instance resolver enforces participation" ("admin=$($bizApprovalAssocAdmin.Status) b=$($bizApprovalAssocB.Status)")

# V033: 文件关联权限收口、审批参与人查看来源单据、已关闭公告查阅、业务打印记录与审批状态变更事件
# 文件列表按业务对象筛选、下载、删除均需校验来源业务对象访问权限：B 越权均返回 403，A 可正常下载
$bizFileListB = Invoke-Api -Method GET -Path "/api/system/files?pageIndex=1&pageSize=10&bizType=form_data&bizId=$bizFormDataId" -Token $bizTokenB
Assert-True ($bizFileListB.Status -eq 403) "file list by biz link denied across org" ("actual=$($bizFileListB.Status)")
$bizFileDownloadB = Invoke-DownloadBytes -Path "/api/system/files/$bizFileId/download" -Token $bizTokenB
Assert-True ($bizFileDownloadB.Status -eq 403) "file download denied for inaccessible linked biz" ("actual=$($bizFileDownloadB.Status)")
$bizFileDownloadA = Invoke-DownloadBytes -Path "/api/system/files/$bizFileId/download" -Token $bizTokenA
Assert-True ($bizFileDownloadA.Status -eq 200 -and $bizFileDownloadA.Bytes.Length -gt 0) "file download allowed for linked biz owner" ("actual=$($bizFileDownloadA.Status)")
$bizFileDeleteB = Invoke-Api -Method DELETE -Path "/api/system/files/$bizFileId" -Token $bizTokenB
Assert-True ($bizFileDeleteB.Status -eq 403) "file delete denied for inaccessible linked biz" ("actual=$($bizFileDeleteB.Status)")

# 跨机构审批人：B 虽不在表单数据数据范围内，但作为关联审批任务受理人可通过关联接口读取来源表单，其他数据仍被拒绝
$bizApproverNodes = '[{"name":"BReview","mode":"any","approvers":[' + $bizUserIdB + '],"cc":[]}]'
$bizApproverFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Biz Approver Flow"
    code = "smoke_biz_approver_$suffix"
    description = "biz approver flow"
    nodesJson = $bizApproverNodes
    status = 1
}
$bizApproverFlowId = $bizApproverFlow.Json.data
$bizApproverSchema = '[{"key":"reason","label":"Reason","type":"text","required":true,"options":[]}]'
$bizApproverForm = Invoke-Api -Method POST -Path "/api/system/forms" -Token $adminToken -Body @{
    name = "Biz Approver Form"
    code = "smoke_biz_approver_form_$suffix"
    description = "biz approver form"
    schemaJson = $bizApproverSchema
    status = 1
    approvalFlowId = [long]$bizApproverFlowId
}
$bizApproverFormId = $bizApproverForm.Json.data
Assert-True ($bizApproverFlow.Status -eq 200 -and $bizApproverForm.Status -eq 200 -and $bizApproverFormId -gt 0) "create cross-org approver flow and form" ("flow=$($bizApproverFlow.Status) form=$($bizApproverForm.Status) content=$($bizApproverForm.Content)")
$bizApproverSubmit = Invoke-Api -Method POST -Path "/api/system/forms/$bizApproverFormId/data" -Token $bizTokenA -Body @{ data = @{ reason = "cross-org approval" } }
$bizApproverFormDataId = $bizApproverSubmit.Json.data.id
$bizApproverInstanceId = $bizApproverSubmit.Json.data.approvalInstanceId
Assert-True ($bizApproverSubmit.Status -eq 200 -and $bizApproverFormDataId -gt 0 -and $bizApproverInstanceId -gt 0) "creator submits form assigned to other org approver" ("status=$($bizApproverSubmit.Status) content=$($bizApproverSubmit.Content)")
$bizApproverTasks = Invoke-Api -Method GET -Path "/api/approval/tasks/mine?pageIndex=1&pageSize=50" -Token $bizTokenB
$bizApproverTask = $bizApproverTasks.Json.data.items | Where-Object { $_.instanceId -eq $bizApproverInstanceId -and $_.status -eq 0 } | Select-Object -First 1
Assert-True ($bizApproverTasks.Status -eq 200 -and $null -ne $bizApproverTask -and $bizApproverTask.bizType -eq "form_data" -and [long]$bizApproverTask.bizId -eq [long]$bizApproverFormDataId) "cross-org approver task carries biz link" ("status=$($bizApproverTasks.Status) content=$($bizApproverTasks.Content)")
$bizApproverAssocB = Invoke-Api -Method GET -Path "/api/system/biz-associations/form_data/$bizApproverFormDataId" -Token $bizTokenB
Assert-True ($bizApproverAssocB.Status -eq 200 -and [long]$bizApproverAssocB.Json.data.bizId -eq [long]$bizApproverFormDataId) "approver can read source form data via association" ("status=$($bizApproverAssocB.Status) content=$($bizApproverAssocB.Content)")
$bizApproverListB = Invoke-Api -Method GET -Path "/api/system/forms/data?pageIndex=1&pageSize=10&formId=$bizApproverFormId" -Token $bizTokenB
Assert-True ($bizApproverListB.Status -eq 200 -and $bizApproverListB.Json.data.total -eq 0) "approver direct form data list remains data-scoped" ("status=$($bizApproverListB.Status) total=$($bizApproverListB.Json.data.total)")
$bizApproverOtherB = Invoke-Api -Method GET -Path "/api/system/biz-associations/form_data/$bizFormDataId" -Token $bizTokenB
Assert-True ($bizApproverOtherB.Status -eq 403) "non-participant unrelated form data remains denied" ("actual=$($bizApproverOtherB.Status)")
$bizApproverHandle = Invoke-Api -Method POST -Path "/api/approval/tasks/$($bizApproverTask.id)/handle" -Token $bizTokenB -Body @{ approved = $true; comment = "B approved" }
$bizApproverAssocAfter = Invoke-Api -Method GET -Path "/api/system/biz-associations/form_data/$bizApproverFormDataId" -Token $bizTokenB
Assert-True ($bizApproverHandle.Status -eq 200 -and $bizApproverHandle.Json.data.instance.status -eq 1 -and $bizApproverAssocAfter.Status -eq 200 -and $bizApproverAssocAfter.Json.data.status -eq 1) "approver retains source access after approval" ("handle=$($bizApproverHandle.Status) assoc=$($bizApproverAssocAfter.Status) content=$($bizApproverHandle.Content)")

# 已关闭公告仍对登录用户保留历史查阅能力，避免历史消息与关联链接失效
$bizNoticeClose = Invoke-Api -Method POST -Path "/api/system/notices/$bizNoticeId/close" -Token $adminToken
$bizNoticeClosedB = Invoke-Api -Method GET -Path "/api/system/biz-associations/notice/$bizNoticeId" -Token $bizTokenB
Assert-True ($bizNoticeClose.Status -eq 200 -and $bizNoticeClosedB.Status -eq 200 -and $bizNoticeClosedB.Json.data.status -eq 2 -and $bizNoticeClosedB.Json.data.statusText -eq "已关闭") "closed notice remains readable via biz association" ("close=$($bizNoticeClose.Status) status=$($bizNoticeClosedB.Status) content=$($bizNoticeClosedB.Content)")

# 打印模板渲染支持 biz_type/biz_id 业务关联：校验访问权限并写入打印记录供关联聚合查询
$bizPrintTemplate = Invoke-Api -Method POST -Path "/api/system/print-templates" -Token $adminToken -Body @{
    name = "Biz Print Template"
    code = "smoke_biz_print_$suffix"
    content = "<div>{{title}}</div>"
    remark = "biz print template"
    status = 1
}
$bizPrintTemplateId = $bizPrintTemplate.Json.data
Assert-True ($bizPrintTemplate.Status -eq 200 -and $bizPrintTemplateId -gt 0) "create print template for biz association" ("status=$($bizPrintTemplate.Status) content=$($bizPrintTemplate.Content)")
$bizPrintRender = Invoke-Api -Method POST -Path "/api/system/print-templates/render" -Token $adminToken -Body @{
    templateId = [long]$bizPrintTemplateId
    variables = @{ title = "biz print title" }
    bizType = "form_data"
    bizId = [long]$bizFormDataId
}
Assert-True ($bizPrintRender.Status -eq 200 -and $bizPrintRender.Json.data.html -match "biz print title") "print render with biz link succeeds" ("status=$($bizPrintRender.Status) content=$($bizPrintRender.Content)")
$bizPrintRenderB = Invoke-Api -Method POST -Path "/api/system/print-templates/render" -Token $bizTokenB -Body @{
    templateId = [long]$bizPrintTemplateId
    variables = @{ title = "denied print" }
    bizType = "form_data"
    bizId = [long]$bizFormDataId
}
Assert-True ($bizPrintRenderB.Status -eq 403) "print render denies inaccessible biz link" ("actual=$($bizPrintRenderB.Status)")
$bizPrintAssoc = Invoke-Api -Method GET -Path "/api/system/biz-associations/form_data/$bizFormDataId" -Token $adminToken
Assert-True ($bizPrintAssoc.Status -eq 200 -and @($bizPrintAssoc.Json.data.prints).Count -eq 1 -and @($bizPrintAssoc.Json.data.prints)[0].templateCode -eq "smoke_biz_print_$suffix" -and @($bizPrintAssoc.Json.data.prints)[0].format -eq "html") "association aggregates print records" ("status=$($bizPrintAssoc.Status) content=$($bizPrintAssoc.Json.data.prints | ConvertTo-Json -Compress)")

# V034: 系统公告与定时任务行级数据权限（按创建人/创建机构快照过滤）
$v034MenuCodes = @(
    "system:notice:list", "system:notice:create", "system:notice:update", "system:notice:delete", "system:notice:publish",
    "system:job:list", "system:job:create", "system:job:update", "system:job:delete", "system:job:run"
)
$v034MenuIds = @()
foreach ($v034Code in $v034MenuCodes) {
    $v034Menu = $allMenus | Where-Object { $_.permissionCode -eq $v034Code } | Select-Object -First 1
    if ($null -ne $v034Menu) { $v034MenuIds += [long]$v034Menu.id }
}
$v034RoleMenus = Invoke-Api -Method PUT -Path "/api/system/roles/$scopeRoleId/menus" -Token $adminToken -Body @{ menuIds = $v034MenuIds }
$v034Login = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = $scopeAccountA; password = $scopePassword }
$v034Token = $v034Login.Json.data.accessToken
Assert-True ($v034RoleMenus.Status -eq 200 -and $v034MenuIds.Count -eq 10 -and $v034Login.Status -eq 200) "prepare self-scope role with notice and job permissions" ("menus=$($v034MenuIds.Count) status=$($v034RoleMenus.Status) login=$($v034Login.Status)")

$v034AdminNotice = Invoke-Api -Method POST -Path "/api/system/notices" -Token $adminToken -Body @{
    title = "V034 Notice Admin $suffix"; type = 1; content = "admin notice content"; isPinned = $false
}
$v034SelfNotice = Invoke-Api -Method POST -Path "/api/system/notices" -Token $v034Token -Body @{
    title = "V034 Notice Self $suffix"; type = 1; content = "self notice content"; isPinned = $false
}
$v034AdminNoticeId = $v034AdminNotice.Json.data
Assert-True ($v034AdminNotice.Status -eq 200 -and $v034AdminNoticeId -gt 0 -and $v034SelfNotice.Status -eq 200 -and $v034SelfNotice.Json.data -gt 0) "create admin and self-scope notices" ("admin=$($v034AdminNotice.Status) self=$($v034SelfNotice.Status) content=$($v034SelfNotice.Content)")
$v034NoticeList = Invoke-Api -Method GET -Path "/api/system/notices?pageIndex=1&pageSize=20&keyword=V034%20Notice" -Token $v034Token
$v034NoticeItems = @($v034NoticeList.Json.data.items)
Assert-True ($v034NoticeList.Status -eq 200 -and $v034NoticeList.Json.data.total -eq 1 -and $v034NoticeItems[0].title -eq "V034 Notice Self $suffix") "notice list restricted to own created records" ("status=$($v034NoticeList.Status) total=$($v034NoticeList.Json.data.total) content=$($v034NoticeList.Content)")
$v034NoticeDetailDenied = Invoke-Api -Method GET -Path "/api/system/notices/$v034AdminNoticeId" -Token $v034Token
Assert-True ($v034NoticeDetailDenied.Status -eq 403) "notice detail denied outside data scope" ("actual=$($v034NoticeDetailDenied.Status)")
$v034NoticeUpdateDenied = Invoke-Api -Method PUT -Path "/api/system/notices/$v034AdminNoticeId" -Token $v034Token -Body @{
    title = "Hacked Notice"; type = 1; content = "hacked"; isPinned = $false
}
Assert-True ($v034NoticeUpdateDenied.Status -eq 403) "notice update denied outside data scope" ("actual=$($v034NoticeUpdateDenied.Status)")
$v034AdminNoticeList = Invoke-Api -Method GET -Path "/api/system/notices?pageIndex=1&pageSize=20&keyword=V034%20Notice" -Token $adminToken
Assert-True ($v034AdminNoticeList.Status -eq 200 -and $v034AdminNoticeList.Json.data.total -eq 2) "super admin sees all notices" ("total=$($v034AdminNoticeList.Json.data.total)")

$v034AdminJob = Invoke-Api -Method POST -Path "/api/system/jobs" -Token $adminToken -Body @{
    name = "V034 Admin Job $suffix"; cron = "0 0 1 * *"; handler = "noop"; payload = "noop-admin"; status = 0; remark = "v034 admin"
}
$v034SelfJob = Invoke-Api -Method POST -Path "/api/system/jobs" -Token $v034Token -Body @{
    name = "V034 Self Job $suffix"; cron = "0 0 1 * *"; handler = "noop"; payload = "noop-self"; status = 0; remark = "v034 self"
}
$v034AdminJobId = $v034AdminJob.Json.data
$v034SelfJobId = $v034SelfJob.Json.data
Assert-True ($v034AdminJob.Status -eq 200 -and $v034AdminJobId -gt 0 -and $v034SelfJob.Status -eq 200 -and $v034SelfJobId -gt 0) "create admin and self-scope jobs" ("admin=$($v034AdminJob.Status) self=$($v034SelfJob.Status) content=$($v034SelfJob.Content)")
$v034JobList = Invoke-Api -Method GET -Path "/api/system/jobs?pageIndex=1&pageSize=20&keyword=V034" -Token $v034Token
$v034JobItems = @($v034JobList.Json.data.items)
Assert-True ($v034JobList.Status -eq 200 -and $v034JobList.Json.data.total -eq 1 -and $v034JobItems[0].name -eq "V034 Self Job $suffix") "job list restricted to own created records" ("status=$($v034JobList.Status) total=$($v034JobList.Json.data.total) content=$($v034JobList.Content)")
$v034JobDetailDenied = Invoke-Api -Method GET -Path "/api/system/jobs/$v034AdminJobId" -Token $v034Token
Assert-True ($v034JobDetailDenied.Status -eq 403) "job detail denied outside data scope" ("actual=$($v034JobDetailDenied.Status)")
$v034JobRunDenied = Invoke-Api -Method POST -Path "/api/system/jobs/$v034AdminJobId/run" -Token $v034Token
Assert-True ($v034JobRunDenied.Status -eq 403) "job run denied outside data scope" ("actual=$($v034JobRunDenied.Status)")
$v034JobDeleteDenied = Invoke-Api -Method DELETE -Path "/api/system/jobs/$v034AdminJobId" -Token $v034Token
Assert-True ($v034JobDeleteDenied.Status -eq 403) "job delete denied outside data scope" ("actual=$($v034JobDeleteDenied.Status)")
$v034AdminJobRun = Invoke-Api -Method POST -Path "/api/system/jobs/$v034AdminJobId/run" -Token $adminToken
Assert-True ($v034AdminJobRun.Status -eq 200 -and $v034AdminJobRun.Json.data.status -eq 1) "admin runs admin job" ("status=$($v034AdminJobRun.Status) content=$($v034AdminJobRun.Content)")
$v034SelfJobRun = Invoke-Api -Method POST -Path "/api/system/jobs/$v034SelfJobId/run" -Token $v034Token
Assert-True ($v034SelfJobRun.Status -eq 200 -and $v034SelfJobRun.Json.data.status -eq 1) "self-scope user runs own job" ("status=$($v034SelfJobRun.Status) content=$($v034SelfJobRun.Content)")
$v034SelfLogs = Invoke-Api -Method GET -Path "/api/system/jobs/logs?pageIndex=1&pageSize=50&keyword=V034" -Token $v034Token
Assert-True ($v034SelfLogs.Status -eq 200 -and $v034SelfLogs.Json.data.total -eq 1 -and $v034SelfLogs.Json.data.items[0].jobName -eq "V034 Self Job $suffix") "job logs restricted to own jobs" ("status=$($v034SelfLogs.Status) total=$($v034SelfLogs.Json.data.total) content=$($v034SelfLogs.Content)")
$v034AdminLogs = Invoke-Api -Method GET -Path "/api/system/jobs/logs?pageIndex=1&pageSize=50&keyword=V034" -Token $adminToken
Assert-True ($v034AdminLogs.Status -eq 200 -and $v034AdminLogs.Json.data.total -ge 2) "super admin sees all job logs" ("total=$($v034AdminLogs.Json.data.total)")

# 清理本轮新增的关联文件、测试用户与角色，避免影响后续清理统计
if ($bizPrintTemplateId) {
    Invoke-Api -Method DELETE -Path "/api/system/print-templates/$bizPrintTemplateId" -Token $adminToken | Out-Null
}
if ($bizNoticeFileId) {
    Invoke-Api -Method DELETE -Path "/api/system/files/$bizNoticeFileId" -Token $adminToken | Out-Null
}
if ($bizFileId) {
    Invoke-Api -Method DELETE -Path "/api/system/files/$bizFileId" -Token $adminToken | Out-Null
}
if (Test-Path $bizFilePath) {
    Remove-Item $bizFilePath -Force -ErrorAction SilentlyContinue
}
if ($bizUserIdA) {
    Invoke-Api -Method DELETE -Path "/api/system/users/$bizUserIdA" -Token $adminToken | Out-Null
}
if ($bizUserIdB) {
    Invoke-Api -Method DELETE -Path "/api/system/users/$bizUserIdB" -Token $adminToken | Out-Null
}
if ($bizRoleId) {
    Invoke-Api -Method DELETE -Path "/api/system/roles/$bizRoleId" -Token $adminToken | Out-Null
}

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
if ($importedUserId) {
    $deleteImported = Invoke-Api -Method DELETE -Path "/api/system/users/$importedUserId" -Token $adminToken
    Assert-True ($deleteImported.Status -eq 200) "cleanup imported user"
    $importedUserId = $null
}
if ($positionId) {
    $deletePosition = Invoke-Api -Method DELETE -Path "/api/system/positions/$positionId" -Token $adminToken
    Assert-True ($deletePosition.Status -eq 200) "cleanup smoke position"
}
if ($roleId) {
    $deleteRole = Invoke-Api -Method DELETE -Path "/api/system/roles/$roleId" -Token $adminToken
    Assert-True ($deleteRole.Status -eq 200) "cleanup smoke role"
}
if ($fileId) {
    $deleteCleanupFile = Invoke-Api -Method DELETE -Path "/api/system/files/$fileId" -Token $adminToken
    Assert-True ($deleteCleanupFile.Status -eq 200) "cleanup smoke file"
}
# V38: 图形化审批流程（条件网关/并行网关）与租户单据流程配置
$graphVarsJson = ConvertTo-Json -InputObject @(@{ key = "days"; label = "资费天数"; type = "number"; required = $true; defaultValue = $null; options = @() }) -Depth 5 -Compress
$graphModel = @{
    nodes = @(
        @{ id = "start_1"; type = "start"; name = "开始"; x = 120; y = 40; props = @{} },
        @{ id = "gw_1"; type = "condition"; name = "天数判断"; x = 120; y = 140; props = @{} },
        @{ id = "approval_big"; type = "approval"; name = "大额审批"; x = 40; y = 250; props = @{ approveMode = "single"; assigneeType = "member"; assigneeIds = @(1); rejectRule = "terminate"; notifyChannels = @("site") } },
        @{ id = "approval_small"; type = "approval"; name = "小额审批"; x = 280; y = 250; props = @{ approveMode = "single"; assigneeType = "member"; assigneeIds = @(1); rejectRule = "terminate"; notifyChannels = @("site"); callback = @{ enabled = $true; method = "POST"; url = "/api/noop/callback"; headers = ""; body = '{"instanceId":"${instanceId}"}' } } },
        @{ id = "end_1"; type = "end"; name = "结束"; x = 120; y = 380; props = @{} }
    )
    edges = @(
        @{ id = "edge_1"; source = "start_1"; target = "gw_1"; name = ""; condition = $null },
        @{ id = "edge_2"; source = "gw_1"; target = "approval_big"; name = "大于1"; condition = @{ logic = "and"; conditions = @(@{ field = "days"; operator = "gt"; value = 1 }) } },
        @{ id = "edge_3"; source = "gw_1"; target = "approval_small"; name = "默认"; condition = $null },
        @{ id = "edge_4"; source = "approval_big"; target = "end_1"; name = ""; condition = $null },
        @{ id = "edge_5"; source = "approval_small"; target = "end_1"; name = ""; condition = $null }
    )
}
$graphFlowName = "Smoke 图流程 $suffix"
$graphFlowCreate = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = $graphFlowName; code = "smoke_graph_$suffix"; description = "图形化条件分支流程"; nodesJson = "[]"
    graphJson = ($graphModel | ConvertTo-Json -Depth 10 -Compress); variableDefsJson = $graphVarsJson; status = 1
}
Assert-True ($graphFlowCreate.Status -eq 200 -and $graphFlowCreate.Json.data -gt 0) "create graph approval flow with condition gateway" ("status=$($graphFlowCreate.Status) content=$($graphFlowCreate.Content)")
$graphFlowId = $graphFlowCreate.Json.data

$badGraphVars = ConvertTo-Json -InputObject @(@{ key = "reason"; label = "事由"; type = "string"; required = $false; options = @() }) -Depth 5 -Compress
$badGraphField = $graphModel | ConvertTo-Json -Depth 10 | ConvertFrom-Json
$badGraphField.edges[1].condition.conditions[0].field = "unknownField"
$badGraphFieldFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 非法条件字段 $suffix"; code = "smoke_badgraph_$suffix"; nodesJson = "[]"
    graphJson = ($badGraphField | ConvertTo-Json -Depth 10 -Compress); variableDefsJson = $badGraphVars; status = 1
}
Assert-True ($badGraphFieldFlow.Status -eq 400) "graph flow rejects condition field not defined in variables" ("status=$($badGraphFieldFlow.Status) content=$($badGraphFieldFlow.Content)")

$graphMissingRequired = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $graphFlowId; title = "Smoke 缺必填图变量"; variablesJson = '{}' }
Assert-True ($graphMissingRequired.Status -eq 400) "graph flow start rejects missing required variable" ("status=$($graphMissingRequired.Status) content=$($graphMissingRequired.Content)")
$graphUnknownKey = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $graphFlowId; title = "Smoke 未知图变量"; variablesJson = '{"days":2,"extraKey":1}' }
Assert-True ($graphUnknownKey.Status -eq 400) "graph flow start rejects unknown variable key" ("status=$($graphUnknownKey.Status) content=$($graphUnknownKey.Content)")
$graphWrongType = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $graphFlowId; title = "Smoke 类型错误"; variablesJson = '{"days":"abc"}' }
Assert-True ($graphWrongType.Status -eq 400) "graph flow start rejects wrong variable type" ("status=$($graphWrongType.Status) content=$($graphWrongType.Content)")

$graphStartBig = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $graphFlowId; title = "Smoke 大额分支 $suffix"; variablesJson = '{"days":5}' }
Assert-True ($graphStartBig.Status -eq 200 -and $graphStartBig.Json.data.status -eq 0) "graph flow start routes to condition branch" ("status=$($graphStartBig.Status) content=$($graphStartBig.Content)")
$graphBigDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$($graphStartBig.Json.data.id)" -Token $adminToken
$graphBigTask = @($graphBigDetail.Json.data.tasks | Where-Object { $_.status -eq 0 }) | Select-Object -First 1
Assert-True ($null -ne $graphBigTask -and $graphBigTask.nodeName -eq "大额审批") "condition branch selects matching approval node" ("content=$($graphBigDetail.Content)")
$graphBigHandle = Invoke-Api -Method POST -Path "/api/approval/tasks/$($graphBigTask.id)/handle" -Token $adminToken -Body @{ approved = $true; comment = "同意" }
Assert-True ($graphBigHandle.Status -eq 200 -and $graphBigHandle.Json.data.instance.status -eq 1) "graph condition branch approval completes instance" ("status=$($graphBigHandle.Status) content=$($graphBigHandle.Content)")

$graphStartSmall = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $graphFlowId; title = "Smoke 默认分支 $suffix"; variablesJson = '{"days":0}' }
$graphSmallDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$($graphStartSmall.Json.data.id)" -Token $adminToken
$graphSmallTask = @($graphSmallDetail.Json.data.tasks | Where-Object { $_.status -eq 0 }) | Select-Object -First 1
Assert-True ($graphStartSmall.Status -eq 200 -and $null -ne $graphSmallTask -and $graphSmallTask.nodeName -eq "小额审批") "condition gateway falls back to default edge node" ("content=$($graphSmallDetail.Content)")
$graphSmallHandle = Invoke-Api -Method POST -Path "/api/approval/tasks/$($graphSmallTask.id)/handle" -Token $adminToken -Body @{ approved = $true; comment = "同意" }
Assert-True ($graphSmallHandle.Status -eq 200 -and $graphSmallHandle.Json.data.instance.status -eq 1) "graph callback failure does not block approval completion" ("status=$($graphSmallHandle.Status) content=$($graphSmallHandle.Content)")

$parallelModel = @{
    nodes = @(
        @{ id = "start_1"; type = "start"; name = "开始"; x = 160; y = 40; props = @{} },
        @{ id = "parallel_1"; type = "parallel"; name = "并行分叉"; x = 160; y = 130; props = @{ groupNo = 1; parallelStrategy = "all" } },
        @{ id = "approval_a"; type = "approval"; name = "并行审批A"; x = 60; y = 230; props = @{ approveMode = "single"; assigneeType = "member"; assigneeIds = @(1); rejectRule = "terminate"; notifyChannels = @("site") } },
        @{ id = "approval_b"; type = "approval"; name = "并行审批B"; x = 260; y = 230; props = @{ approveMode = "single"; assigneeType = "member"; assigneeIds = @(1); rejectRule = "terminate"; notifyChannels = @("site") } },
        @{ id = "parallel_2"; type = "parallel"; name = "并行汇聚"; x = 160; y = 330; props = @{ groupNo = 1; parallelStrategy = "all" } },
        @{ id = "end_1"; type = "end"; name = "结束"; x = 160; y = 420; props = @{} }
    )
    edges = @(
        @{ id = "pe1"; source = "start_1"; target = "parallel_1"; name = ""; condition = $null },
        @{ id = "pe2"; source = "parallel_1"; target = "approval_a"; name = ""; condition = $null },
        @{ id = "pe3"; source = "parallel_1"; target = "approval_b"; name = ""; condition = $null },
        @{ id = "pe4"; source = "approval_a"; target = "parallel_2"; name = ""; condition = $null },
        @{ id = "pe5"; source = "approval_b"; target = "parallel_2"; name = ""; condition = $null },
        @{ id = "pe6"; source = "parallel_2"; target = "end_1"; name = ""; condition = $null }
    )
}
$parallelFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 并行流程 $suffix"; code = "smoke_parallel_$suffix"; nodesJson = "[]"
    graphJson = ($parallelModel | ConvertTo-Json -Depth 10 -Compress); variableDefsJson = "[]"; status = 1
}
Assert-True ($parallelFlow.Status -eq 200 -and $parallelFlow.Json.data -gt 0) "create parallel gateway approval flow" ("status=$($parallelFlow.Status) content=$($parallelFlow.Content)")
$parallelStart = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $parallelFlow.Json.data; title = "Smoke 并行审批 $suffix" }
$parallelDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$($parallelStart.Json.data.id)" -Token $adminToken
$parallelPending = @($parallelDetail.Json.data.tasks | Where-Object { $_.status -eq 0 })
Assert-True ($parallelStart.Status -eq 200 -and $parallelPending.Count -eq 2) "parallel gateway creates tasks for both branches" ("content=$($parallelDetail.Content)")
$parallelFirst = Invoke-Api -Method POST -Path "/api/approval/tasks/$($parallelPending[0].id)/handle" -Token $adminToken -Body @{ approved = $true; comment = "A通过" }
Assert-True ($parallelFirst.Status -eq 200 -and $parallelFirst.Json.data.instance.status -eq 0) "parallel gateway waits for remaining branch" ("status=$($parallelFirst.Status) content=$($parallelFirst.Content)")
$parallelSecond = Invoke-Api -Method POST -Path "/api/approval/tasks/$($parallelPending[1].id)/handle" -Token $adminToken -Body @{ approved = $true; comment = "B通过" }
Assert-True ($parallelSecond.Status -eq 200 -and $parallelSecond.Json.data.instance.status -eq 1) "parallel gateway completes instance after merge" ("status=$($parallelSecond.Status) content=$($parallelSecond.Content)")

# V49: 审批流产品化增强（流程版本发布回滚、分类可见范围、实例控制、催办、评论附件）
$v49RoleResp = Invoke-Api -Method POST -Path "/api/system/roles" -Token $adminToken -Body @{
    code = "smoke_approval_user_$suffix"; name = "Smoke Approval User Role"; orgId = [long]$hqOrgId
    sort = 96; status = 1; dataScope = 1; dataScopeOrgIds = @(); remark = "v49 approval user role"
}
$v49RoleId = [long]$v49RoleResp.Json.data
$v49PermCodes = @("approval:instance:create", "approval:instance:list", "approval:approve")
$v49MenuIds = @()
foreach ($v49PermCode in $v49PermCodes) {
    $v49PermMenu = $allMenus | Where-Object { $_.permissionCode -eq $v49PermCode } | Select-Object -First 1
    if ($null -ne $v49PermMenu) { $v49MenuIds += [long]$v49PermMenu.id }
}
$v49RoleMenus = Invoke-Api -Method PUT -Path "/api/system/roles/$v49RoleId/menus" -Token $adminToken -Body @{ menuIds = $v49MenuIds }
$v49UserAccount = "smoke_apv_$suffix"
$v49UserResp = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = $v49UserAccount; password = "V49a@123456"; name = "Smoke Approval User"; gender = 0; status = 1
    orgId = [long]$hqOrgId; roleIds = @([long]$v49RoleId); positionIds = @(); remark = "v49 approval user"
}
$v49UserId = [long]$v49UserResp.Json.data
$v49UserLogin = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = $v49UserAccount; password = "V49a@123456" }
$v49UserToken = $v49UserLogin.Json.data.accessToken
Assert-True ($v49RoleResp.Status -eq 200 -and $v49UserResp.Status -eq 200 -and $v49UserLogin.Status -eq 200 -and $v49MenuIds.Count -eq 3) "prepare approval runtime test user" ("role=$($v49RoleResp.Status) menus=$($v49MenuIds.Count) user=$($v49UserResp.Status) login=$($v49UserLogin.Status) userContent=$($v49UserResp.Content)")

$v49CategoryCode = "smoke_cat_$suffix"
$v49CategoryBad = Invoke-Api -Method POST -Path "/api/approval/categories" -Token $adminToken -Body @{
    name = "Bad Cat"; code = "bad cat!"; sortNo = 1; status = 1; roleCodes = @()
}
Assert-True ($v49CategoryBad.Status -eq 400) "reject invalid approval category code" ("actual=$($v49CategoryBad.Status)")
$v49CategoryCreate = Invoke-Api -Method POST -Path "/api/approval/categories" -Token $adminToken -Body @{
    name = "Smoke 财务类 $suffix"; code = $v49CategoryCode; sortNo = 10; status = 1; roleCodes = @(); remark = "smoke category"
}
Assert-True ($v49CategoryCreate.Status -eq 200 -and $v49CategoryCreate.Json.data -gt 0) "create approval category" ("status=$($v49CategoryCreate.Status) content=$($v49CategoryCreate.Content)")
$v49CategoryId = [long]$v49CategoryCreate.Json.data
$v49CategoryDup = Invoke-Api -Method POST -Path "/api/approval/categories" -Token $adminToken -Body @{
    name = "Duplicate Code $suffix"; code = $v49CategoryCode; sortNo = 1; status = 1; roleCodes = @()
}
Assert-True ($v49CategoryDup.Status -eq 400) "reject duplicate approval category code" ("actual=$($v49CategoryDup.Status)")
$v49Categories = Invoke-Api -Method GET -Path "/api/approval/categories" -Token $adminToken
Assert-True ($v49Categories.Status -eq 200 -and @($v49Categories.Json.data | Where-Object { $_.id -eq $v49CategoryId }).Count -eq 1) "list approval categories" ("status=$($v49Categories.Status)")

$v49DraftNodes = '[{"name":"草稿审批","mode":"any","approvers":[1],"cc":[]}]'
$v49FlowCreate = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 产品化流程 $suffix"; code = "smoke_prod_$suffix"; description = "v49 draft"
    nodesJson = $v49DraftNodes; status = 1; categoryId = $v49CategoryId; formType = "custom"; saveAsDraft = $true
}
Assert-True ($v49FlowCreate.Status -eq 200 -and $v49FlowCreate.Json.data -gt 0) "create draft approval flow" ("status=$($v49FlowCreate.Status) content=$($v49FlowCreate.Content)")
$v49FlowId = [long]$v49FlowCreate.Json.data
$v49DraftDetail = Invoke-Api -Method GET -Path "/api/approval/flows/$v49FlowId" -Token $adminToken
Assert-True ($v49DraftDetail.Status -eq 200 -and $v49DraftDetail.Json.data.publishState -eq 0 -and $v49DraftDetail.Json.data.versionNo -eq 0 -and $v49DraftDetail.Json.data.formType -eq "custom" -and [long]$v49DraftDetail.Json.data.categoryId -eq $v49CategoryId) "draft flow exposes unpublished state and metadata" ("content=$($v49DraftDetail.Content)")
$v49StartDraft = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $v49FlowId; title = "Draft Cannot Start" }
Assert-True ($v49StartDraft.Status -eq 400) "draft flow cannot start approval" ("actual=$($v49StartDraft.Status) content=$($v49StartDraft.Content)")
$v49PublishV1 = Invoke-Api -Method POST -Path "/api/approval/flows/$v49FlowId/publish" -Token $adminToken -Body @{ changeNote = "首次发布" }
Assert-True ($v49PublishV1.Status -eq 200 -and $v49PublishV1.Json.data.versionNo -eq 1 -and $v49PublishV1.Json.data.isCurrent -eq 1) "publish draft flow as v1" ("status=$($v49PublishV1.Status) content=$($v49PublishV1.Content)")
$v49PublishedDetail = Invoke-Api -Method GET -Path "/api/approval/flows/$v49FlowId" -Token $adminToken
Assert-True ($v49PublishedDetail.Status -eq 200 -and $v49PublishedDetail.Json.data.publishState -eq 1 -and $v49PublishedDetail.Json.data.versionNo -eq 1) "published flow state updated" ("content=$($v49PublishedDetail.Content)")
$v49StartV1 = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $v49FlowId; title = "V1 实例 $suffix" }
Assert-True ($v49StartV1.Status -eq 200 -and $v49StartV1.Json.data.flowVersionNo -eq 1) "start instance pinned to version 1" ("status=$($v49StartV1.Status) content=$($v49StartV1.Content)")
$v49V1InstanceId = [long]$v49StartV1.Json.data.id

$v49NodesV2 = '[{"name":"第二版审批","mode":"any","approvers":[1],"cc":[]}]'
$v49UpdateV2 = Invoke-Api -Method PUT -Path "/api/approval/flows/$v49FlowId" -Token $adminToken -Body @{
    name = "Smoke 产品化流程 $suffix"; code = "smoke_prod_$suffix"; description = "v49 v2"
    nodesJson = $v49NodesV2; status = 1; categoryId = $v49CategoryId; formType = "custom"
}
Assert-True ($v49UpdateV2.Status -eq 200) "update published flow working copy" ("status=$($v49UpdateV2.Status) content=$($v49UpdateV2.Content)")
$v49DirtyDetail = Invoke-Api -Method GET -Path "/api/approval/flows/$v49FlowId" -Token $adminToken
Assert-True ($v49DirtyDetail.Status -eq 200 -and $v49DirtyDetail.Json.data.publishState -eq 2 -and $v49DirtyDetail.Json.data.hasUnpublishedChanges -eq 1 -and $v49DirtyDetail.Json.data.versionNo -eq 1) "published flow marks unpublished changes" ("content=$($v49DirtyDetail.Content)")
$v49StartStillV1 = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $v49FlowId; title = "未发布修改仍走 V1 $suffix" }
Assert-True ($v49StartStillV1.Status -eq 200 -and $v49StartStillV1.Json.data.flowVersionNo -eq 1) "new instance uses published v1 before republish" ("status=$($v49StartStillV1.Status) content=$($v49StartStillV1.Content)")
$v49StillV1Detail = Invoke-Api -Method GET -Path "/api/approval/instances/$($v49StartStillV1.Json.data.id)" -Token $adminToken
$v49StillV1Task = @($v49StillV1Detail.Json.data.tasks | Where-Object { $_.status -eq 0 }) | Select-Object -First 1
Assert-True ($null -ne $v49StillV1Task -and $v49StillV1Task.nodeName -eq "草稿审批") "unpublished changes do not affect running flow definition" ("content=$($v49StillV1Detail.Content)")
$v49PublishV2 = Invoke-Api -Method POST -Path "/api/approval/flows/$v49FlowId/publish" -Token $adminToken -Body @{ changeNote = "升级第二版" }
Assert-True ($v49PublishV2.Status -eq 200 -and $v49PublishV2.Json.data.versionNo -eq 2) "publish flow v2" ("status=$($v49PublishV2.Status) content=$($v49PublishV2.Content)")
$v49StartV2 = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $v49FlowId; title = "V2 实例 $suffix" }
$v49V2Detail = Invoke-Api -Method GET -Path "/api/approval/instances/$($v49StartV2.Json.data.id)" -Token $adminToken
$v49V2Task = @($v49V2Detail.Json.data.tasks | Where-Object { $_.status -eq 0 }) | Select-Object -First 1
Assert-True ($v49StartV2.Status -eq 200 -and $v49StartV2.Json.data.flowVersionNo -eq 2 -and $null -ne $v49V2Task -and $v49V2Task.nodeName -eq "第二版审批") "new instance after publish uses v2 definition" ("status=$($v49StartV2.Status) content=$($v49V2Detail.Content)")
$v49Versions = Invoke-Api -Method GET -Path "/api/approval/flows/$v49FlowId/versions" -Token $adminToken
Assert-True ($v49Versions.Status -eq 200 -and @($v49Versions.Json.data).Count -eq 2 -and @($v49Versions.Json.data | Where-Object { $_.versionNo -eq 2 -and $_.isCurrent -eq 1 }).Count -eq 1) "list flow versions ordered with current flag" ("content=$($v49Versions.Content)")
$v49VersionOne = Invoke-Api -Method GET -Path "/api/approval/flows/$v49FlowId/versions/1" -Token $adminToken
$v49VersionOneNodes = @($v49VersionOne.Json.data.nodesJson | ConvertFrom-Json)
Assert-True ($v49VersionOne.Status -eq 200 -and $v49VersionOneNodes.Count -eq 1 -and $v49VersionOneNodes[0].name -eq "草稿审批" -and $v49VersionOne.Json.data.changeNote -eq "首次发布") "view historical version snapshot" ("status=$($v49VersionOne.Status) content=$($v49VersionOne.Content)")
$v49PendingTaskV2 = Invoke-Api -Method GET -Path "/api/approval/tasks/mine?pageIndex=1&pageSize=100" -Token $adminToken
$v49V2Pending = $v49PendingTaskV2.Json.data.items | Where-Object { $_.instanceId -eq [long]$v49StartV2.Json.data.id -and $_.status -eq 0 } | Select-Object -First 1
$v49HandleV2 = Invoke-Api -Method POST -Path "/api/approval/tasks/$($v49V2Pending.id)/handle" -Token $adminToken -Body @{ approved = $true; comment = "v2 通过" }
Assert-True ($v49HandleV2.Status -eq 200 -and $v49HandleV2.Json.data.instance.status -eq 1) "v2 instance completes with v2 definition" ("status=$($v49HandleV2.Status) content=$($v49HandleV2.Content)")
$v49BadRollback = Invoke-Api -Method POST -Path "/api/approval/flows/$v49FlowId/rollback" -Token $adminToken -Body @{ versionNo = 99 }
Assert-True ($v49BadRollback.Status -eq 404) "rollback to missing version rejected" ("actual=$($v49BadRollback.Status)")
$v49Rollback = Invoke-Api -Method POST -Path "/api/approval/flows/$v49FlowId/rollback" -Token $adminToken -Body @{ versionNo = 1; changeNote = "回退稳定版" }
$v49RollbackNodes = @($v49Rollback.Json.data.nodesJson | ConvertFrom-Json)
Assert-True ($v49Rollback.Status -eq 200 -and $v49Rollback.Json.data.versionNo -eq 3 -and $v49RollbackNodes.Count -eq 1 -and $v49RollbackNodes[0].name -eq "草稿审批") "rollback creates new version from history snapshot" ("status=$($v49Rollback.Status) content=$($v49Rollback.Content)")
$v49AfterRollback = Invoke-Api -Method GET -Path "/api/approval/flows/$v49FlowId" -Token $adminToken
$v49AfterRollbackNodes = @($v49AfterRollback.Json.data.nodesJson | ConvertFrom-Json)
Assert-True ($v49AfterRollback.Status -eq 200 -and $v49AfterRollback.Json.data.versionNo -eq 3 -and $v49AfterRollback.Json.data.publishState -eq 1 -and $v49AfterRollbackNodes.Count -eq 1 -and $v49AfterRollbackNodes[0].name -eq "草稿审批") "rollback updates working copy and clears dirty flag" ("content=$($v49AfterRollback.Content)")

# 流程分类可见角色范围：限制为不存在的角色后普通业务用户启用流程列表不可见，管理员仍可见；清空限制后恢复可见
$v49CategoryRestrict = Invoke-Api -Method PUT -Path "/api/approval/categories/$v49CategoryId" -Token $adminToken -Body @{
    name = "Smoke 财务类 $suffix"; code = $v49CategoryCode; sortNo = 10; status = 1; roleCodes = @("role_not_exists_$suffix")
}
Assert-True ($v49CategoryRestrict.Status -eq 200) "restrict approval category to role" ("status=$($v49CategoryRestrict.Status) content=$($v49CategoryRestrict.Content)")
$v49AdminEnabled = Invoke-Api -Method GET -Path "/api/approval/flows/enabled" -Token $adminToken
$v49UserEnabled = Invoke-Api -Method GET -Path "/api/approval/flows/enabled" -Token $v49UserToken
Assert-True (@($v49AdminEnabled.Json.data | Where-Object { $_.id -eq $v49FlowId }).Count -eq 1 -and @($v49UserEnabled.Json.data | Where-Object { $_.id -eq $v49FlowId }).Count -eq 0) "category role scope filters enabled flows for regular user" ("admin=$($v49AdminEnabled.Status) user=$($v49UserEnabled.Status) content=$($v49UserEnabled.Content)")
$v49CategoryOpen = Invoke-Api -Method PUT -Path "/api/approval/categories/$v49CategoryId" -Token $adminToken -Body @{
    name = "Smoke 财务类 $suffix"; code = $v49CategoryCode; sortNo = 10; status = 1; roleCodes = @()
}
$v49UserEnabledOpen = Invoke-Api -Method GET -Path "/api/approval/flows/enabled" -Token $v49UserToken
Assert-True ($v49CategoryOpen.Status -eq 200 -and @($v49UserEnabledOpen.Json.data | Where-Object { $_.id -eq $v49FlowId }).Count -eq 1) "unrestricted category visible to regular user" ("status=$($v49UserEnabledOpen.Status) content=$($v49UserEnabledOpen.Content)")
$v49CategoryInUse = Invoke-Api -Method DELETE -Path "/api/approval/categories/$v49CategoryId" -Token $adminToken
Assert-True ($v49CategoryInUse.Status -eq 400) "reject deleting category used by flow" ("actual=$($v49CategoryInUse.Status)")
$v49FlowDetach = Invoke-Api -Method PUT -Path "/api/approval/flows/$v49FlowId" -Token $adminToken -Body @{
    name = "Smoke 产品化流程 $suffix"; code = "smoke_prod_$suffix"; description = "v49 v2"
    nodesJson = $v49DraftNodes; status = 1; formType = "custom"
}
Assert-True ($v49FlowDetach.Status -eq 200) "detach category from approval flow" ("status=$($v49FlowDetach.Status) content=$($v49FlowDetach.Content)")
$v49CategoryDelete = Invoke-Api -Method DELETE -Path "/api/approval/categories/$v49CategoryId" -Token $adminToken
Assert-True ($v49CategoryDelete.Status -eq 200) "delete unused approval category" ("status=$($v49CategoryDelete.Status) content=$($v49CategoryDelete.Content)")

# 实例运行控制、催办与评论附件：以封板后的 v4 流程创建实例
$v49PublishV4 = Invoke-Api -Method POST -Path "/api/approval/flows/$v49FlowId/publish" -Token $adminToken -Body @{ changeNote = "运行控制测试版本" }
Assert-True ($v49PublishV4.Status -eq 200 -and $v49PublishV4.Json.data.versionNo -eq 4) "publish detached flow version for runtime control" ("status=$($v49PublishV4.Status) content=$($v49PublishV4.Content)")
$v49RuntimeStart = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $v49FlowId; title = "运行控制实例 $suffix"; content = "runtime controls" }
Assert-True ($v49RuntimeStart.Status -eq 200 -and $v49RuntimeStart.Json.data.status -eq 0) "start instance for runtime controls" ("status=$($v49RuntimeStart.Status) content=$($v49RuntimeStart.Content)")
$v49RuntimeId = [long]$v49RuntimeStart.Json.data.id
$v49Urge = Invoke-Api -Method POST -Path "/api/approval/instances/$v49RuntimeId/urge" -Token $adminToken
Assert-True ($v49Urge.Status -eq 200 -and $v49Urge.Json.data -ge 1) "urge pending approval assignees" ("status=$($v49Urge.Status) content=$($v49Urge.Content)")
$v49UrgeAgain = Invoke-Api -Method POST -Path "/api/approval/instances/$v49RuntimeId/urge" -Token $adminToken
Assert-True ($v49UrgeAgain.Status -eq 400 -and $v49UrgeAgain.Json.message -match "5 分钟") "urge cooldown enforced" ("status=$($v49UrgeAgain.Status) content=$($v49UrgeAgain.Content)")
$v49UrgeDenied = Invoke-Api -Method POST -Path "/api/approval/instances/$v49RuntimeId/urge" -Token $v49UserToken
Assert-True ($v49UrgeDenied.Status -eq 403) "non applicant cannot urge approval" ("actual=$($v49UrgeDenied.Status)")

$v49CommentFile = Join-Path ([System.IO.Path]::GetTempPath()) "smoke-approval-comment-$suffix.txt"
Set-Content -Path $v49CommentFile -Value "smoke approval comment attachment" -Encoding UTF8
$v49Upload = Invoke-UploadFile -FilePath $v49CommentFile -Token $adminToken
$v49FileId = [long]$v49Upload.Json.data.id
Assert-True ($v49Upload.Status -eq 200 -and $v49FileId -gt 0) "upload approval comment attachment" ("status=$($v49Upload.Status) content=$($v49Upload.Content)")
$v49CommentAdd = Invoke-Api -Method POST -Path "/api/approval/instances/$v49RuntimeId/comments" -Token $adminToken -Body @{
    content = "审批评论 $suffix"; attachmentIds = @($v49FileId)
}
Assert-True ($v49CommentAdd.Status -eq 200 -and $v49CommentAdd.Json.data.content -eq "审批评论 $suffix" -and @($v49CommentAdd.Json.data.attachments).Count -eq 1 -and $v49CommentAdd.Json.data.attachments[0].id -eq $v49FileId) "add approval comment with attachment" ("status=$($v49CommentAdd.Status) content=$($v49CommentAdd.Content)")
$v49CommentId = [long]$v49CommentAdd.Json.data.id
$v49BadAttachment = Invoke-Api -Method POST -Path "/api/approval/instances/$v49RuntimeId/comments" -Token $adminToken -Body @{
    content = "非法附件"; attachmentIds = @(99999999)
}
Assert-True ($v49BadAttachment.Status -eq 400) "reject comment with invalid attachment" ("actual=$($v49BadAttachment.Status)")
$v49EmptyComment = Invoke-Api -Method POST -Path "/api/approval/instances/$v49RuntimeId/comments" -Token $adminToken -Body @{ content = "   " }
Assert-True ($v49EmptyComment.Status -eq 400) "reject blank approval comment" ("actual=$($v49EmptyComment.Status)")
$v49CommentOutsider = Invoke-Api -Method POST -Path "/api/approval/instances/$v49RuntimeId/comments" -Token $v49UserToken -Body @{ content = "越权评论" }
Assert-True ($v49CommentOutsider.Status -eq 403) "outsider cannot comment approval instance" ("actual=$($v49CommentOutsider.Status)")
$v49CommentDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$v49RuntimeId" -Token $adminToken
Assert-True ($v49CommentDetail.Status -eq 200 -and @($v49CommentDetail.Json.data.comments).Count -eq 1 -and $v49CommentDetail.Json.data.comments[0].attachments[0].name -eq "smoke-approval-comment-$suffix.txt") "approval detail includes comments and attachment names" ("content=$($v49CommentDetail.Content)")
$v49CommentDelete = Invoke-Api -Method DELETE -Path "/api/approval/comments/$v49CommentId" -Token $adminToken
$v49DetailAfterCommentDelete = Invoke-Api -Method GET -Path "/api/approval/instances/$v49RuntimeId" -Token $adminToken
Assert-True ($v49CommentDelete.Status -eq 200 -and @($v49DetailAfterCommentDelete.Json.data.comments).Count -eq 0) "delete approval comment" ("status=$($v49CommentDelete.Status) content=$($v49DetailAfterCommentDelete.Content)")
Remove-Item -Path $v49CommentFile -Force -ErrorAction SilentlyContinue

$v49Pause = Invoke-Api -Method POST -Path "/api/approval/instances/$v49RuntimeId/pause" -Token $adminToken
$v49PauseDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$v49RuntimeId" -Token $adminToken
Assert-True ($v49Pause.Status -eq 200 -and $v49PauseDetail.Json.data.instance.status -eq 4) "pause running approval instance" ("status=$($v49Pause.Status) content=$($v49PauseDetail.Content)")
$v49PauseAgain = Invoke-Api -Method POST -Path "/api/approval/instances/$v49RuntimeId/pause" -Token $adminToken
Assert-True ($v49PauseAgain.Status -eq 400) "cannot pause non running instance" ("actual=$($v49PauseAgain.Status)")
$v49PausedTask = @($v49PauseDetail.Json.data.tasks | Where-Object { $_.status -eq 0 }) | Select-Object -First 1
$v49PausedHandle = Invoke-Api -Method POST -Path "/api/approval/tasks/$($v49PausedTask.id)/handle" -Token $adminToken -Body @{ approved = $true; comment = "暂停中处理" }
Assert-True ($v49PausedHandle.Status -eq 400 -and $v49PausedHandle.Json.message -match "暂停") "cannot handle task of paused instance" ("status=$($v49PausedHandle.Status) content=$($v49PausedHandle.Content)")
$v49PausedUrge = Invoke-Api -Method POST -Path "/api/approval/instances/$v49RuntimeId/urge" -Token $adminToken
Assert-True ($v49PausedUrge.Status -eq 400) "cannot urge paused instance" ("actual=$($v49PausedUrge.Status)")
$v49Resume = Invoke-Api -Method POST -Path "/api/approval/instances/$v49RuntimeId/resume" -Token $adminToken
$v49ResumeDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$v49RuntimeId" -Token $adminToken
Assert-True ($v49Resume.Status -eq 200 -and $v49ResumeDetail.Json.data.instance.status -eq 0) "resume paused approval instance" ("status=$($v49Resume.Status) content=$($v49ResumeDetail.Content)")
$v49ResumedHandle = Invoke-Api -Method POST -Path "/api/approval/tasks/$($v49PausedTask.id)/handle" -Token $adminToken -Body @{ approved = $true; comment = "恢复后通过" }
Assert-True ($v49ResumedHandle.Status -eq 200 -and $v49ResumedHandle.Json.data.instance.status -eq 1) "resumed instance task can be handled" ("status=$($v49ResumedHandle.Status) content=$($v49ResumedHandle.Content)")

$v49CancelStart = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $v49FlowId; title = "取消实例 $suffix" }
$v49CancelId = [long]$v49CancelStart.Json.data.id
$v49PauseForCancel = Invoke-Api -Method POST -Path "/api/approval/instances/$v49CancelId/pause" -Token $adminToken
$v49Cancel = Invoke-Api -Method POST -Path "/api/approval/instances/$v49CancelId/cancel" -Token $adminToken
$v49CancelDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$v49CancelId" -Token $adminToken
$v49CancelPending = @($v49CancelDetail.Json.data.tasks | Where-Object { $_.status -eq 0 }).Count
Assert-True ($v49PauseForCancel.Status -eq 200 -and $v49Cancel.Status -eq 200 -and $v49CancelDetail.Json.data.instance.status -eq 5 -and $v49CancelPending -eq 0) "cancel paused approval closes pending tasks" ("pause=$($v49PauseForCancel.Status) cancel=$($v49Cancel.Status) content=$($v49CancelDetail.Content)")
$v49CancelAgain = Invoke-Api -Method POST -Path "/api/approval/instances/$v49CancelId/cancel" -Token $adminToken
Assert-True ($v49CancelAgain.Status -eq 400) "cannot cancel finished instance" ("actual=$($v49CancelAgain.Status)")
$v49DeleteCancelled = Invoke-Api -Method DELETE -Path "/api/approval/instances/$v49CancelId" -Token $adminToken
$v49DeletedDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$v49CancelId" -Token $adminToken
Assert-True ($v49DeleteCancelled.Status -eq 200 -and $v49DeletedDetail.Status -eq 404) "delete cancelled approval instance hides detail" ("delete=$($v49DeleteCancelled.Status) detail=$($v49DeletedDetail.Status)")
$v49DeleteRunningStart = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $v49FlowId; title = "删除运行中实例 $suffix" }
$v49DeleteRunningId = [long]$v49DeleteRunningStart.Json.data.id
$v49DeleteRunning = Invoke-Api -Method DELETE -Path "/api/approval/instances/$v49DeleteRunningId" -Token $adminToken
$v49DeleteRunningDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$v49DeleteRunningId" -Token $adminToken
$v49TodoAfterDelete = Invoke-Api -Method GET -Path "/api/approval/tasks/mine?pageIndex=1&pageSize=100" -Token $adminToken
$v49RemainingTasks = @($v49TodoAfterDelete.Json.data.items | Where-Object { $_.instanceId -eq $v49DeleteRunningId -and $_.status -eq 0 }).Count
Assert-True ($v49DeleteRunning.Status -eq 200 -and $v49DeleteRunningDetail.Status -eq 404 -and $v49RemainingTasks -eq 0) "delete running approval auto cancels and hides tasks" ("delete=$($v49DeleteRunning.Status) detail=$($v49DeleteRunningDetail.Status) tasks=$v49RemainingTasks")
# V50: 审批超时提醒/自动处理、委托代理与节点字段级权限
$v50DelegationStart = (Get-Date).AddMinutes(-1).ToString("yyyy-MM-ddTHH:mm:ss")
$v50DelegationEnd = (Get-Date).AddHours(1).ToString("yyyy-MM-ddTHH:mm:ss")
$v50DelegationSelf = Invoke-Api -Method POST -Path "/api/approval/delegations" -Token $adminToken -Body @{
    delegateeId = 1; startTime = $v50DelegationStart; endTime = $v50DelegationEnd; reason = "self"; status = 1
}
Assert-True ($v50DelegationSelf.Status -eq 400) "reject delegation to self" ("actual=$($v50DelegationSelf.Status)")
$v50DelegationBadRange = Invoke-Api -Method POST -Path "/api/approval/delegations" -Token $adminToken -Body @{
    delegateeId = [long]$v49UserId; startTime = $v50DelegationEnd; endTime = $v50DelegationStart; reason = "bad range"; status = 1
}
Assert-True ($v50DelegationBadRange.Status -eq 400) "reject delegation with inverted time range" ("actual=$($v50DelegationBadRange.Status)")
$v50DelegationCreate = Invoke-Api -Method POST -Path "/api/approval/delegations" -Token $adminToken -Body @{
    delegateeId = [long]$v49UserId; startTime = $v50DelegationStart; endTime = $v50DelegationEnd
    reason = "V50 委托代理测试"; status = 1
}
Assert-True ($v50DelegationCreate.Status -eq 200 -and $v50DelegationCreate.Json.data -gt 0) "create approval delegation" ("status=$($v50DelegationCreate.Status) content=$($v50DelegationCreate.Content)")
$v50DelegationId = [long]$v50DelegationCreate.Json.data
$v50DelegationOverlap = Invoke-Api -Method POST -Path "/api/approval/delegations" -Token $adminToken -Body @{
    delegateeId = [long]$v49UserId; startTime = $v50DelegationStart; endTime = $v50DelegationEnd; reason = "overlap"; status = 1
}
Assert-True ($v50DelegationOverlap.Status -eq 400 -and $v50DelegationOverlap.Json.message -match "已存在启用") "reject overlapping approval delegation" ("status=$($v50DelegationOverlap.Status) content=$($v50DelegationOverlap.Content)")
$v50DelegationList = Invoke-Api -Method GET -Path "/api/approval/delegations" -Token $adminToken
$v50DelegationRow = @($v50DelegationList.Json.data | Where-Object { $_.id -eq $v50DelegationId }) | Select-Object -First 1
Assert-True ($v50DelegationList.Status -eq 200 -and $null -ne $v50DelegationRow -and $v50DelegationRow.isEffective -eq $true -and [long]$v50DelegationRow.delegateeId -eq [long]$v49UserId) "list my approval delegations with effective state" ("status=$($v50DelegationList.Status) content=$($v50DelegationList.Content)")
$v50DelegationUpdateDenied = Invoke-Api -Method PUT -Path "/api/approval/delegations/$v50DelegationId" -Token $v49UserToken -Body @{
    delegateeId = [long]$v49UserId; startTime = $v50DelegationStart; endTime = $v50DelegationEnd; reason = "denied"; status = 1
}
Assert-True ($v50DelegationUpdateDenied.Status -eq 403) "non owner cannot edit delegation" ("actual=$($v50DelegationUpdateDenied.Status)")

$v50DelegatedStart = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $v49FlowId; title = "委托代理实例 $suffix" }
$v50DelegatedInstanceId = [long]$v50DelegatedStart.Json.data.id
$v50DelegateeTasks = Invoke-Api -Method GET -Path "/api/approval/tasks/mine?pageIndex=1&pageSize=100" -Token $v49UserToken
$v50DelegatedTask = @($v50DelegateeTasks.Json.data.items | Where-Object { $_.instanceId -eq $v50DelegatedInstanceId -and $_.status -eq 0 }) | Select-Object -First 1
Assert-True ($v50DelegatedStart.Status -eq 200 -and $null -ne $v50DelegatedTask -and [long]$v50DelegatedTask.delegateFromId -eq 1 -and $v50DelegatedTask.delegateFromName -eq "超级管理员") "active delegation routes task to delegatee with source" ("status=$($v50DelegatedStart.Status) content=$($v50DelegateeTasks.Content)")
$v50AdminTasksDuringDelegation = Invoke-Api -Method GET -Path "/api/approval/tasks/mine?pageIndex=1&pageSize=100" -Token $adminToken
$v50AdminDelegatedPending = @($v50AdminTasksDuringDelegation.Json.data.items | Where-Object { $_.instanceId -eq $v50DelegatedInstanceId -and $_.status -eq 0 }).Count
Assert-True ($v50AdminDelegatedPending -eq 0) "delegated task hidden from delegator pending list" ("count=$v50AdminDelegatedPending")
$v50DelegateeHandle = Invoke-Api -Method POST -Path "/api/approval/tasks/$($v50DelegatedTask.id)/handle" -Token $v49UserToken -Body @{ approved = $true; comment = "代理人通过" }
Assert-True ($v50DelegateeHandle.Status -eq 200 -and $v50DelegateeHandle.Json.data.instance.status -eq 1) "delegatee can handle delegated task" ("status=$($v50DelegateeHandle.Status) content=$($v50DelegateeHandle.Content)")
$v50DelegationDelete = Invoke-Api -Method DELETE -Path "/api/approval/delegations/$v50DelegationId" -Token $adminToken
Assert-True ($v50DelegationDelete.Status -eq 200) "delete approval delegation" ("status=$($v50DelegationDelete.Status) content=$($v50DelegationDelete.Content)")
$v50AfterDeleteStart = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $v49FlowId; title = "委托删除后实例 $suffix" }
$v50AfterDeleteTasks = Invoke-Api -Method GET -Path "/api/approval/tasks/mine?pageIndex=1&pageSize=100" -Token $adminToken
$v50AfterDeletePending = @($v50AfterDeleteTasks.Json.data.items | Where-Object { $_.instanceId -eq [long]$v50AfterDeleteStart.Json.data.id -and $_.status -eq 0 -and $null -eq $_.delegateFromId }) | Select-Object -First 1
Assert-True ($null -ne $v50AfterDeletePending) "task returns to delegator after delegation deleted" ("content=$($v50AfterDeleteTasks.Content)")
$v50AfterDeleteInstanceId = [long]$v50AfterDeleteStart.Json.data.id
$v50AfterDeleteWithdraw = Invoke-Api -Method POST -Path "/api/approval/instances/$v50AfterDeleteInstanceId/withdraw" -Token $adminToken
Assert-True ($v50AfterDeleteWithdraw.Status -eq 200) "withdraw after delegation deletion instance" ("status=$($v50AfterDeleteWithdraw.Status)")

# 超时提醒流程：节点配置极短超时时间，扫描后写入 timeout_remind 记录并只提醒一次
$v50RemindGraph = @{
    nodes = @(
        @{ id = "start_1"; type = "start"; name = "开始"; x = 160; y = 40; props = @{} },
        @{ id = "approval_1"; type = "approval"; name = "超时提醒审批"; x = 160; y = 150; props = @{ approveMode = "single"; assigneeType = "member"; assigneeIds = @(1); rejectRule = "terminate"; notifyChannels = @("site"); timeoutAction = "remind"; timeoutHours = 0.0005 } },
        @{ id = "end_1"; type = "end"; name = "结束"; x = 160; y = 280; props = @{} }
    )
    edges = @(
        @{ id = "edge_1"; source = "start_1"; target = "approval_1"; name = ""; condition = $null },
        @{ id = "edge_2"; source = "approval_1"; target = "end_1"; name = ""; condition = $null }
    )
}
$v50RemindFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 超时提醒流程 $suffix"; code = "smoke_timeout_remind_$suffix"; nodesJson = "[]"
    graphJson = ($v50RemindGraph | ConvertTo-Json -Depth 10 -Compress); variableDefsJson = "[]"; status = 1
}
Assert-True ($v50RemindFlow.Status -eq 200 -and $v50RemindFlow.Json.data -gt 0) "create timeout remind flow" ("status=$($v50RemindFlow.Status) content=$($v50RemindFlow.Content)")
$v50RemindFlowId = [long]$v50RemindFlow.Json.data
$v50RemindStart = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $v50RemindFlowId; title = "超时提醒实例 $suffix" }
$v50RemindInstanceId = [long]$v50RemindStart.Json.data.id
Start-Sleep -Milliseconds 2300
$v50RemindScan = Invoke-Api -Method POST -Path "/api/approval/timeout/scan" -Token $adminToken
Assert-True ($v50RemindScan.Status -eq 200) "timeout scan endpoint succeeds" ("status=$($v50RemindScan.Status) content=$($v50RemindScan.Content)")
$v50RemindDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$v50RemindInstanceId" -Token $adminToken
$v50RemindRecords = @($v50RemindDetail.Json.data.records | Where-Object { $_.action -eq "timeout_remind" }).Count
Assert-True ($v50RemindDetail.Status -eq 200 -and $v50RemindDetail.Json.data.instance.status -eq 0 -and $v50RemindRecords -eq 1) "timeout remind logs single reminder and keeps task pending" ("status=$($v50RemindDetail.Status) records=$v50RemindRecords content=$($v50RemindDetail.Content)")
$v50RemindScanAgain = Invoke-Api -Method POST -Path "/api/approval/timeout/scan" -Token $adminToken
$v50RemindDetailAgain = Invoke-Api -Method GET -Path "/api/approval/instances/$v50RemindInstanceId" -Token $adminToken
$v50RemindRecordsAgain = @($v50RemindDetailAgain.Json.data.records | Where-Object { $_.action -eq "timeout_remind" }).Count
Assert-True ($v50RemindScanAgain.Status -eq 200 -and $v50RemindRecordsAgain -eq 1) "timeout remind not duplicated on rescan" ("records=$v50RemindRecordsAgain")
$v50RemindWithdraw = Invoke-Api -Method POST -Path "/api/approval/instances/$v50RemindInstanceId/withdraw" -Token $adminToken
Assert-True ($v50RemindWithdraw.Status -eq 200) "withdraw timeout remind instance" ("status=$($v50RemindWithdraw.Status)")

# 超时自动通过/自动驳回流程
$v50AutoApproveGraph = @{
    nodes = @(
        @{ id = "start_1"; type = "start"; name = "开始"; x = 160; y = 40; props = @{} },
        @{ id = "approval_1"; type = "approval"; name = "超时自动通过"; x = 160; y = 150; props = @{ approveMode = "single"; assigneeType = "member"; assigneeIds = @(1); rejectRule = "terminate"; notifyChannels = @("site"); timeoutAction = "auto_approve"; timeoutHours = 0.0005 } },
        @{ id = "end_1"; type = "end"; name = "结束"; x = 160; y = 280; props = @{} }
    )
    edges = @(
        @{ id = "edge_1"; source = "start_1"; target = "approval_1"; name = ""; condition = $null },
        @{ id = "edge_2"; source = "approval_1"; target = "end_1"; name = ""; condition = $null }
    )
}
$v50AutoApproveFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 超时自动通过流程 $suffix"; code = "smoke_timeout_approve_$suffix"; nodesJson = "[]"
    graphJson = ($v50AutoApproveGraph | ConvertTo-Json -Depth 10 -Compress); variableDefsJson = "[]"; status = 1
}
Assert-True ($v50AutoApproveFlow.Status -eq 200 -and $v50AutoApproveFlow.Json.data -gt 0) "create timeout auto approve flow" ("status=$($v50AutoApproveFlow.Status) content=$($v50AutoApproveFlow.Content)")
$v50AutoApproveStart = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = [long]$v50AutoApproveFlow.Json.data; title = "超时自动通过实例 $suffix" }
$v50AutoApproveId = [long]$v50AutoApproveStart.Json.data.id
Start-Sleep -Milliseconds 2300
$v50AutoApproveScan = Invoke-Api -Method POST -Path "/api/approval/timeout/scan" -Token $adminToken
$v50AutoApproveDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$v50AutoApproveId" -Token $adminToken
$v50AutoApproveRecords = @($v50AutoApproveDetail.Json.data.records | Where-Object { $_.action -eq "approve" -and $_.operatorId -eq 0 }).Count
Assert-True ($v50AutoApproveScan.Status -eq 200 -and $v50AutoApproveDetail.Json.data.instance.status -eq 1 -and $v50AutoApproveRecords -eq 1) "timeout auto approve completes instance with system operator" ("status=$($v50AutoApproveDetail.Status) content=$($v50AutoApproveDetail.Content)")

$v50AutoRejectGraph = @{
    nodes = @(
        @{ id = "start_1"; type = "start"; name = "开始"; x = 160; y = 40; props = @{} },
        @{ id = "approval_1"; type = "approval"; name = "超时自动驳回"; x = 160; y = 150; props = @{ approveMode = "single"; assigneeType = "member"; assigneeIds = @(1); rejectRule = "terminate"; notifyChannels = @("site"); timeoutAction = "auto_reject"; timeoutHours = 0.0005 } },
        @{ id = "end_1"; type = "end"; name = "结束"; x = 160; y = 280; props = @{} }
    )
    edges = @(
        @{ id = "edge_1"; source = "start_1"; target = "approval_1"; name = ""; condition = $null },
        @{ id = "edge_2"; source = "approval_1"; target = "end_1"; name = ""; condition = $null }
    )
}
$v50AutoRejectFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 超时自动驳回流程 $suffix"; code = "smoke_timeout_reject_$suffix"; nodesJson = "[]"
    graphJson = ($v50AutoRejectGraph | ConvertTo-Json -Depth 10 -Compress); variableDefsJson = "[]"; status = 1
}
Assert-True ($v50AutoRejectFlow.Status -eq 200 -and $v50AutoRejectFlow.Json.data -gt 0) "create timeout auto reject flow" ("status=$($v50AutoRejectFlow.Status) content=$($v50AutoRejectFlow.Content)")
$v50AutoRejectStart = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = [long]$v50AutoRejectFlow.Json.data; title = "超时自动驳回实例 $suffix" }
$v50AutoRejectId = [long]$v50AutoRejectStart.Json.data.id
Start-Sleep -Milliseconds 2300
$v50AutoRejectScan = Invoke-Api -Method POST -Path "/api/approval/timeout/scan" -Token $adminToken
$v50AutoRejectDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$v50AutoRejectId" -Token $adminToken
$v50AutoRejectRecords = @($v50AutoRejectDetail.Json.data.records | Where-Object { $_.action -eq "reject" -and $_.operatorId -eq 0 }).Count
Assert-True ($v50AutoRejectScan.Status -eq 200 -and $v50AutoRejectDetail.Json.data.instance.status -eq 2 -and $v50AutoRejectRecords -eq 1) "timeout auto reject completes instance with system operator" ("status=$($v50AutoRejectDetail.Status) content=$($v50AutoRejectDetail.Content)")

$v50BadTimeoutFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 非法超时 $suffix"; code = "smoke_timeout_bad_$suffix"; nodesJson = "[]"
    graphJson = ($v50RemindGraph | ConvertTo-Json -Depth 10 -Compress).Replace('"timeoutAction":"remind"', '"timeoutAction":"unknown"'); variableDefsJson = "[]"; status = 1
}
Assert-True ($v50BadTimeoutFlow.Status -eq 400) "reject invalid timeout action" ("actual=$($v50BadTimeoutFlow.Status)")

# 节点字段级权限：审批人查看详情时隐藏 hidden 字段并返回只读标记，申请人仍可查看完整内容
$v50FieldVars = (@(
    @{ key = "days"; label = "天数"; type = "number"; required = $true; defaultValue = $null; options = @() },
    @{ key = "secret"; label = "密级"; type = "string"; required = $false; defaultValue = $null; options = @() },
    @{ key = "reason"; label = "事由"; type = "string"; required = $false; defaultValue = $null; options = @() }
) | ConvertTo-Json -Depth 5 -Compress)
$v50FieldGraph = @{
    nodes = @(
        @{ id = "start_1"; type = "start"; name = "开始"; x = 160; y = 40; props = @{} },
        @{ id = "approval_1"; type = "approval"; name = "字段权限审批"; x = 160; y = 150; props = @{
            approveMode = "single"; assigneeType = "member"; assigneeIds = @([long]$v49UserId); rejectRule = "terminate"; notifyChannels = @("site")
            fieldPermissions = @(
                @{ field = "secret"; access = "hidden" },
                @{ field = "days"; access = "readonly" }
            )
        } },
        @{ id = "end_1"; type = "end"; name = "结束"; x = 160; y = 280; props = @{} }
    )
    edges = @(
        @{ id = "edge_1"; source = "start_1"; target = "approval_1"; name = ""; condition = $null },
        @{ id = "edge_2"; source = "approval_1"; target = "end_1"; name = ""; condition = $null }
    )
}
$v50FieldFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 字段权限流程 $suffix"; code = "smoke_field_perm_$suffix"; nodesJson = "[]"
    graphJson = ($v50FieldGraph | ConvertTo-Json -Depth 12 -Compress); variableDefsJson = $v50FieldVars; status = 1
}
Assert-True ($v50FieldFlow.Status -eq 200 -and $v50FieldFlow.Json.data -gt 0) "create field permission approval flow" ("status=$($v50FieldFlow.Status) content=$($v50FieldFlow.Content)")
$v50FieldFlowId = [long]$v50FieldFlow.Json.data
$v50FieldStart = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{
    flowId = $v50FieldFlowId; title = "字段权限实例 $suffix"; variablesJson = '{"days":3,"secret":"TOP-SECRET-VALUE","reason":"business"}'
}
$v50FieldInstanceId = [long]$v50FieldStart.Json.data.id
Assert-True ($v50FieldStart.Status -eq 200 -and $v50FieldStart.Json.data.status -eq 0) "start field permission instance" ("status=$($v50FieldStart.Status) content=$($v50FieldStart.Content)")
$v50ApproverDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$v50FieldInstanceId" -Token $v49UserToken
$v50ApproverVars = [string]$v50ApproverDetail.Json.data.instance.variablesJson
$v50ApproverPerms = @($v50ApproverDetail.Json.data.fieldPermissions)
$v50HiddenPerm = @($v50ApproverPerms | Where-Object { $_.field -eq "secret" -and $_.access -eq "hidden" }).Count
$v50ReadonlyPerm = @($v50ApproverPerms | Where-Object { $_.field -eq "days" -and $_.access -eq "readonly" }).Count
Assert-True ($v50ApproverDetail.Status -eq 200 -and $v50ApproverVars -notmatch "TOP-SECRET-VALUE" -and $v50ApproverVars -match "business" -and $v50HiddenPerm -eq 1 -and $v50ReadonlyPerm -eq 1) "approver detail hides hidden field and marks readonly field" ("status=$($v50ApproverDetail.Status) vars=$v50ApproverVars perms=$($v50ApproverDetail.Content)")
$v50ApplicantDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$v50FieldInstanceId" -Token $adminToken
Assert-True ($v50ApplicantDetail.Status -eq 200 -and $v50ApplicantDetail.Json.data.instance.variablesJson -match "TOP-SECRET-VALUE" -and @($v50ApplicantDetail.Json.data.fieldPermissions).Count -eq 0) "applicant sees full variables without field restriction" ("status=$($v50ApplicantDetail.Status) content=$($v50ApplicantDetail.Content)")
$v50FieldTasks = Invoke-Api -Method GET -Path "/api/approval/tasks/mine?pageIndex=1&pageSize=100" -Token $v49UserToken
$v50FieldTask = @($v50FieldTasks.Json.data.items | Where-Object { $_.instanceId -eq $v50FieldInstanceId -and $_.status -eq 0 }) | Select-Object -First 1
$v50FieldHandle = Invoke-Api -Method POST -Path "/api/approval/tasks/$($v50FieldTask.id)/handle" -Token $v49UserToken -Body @{ approved = $true; comment = "字段权限审批通过" }
Assert-True ($v50FieldHandle.Status -eq 200 -and $v50FieldHandle.Json.data.instance.status -eq 1) "approver handles field permission task" ("status=$($v50FieldHandle.Status) content=$($v50FieldHandle.Content)")
$v50BadFieldGraph = $v50FieldGraph | ConvertTo-Json -Depth 12 | ConvertFrom-Json
$v50BadFieldGraph.nodes[1].props.fieldPermissions[0].field = "notDefined"
$v50BadFieldFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 非法字段权限 $suffix"; code = "smoke_field_bad_$suffix"; nodesJson = "[]"
    graphJson = ($v50BadFieldGraph | ConvertTo-Json -Depth 12 -Compress); variableDefsJson = $v50FieldVars; status = 1
}
Assert-True ($v50BadFieldFlow.Status -eq 400) "reject field permission not defined in variables" ("actual=$($v50BadFieldFlow.Status)")

# V51: 流程绑定表单、发起流程中心、抄送我的、已办任务与统计卡片
$v51PermCodes = @(
    "approval:instance:create", "approval:instance:list", "approval:approve",
    "approval:start:center", "approval:mine:list", "approval:todo:list", "approval:done:list", "approval:cc:list",
    "system:doc:list"
)
$v51MenuIds = @()
foreach ($v51Code in $v51PermCodes) {
    $v51Menu = $allMenus | Where-Object { $_.permissionCode -eq $v51Code } | Select-Object -First 1
    if ($null -ne $v51Menu) { $v51MenuIds += [long]$v51Menu.id }
}
$v51RoleMenus = Invoke-Api -Method PUT -Path "/api/system/roles/$v49RoleId/menus" -Token $adminToken -Body @{ menuIds = $v51MenuIds }
Assert-True ($v51RoleMenus.Status -eq 200 -and $v51MenuIds.Count -eq 9) "grant standalone approval page permissions to test role" ("status=$($v51RoleMenus.Status) menus=$($v51MenuIds.Count)")
$v51CcAccount = "smoke_cc_$suffix"
$v51CcCreate = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = $v51CcAccount; password = "V51a@123456"; name = "Smoke Cc User"; gender = 0; status = 1
    orgId = [long]$hqOrgId; roleIds = @([long]$v49RoleId); positionIds = @(); remark = "v51 cc user"
}
$v51CcUserId = [long]$v51CcCreate.Json.data
$v51CcLogin = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = $v51CcAccount; password = "V51a@123456" }
$v51CcToken = $v51CcLogin.Json.data.accessToken
Assert-True ($v51CcCreate.Status -eq 200 -and $v51CcLogin.Status -eq 200 -and $v51CcUserId -gt 0) "prepare v51 cc user" ("create=$($v51CcCreate.Status) login=$($v51CcLogin.Status) content=$($v51CcCreate.Content)")

$v51Schema = '[{"key":"days","label":"天数","type":"number","required":true,"options":[]},{"key":"reason","label":"事由","type":"text","required":false,"options":[]}]'
$v51FormCreate = Invoke-Api -Method POST -Path "/api/system/forms" -Token $adminToken -Body @{
    name = "Smoke 绑定表单 $suffix"; code = "smoke_bound_form_$suffix"; description = "v51 bound form"; schemaJson = $v51Schema; status = 1
}
Assert-True ($v51FormCreate.Status -eq 200 -and $v51FormCreate.Json.data -gt 0) "create online form for flow binding" ("status=$($v51FormCreate.Status) content=$($v51FormCreate.Content)")
$v51FormId = [long]$v51FormCreate.Json.data
$v51CategoryCreate = Invoke-Api -Method POST -Path "/api/approval/categories" -Token $adminToken -Body @{
    name = "Smoke 发起中心分类 $suffix"; code = "smoke_start_cat_$suffix"; sortNo = 5; status = 1; roleCodes = @()
}
$v51CategoryId = [long]$v51CategoryCreate.Json.data
Assert-True ($v51CategoryCreate.Status -eq 200 -and $v51CategoryId -gt 0) "create category for start center flow" ("status=$($v51CategoryCreate.Status) content=$($v51CategoryCreate.Content)")

$v51BadBoundFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 非法绑定表单 $suffix"; code = "smoke_bound_bad_$suffix"
    nodesJson = '[{"name":"审批","mode":"any","approvers":[1],"cc":[]}]'; status = 1; formType = "custom"; formId = 99999999
}
Assert-True ($v51BadBoundFlow.Status -eq 400) "reject flow binding nonexistent form" ("actual=$($v51BadBoundFlow.Status)")
$v51FlowNodes = '[{"name":"绑定表单审批","mode":"any","approvers":[1],"cc":[' + $v51CcUserId + ']}]'
$v51FlowCreate = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 绑定表单流程 $suffix"; code = "smoke_bound_$suffix"; description = "bound form flow"
    nodesJson = $v51FlowNodes; status = 1; formType = "custom"; formId = $v51FormId; categoryId = $v51CategoryId
}
Assert-True ($v51FlowCreate.Status -eq 200 -and $v51FlowCreate.Json.data -gt 0) "create flow bound to online form" ("status=$($v51FlowCreate.Status) content=$($v51FlowCreate.Content)")
$v51FlowId = [long]$v51FlowCreate.Json.data
$v51FlowDetail = Invoke-Api -Method GET -Path "/api/approval/flows/$v51FlowId" -Token $adminToken
Assert-True ($v51FlowDetail.Status -eq 200 -and [long]$v51FlowDetail.Json.data.formId -eq $v51FormId -and $v51FlowDetail.Json.data.formName -eq "Smoke 绑定表单 $suffix" -and $v51FlowDetail.Json.data.categoryName -eq "Smoke 发起中心分类 $suffix") "flow detail returns bound form and category names" ("content=$($v51FlowDetail.Content)")

$v51StartCenter = Invoke-Api -Method GET -Path "/api/approval/start-center?formType=custom&keyword=smoke_bound_$suffix" -Token $adminToken
$v51CenterFlow = @($v51StartCenter.Json.data.flows | Where-Object { $_.id -eq $v51FlowId }) | Select-Object -First 1
$v51CustomStat = @($v51StartCenter.Json.data.formTypeStats | Where-Object { $_.formType -eq "custom" }) | Select-Object -First 1
Assert-True ($v51StartCenter.Status -eq 200 -and $null -ne $v51CenterFlow -and [long]$v51CenterFlow.formId -eq $v51FormId -and $v51CenterFlow.formName -eq "Smoke 绑定表单 $suffix" -and $v51StartCenter.Json.data.total -ge 1 -and $null -ne $v51CustomStat -and $v51CustomStat.count -ge 1) "start center filters visible published flows with form info and stats" ("status=$($v51StartCenter.Status) content=$($v51StartCenter.Content)")

$v51StartTitle = "绑定表单申请 $suffix"
$v51Start = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $v49UserToken -Body @{
    flowId = $v51FlowId; title = $v51StartTitle; content = "bound form submit"; variablesJson = '{"days":2,"reason":"annual leave"}'; priority = 2
}
Assert-True ($v51Start.Status -eq 200 -and $v51Start.Json.data.priority -eq 2 -and $v51Start.Json.data.flowVersionNo -eq 1) "start approval with bound form values and priority" ("status=$($v51Start.Status) content=$($v51Start.Content)")
$v51InstanceId = [long]$v51Start.Json.data.id
$v51ApplicantDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$v51InstanceId" -Token $v49UserToken
$v51OrgName = $v51ApplicantDetail.Json.data.instance.applicantOrgName
Assert-True ($v51ApplicantDetail.Status -eq 200 -and $v51ApplicantDetail.Json.data.instance.priority -eq 2 -and $v51ApplicantDetail.Json.data.instance.currentStep -eq "绑定表单审批" -and $v51ApplicantDetail.Json.data.instance.categoryName -eq "Smoke 发起中心分类 $suffix" -and -not [string]::IsNullOrWhiteSpace($v51OrgName)) "instance detail enriches category current step and applicant org" ("content=$($v51ApplicantDetail.Content)")

$v51CcList = Invoke-Api -Method GET -Path "/api/approval/cc/mine?pageIndex=1&pageSize=20&keyword=绑定表单申请" -Token $v51CcToken
$v51CcRow = @($v51CcList.Json.data.items | Where-Object { $_.instanceId -eq $v51InstanceId }) | Select-Object -First 1
Assert-True ($v51CcList.Status -eq 200 -and $null -ne $v51CcRow -and $v51CcRow.nodeName -eq "绑定表单审批" -and $v51CcRow.instanceTitle -eq $v51StartTitle -and $v51CcRow.instanceStatus -eq 0) "cc mine lists approval copied to current user" ("status=$($v51CcList.Status) content=$($v51CcList.Content)")
$v51CcDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$v51InstanceId" -Token $v51CcToken
Assert-True ($v51CcDetail.Status -eq 200 -and $v51CcDetail.Json.data.instance.id -eq $v51InstanceId) "cc recipient can view approval detail" ("status=$($v51CcDetail.Status) content=$($v51CcDetail.Content)")
$v51CcStats = Invoke-Api -Method GET -Path "/api/approval/stats/overview" -Token $v51CcToken
Assert-True ($v51CcStats.Status -eq 200 -and $v51CcStats.Json.data.ccTotal -ge 1) "overview stats count cc records" ("content=$($v51CcStats.Content)")

$v51AdminTasks = Invoke-Api -Method GET -Path "/api/approval/tasks/mine?pageIndex=1&pageSize=100" -Token $adminToken
$v51AdminTask = @($v51AdminTasks.Json.data.items | Where-Object { $_.instanceId -eq $v51InstanceId -and $_.status -eq 0 }) | Select-Object -First 1
Assert-True ($null -ne $v51AdminTask -and $v51AdminTask.categoryName -eq "Smoke 发起中心分类 $suffix" -and -not [string]::IsNullOrWhiteSpace($v51AdminTask.applicantOrgName) -and $v51AdminTask.priority -eq 2) "pending task enriches category applicant org and priority" ("content=$($v51AdminTasks.Content)")
$v51AdminStats = Invoke-Api -Method GET -Path "/api/approval/stats/overview" -Token $adminToken
Assert-True ($v51AdminStats.Status -eq 200 -and $v51AdminStats.Json.data.todoPending -ge 1) "overview stats count pending todo" ("content=$($v51AdminStats.Content)")
$v51Handle = Invoke-Api -Method POST -Path "/api/approval/tasks/$($v51AdminTask.id)/handle" -Token $adminToken -Body @{ approved = $true; comment = "同意绑定表单" }
Assert-True ($v51Handle.Status -eq 200 -and $v51Handle.Json.data.instance.status -eq 1) "approve bound form instance task" ("status=$($v51Handle.Status) content=$($v51Handle.Content)")
$v51DoneList = Invoke-Api -Method GET -Path "/api/approval/tasks/done?pageIndex=1&pageSize=20&keyword=绑定表单申请" -Token $adminToken
$v51DoneRow = @($v51DoneList.Json.data.items | Where-Object { $_.instanceId -eq $v51InstanceId }) | Select-Object -First 1
Assert-True ($v51DoneList.Status -eq 200 -and $null -ne $v51DoneRow -and $v51DoneRow.status -eq 1 -and $v51DoneRow.comment -eq "同意绑定表单" -and $v51DoneRow.categoryName -eq "Smoke 发起中心分类 $suffix") "done tasks list handled task with result and extras" ("status=$($v51DoneList.Status) content=$($v51DoneList.Content)")
$v51DoneFiltered = Invoke-Api -Method GET -Path "/api/approval/tasks/done?pageIndex=1&pageSize=20&status=2&keyword=绑定表单申请" -Token $adminToken
Assert-True ($v51DoneFiltered.Status -eq 200 -and $v51DoneFiltered.Json.data.total -eq 0) "done tasks status filter excludes approved tasks" ("content=$($v51DoneFiltered.Content)")
$v51MineList = Invoke-Api -Method GET -Path "/api/approval/instances/mine?pageIndex=1&pageSize=10&keyword=绑定表单申请" -Token $v49UserToken
$v51MineRow = @($v51MineList.Json.data.items | Where-Object { $_.id -eq $v51InstanceId }) | Select-Object -First 1
Assert-True ($v51MineList.Status -eq 200 -and $null -ne $v51MineRow -and $v51MineRow.status -eq 1 -and $v51MineRow.priority -eq 2 -and $v51MineRow.categoryName -eq "Smoke 发起中心分类 $suffix") "my instances list enriches extra fields" ("content=$($v51MineList.Content)")
Invoke-Api -Method DELETE -Path "/api/system/users/$v51CcUserId" -Token $adminToken | Out-Null

# V52: 审批节点审批人解析扩展（部门主管、发起人上级、表单变量、发起人自选、依次审批、无审批人策略）
function New-V52Graph {
    param([string]$NodeName, [hashtable]$Props)
    return @{
        nodes = @(
            @{ id = "start_1"; type = "start"; name = "开始"; x = 160; y = 40; props = @{} },
            @{ id = "approval_1"; type = "approval"; name = $NodeName; x = 160; y = 150; props = $Props },
            @{ id = "end_1"; type = "end"; name = "结束"; x = 160; y = 280; props = @{} }
        )
        edges = @(
            @{ id = "edge_1"; source = "start_1"; target = "approval_1"; name = ""; condition = $null },
            @{ id = "edge_2"; source = "approval_1"; target = "end_1"; name = ""; condition = $null }
        )
    } | ConvertTo-Json -Depth 12 -Compress
}
$v52ApplicantAccount = "smoke_v52_$suffix"
$v52Org1Create = Invoke-Api -Method POST -Path "/api/system/orgs" -Token $adminToken -Body @{
    parentId = [long]$hqOrgId; name = "V52 Org Leader $suffix"; code = "v52_org1_$suffix"; sort = 93; status = 1; leader = "admin"; remark = "v52 leader org"
}
$v52Org1Id = [long]$v52Org1Create.Json.data
$v52Org2Create = Invoke-Api -Method POST -Path "/api/system/orgs" -Token $adminToken -Body @{
    parentId = $v52Org1Id; name = "V52 Org Applicant $suffix"; code = "v52_org2_$suffix"; sort = 94; status = 1; leader = $v52ApplicantAccount; remark = "v52 applicant org"
}
$v52Org2Id = [long]$v52Org2Create.Json.data
$v52ApplicantCreate = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = $v52ApplicantAccount; password = "V52a@123456"; name = "Smoke V52 Applicant"; gender = 0; status = 1
    orgId = $v52Org2Id; roleIds = @([long]$v49RoleId); positionIds = @(); remark = "v52 applicant"
}
$v52ApplicantId = [long]$v52ApplicantCreate.Json.data
$v52ApplicantLogin = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = $v52ApplicantAccount; password = "V52a@123456" }
$v52ApplicantToken = $v52ApplicantLogin.Json.data.accessToken
Assert-True ($v52Org1Create.Status -eq 200 -and $v52Org2Create.Status -eq 200 -and $v52ApplicantCreate.Status -eq 200 -and $v52ApplicantLogin.Status -eq 200) "prepare org chain and applicant user for advanced assignees" ("org1=$($v52Org1Create.Status) org2=$($v52Org2Create.Status) user=$($v52ApplicantCreate.Status) login=$($v52ApplicantLogin.Status)")

$v52DeptLeaderFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 部门主管 $suffix"; code = "smoke_v52_leader_$suffix"; nodesJson = "[]"; variableDefsJson = "[]"; status = 1
    graphJson = (New-V52Graph -NodeName "部门主管审批" -Props @{ approveMode = "single"; assigneeType = "dept_leader"; rejectRule = "terminate"; notifyChannels = @("site") })
}
$v52DeptLeaderFlowId = [long]$v52DeptLeaderFlow.Json.data
$v52DeptStart = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $v52ApplicantToken -Body @{ flowId = $v52DeptLeaderFlowId; title = "部门主管审批实例 $suffix" }
$v52DeptDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$($v52DeptStart.Json.data.id)" -Token $v52ApplicantToken
$v52DeptTask = @($v52DeptDetail.Json.data.tasks | Where-Object { $_.status -eq 0 }) | Select-Object -First 1
Assert-True ($v52DeptStart.Status -eq 200 -and $null -ne $v52DeptTask -and [long]$v52DeptTask.assigneeId -eq $v52ApplicantId) "dept leader resolves applicant org leader" ("status=$($v52DeptStart.Status) content=$($v52DeptDetail.Content)")
Invoke-Api -Method POST -Path "/api/approval/instances/$($v52DeptStart.Json.data.id)/withdraw" -Token $v52ApplicantToken | Out-Null

$v52SuperiorFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 发起人上级 $suffix"; code = "smoke_v52_superior_$suffix"; nodesJson = "[]"; variableDefsJson = "[]"; status = 1
    graphJson = (New-V52Graph -NodeName "上级审批" -Props @{ approveMode = "single"; assigneeType = "initiator_superior"; rejectRule = "terminate"; notifyChannels = @("site") })
}
$v52SuperiorStart = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $v52ApplicantToken -Body @{ flowId = [long]$v52SuperiorFlow.Json.data; title = "发起人上级审批实例 $suffix" }
$v52SuperiorDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$($v52SuperiorStart.Json.data.id)" -Token $v52ApplicantToken
$v52SuperiorTask = @($v52SuperiorDetail.Json.data.tasks | Where-Object { $_.status -eq 0 }) | Select-Object -First 1
Assert-True ($v52SuperiorStart.Status -eq 200 -and $null -ne $v52SuperiorTask -and [long]$v52SuperiorTask.assigneeId -eq 1) "initiator superior walks parent org leader excluding self" ("status=$($v52SuperiorStart.Status) content=$($v52SuperiorDetail.Content)")
Invoke-Api -Method POST -Path "/api/approval/instances/$($v52SuperiorStart.Json.data.id)/withdraw" -Token $v52ApplicantToken | Out-Null

$v52VarDefs = '[{"key":"approverId","label":"审批人","type":"string","required":false,"defaultValue":null,"options":[]}]'
$v52FormVarFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 表单变量审批人 $suffix"; code = "smoke_v52_formvar_$suffix"; nodesJson = "[]"; variableDefsJson = $v52VarDefs; status = 1
    graphJson = (New-V52Graph -NodeName "变量审批" -Props @{ approveMode = "single"; assigneeType = "form_variable"; assigneeVariable = "approverId"; rejectRule = "terminate"; notifyChannels = @("site") })
}
$v52FormVarFlowId = [long]$v52FormVarFlow.Json.data
$v52FormVarStart = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{
    flowId = $v52FormVarFlowId; title = "表单变量审批实例 $suffix"; variablesJson = '{"approverId":"1"}'
}
$v52FormVarDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$($v52FormVarStart.Json.data.id)" -Token $adminToken
$v52FormVarTask = @($v52FormVarDetail.Json.data.tasks | Where-Object { $_.status -eq 0 }) | Select-Object -First 1
Assert-True ($v52FormVarStart.Status -eq 200 -and $null -ne $v52FormVarTask -and [long]$v52FormVarTask.assigneeId -eq 1) "form variable resolves approver user" ("status=$($v52FormVarStart.Status) content=$($v52FormVarDetail.Content)")
Invoke-Api -Method POST -Path "/api/approval/instances/$($v52FormVarStart.Json.data.id)/withdraw" -Token $adminToken | Out-Null

$v52SelectFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 发起人自选 $suffix"; code = "smoke_v52_select_$suffix"; nodesJson = "[]"; variableDefsJson = "[]"; status = 1
    graphJson = (New-V52Graph -NodeName "自选审批" -Props @{ approveMode = "single"; assigneeType = "initiator_select"; rejectRule = "terminate"; notifyChannels = @("site") })
}
$v52SelectFlowId = [long]$v52SelectFlow.Json.data
$v52SelectMissing = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = $v52SelectFlowId; title = "缺少自选审批人 $suffix" }
Assert-True ($v52SelectMissing.Status -eq 400 -and $v52SelectMissing.Json.message -match "发起人选择审批人") "initiator select requires selection on start" ("status=$($v52SelectMissing.Status) content=$($v52SelectMissing.Content)")
$v52SelectBadUser = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{
    flowId = $v52SelectFlowId; title = "非法自选审批人 $suffix"; selectedApprovers = @{ approval_1 = @(99999999) }
}
Assert-True ($v52SelectBadUser.Status -eq 400) "initiator select rejects invalid user" ("actual=$($v52SelectBadUser.Status)")
$v52SelectStart = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{
    flowId = $v52SelectFlowId; title = "自选审批实例 $suffix"; selectedApprovers = @{ approval_1 = @([long]$v52ApplicantId) }
}
$v52SelectDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$($v52SelectStart.Json.data.id)" -Token $adminToken
$v52SelectTask = @($v52SelectDetail.Json.data.tasks | Where-Object { $_.status -eq 0 }) | Select-Object -First 1
Assert-True ($v52SelectStart.Status -eq 200 -and $null -ne $v52SelectTask -and [long]$v52SelectTask.assigneeId -eq $v52ApplicantId) "initiator selected approver assigned to task" ("status=$($v52SelectStart.Status) content=$($v52SelectDetail.Content)")
Invoke-Api -Method POST -Path "/api/approval/instances/$($v52SelectStart.Json.data.id)/withdraw" -Token $adminToken | Out-Null

$v52SequentialFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 依次审批 $suffix"; code = "smoke_v52_seq_$suffix"; nodesJson = "[]"; variableDefsJson = "[]"; status = 1
    graphJson = (New-V52Graph -NodeName "依次审批" -Props @{ approveMode = "single"; assigneeType = "member"; assigneeIds = @(1, [long]$v49UserId); sequential = $true; rejectRule = "terminate"; notifyChannels = @("site") })
}
$v52SeqStart = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = [long]$v52SequentialFlow.Json.data; title = "依次审批实例 $suffix" }
$v52SeqId = [long]$v52SeqStart.Json.data.id
$v52SeqDetail1 = Invoke-Api -Method GET -Path "/api/approval/instances/$v52SeqId" -Token $adminToken
$v52SeqPending1 = @($v52SeqDetail1.Json.data.tasks | Where-Object { $_.status -eq 0 })
Assert-True ($v52SeqStart.Status -eq 200 -and $v52SeqPending1.Count -eq 1 -and [long]$v52SeqPending1[0].assigneeId -eq 1) "sequential approval creates only first approver task" ("content=$($v52SeqDetail1.Content)")
$v52SeqHandle1 = Invoke-Api -Method POST -Path "/api/approval/tasks/$($v52SeqPending1[0].id)/handle" -Token $adminToken -Body @{ approved = $true; comment = "依次第一步" }
$v52SeqDetail2 = Invoke-Api -Method GET -Path "/api/approval/instances/$v52SeqId" -Token $adminToken
$v52SeqPending2 = @($v52SeqDetail2.Json.data.tasks | Where-Object { $_.status -eq 0 })
Assert-True ($v52SeqHandle1.Status -eq 200 -and $v52SeqDetail2.Json.data.instance.status -eq 0 -and $v52SeqPending2.Count -eq 1 -and [long]$v52SeqPending2[0].assigneeId -eq [long]$v49UserId) "sequential approval creates next approver task after approval" ("status=$($v52SeqHandle1.Status) content=$($v52SeqDetail2.Content)")
$v52SeqHandle2 = Invoke-Api -Method POST -Path "/api/approval/tasks/$($v52SeqPending2[0].id)/handle" -Token $v49UserToken -Body @{ approved = $true; comment = "依次第二步" }
Assert-True ($v52SeqHandle2.Status -eq 200 -and $v52SeqHandle2.Json.data.instance.status -eq 1) "sequential approval completes after last approver" ("status=$($v52SeqHandle2.Status) content=$($v52SeqHandle2.Content)")

$v52FallbackFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 无审批人兜底 $suffix"; code = "smoke_v52_fallback_$suffix"; nodesJson = "[]"; variableDefsJson = "[]"; status = 1
    graphJson = (New-V52Graph -NodeName "兜底审批" -Props @{ approveMode = "single"; assigneeType = "role"; roleCodes = @("nonexistent_v52_$suffix"); noApproverPolicy = "assign_user"; noApproverUserId = 1; rejectRule = "terminate"; notifyChannels = @("site") })
}
$v52FallbackStart = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = [long]$v52FallbackFlow.Json.data; title = "无审批人兜底实例 $suffix" }
$v52FallbackDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$($v52FallbackStart.Json.data.id)" -Token $adminToken
$v52FallbackTask = @($v52FallbackDetail.Json.data.tasks | Where-Object { $_.status -eq 0 }) | Select-Object -First 1
Assert-True ($v52FallbackStart.Status -eq 200 -and $null -ne $v52FallbackTask -and [long]$v52FallbackTask.assigneeId -eq 1) "no approver policy assigns fallback user" ("status=$($v52FallbackStart.Status) content=$($v52FallbackDetail.Content)")
Invoke-Api -Method POST -Path "/api/approval/instances/$($v52FallbackStart.Json.data.id)/withdraw" -Token $adminToken | Out-Null

$v52AutoPassFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 无审批人自动通过 $suffix"; code = "smoke_v52_autopass_$suffix"; nodesJson = "[]"; variableDefsJson = "[]"; status = 1
    graphJson = (New-V52Graph -NodeName "自动通过审批" -Props @{ approveMode = "single"; assigneeType = "role"; roleCodes = @("nonexistent_v52_$suffix"); noApproverPolicy = "auto_approve"; rejectRule = "terminate"; notifyChannels = @("site") })
}
$v52AutoPassStart = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{ flowId = [long]$v52AutoPassFlow.Json.data; title = "无审批人自动通过实例 $suffix" }
$v52AutoPassDetail = Invoke-Api -Method GET -Path "/api/approval/instances/$($v52AutoPassStart.Json.data.id)" -Token $adminToken
$v52AutoPassSkip = @($v52AutoPassDetail.Json.data.records | Where-Object { $_.action -eq "skip" -and $_.comment -match "未解析到有效审批人" }).Count
Assert-True ($v52AutoPassStart.Status -eq 200 -and $v52AutoPassDetail.Json.data.instance.status -eq 1 -and $v52AutoPassSkip -eq 1) "no approver auto pass completes instance with skip record" ("status=$($v52AutoPassStart.Status) content=$($v52AutoPassDetail.Content)")

$v52BadVarFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 缺审批人变量 $suffix"; code = "smoke_v52_badvar_$suffix"; nodesJson = "[]"; variableDefsJson = $v52VarDefs; status = 1
    graphJson = (New-V52Graph -NodeName "非法变量审批" -Props @{ approveMode = "single"; assigneeType = "form_variable"; rejectRule = "terminate"; notifyChannels = @("site") })
}
Assert-True ($v52BadVarFlow.Status -eq 400) "reject form variable approver without variable key" ("actual=$($v52BadVarFlow.Status)")
$v52BadFallbackFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 缺兜底审批人 $suffix"; code = "smoke_v52_badfallback_$suffix"; nodesJson = "[]"; variableDefsJson = "[]"; status = 1
    graphJson = (New-V52Graph -NodeName "非法兜底审批" -Props @{ approveMode = "single"; assigneeType = "role"; roleCodes = @("nonexistent_v52_$suffix"); noApproverPolicy = "assign_user"; rejectRule = "terminate"; notifyChannels = @("site") })
}
Assert-True ($v52BadFallbackFlow.Status -eq 400) "reject assign_user policy without fallback user" ("actual=$($v52BadFallbackFlow.Status)")

$v52BoundGraphFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 图流程绑定表单 $suffix"; code = "smoke_v52_boundgraph_$suffix"; nodesJson = "[]"; variableDefsJson = "[]"; status = 1
    formType = "custom"; formId = $v51FormId
    graphJson = (New-V52Graph -NodeName "图绑定审批" -Props @{ approveMode = "single"; assigneeType = "member"; assigneeIds = @(1); rejectRule = "terminate"; notifyChannels = @("site") })
}
$v52BoundGraphStart = Invoke-Api -Method POST -Path "/api/approval/instances" -Token $adminToken -Body @{
    flowId = [long]$v52BoundGraphFlow.Json.data; title = "图流程绑定表单实例 $suffix"; variablesJson = '{"days":2,"reason":"dynamic form field"}'
}
Assert-True ($v52BoundGraphFlow.Status -eq 200 -and $v52BoundGraphStart.Status -eq 200 -and $v52BoundGraphStart.Json.data.status -eq 0) "bound form dynamic fields accepted by graph flow start" ("flow=$($v52BoundGraphFlow.Status) start=$($v52BoundGraphStart.Status) content=$($v52BoundGraphStart.Content)")
Invoke-Api -Method POST -Path "/api/approval/instances/$($v52BoundGraphStart.Json.data.id)/withdraw" -Token $adminToken | Out-Null

Invoke-Api -Method DELETE -Path "/api/system/users/$v52ApplicantId" -Token $adminToken | Out-Null
Invoke-Api -Method DELETE -Path "/api/system/orgs/$v52Org2Id" -Token $adminToken | Out-Null
Invoke-Api -Method DELETE -Path "/api/system/orgs/$v52Org1Id" -Token $adminToken | Out-Null

# V53: 文档中心（分类树与修改记录、标签、文档上传/回收站、权限、分享、批量操作与统计）
$v53Categories = Invoke-Api -Method GET -Path "/api/doc/categories" -Token $adminToken
$v53OfficeCat = @($v53Categories.Json.data | Where-Object { $_.code -eq "office" }) | Select-Object -First 1
Assert-True ($v53Categories.Status -eq 200 -and @($v53Categories.Json.data).Count -ge 7 -and $null -ne $v53OfficeCat) "document center seeds default categories" ("status=$($v53Categories.Status) content=$($v53Categories.Content)")
$v53CategoryCreate = Invoke-Api -Method POST -Path "/api/doc/categories" -Token $adminToken -Body @{
    parentId = [long]$v53OfficeCat.id; name = "Smoke 制度文档 $suffix"; code = "smoke_doc_cat_$suffix"; color = "#1677ff"; sortNo = 5; description = "v53 test category"
}
Assert-True ($v53CategoryCreate.Status -eq 200 -and $v53CategoryCreate.Json.data -gt 0) "create document category" ("status=$($v53CategoryCreate.Status) content=$($v53CategoryCreate.Content)")
$v53CategoryId = [long]$v53CategoryCreate.Json.data
$v53CategoryDup = Invoke-Api -Method POST -Path "/api/doc/categories" -Token $adminToken -Body @{ parentId = 0; name = "Duplicated"; code = "smoke_doc_cat_$suffix"; sortNo = 1 }
Assert-True ($v53CategoryDup.Status -eq 400) "reject duplicate document category code" ("actual=$($v53CategoryDup.Status)")
$v53Tag1 = Invoke-Api -Method POST -Path "/api/doc/tags" -Token $adminToken -Body @{ name = "Smoke 标签A $suffix"; color = "#1677ff" }
$v53Tag2 = Invoke-Api -Method POST -Path "/api/doc/tags" -Token $adminToken -Body @{ name = "Smoke 标签B $suffix"; color = "#52c41a" }
$v53Tag1Id = [long]$v53Tag1.Json.data
$v53Tag2Id = [long]$v53Tag2.Json.data
$v53TagDup = Invoke-Api -Method POST -Path "/api/doc/tags" -Token $adminToken -Body @{ name = "Smoke 标签A $suffix"; color = "#000" }
Assert-True ($v53Tag1.Status -eq 200 -and $v53Tag2.Status -eq 200 -and $v53TagDup.Status -eq 400) "create document tags and reject duplicate name" ("tag1=$($v53Tag1.Status) tag2=$($v53Tag2.Status) dup=$($v53TagDup.Status)")

$v53FilePath = Join-Path ([System.IO.Path]::GetTempPath()) "smoke-doc-$suffix.txt"
Set-Content -Path $v53FilePath -Value "LunarXanadu document center content $suffix" -Encoding UTF8
$v53Upload = Invoke-UploadFile -FilePath $v53FilePath -Token $adminToken
$v53FileId = [long]$v53Upload.Json.data.id
Assert-True ($v53Upload.Status -eq 200 -and $v53FileId -gt 0) "upload file for document center" ("status=$($v53Upload.Status) content=$($v53Upload.Content)")
$v53DocCreate = Invoke-Api -Method POST -Path "/api/doc/documents" -Token $adminToken -Body @{
    title = "Smoke 制度文档 $suffix"; description = "v53 document"; categoryId = $v53CategoryId; fileId = $v53FileId
    status = 1; tagIds = @($v53Tag1Id, $v53Tag2Id); remark = "v53"
}
Assert-True ($v53DocCreate.Status -eq 200 -and $v53DocCreate.Json.data -gt 0) "create document with tags and file" ("status=$($v53DocCreate.Status) content=$($v53DocCreate.Content)")
$v53DocId = [long]$v53DocCreate.Json.data
$v53DocDetail = Invoke-Api -Method GET -Path "/api/doc/documents/$v53DocId" -Token $adminToken
Assert-True ($v53DocDetail.Status -eq 200 -and $v53DocDetail.Json.data.docNo -match "^DOC-\d{8}-\d{4}$" -and $v53DocDetail.Json.data.categoryName -eq "Smoke 制度文档 $suffix" -and @($v53DocDetail.Json.data.tags).Count -eq 2 -and $v53DocDetail.Json.data.fileType -eq "office" -and $v53DocDetail.Json.data.canEdit -eq $true) "document detail returns doc no category tags type and access" ("status=$($v53DocDetail.Status) content=$($v53DocDetail.Content)")
$v53List = Invoke-Api -Method GET -Path "/api/doc/documents?pageIndex=1&pageSize=10&keyword=Smoke%20制度文档%20$suffix&categoryId=$v53CategoryId&tagId=$v53Tag1Id" -Token $adminToken
Assert-True ($v53List.Status -eq 200 -and $v53List.Json.data.total -ge 1 -and @($v53List.Json.data.items | Where-Object { $_.id -eq $v53DocId }).Count -eq 1) "document list filters by keyword category and tag" ("status=$($v53List.Status) content=$($v53List.Content)")
$v53CatLogs = Invoke-Api -Method GET -Path "/api/doc/categories/$v53CategoryId/logs" -Token $adminToken
Assert-True ($v53CatLogs.Status -eq 200 -and @($v53CatLogs.Json.data | Where-Object { $_.action -eq "create" }).Count -ge 1) "category modification logs recorded" ("content=$($v53CatLogs.Content)")
$v53CatUpdate = Invoke-Api -Method PUT -Path "/api/doc/categories/$v53CategoryId" -Token $adminToken -Body @{
    parentId = [long]$v53OfficeCat.id; name = "Smoke 制度文档B $suffix"; code = "smoke_doc_cat_$suffix"; color = "#722ed1"; sortNo = 6; description = "updated"
}
$v53CatLogs2 = Invoke-Api -Method GET -Path "/api/doc/categories/$v53CategoryId/logs" -Token $adminToken
Assert-True ($v53CatUpdate.Status -eq 200 -and @($v53CatLogs2.Json.data).Count -ge 2) "update category and record modification log" ("status=$($v53CatUpdate.Status) logs=$(@($v53CatLogs2.Json.data).Count)")

$v53NoPermList = Invoke-Api -Method GET -Path "/api/doc/documents?pageIndex=1&pageSize=10&keyword=Smoke%20制度文档%20$suffix" -Token $v49UserToken
$v53NoPermDetail = Invoke-Api -Method GET -Path "/api/doc/documents/$v53DocId" -Token $v49UserToken
Assert-True ($v53NoPermList.Status -eq 200 -and $v53NoPermList.Json.data.total -eq 0 -and $v53NoPermDetail.Status -eq 403) "unauthorized user cannot see or read document" ("list=$($v53NoPermList.Json.data.total) detail=$($v53NoPermDetail.Status)")
$v53PermSave = Invoke-Api -Method POST -Path "/api/doc/documents/$v53DocId/permissions" -Token $adminToken -Body @{
    subjectType = "user"; subjectId = [long]$v49UserId; canView = $true; canDownload = $true; canEdit = $false; canDelete = $false; canShare = $false
}
Assert-True ($v53PermSave.Status -eq 200 -and $v53PermSave.Json.data -gt 0) "grant document permission to user" ("status=$($v53PermSave.Status) content=$($v53PermSave.Content)")
$v53PermId = [long]$v53PermSave.Json.data
$v53PermList = Invoke-Api -Method GET -Path "/api/doc/documents/$v53DocId/permissions" -Token $adminToken
$v53AllowedList = Invoke-Api -Method GET -Path "/api/doc/documents?pageIndex=1&pageSize=10&keyword=Smoke%20制度文档%20$suffix" -Token $v49UserToken
$v53AllowedDetail = Invoke-Api -Method GET -Path "/api/doc/documents/$v53DocId" -Token $v49UserToken
Assert-True ($v53PermList.Status -eq 200 -and @($v53PermList.Json.data).Count -eq 1 -and $v53AllowedList.Json.data.total -eq 1 -and $v53AllowedDetail.Status -eq 200 -and $v53AllowedDetail.Json.data.canDownload -eq $true -and $v53AllowedDetail.Json.data.canEdit -eq $false) "granted user sees document with limited permissions" ("permissions=$($v53PermList.Content) list=$($v53AllowedList.Json.data.total) detail=$($v53AllowedDetail.Status)")
$v53DeletePermission = Invoke-Api -Method DELETE -Path "/api/doc/permissions/$v53PermId" -Token $adminToken
$v53AfterPermDelete = Invoke-Api -Method GET -Path "/api/doc/documents/$v53DocId" -Token $v49UserToken
Assert-True ($v53DeletePermission.Status -eq 200 -and $v53AfterPermDelete.Status -eq 403) "removing permission hides document again" ("delete=$($v53DeletePermission.Status) detail=$($v53AfterPermDelete.Status)")

$v53ShareCreate = Invoke-Api -Method POST -Path "/api/doc/documents/$v53DocId/shares" -Token $adminToken -Body @{
    permission = "download"; password = "Share@123"; expireTime = (Get-Date).AddDays(1).ToString("yyyy-MM-ddTHH:mm:ss")
}
Assert-True ($v53ShareCreate.Status -eq 200 -and $v53ShareCreate.Json.data.shareCode.Length -ge 8 -and $v53ShareCreate.Json.data.needPassword -eq $true) "create password protected document share" ("status=$($v53ShareCreate.Status) content=$($v53ShareCreate.Content)")
$v53ShareId = [long]$v53ShareCreate.Json.data.id
$v53ShareCode = [string]$v53ShareCreate.Json.data.shareCode
$v53ShareInfo = Invoke-Api -Method GET -Path "/api/doc/public/$v53ShareCode"
Assert-True ($v53ShareInfo.Status -eq 200 -and $v53ShareInfo.Json.data.docTitle -eq "Smoke 制度文档 $suffix" -and $v53ShareInfo.Json.data.needPassword -eq $true) "public share info exposes metadata without login" ("status=$($v53ShareInfo.Status) content=$($v53ShareInfo.Content)")
$v53ShareBadPwd = Invoke-Api -Method GET -Path "/api/doc/public/$v53ShareCode/preview?password=wrong"
$v53SharePreview = Invoke-Api -Method GET -Path "/api/doc/public/$v53ShareCode/preview?password=Share%40123"
$v53ShareDownload = Invoke-Api -Method GET -Path "/api/doc/public/$v53ShareCode/download?password=Share%40123"
Assert-True ($v53ShareBadPwd.Status -eq 400 -and $v53SharePreview.Status -eq 200 -and $v53ShareDownload.Status -eq 200) "public share validates password and serves preview and download" ("bad=$($v53ShareBadPwd.Status) preview=$($v53SharePreview.Status) download=$($v53ShareDownload.Status)")
$v53ShareList = Invoke-Api -Method GET -Path "/api/doc/documents/$v53DocId/shares" -Token $adminToken
$v53ShareRow = @($v53ShareList.Json.data | Where-Object { $_.id -eq $v53ShareId }) | Select-Object -First 1
Assert-True ($v53ShareList.Status -eq 200 -and $null -ne $v53ShareRow -and $v53ShareRow.accessCount -ge 2) "share access count increments" ("content=$($v53ShareList.Content)")
$v53ShareCancel = Invoke-Api -Method DELETE -Path "/api/doc/shares/$v53ShareId" -Token $adminToken
$v53ShareAfterCancel = Invoke-Api -Method GET -Path "/api/doc/public/$v53ShareCode"
Assert-True ($v53ShareCancel.Status -eq 200 -and $v53ShareAfterCancel.Status -eq 400) "cancelled share immediately unavailable" ("cancel=$($v53ShareCancel.Status) info=$($v53ShareAfterCancel.Status)")

$v53DocDownload = Invoke-Api -Method GET -Path "/api/doc/documents/$v53DocId/download" -Token $adminToken
$v53Stats = Invoke-Api -Method GET -Path "/api/doc/stats" -Token $adminToken
Assert-True ($v53DocDownload.Status -eq 200 -and $v53Stats.Status -eq 200 -and $v53Stats.Json.data.totalCount -ge 1 -and $v53Stats.Json.data.todayUploads -ge 1 -and $v53Stats.Json.data.todayVisits -ge 1 -and @($v53Stats.Json.data.byType).Count -ge 1) "document download and statistics report" ("download=$($v53DocDownload.Status) stats=$($v53Stats.Content)")

$v53Doc2 = Invoke-Api -Method POST -Path "/api/doc/documents" -Token $adminToken -Body @{
    title = "Smoke 批量文档 $suffix"; description = "batch"; categoryId = $v53CategoryId; fileId = $v53FileId; status = 0; tagIds = @()
}
$v53Doc2Id = [long]$v53Doc2.Json.data
$v53BatchDownload = Invoke-Api -Method POST -Path "/api/doc/documents/batch/download" -Token $adminToken -Body @{ ids = @($v53DocId, $v53Doc2Id) }
$v53BatchDelete = Invoke-Api -Method POST -Path "/api/doc/documents/batch/delete" -Token $adminToken -Body @{ ids = @($v53Doc2Id) }
$v53Recycle = Invoke-Api -Method GET -Path "/api/doc/documents?pageIndex=1&pageSize=10&recycle=true&keyword=Smoke%20批量文档%20$suffix" -Token $adminToken
$v53Restore = Invoke-Api -Method POST -Path "/api/doc/documents/batch/restore" -Token $adminToken -Body @{ ids = @($v53Doc2Id) }
$v53AfterRestore = Invoke-Api -Method GET -Path "/api/doc/documents?pageIndex=1&pageSize=10&keyword=Smoke%20批量文档%20$suffix" -Token $adminToken
Assert-True ($v53Doc2.Status -eq 200 -and $v53BatchDownload.Status -eq 200 -and $v53BatchDelete.Status -eq 200 -and $v53Recycle.Json.data.total -eq 1 -and $v53Restore.Status -eq 200 -and $v53AfterRestore.Json.data.total -eq 1) "document batch download delete restore" ("doc2=$($v53Doc2.Status) zip=$($v53BatchDownload.Status) delete=$($v53BatchDelete.Status) recycle=$($v53Recycle.Json.data.total) restore=$($v53Restore.Status) active=$($v53AfterRestore.Json.data.total)")
$v53Delete2 = Invoke-Api -Method DELETE -Path "/api/doc/documents/$v53Doc2Id" -Token $adminToken
$v53Purge2 = Invoke-Api -Method DELETE -Path "/api/doc/documents/$v53Doc2Id/purge" -Token $adminToken
$v53PurgeAgain = Invoke-Api -Method GET -Path "/api/doc/documents/$v53Doc2Id" -Token $adminToken
Assert-True ($v53Delete2.Status -eq 200 -and $v53Purge2.Status -eq 200 -and $v53PurgeAgain.Status -eq 404) "document recycle and purge permanently remove record" ("delete=$($v53Delete2.Status) purge=$($v53Purge2.Status) detail=$($v53PurgeAgain.Status)")
$v53CatInUse = Invoke-Api -Method DELETE -Path "/api/doc/categories/$v53CategoryId" -Token $adminToken
Assert-True ($v53CatInUse.Status -eq 400) "reject deleting document category in use" ("actual=$($v53CatInUse.Status)")
Remove-Item -Path $v53FilePath -Force -ErrorAction SilentlyContinue

Invoke-Api -Method DELETE -Path "/api/system/users/$v49UserId" -Token $adminToken | Out-Null
Invoke-Api -Method DELETE -Path "/api/system/roles/$v49RoleId" -Token $adminToken | Out-Null

# V38: 租户单据流程配置、字段来源与自动触发
$docFormSchema = (@(
    @{ key = "applyReason"; label = "申请事由"; type = "text"; required = $true; options = @() },
    @{ key = "days"; label = "申请天数"; type = "number"; required = $false; options = @() }
) | ConvertTo-Json -Depth 5 -Compress)
$docFormCreate = Invoke-Api -Method POST -Path "/api/system/forms" -Token $adminToken -Body @{
    name = "Smoke 单据流程表单 $suffix"; code = "smoke_docform_$suffix"; schemaJson = $docFormSchema; status = 1
}
Assert-True ($docFormCreate.Status -eq 200 -and $docFormCreate.Json.data -gt 0) "create form for doc approval flow" ("status=$($docFormCreate.Status) content=$($docFormCreate.Content)")
$docFormId = $docFormCreate.Json.data

$docMenuCreate = Invoke-Api -Method POST -Path "/api/system/menus" -Token $adminToken -Body @{
    name = "Smoke 单据字段菜单 $suffix"; type = 2; path = "/smoke-docflow-$suffix"; component = "smoke/docflow/index"; sort = 999; visible = $false; status = 1
    dataSourceType = "table"; dataSourceName = "sys_form_data"
    dataBindings = @(@{ name = "主表"; isMaster = $true; dataSourceType = "table"; dataSourceName = "sys_form_data"; sort = 0 })
}
Assert-True ($docMenuCreate.Status -eq 200 -and $docMenuCreate.Json.data -gt 0) "create menu bound to form data table for condition fields" ("status=$($docMenuCreate.Status) content=$($docMenuCreate.Content)")
$docMenuId = $docMenuCreate.Json.data
$docMenuFields = Invoke-Api -Method GET -Path "/api/approval/doc-flows/fields?menuId=$docMenuId" -Token $adminToken
$docMenuColumns = @($docMenuFields.Json.data.bindings[0].columns | ForEach-Object { $_.name })
Assert-True ($docMenuFields.Status -eq 200 -and ($docMenuColumns -contains "form_id") -and ($docMenuColumns -contains "id")) "doc flow menu fields come from bound table columns" ("status=$($docMenuFields.Status) content=$($docMenuFields.Content)")

$docOptions = Invoke-Api -Method GET -Path "/api/approval/doc-flows/options" -Token $adminToken
$docOptionTypes = @($docOptions.Json.data.docTypes | ForEach-Object { $_.bizType })
Assert-True ($docOptions.Status -eq 200 -and ($docOptionTypes -contains "form_data") -and ($docOptionTypes -contains "pay_order") -and $docOptions.Json.data.canSelectTenant -eq $true) "doc flow options expose registered business types and tenant selection" ("status=$($docOptions.Status)")
$docOptionMenuIds = @($docOptions.Json.data.docMenus | ForEach-Object { [long]$_.id })
Assert-True (($docOptionTypes -contains "sys_menu") -and ($docOptionMenuIds -contains [long]$docMenuId)) "doc flow options include system menu type and all menu management pages" ("status=$($docOptions.Status) content=$($docOptions.Content)")

$docBadCondition = Invoke-Api -Method POST -Path "/api/approval/doc-flows" -Token $adminToken -Body @{
    docType = "form_data"; docKey = "$docFormId"; flowId = $graphFlowId; enabled = 1; menuId = $docMenuId
    conditionJson = '[{"source":"master","field":"no_such_column","operator":"eq","value":1}]'
}
Assert-True ($docBadCondition.Status -eq 400) "doc flow rejects condition field not in menu binding" ("status=$($docBadCondition.Status) content=$($docBadCondition.Content)")

$docFlowCondition = ConvertTo-Json -InputObject @(@{ source = "master"; field = "form_id"; operator = "eq"; value = $docFormId }) -Depth 5 -Compress
$docFlowCreate = Invoke-Api -Method POST -Path "/api/approval/doc-flows" -Token $adminToken -Body @{
    docType = "form_data"; docKey = "$docFormId"; docName = "Smoke 单据流程 $suffix"; flowId = $parallelFlow.Json.data
    enabled = 1; menuId = $docMenuId; conditionJson = $docFlowCondition; remark = "smoke doc flow"
}
Assert-True ($docFlowCreate.Status -eq 200 -and $docFlowCreate.Json.data -gt 0) "create tenant doc approval flow with condition from menu field" ("status=$($docFlowCreate.Status) content=$($docFlowCreate.Content)")
$docFlowId = $docFlowCreate.Json.data

$docFlowDuplicate = Invoke-Api -Method POST -Path "/api/approval/doc-flows" -Token $adminToken -Body @{
    docType = "form_data"; docKey = "$docFormId"; flowId = $parallelFlow.Json.data; enabled = 1; menuId = $docMenuId; conditionJson = $docFlowCondition
}
Assert-True ($docFlowDuplicate.Status -eq 400) "same tenant and document rejects second enabled doc flow" ("status=$($docFlowDuplicate.Status) content=$($docFlowDuplicate.Content)")

$docFlowSecondTenantCheck = Invoke-Api -Method POST -Path "/api/approval/doc-flows" -Token $adminToken -Body @{
    tenantId = 99999; docType = "form_data"; docKey = "$docFormId"; flowId = $parallelFlow.Json.Data; enabled = 0
}
Assert-True ($docFlowSecondTenantCheck.Status -eq 400) "doc flow rejects nonexistent target tenant" ("status=$($docFlowSecondTenantCheck.Status)")

$docSubmit = Invoke-Api -Method POST -Path "/api/system/forms/$docFormId/data" -Token $adminToken -Body @{ data = @{ applyReason = "smoke doc flow"; days = 2 } }
Assert-True ($docSubmit.Status -eq 200 -and $docSubmit.Json.data.approvalInstanceId -gt 0) "form submit triggers approval through enabled tenant doc flow with satisfied condition" ("status=$($docSubmit.Status) content=$($docSubmit.Content)")

$docFlowDisable = Invoke-Api -Method PUT -Path "/api/approval/doc-flows/$docFlowId" -Token $adminToken -Body @{
    docType = "form_data"; docKey = "$docFormId"; docName = "Smoke 单据流程 $suffix"; flowId = $parallelFlow.Json.data
    enabled = 0; menuId = $docMenuId; conditionJson = $docFlowCondition; remark = "smoke doc flow disabled"
}
Assert-True ($docFlowDisable.Status -eq 200) "disable tenant doc approval flow" ("status=$($docFlowDisable.Status) content=$($docFlowDisable.Content)")
$docSubmitDisabled = Invoke-Api -Method POST -Path "/api/system/forms/$docFormId/data" -Token $adminToken -Body @{ data = @{ applyReason = "smoke disabled"; days = 1 } }
Assert-True ($docSubmitDisabled.Status -eq 200 -and $null -eq $docSubmitDisabled.Json.data.approvalInstanceId) "disabled tenant doc flow does not start approval" ("status=$($docSubmitDisabled.Status) content=$($docSubmitDisabled.Content)")

$docFlowUnmetUpdate = Invoke-Api -Method PUT -Path "/api/approval/doc-flows/$docFlowId" -Token $adminToken -Body @{
    docType = "form_data"; docKey = "$docFormId"; docName = "Smoke 单据流程 $suffix"; flowId = $parallelFlow.Json.data
    enabled = 1; menuId = $docMenuId
    conditionJson = (ConvertTo-Json -InputObject @(@{ source = "master"; field = "form_id"; operator = "eq"; value = -1 }) -Depth 5 -Compress)
}
Assert-True ($docFlowUnmetUpdate.Status -eq 200) "enable doc flow with unsatisfied condition" ("status=$($docFlowUnmetUpdate.Status) content=$($docFlowUnmetUpdate.Content)")
$docSubmitUnmet = Invoke-Api -Method POST -Path "/api/system/forms/$docFormId/data" -Token $adminToken -Body @{ data = @{ applyReason = "smoke unmet"; days = 1 } }
Assert-True ($docSubmitUnmet.Status -eq 200 -and $null -eq $docSubmitUnmet.Json.data.approvalInstanceId) "doc flow condition not satisfied does not start approval" ("status=$($docSubmitUnmet.Status) content=$($docSubmitUnmet.Content)")

$docTriggerPayload = @{ docType = "form_data"; docKey = "$docFormId"; bizId = $docSubmit.Json.data.id; title = "Smoke 单据触发审批 $suffix" }
$docFlowRestore = Invoke-Api -Method PUT -Path "/api/approval/doc-flows/$docFlowId" -Token $adminToken -Body @{
    docType = "form_data"; docKey = "$docFormId"; docName = "Smoke 单据流程 $suffix"; flowId = $parallelFlow.Json.data
    enabled = 1; menuId = $docMenuId; conditionJson = $docFlowCondition
}
$docTrigger = Invoke-Api -Method POST -Path "/api/approval/doc-flows/trigger" -Token $adminToken -Body $docTriggerPayload
Assert-True ($docFlowRestore.Status -eq 200 -and $docTrigger.Status -eq 200 -and $docTrigger.Json.data.started -eq $true -and $docTrigger.Json.data.instance.id -gt 0) "doc flow trigger endpoint starts approval when enabled and condition satisfied" ("status=$($docTrigger.Status) content=$($docTrigger.Content)")

$docFlowList = Invoke-Api -Method GET -Path "/api/approval/doc-flows?pageIndex=1&pageSize=50&keyword=Smoke%20%E5%8D%95%E6%8D%AE%E6%B5%81%E7%A8%8B&tenantId=1" -Token $adminToken
Assert-True ($docFlowList.Status -eq 200 -and $docFlowList.Json.data.total -ge 1 -and $docFlowList.Json.data.items[0].conditionText -match "form_id") "doc flow page returns condition summary" ("status=$($docFlowList.Status) content=$($docFlowList.Content)")

$systemMenuFlowCreate = Invoke-Api -Method POST -Path "/api/approval/doc-flows" -Token $adminToken -Body @{
    docType = "sys_menu"; docKey = "$docMenuId"; flowId = $parallelFlow.Json.data; enabled = 1; remark = "smoke system menu doc flow"
}
Assert-True ($systemMenuFlowCreate.Status -eq 200 -and $systemMenuFlowCreate.Json.data -gt 0) "create system menu doc flow bound to menu management page" ("status=$($systemMenuFlowCreate.Status) content=$($systemMenuFlowCreate.Content)")
$systemMenuFlowId = $systemMenuFlowCreate.Json.data
$systemMenuFlowInvalid = Invoke-Api -Method POST -Path "/api/approval/doc-flows" -Token $adminToken -Body @{
    docType = "sys_menu"; docKey = "999999"; flowId = $parallelFlow.Json.data; enabled = 0
}
Assert-True ($systemMenuFlowInvalid.Status -eq 400) "system menu doc flow rejects nonexistent menu" ("status=$($systemMenuFlowInvalid.Status) content=$($systemMenuFlowInvalid.Content)")
$systemMenuFlowList = Invoke-Api -Method GET -Path "/api/approval/doc-flows?pageIndex=1&pageSize=20&docType=sys_menu" -Token $adminToken
$systemMenuFlowRow = @($systemMenuFlowList.Json.data.items | Where-Object { $_.id -eq $systemMenuFlowId }) | Select-Object -First 1
Assert-True ($systemMenuFlowList.Status -eq 200 -and $null -ne $systemMenuFlowRow -and $systemMenuFlowRow.docTypeLabel -eq "系统菜单" -and $systemMenuFlowRow.docName -eq "Smoke 单据字段菜单 $suffix") "system menu doc flow returns menu name and label" ("status=$($systemMenuFlowList.Status) content=$($systemMenuFlowList.Content)")
$systemMenuTrigger = Invoke-Api -Method POST -Path "/api/approval/doc-flows/trigger" -Token $adminToken -Body @{
    docType = "sys_menu"; docKey = "$docMenuId"; bizId = 1; title = "Smoke 系统菜单触发审批 $suffix"
}
Assert-True ($systemMenuTrigger.Status -eq 200 -and $systemMenuTrigger.Json.data.started -eq $true -and $systemMenuTrigger.Json.data.instance.id -gt 0) "system menu doc flow trigger starts approval" ("status=$($systemMenuTrigger.Status) content=$($systemMenuTrigger.Content)")
$systemMenuFlowDelete = Invoke-Api -Method DELETE -Path "/api/approval/doc-flows/$systemMenuFlowId" -Token $adminToken
Assert-True ($systemMenuFlowDelete.Status -eq 200) "cleanup system menu doc flow" ("status=$($systemMenuFlowDelete.Status)")

# V39: 系统菜单单据新增进入审批、审批通过后才生效（以用户管理新增用户为例）
$userApprovalGraph = @{
    nodes = @(
        @{ id = "start_1"; type = "start"; name = "开始"; x = 120; y = 40; props = @{} },
        @{ id = "approval_1"; type = "approval"; name = "用户新增审批"; x = 120; y = 150; props = @{ approveMode = "single"; assigneeType = "member"; assigneeIds = @(1); rejectRule = "terminate"; notifyChannels = @("site") } },
        @{ id = "end_1"; type = "end"; name = "结束"; x = 120; y = 260; props = @{} }
    )
    edges = @(
        @{ id = "ue1"; source = "start_1"; target = "approval_1"; name = ""; condition = $null },
        @{ id = "ue2"; source = "approval_1"; target = "end_1"; name = ""; condition = $null }
    )
}
$userApprovalFlow = Invoke-Api -Method POST -Path "/api/approval/flows" -Token $adminToken -Body @{
    name = "Smoke 用户新增审批 $suffix"; code = "smoke_userapprove_$suffix"; nodesJson = "[]"
    graphJson = ($userApprovalGraph | ConvertTo-Json -Depth 10 -Compress); variableDefsJson = "[]"; status = 1
}
Assert-True ($userApprovalFlow.Status -eq 200 -and $userApprovalFlow.Json.data -gt 0) "create user creation approval flow" ("status=$($userApprovalFlow.Status) content=$($userApprovalFlow.Content)")
$userApprovalFlowId = $userApprovalFlow.Json.data
$sysUserMenuCreate = Invoke-Api -Method POST -Path "/api/system/menus" -Token $adminToken -Body @{
    name = "Smoke 用户审批菜单 $suffix"; type = 2; path = "/smoke-user-approve-$suffix"; component = "smoke/user-approve/index"; sort = 999; visible = $false; status = 1
    dataSourceType = "table"; dataSourceName = "sys_user"
    dataBindings = @(@{ name = "主表"; isMaster = $true; dataSourceType = "table"; dataSourceName = "sys_user"; sort = 0 })
}
Assert-True ($sysUserMenuCreate.Status -eq 200 -and $sysUserMenuCreate.Json.data -gt 0) "create menu bound to sys_user for create approval" ("status=$($sysUserMenuCreate.Status) content=$($sysUserMenuCreate.Content)")
$sysUserMenuId = $sysUserMenuCreate.Json.data
$userCreateDocFlow = Invoke-Api -Method POST -Path "/api/approval/doc-flows" -Token $adminToken -Body @{
    docType = "sys_menu"; docKey = "3"; flowId = $userApprovalFlowId; enabled = 1; remark = "smoke builtin user menu create approval"
}
Assert-True ($userCreateDocFlow.Status -eq 200 -and $userCreateDocFlow.Json.data -gt 0) "create enabled sys menu doc flow for user creation approval" ("status=$($userCreateDocFlow.Status) content=$($userCreateDocFlow.Content)")
$userCreateDocFlowId = $userCreateDocFlow.Json.data

$pendingAccount = "smoke_pending_$suffix"
$pendingCreate = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = $pendingAccount; password = "Pending@123456"; name = "Smoke Pending User"; gender = 0; status = 1; orgId = [long]$hqOrgId; roleIds = @(); positionIds = @(); remark = "pending approval"
}
Assert-True ($pendingCreate.Status -eq 200 -and [long]$pendingCreate.Json.data -eq 0) "user create enters approval pending state" ("status=$($pendingCreate.Status) content=$($pendingCreate.Content)")
$pendingBefore = Invoke-Api -Method GET -Path "/api/system/users?pageIndex=1&pageSize=10&keyword=$pendingAccount" -Token $adminToken
Assert-True ($pendingBefore.Status -eq 200 -and $pendingBefore.Json.data.total -eq 0) "pending user is not in user list before approval" ("status=$($pendingBefore.Status) content=$($pendingBefore.Content)")
$pendingTasks = Invoke-Api -Method GET -Path "/api/approval/tasks/mine?pageIndex=1&pageSize=100" -Token $adminToken
$pendingTask = @($pendingTasks.Json.data.items | Where-Object { $_.instanceTitle -like "*$pendingAccount*" }) | Select-Object -First 1
Assert-True ($null -ne $pendingTask) "pending user creation creates approval task" ("status=$($pendingTasks.Status) content=$($pendingTasks.Content)")
$pendingHandle = Invoke-Api -Method POST -Path "/api/approval/tasks/$($pendingTask.id)/handle" -Token $adminToken -Body @{ approved = $true; comment = "同意新增用户" }
Assert-True ($pendingHandle.Status -eq 200 -and $pendingHandle.Json.data.instance.status -eq 1) "approve pending user creation completes approval" ("status=$($pendingHandle.Status) content=$($pendingHandle.Content)")
$pendingAfter = Invoke-Api -Method GET -Path "/api/system/users?pageIndex=1&pageSize=10&keyword=$pendingAccount" -Token $adminToken
$pendingUserRow = @($pendingAfter.Json.data.items | Where-Object { $_.account -eq $pendingAccount }) | Select-Object -First 1
Assert-True ($pendingAfter.Status -eq 200 -and $null -ne $pendingUserRow) "approved user creation becomes effective in user list" ("status=$($pendingAfter.Status) content=$($pendingAfter.Content)")
if ($pendingUserRow) {
    [void](Invoke-Api -Method DELETE -Path "/api/system/users/$($pendingUserRow.id)" -Token $adminToken)
}

$rejectAccount = "smoke_rejected_$suffix"
$rejectCreate = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = $rejectAccount; password = "Reject@123456"; name = "Smoke Rejected User"; gender = 0; status = 1; orgId = [long]$hqOrgId; roleIds = @(); positionIds = @()
}
Assert-True ($rejectCreate.Status -eq 200 -and [long]$rejectCreate.Json.data -eq 0) "second user create also enters approval pending state" ("status=$($rejectCreate.Status) content=$($rejectCreate.Content)")
$rejectTasks = Invoke-Api -Method GET -Path "/api/approval/tasks/mine?pageIndex=1&pageSize=100" -Token $adminToken
$rejectTask = @($rejectTasks.Json.data.items | Where-Object { $_.instanceTitle -like "*$rejectAccount*" }) | Select-Object -First 1
$rejectHandle = Invoke-Api -Method POST -Path "/api/approval/tasks/$($rejectTask.id)/handle" -Token $adminToken -Body @{ approved = $false; comment = "驳回新增用户" }
$rejectAfter = Invoke-Api -Method GET -Path "/api/system/users?pageIndex=1&pageSize=10&keyword=$rejectAccount" -Token $adminToken
Assert-True ($null -ne $rejectTask -and $rejectHandle.Status -eq 200 -and $rejectHandle.Json.data.instance.status -eq 2 -and $rejectAfter.Json.data.total -eq 0) "rejected user creation does not take effect" ("task=$($null -ne $rejectTask) handle=$($rejectHandle.Status) total=$($rejectAfter.Json.data.total)")

$userCreateDocFlowDelete = Invoke-Api -Method DELETE -Path "/api/approval/doc-flows/$userCreateDocFlowId" -Token $adminToken
$userApprovalFlowDelete = Invoke-Api -Method DELETE -Path "/api/approval/flows/$userApprovalFlowId" -Token $adminToken
$sysUserMenuDelete = Invoke-Api -Method DELETE -Path "/api/system/menus/$sysUserMenuId" -Token $adminToken
Assert-True ($userCreateDocFlowDelete.Status -eq 200 -and $userApprovalFlowDelete.Status -eq 200 -and $sysUserMenuDelete.Status -eq 200) "cleanup user creation approval resources" ("docflow=$($userCreateDocFlowDelete.Status) flow=$($userApprovalFlowDelete.Status) menu=$($sysUserMenuDelete.Status)")

$docFlowDelete = Invoke-Api -Method DELETE -Path "/api/approval/doc-flows/$docFlowId" -Token $adminToken
$docMenuDelete = Invoke-Api -Method DELETE -Path "/api/system/menus/$docMenuId" -Token $adminToken
Assert-True ($docFlowDelete.Status -eq 200 -and $docMenuDelete.Status -eq 200) "cleanup doc flow config and condition source menu" ("flow=$($docFlowDelete.Status) menu=$($docMenuDelete.Status)")

# V40: 超级管理员账号与超级管理员角色在每个租户均可见
$visibleTenantCreate = Invoke-Api -Method POST -Path "/api/system/extensions/tenants" -Token $adminToken -Body @{
    name = "Smoke 可见租户 $suffix"; code = "smoke_visible_$suffix"; status = 1; remark = "visibility test"
}
Assert-True ($visibleTenantCreate.Status -eq 200 -and $visibleTenantCreate.Json.data -gt 0) "create tenant for super admin visibility" ("status=$($visibleTenantCreate.Status) content=$($visibleTenantCreate.Content)")
$visibleTenantId = $visibleTenantCreate.Json.data
$visibleTenantHeaders = @{ "X-Tenant-Id" = [string]$visibleTenantId }
$visibleTenantUsers = Invoke-Api -Method GET -Path "/api/system/users?pageIndex=1&pageSize=50" -Token $adminToken -ExtraHeaders $visibleTenantHeaders
$visibleAdminRow = @($visibleTenantUsers.Json.data.items | Where-Object { $_.account -eq "admin" -and $_.isSuperAdmin -eq $true }) | Select-Object -First 1
$visibleAdminRoleCodes = if ($visibleAdminRow) { @($visibleAdminRow.roles | ForEach-Object { $_.code }) } else { @() }
Assert-True ($visibleTenantUsers.Status -eq 200 -and $null -ne $visibleAdminRow -and [long]$visibleAdminRow.tenantId -ne [long]$visibleTenantId -and ($visibleAdminRoleCodes -contains "super_admin")) "tenant user list shows platform super admin account with role" ("status=$($visibleTenantUsers.Status) content=$($visibleTenantUsers.Content)")
$visibleTenantRoles = Invoke-Api -Method GET -Path "/api/system/roles?pageIndex=1&pageSize=50" -Token $adminToken -ExtraHeaders $visibleTenantHeaders
$visibleRoleRow = @($visibleTenantRoles.Json.data.items | Where-Object { $_.code -eq "super_admin" }) | Select-Object -First 1
Assert-True ($visibleTenantRoles.Status -eq 200 -and $null -ne $visibleRoleRow -and [long]$visibleRoleRow.tenantId -eq 1) "tenant role list shows global super admin role" ("status=$($visibleTenantRoles.Status) content=$($visibleTenantRoles.Content)")
$visibleTenantRoleAll = Invoke-Api -Method GET -Path "/api/system/roles/all" -Token $adminToken -ExtraHeaders $visibleTenantHeaders
$visibleRoleCodes = if ($visibleTenantRoleAll.Json.data) { @($visibleTenantRoleAll.Json.data | ForEach-Object { $_.code }) } else { @() }
Assert-True ($visibleTenantRoleAll.Status -eq 200 -and ($visibleRoleCodes -contains "super_admin")) "tenant role options include global super admin role" ("status=$($visibleTenantRoleAll.Status) content=$($visibleTenantRoleAll.Content)")
$visibleTenantDelete = Invoke-Api -Method DELETE -Path "/api/system/extensions/tenants/$visibleTenantId" -Token $adminToken
Assert-True ($visibleTenantDelete.Status -eq 200) "cleanup super admin visibility tenant" ("status=$($visibleTenantDelete.Status)")

if ($smokeFilePath) {
    Remove-Item $smokeFilePath -Force -ErrorAction SilentlyContinue
}
# V043: FormCreate 设计器配置持久化与扩展组件类型提交校验
$designerSchema = '[{"key":"title","label":"标题","type":"text","required":true,"options":[]},{"key":"tags","label":"标签","type":"checkbox","required":false,"options":["A","B"]},{"key":"range","label":"区间","type":"daterange","required":false,"options":[]},{"key":"multi","label":"多选","type":"multiselect","required":false,"options":["X","Y"]},{"key":"attachment","label":"附件","type":"upload","required":false,"options":[]}]'
$designerConfig = '{"rule":[{"type":"input","field":"title","title":"标题","$required":true},{"type":"checkbox","field":"tags","title":"标签","options":[{"label":"A","value":"A"},{"label":"B","value":"B"}]}],"option":{"form":{"layout":"vertical","size":"middle"}}}'
$designerForm = Invoke-Api -Method POST -Path "/api/system/forms" -Token $adminToken -Body @{
    name = "Smoke 设计器表单 $suffix"; code = "smoke_designer_$suffix"; schemaJson = $designerSchema; designerJson = $designerConfig; status = 1
}
$designerFormId = $designerForm.Json.data
$designerFormDetail = Invoke-Api -Method GET -Path "/api/system/forms/$designerFormId" -Token $adminToken
Assert-True ($designerForm.Status -eq 200 -and $designerFormId -gt 0 -and $designerFormDetail.Status -eq 200 -and $designerFormDetail.Json.data.designerJson -match '"checkbox"' -and $designerFormDetail.Json.data.designerJson -match '"layout":"vertical"') "create form with designer json config" ("status=$($designerForm.Status) content=$($designerForm.Content)")
$designerBadConfig = Invoke-Api -Method POST -Path "/api/system/forms" -Token $adminToken -Body @{
    name = "Smoke 设计器非法 $suffix"; code = "smoke_designer_bad_$suffix"; schemaJson = $designerSchema; designerJson = '{"rule":{}}'; status = 1
}
Assert-True ($designerBadConfig.Status -eq 400) "reject designer json when rule is not array" ("status=$($designerBadConfig.Status)")
$designerSubmit = Invoke-Api -Method POST -Path "/api/system/forms/$designerFormId/data" -Token $adminToken -Body @{
    data = @{ title = "Designer Smoke"; tags = @("A", "B"); range = @("2026-12-01", "2026-12-31"); multi = @("X", "Y"); attachment = @("file1.pdf", "file2.png") }
}
$designerSubmitJson = $designerSubmit.Json.data.dataJson
Assert-True ($designerSubmit.Status -eq 200 -and $designerSubmitJson -match '"tags":\["A","B"\]' -and $designerSubmitJson -match '"range":\["2026-12-01","2026-12-31"\]' -and $designerSubmitJson -match '"multi":\["X","Y"\]') "submit formcreate extended widget values" ("status=$($designerSubmit.Status) content=$($designerSubmit.Content)")
$designerBadTags = Invoke-Api -Method POST -Path "/api/system/forms/$designerFormId/data" -Token $adminToken -Body @{
    data = @{ title = "Designer Smoke"; tags = @("BAD") }
}
Assert-True ($designerBadTags.Status -eq 400) "reject checkbox value outside designed options" ("status=$($designerBadTags.Status)")
if ($designerSubmit.Json.data.id) { [void](Invoke-Api -Method DELETE -Path "/api/system/forms/data/$($designerSubmit.Json.data.id)" -Token $adminToken) }
if ($designerFormId) { [void](Invoke-Api -Method DELETE -Path "/api/system/forms/$designerFormId" -Token $adminToken) }

# V044: 菜单/按钮关联在线表单，菜单打开表单界面、按钮弹窗打开表单与运行时访问鉴权
$bindFormSchema = '[{"key":"title","label":"标题","type":"text","required":true,"options":[]}]'
$bindFormCreate = Invoke-Api -Method POST -Path "/api/system/forms" -Token $adminToken -Body @{
    name = "Smoke 关联表单 $suffix"; code = "smoke_bindform_$suffix"; schemaJson = $bindFormSchema; status = 1
}
$bindFormId = $bindFormCreate.Json.data
$bindMenu = Invoke-Api -Method POST -Path "/api/system/menus" -Token $adminToken -Body @{
    parentId = 0; name = "Smoke 在线表单菜单 $suffix"; type = 2; path = ""; component = ""; formDefId = $bindFormId
    icon = "FileTextOutlined"; sort = 99; visible = $true; keepAlive = $true; status = 1
    buttons = @(@{ name = "打开表单按钮"; permissionCode = "online:smoke_$suffix"; formDefId = $bindFormId; sort = 1; status = 1 })
}
$bindMenuId = $bindMenu.Json.data
$bindMenuDetail = Invoke-Api -Method GET -Path "/api/system/menus/$bindMenuId" -Token $adminToken
Assert-True ($bindFormCreate.Status -eq 200 -and $bindMenu.Status -eq 200 -and $bindMenuId -gt 0 -and $bindMenuDetail.Status -eq 200 -and $bindMenuDetail.Json.data.path -eq "/online-form/$bindFormId" -and $bindMenuDetail.Json.data.component -eq "system/form/runtime/index" -and $bindMenuDetail.Json.data.formDefId -eq $bindFormId) "create menu bound to online form auto fills runtime path and component" ("menu=$($bindMenu.Status) detail=$($bindMenuDetail.Content)")
$bindButtons = Invoke-Api -Method GET -Path "/api/system/menus/$bindMenuId/buttons" -Token $adminToken
$bindButtonRow = @($bindButtons.Json.data | Where-Object { $_.formDefId -eq $bindFormId }) | Select-Object -First 1
Assert-True ($bindButtons.Status -eq 200 -and $null -ne $bindButtonRow) "button stores bound online form id" ("status=$($bindButtons.Status) content=$($bindButtons.Content)")
$bindRuntimeForm = Invoke-Api -Method GET -Path "/api/system/forms/runtime/$bindFormId" -Token $adminToken
Assert-True ($bindRuntimeForm.Status -eq 200 -and $bindRuntimeForm.Json.data.id -eq $bindFormId -and $bindRuntimeForm.Json.data.schemaJson -match "title") "runtime form endpoint loads form definition" ("status=$($bindRuntimeForm.Status) content=$($bindRuntimeForm.Content)")
$bindRuntimeSubmit = Invoke-Api -Method POST -Path "/api/system/forms/runtime/$bindFormId/data" -Token $adminToken -Body @{ data = @{ title = "runtime smoke" } }
$bindRuntimeDataId = $bindRuntimeSubmit.Json.data.id
Assert-True ($bindRuntimeSubmit.Status -eq 200 -and $bindRuntimeSubmit.Json.data.dataJson -match "runtime smoke") "runtime form submit saves data" ("status=$($bindRuntimeSubmit.Status) content=$($bindRuntimeSubmit.Content)")
$bindRuntimeButtons = Invoke-Api -Method GET -Path "/api/system/menus/runtime-buttons?menuId=$bindMenuId" -Token $adminToken
$bindRuntimeButtonRow = @($bindRuntimeButtons.Json.data | Where-Object { $_.formDefId -eq $bindFormId }) | Select-Object -First 1
Assert-True ($bindRuntimeButtons.Status -eq 200 -and $null -ne $bindRuntimeButtonRow) "runtime buttons endpoint returns form linked buttons" ("status=$($bindRuntimeButtons.Status) content=$($bindRuntimeButtons.Content)")
$bindBadMenu = Invoke-Api -Method POST -Path "/api/system/menus" -Token $adminToken -Body @{
    parentId = 0; name = "Smoke 非法表单菜单 $suffix"; type = 2; path = "/smoke-bad-form-$suffix"; component = "system/form/runtime/index"; formDefId = 999999; status = 1
}
Assert-True ($bindBadMenu.Status -eq 400) "menu rejects nonexistent online form binding" ("status=$($bindBadMenu.Status)")
$bindDeleteBlocked = Invoke-Api -Method DELETE -Path "/api/system/forms/$bindFormId" -Token $adminToken
Assert-True ($bindDeleteBlocked.Status -eq 400) "bound online form cannot be deleted before menu unbind" ("status=$($bindDeleteBlocked.Status)")
if ($bindRuntimeDataId) { [void](Invoke-Api -Method DELETE -Path "/api/system/forms/data/$bindRuntimeDataId" -Token $adminToken) }
if ($bindMenuId) { [void](Invoke-Api -Method DELETE -Path "/api/system/menus/$bindMenuId" -Token $adminToken) }
if ($bindFormId) { [void](Invoke-Api -Method DELETE -Path "/api/system/forms/$bindFormId" -Token $adminToken) }

# V048: 安全策略中心（密码复杂度、首次登录强制改密、密码历史防复用、运行配置动态热更新）
$securitySchema = Invoke-Api -Method GET -Path "/api/system/runtime-config/schema" -Token $adminToken
$securitySection = @($securitySchema.Json.data | Where-Object { $_.key -eq "Security" }) | Select-Object -First 1
$securityFieldKeys = @($securitySection.fields | ForEach-Object { $_.key })
Assert-True ($securitySchema.Status -eq 200 -and $null -ne $securitySection -and
    $securityFieldKeys -contains "Password.MinLength" -and
    $securityFieldKeys -contains "Password.RequireUppercase" -and
    $securityFieldKeys -contains "Password.RequireLowercase" -and
    $securityFieldKeys -contains "Password.RequireDigit" -and
    $securityFieldKeys -contains "Password.RequireSpecialChar" -and
    $securityFieldKeys -contains "Password.HistoryCount" -and
    $securityFieldKeys -contains "Password.ForceChangeOnFirstLogin") "security runtime config schema includes password policy fields" ("content=$($securitySchema.Content)")
$publicPolicy = Invoke-Api -Method GET -Path "/api/auth/password-policy"
Assert-True ($publicPolicy.Status -eq 200 -and $publicPolicy.Json.data.minLength -ge 8 -and $publicPolicy.Json.data.requireUppercase -eq $true -and $publicPolicy.Json.data.historyCount -ge 1 -and $publicPolicy.Json.data.forceChangeOnFirstLogin -eq $true) "public password policy endpoint returns active policy" ("content=$($publicPolicy.Content)")

$weakAccount = "weak_policy_$suffix"
$weakCreate = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = $weakAccount; password = "123456"; name = "Weak Policy User"; gender = 0; status = 1
    orgId = [long]$hqOrgId; roleIds = @(); positionIds = @()
}
Assert-True ($weakCreate.Status -eq 400 -and $weakCreate.Json.message -match "密码不符合安全策略") "reject weak password on user create" ("status=$($weakCreate.Status) message=$($weakCreate.Json.message)")

$policyAccount = "policy_user_$suffix"
$policyPass1 = "Policy@123456"
$policyPass2 = "Policy@654321"
$policyPass3 = "Policy@987654"
$policyCreate = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = $policyAccount; password = $policyPass1; name = "Policy Smoke User"; gender = 0; status = 1
    orgId = [long]$hqOrgId; roleIds = @(); positionIds = @()
}
$policyUserId = [long]$policyCreate.Json.data
Assert-True ($policyCreate.Status -eq 200 -and $policyUserId -gt 0) "create strong password user" ("status=$($policyCreate.Status) content=$($policyCreate.Content)")
$policyLogin1 = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = $policyAccount; password = $policyPass1 }
Assert-True ($policyLogin1.Status -eq 200 -and $policyLogin1.Json.data.passwordExpired -eq $true) "new user first login requires password change" ("status=$($policyLogin1.Status) content=$($policyLogin1.Content)")
$policyToken1 = $policyLogin1.Json.data.accessToken

$weakChange = Invoke-Api -Method POST -Path "/api/auth/change-password" -Token $policyToken1 -Body @{ oldPassword = $policyPass1; newPassword = "123456" }
Assert-True ($weakChange.Status -eq 400 -and $weakChange.Json.message -match "密码不符合安全策略") "reject weak password on change password" ("status=$($weakChange.Status) message=$($weakChange.Json.message)")
$goodPolicyChange = Invoke-Api -Method POST -Path "/api/auth/change-password" -Token $policyToken1 -Body @{ oldPassword = $policyPass1; newPassword = $policyPass2 }
Assert-True ($goodPolicyChange.Status -eq 200) "change password satisfies policy" ("status=$($goodPolicyChange.Status) content=$($goodPolicyChange.Content)")
$policyLogin2 = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = $policyAccount; password = $policyPass2 }
Assert-True ($policyLogin2.Status -eq 200 -and $policyLogin2.Json.data.passwordExpired -eq $false) "changed password clears forced change flag" ("status=$($policyLogin2.Status) content=$($policyLogin2.Content)")
$policyToken2 = $policyLogin2.Json.data.accessToken
$reuseOldChange = Invoke-Api -Method POST -Path "/api/auth/change-password" -Token $policyToken2 -Body @{ oldPassword = $policyPass2; newPassword = $policyPass1 }
Assert-True ($reuseOldChange.Status -eq 400 -and $reuseOldChange.Json.message -match "最近 5 次") "reject reused historical password" ("status=$($reuseOldChange.Status) message=$($reuseOldChange.Json.message)")
$secondGoodChange = Invoke-Api -Method POST -Path "/api/auth/change-password" -Token $policyToken2 -Body @{ oldPassword = $policyPass2; newPassword = $policyPass3 }
Assert-True ($secondGoodChange.Status -eq 200) "change password to new non historical password" ("status=$($secondGoodChange.Status) content=$($secondGoodChange.Content)")
$resetSame = Invoke-Api -Method POST -Path "/api/system/users/$policyUserId/reset-password" -Token $adminToken -Body @{ newPassword = $policyPass3 }
Assert-True ($resetSame.Status -eq 400 -and $resetSame.Json.message -match "最近 5 次") "reject reset password equal to recent password" ("status=$($resetSame.Status) message=$($resetSame.Json.message)")
$resetNew = Invoke-Api -Method POST -Path "/api/system/users/$policyUserId/reset-password" -Token $adminToken -Body @{ newPassword = "Reset@123456" }
Assert-True ($resetNew.Status -eq 200) "reset password satisfies policy" ("status=$($resetNew.Status) content=$($resetNew.Content)")
$policyLoginReset = Invoke-Api -Method POST -Path "/api/auth/login" -Body @{ account = $policyAccount; password = "Reset@123456" }
Assert-True ($policyLoginReset.Status -eq 200 -and $policyLoginReset.Json.data.passwordExpired -eq $true) "reset password requires change on next login" ("status=$($policyLoginReset.Status) content=$($policyLoginReset.Content)")

$policySave = Invoke-Api -Method PUT -Path "/api/system/runtime-config/Security" -Token $adminToken -Body @{ values = @{ "Password.MinLength" = "12" } }
Assert-True ($policySave.Status -eq 200) "save runtime password min length" ("status=$($policySave.Status) content=$($policySave.Content)")
$publicPolicyAfter = Invoke-Api -Method GET -Path "/api/auth/password-policy"
Assert-True ($publicPolicyAfter.Status -eq 200 -and $publicPolicyAfter.Json.data.minLength -eq 12) "runtime password policy takes effect immediately" ("content=$($publicPolicyAfter.Content)")
$shortPolicyCreate = Invoke-Api -Method POST -Path "/api/system/users" -Token $adminToken -Body @{
    account = "short_policy_$suffix"; password = "Short@1234"; name = "Short Policy User"; gender = 0; status = 1
    orgId = [long]$hqOrgId; roleIds = @(); positionIds = @()
}
Assert-True ($shortPolicyCreate.Status -eq 400 -and $shortPolicyCreate.Json.message -match "长度不能少于 12 位") "reject password shorter than runtime min length" ("status=$($shortPolicyCreate.Status) message=$($shortPolicyCreate.Json.message)")
$policyReset = Invoke-Api -Method POST -Path "/api/system/runtime-config/Security/reset" -Token $adminToken
Assert-True ($policyReset.Status -eq 200) "reset runtime security policy" ("status=$($policyReset.Status) content=$($policyReset.Content)")
$publicPolicyRestored = Invoke-Api -Method GET -Path "/api/auth/password-policy"
Assert-True ($publicPolicyRestored.Status -eq 200 -and $publicPolicyRestored.Json.data.minLength -eq 8) "reset password policy restores deployment default" ("content=$($publicPolicyRestored.Content)")
if ($policyUserId -gt 0) {
    $deletePolicyUser = Invoke-Api -Method DELETE -Path "/api/system/users/$policyUserId" -Token $adminToken
    Assert-True ($deletePolicyUser.Status -eq 200) "cleanup policy user" ("status=$($deletePolicyUser.Status)")
}

if ($dangerFilePath) {
    Remove-Item $dangerFilePath -Force -ErrorAction SilentlyContinue
}
if ($importXlsxPath) {
    Remove-Item $importXlsxPath -Force -ErrorAction SilentlyContinue
}
if ($importTxtPath) {
    Remove-Item $importTxtPath -Force -ErrorAction SilentlyContinue
}
if ($scopeUserAId) {
    $deleteScopeUserA = Invoke-Api -Method DELETE -Path "/api/system/users/$scopeUserAId" -Token $adminToken
    Assert-True ($deleteScopeUserA.Status -eq 200) "cleanup scope user A"
}
if ($scopeUserBId) {
    $deleteScopeUserB = Invoke-Api -Method DELETE -Path "/api/system/users/$scopeUserBId" -Token $adminToken
    Assert-True ($deleteScopeUserB.Status -eq 200) "cleanup scope user B"
}
if ($scopeUserA1Id) {
    $deleteScopeUserA1 = Invoke-Api -Method DELETE -Path "/api/system/users/$scopeUserA1Id" -Token $adminToken
    Assert-True ($deleteScopeUserA1.Status -eq 200) "cleanup scope user A1"
}
if ($scopeRoleId) {
    $deleteScopeRole = Invoke-Api -Method DELETE -Path "/api/system/roles/$scopeRoleId" -Token $adminToken
    Assert-True ($deleteScopeRole.Status -eq 200) "cleanup scope role"
}
if ($scopeOrgA1Id) {
    $deleteScopeOrgA1 = Invoke-Api -Method DELETE -Path "/api/system/orgs/$scopeOrgA1Id" -Token $adminToken
    Assert-True ($deleteScopeOrgA1.Status -eq 200) "cleanup scope org A1"
}
if ($scopeOrgAId) {
    $deleteScopeOrgA = Invoke-Api -Method DELETE -Path "/api/system/orgs/$scopeOrgAId" -Token $adminToken
    Assert-True ($deleteScopeOrgA.Status -eq 200) "cleanup scope org A"
}
if ($scopeOrgBId) {
    $deleteScopeOrgB = Invoke-Api -Method DELETE -Path "/api/system/orgs/$scopeOrgBId" -Token $adminToken
    Assert-True ($deleteScopeOrgB.Status -eq 200) "cleanup scope org B"
}

if ($script:Failed -gt 0) {
    Write-Host "Smoke test failed: $($script:Failed) failure(s)" -ForegroundColor Red
    exit 1
}

Write-Host "Smoke test passed." -ForegroundColor Green
exit 0
