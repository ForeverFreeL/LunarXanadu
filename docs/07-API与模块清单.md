# 07 API 与模块清单

## 1. 通用约定

- Base URL：`/api`
- 认证方式：`Authorization: Bearer <accessToken>`
- 请求/响应：`application/json`
- 统一响应：`ApiResult<T>`
- 分页响应：`ApiResult<PageResult<T>>`
- 权限码在接口表中“权限”列标注；未标注表示仅需登录。

### 1.1 分页请求参数

| 参数 | 类型 | 默认值 | 说明 |
| --- | --- | --- | --- |
| pageIndex | int | 1 | 页码，从 1 开始 |
| pageSize | int | 20 | 每页条数，最大 200 |
| keyword | string | - | 关键字 |

### 1.2 分页响应

```json
{
  "code": 200,
  "message": "操作成功",
  "data": {
    "items": [],
    "total": 0,
    "pageIndex": 1,
    "pageSize": 20
  },
  "traceId": "...",
  "timestamp": 1767000000000
}
```

## 2. 认证模块 `/api/auth`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/captcha` | 匿名（限流） | 获取图形验证码开关、captchaId、SVG 图片 |
| POST | `/login` | 匿名（限流） | 账号密码登录，验证码开启时需携带 captchaId/captchaCode；无需传租户，后端按账号+密码跨租户解析所属租户，响应返回 `tenantId`/`tenantName` |
| POST | `/refresh` | 匿名 | 使用 Refresh Token 刷新 |
| POST | `/heartbeat` | 登录 | 在线心跳：JWT 会话校验通过后节流刷新 `LastActiveTime`（供前端布局每分钟调用，用于区分当前在线与离线） |
| POST | `/logout` | 登录 | 退出登录，撤销当前用户全部 Refresh Token 与在线会话（Access Token 立即失效） |
| POST | `/change-password` | 登录 | 修改当前用户密码，成功后撤销全部 Refresh Token 与在线会话 |
| GET | `/profile` | 登录 | 当前用户信息、角色、权限码 |
| GET | `/menus` | 登录 | 当前用户菜单树（动态路由） |

### 2.1 登录请求

```json
{
  "account": "admin",
  "password": "Admin@123456",
  "captchaId": "可选，验证码开启时必填",
  "captchaCode": "可选，验证码开启时必填"
}
```

说明：

- 登录请求无需传租户：账号本身已绑定租户，后端在共享主库与各独立库中按账号查找候选并校验密码定位唯一租户；同一账号可跨租户重名，但账号+密码组合必须全租户唯一，命中多个租户时返回 409 业务错误。
- 显式 `X-Tenant-Id` 请求头仅作兼容与独立库刷新令牌/验证码等匿名白名单接口使用；普通已登录用户携带该头会被忽略，仅平台超级管理员可用其切换租户上下文。
- 登录失败次数达到 `Security:Login:MaxFailedAttempts`（默认 5 次）后锁定账号 `LockoutMinutes`（默认 15 分钟），返回 HTTP 423。
- 登录接口按 IP 固定窗口限流（默认 20 次 / 60 秒，可通过 `Security:RateLimit` 配置），超限返回 HTTP 429。
- 账号与密码仅校验必填非空，不做格式、长度与复杂度限制：登录、用户自行修改密码（`/api/auth/change-password`）、用户管理中的新增用户与管理员重置密码规则一致；`Security:Password` 仅保留 `ExpireDays` 用于密码过期判定，不再限制密码长度与字符组成，所有密码仍使用哈希存储并执行账号+密码组合全租户唯一校验。
- 图形验证码通过系统配置 `system.login.captcha.enabled` 开关控制，默认关闭。

### 2.2 登录响应

```json
{
  "accessToken": "...",
  "refreshToken": "...",
  "expiresIn": 7200,
  "tokenType": "Bearer",
  "tenantId": 1,
  "tenantName": "平台默认租户",
  "passwordExpired": false
}
```

### 2.3 个人信息响应

```json
{
  "id": 1,
  "account": "admin",
  "name": "超级管理员",
  "avatar": "",
  "email": "",
  "phone": "",
  "orgId": 1,
  "orgName": "总公司",
  "isSuperAdmin": true,
  "roles": [{ "id": 1, "code": "super_admin", "name": "超级管理员" }],
  "permissions": ["system:user:list", "..."]
}
```

### 2.4 租户品牌公开接口

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/branding`（位于 `/api/auth`） | 匿名（支持 `X-Tenant-Id` 指定租户） | 获取当前租户唯一品牌配置：品牌名称、副标题、Logo 图片或文字标记、水印开关与水印文本；未配置时返回默认品牌（LunarXanadu / 文字标记 L），供登录页与后台布局渲染 |

## 3. 用户管理 `/api/system/users`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `` | `system:user:list` | 分页列表，支持 keyword、status、orgId，按当前用户数据范围过滤 |
| GET | `/{id}` | `system:user:list` | 详情（含角色 ID 与职位 ID），越权返回 403 |
| POST | `` | `system:user:create` | 新增用户（`orgId` 必填，用户所属租户由所选机构自动确定；账号与密码仅校验必填非空，不做格式/长度/复杂度限制；支持 roleIds、positionIds，校验机构数据范围与账号+密码全租户唯一；超级管理员可通过 `X-Tenant-Id` 指定任意目标租户并提交该租户机构/角色/职位，实现跨租户创建账号） |
| PUT | `/{id}` | `system:user:update` | 修改用户（普通用户 `orgId` 必填且租户随机构保持当前租户；编辑超级管理员自身时 `orgId` 可为空并由后端清空机构绑定；支持 roleIds、positionIds，越权返回 403） |
| DELETE | `/{id}` | `system:user:delete` | 删除用户（软删除） |
| POST | `/{id}/reset-password` | `system:user:reset-password` | 重置密码（新密码仅校验必填非空，不做长度/复杂度限制；仍校验账号+密码组合全租户唯一并吊销刷新令牌） |
| PUT | `/{id}/roles` | `system:user:assign-role` | 分配角色 |
| PUT | `/{id}/status` | `system:user:update` | 启用/禁用 |
| GET | `/export` | `system:user:export` | 按当前查询条件导出用户 Excel（.xlsx，最多 5000 行） |
| POST | `/import` | `system:user:import` | 导入用户 Excel（multipart/form-data，字段名 file；仅 .xlsx、≤5MB、≤1000 行；返回成功/失败明细） |

## 4. 角色管理 `/api/system/roles`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `` | `system:role:list` | 分页列表（含所属机构 `orgId`/`orgName`） |
| GET | `/all` | 登录 | 所有启用角色（下拉框使用，含所属机构名称） |
| GET | `/{id}` | `system:role:list` | 详情（含所属机构、菜单 ID 集合与自定义数据范围机构 ID 集合） |
| POST | `` | `system:role:create` | 新增角色（`orgId` 必填，校验当前租户内有效机构；dataScope=5 时传 dataScopeOrgIds） |
| PUT | `/{id}` | `system:role:update` | 修改角色（`orgId` 必填可调整绑定机构；dataScope=5 时传 dataScopeOrgIds） |
| DELETE | `/{id}` | `system:role:delete` | 删除角色 |
| GET | `/assignable-menus` | `system:role:assign-menu` | 查询当前租户角色可分配菜单树：按当前租户套餐允许的菜单范围过滤，套餐外菜单不在可选列表中 |
| PUT | `/{id}/menus` | `system:role:assign-menu` | 分配菜单权限（服务端校验所有菜单存在且位于当前租户套餐允许范围内，提交套餐外菜单返回 400） |

数据范围取值：1 全部，2 本机构及下级，3 本机构，4 仅本人，5 自定义机构（`dataScopeOrgIds`）。

角色接口级数据范围接口：

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/api/system/roles/{id}/api-scopes` | `system:role:list` | 查询角色在受支持接口（用户列表与导出 `system:user:list`、组织机构树 `system:org:list`）上的覆盖配置，`dataScope=null` 表示继承角色基础范围 |
| PUT | `/api/system/roles/{id}/api-scopes` | `system:role:update` | 保存接口数据范围覆盖，提交项重建、未提交接口恢复继承；自定义机构范围校验机构有效，写操作记录操作日志 |

> 在线会话说明：同一用户在同一 IP 与同一 User-Agent 设备上重新登录时，新登录会自动撤销该设备旧会话并作废对应刷新令牌，在线用户列表仅保留该设备最新一条“当前在线”记录；V021 迁移已清理历史重复会话。

## 5. 菜单管理 `/api/system/menus`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/tree?includeButtons=true` | `system:menu:list` | 菜单树；默认包含按钮节点供角色/套餐授权；菜单管理主列表传 `includeButtons=false` 仅返回目录与页面菜单，减少菜单数据量 |
| GET | `/{id}/buttons` | `system:menu:list` | 查询指定页面菜单下内嵌的按钮权限列表（按 Sort、Id 排序），供菜单编辑弹窗回显 |
| GET | `/{id}` | `system:menu:list` | 详情（含 `dataBindings` 主表/表体数据绑定列表） |
| POST | `` | `system:menu:create` | 新增目录/页面菜单；页面类型可携带 `buttons` 数组在同一事务内创建页面及内嵌按钮权限，携带 `dataBindings` 绑定一张主表与多张表体（含关联字段），并可携带 `codeTable/codeField/codeFields/codeRule` 配置编码规则；页面选项包含 `visible`/`keepAlive`/`isExternal`/`softDelete`（是否软删除，默认 false）；旧 `dataSourceType/dataSourceName` 仍兼容为单主表 |
| PUT | `/{id}` | `system:menu:update` | 修改菜单；保存页面选项 `visible`/`keepAlive`/`isExternal`/`softDelete`；页面类型可携带 `buttons` 数组按按钮 Id 同步新增/修改/删除，携带 `dataBindings` 全量同步主表/表体绑定（null 时兼容旧字段并保留未变更绑定），并保存编码规则配置；编码规则修改不会改变业务数据已有编码 |
| DELETE | `/{id}` | `system:menu:delete` | 删除菜单（存在下级目录/页面禁止）；页面内嵌按钮随页面级联软删除并清理角色菜单授权 |
| GET | `/code-rule/tables` | `system:menu:list` | 查询编码规则可选数据表清单（表名、字段数、实体名建议），供菜单编辑弹窗选择绑定数据表 |
| GET | `/code-rule/columns/{tableName}` | `system:menu:list` | 查询指定数据表字段元数据，供选择目标编码字段与规则参与字段 |
| GET | `/code-rule/config?tableName=&fieldName=` | 登录 | 查询数据表与目标字段是否配置编码规则及规则模板，供角色等业务表单判断编码字段是否禁用输入并由后端自动生成 |
| POST | `/code-rule/preview` | `system:menu:list` | 按数据表、规则模板与示例字段值预览编码示例并校验占位符合法性，不占用真实流水号 |
| POST | `/{id}/code-rule/generate` | 登录 | 按菜单配置编码规则生成业务数据编码：新增时生成并递增每日流水号，`isEdit=true` 时原样返回 `currentCode` 不重新生成 |
| GET | `/data-sources?type=table|view` | `system:menu:list` | 查询菜单数据绑定可选的数据表或数据库视图清单（名称、类型、字段数），供菜单管理“数据绑定”标签选择 |
| GET | `/data-sources/fields?type=&name=` | `system:menu:list` | 查询指定数据表或数据库视图的字段元数据（字段名、类型、主键、可空、注释），供菜单绑定字段预览与打印模板字段面板 |

> 菜单页面选项：菜单树、详情与前端动态路由均返回 `visible`/`keepAlive`/`isExternal`/`softDelete` 字段；其中 `softDelete` 对应菜单管理编辑弹窗“页面选项”的“软删除”开关（默认 false），用于标记该页面业务数据删除时是否采用标记删除并保留历史记录，前端路由 `meta.softDelete` 同步透传。

## 6. 机构管理 `/api/system/orgs`

机构租户绑定说明：根机构创建时必须选择所属租户（普通管理员仅当前租户，超级管理员通过 `X-Tenant-Id` 切换到目标租户后指定）；子机构默认继承上级机构 `tenantId` 且不可修改；机构编辑不能修改所属租户；用户创建/编辑必须选择当前租户下的机构，用户所属租户由所选机构 `tenantId` 自动确定。超级管理员在机构管理页通过 `GET /api/system/orgs/tree?allTenants=true` 一次查看全部租户机构（含独立库租户），跨租户编辑/删除机构需在请求头携带目标租户 `X-Tenant-Id`。

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/tree` | `system:org:list` | 机构树（返回租户绑定字段 `tenantId`/`tenantName`/`rowKey=tenantId:id`）；超级管理员传 `allTenants=true` 时合并返回全部租户机构（共享库 + 独立库，按租户分组建树），普通用户仅返回当前租户且经数据范围过滤的机构 |
| GET | `/{id}` | `system:org:list` | 详情 |
| POST | `` | `system:org:create` | 新增机构：根机构 `parentId=0` 必须提交 `tenantId`（超级管理员可指定目标租户，普通管理员只能当前租户）；子机构强制继承父机构租户且不可修改，不同租户可使用相同机构编码 |
| PUT | `/{id}` | `system:org:update` | 修改机构：所属租户创建后不可修改；根机构需回传 `tenantId`，子机构新父机构必须属于同一租户 |
| DELETE | `/{id}` | `system:org:delete` | 删除（有子机构或用户禁止） |

### 6.1 职位管理 `/api/system/positions`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `` | `system:position:list` | 职位分页，支持 keyword、status |
| GET | `/all` | 登录 | 所有启用职位（用户表单下拉使用） |
| GET | `/{id}` | `system:position:list` | 详情 |
| POST | `` | `system:position:create` | 新增职位 |
| PUT | `/{id}` | `system:position:update` | 修改职位 |
| DELETE | `/{id}` | `system:position:delete` | 删除（已分配给用户禁止） |

## 7. 字典管理 `/api/system/dicts`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/types` | `system:dict:list` | 字典类型分页 |
| GET | `/types/all` | 登录 | 所有启用字典类型 |
| GET | `/types/{id}` | `system:dict:list` | 类型详情 |
| POST | `/types` | `system:dict:create` | 新增类型 |
| PUT | `/types/{id}` | `system:dict:update` | 修改类型 |
| DELETE | `/types/{id}` | `system:dict:delete` | 删除类型及数据 |
| GET | `/data?typeCode=` | `system:dict:list` 或登录 | 按类型编码查询数据 |
| GET | `/data/{id}` | `system:dict:list` | 数据详情 |
| POST | `/data` | `system:dict:create` | 新增数据 |
| PUT | `/data/{id}` | `system:dict:update` | 修改数据 |
| DELETE | `/data/{id}` | `system:dict:delete` | 删除数据 |

说明：`GET /api/system/dicts/data?typeCode=xxx` 允许登录用户访问，用于业务页面读取字典；其他管理接口需要 `system:dict:*` 权限。前端公共下拉统一通过 `src/composables/useDictOptions.js` 按 `typeCode` 加载启用字典项，支持数字/布尔值转换、兜底选项、同编码请求缓存与字典修改后的缓存失效刷新，覆盖启停状态、性别、菜单类型、数据范围、公告类型/状态、任务状态、审批状态、支付渠道/状态、日志结果、消息阅读状态等公共枚举。

## 8. 系统配置 `/api/system/configs`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `` | `system:config:list` | 分页列表 |
| GET | `/{id}` | `system:config:list` | 详情 |
| POST | `` | `system:config:create` | 新增 |
| PUT | `/{id}` | `system:config:update` | 修改 |
| DELETE | `/{id}` | `system:config:delete` | 删除（内置配置禁止） |

### 8.1 文件管理 `/api/system/files`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `` | `system:file:list` | 文件分页列表，支持 keyword（同时匹配 `originalName` 与所在目录 `relativePath`）、extension、`directoryPath` 目录层级筛选（返回该目录及其全部子目录下的文件），以及 `bizType`/`bizId` 按业务对象精确筛选关联附件（指定业务对象时先校验来源对象访问权限，无权返回 403） |
| GET | `/directories` | `system:file:list` | 文件目录树总览：按未删除文件的 `relativePath` 拆分聚合多级目录，返回全部文件总数与顶级目录节点（每个节点包含目录名、完整路径、父路径、直属文件数、累计文件数及排序后的 children 子目录） |
| POST | `/upload` | `system:file:upload` | 上传文件（multipart/form-data，字段名 file；可选 `bizType`/`bizId` 挂接业务对象并校验访问权限，可选 `relativePath` 保存文件夹上传的父级目录相对路径） |
| GET | `/{id}/download` | `system:file:list` | 下载/预览原始文件内容（前端预览经此接口获取 Blob 后渲染图片/PDF/Markdown/CSV/文本）；已关联业务对象时复核来源对象访问权限，越权返回 403 |
| GET | `/{id}/preview` | `system:file:list` | 结构化在线预览：服务端解析 doc/docx/xls/xlsx 返回文档 HTML、旧版 doc 文本或工作表二维数据，解析 zip/rar 返回压缩包内部目录条目列表；同样复核业务关联访问权限 |
| DELETE | `/{id}` | `system:file:delete` | 删除文件并移除物理文件；已关联业务对象时复核来源对象访问权限，越权返回 403 |

上传限制通过 `FileStorage` 配置：默认最大 10MB，扩展名白名单包括图片（jpg/jpeg/png/gif/webp）、PDF、Office 文档（doc/docx/xls/xlsx）、文本/CSV/Markdown（`.md` 统一以 `text/markdown; charset=utf-8` 保存）和压缩包（zip/rar）；禁止可执行文件等危险类型。存储通过 `IFileStorageProvider` 抽象，`FileStorage:Provider=Local` 使用本地磁盘，`Provider=Minio` 使用 MinIO / S3 兼容对象存储。V031 起文件元数据带 `bizType`/`bizId` 多态业务关联字段，上传时两者须同时提供并校验当前用户对来源业务对象的访问权限；V036 起支持 browser 文件夹上传，保留父级目录 `relativePath` 供列表展示与检索，不参与存储路径拼接。

文件管理页支持单文件上传与“上传文件夹”：文件夹上传按前端白名单过滤不支持的类型、逐文件提交并汇总成功/跳过/失败数量；左侧新增多级文件目录树，按 `relativePath` 逐级缩进展示目录层级与累计文件数，点击目录节点后文件列表按该目录及全部子目录筛选，点击“全部文件”或关闭当前目录标签恢复全部文件，上传/删除/重置后目录树与计数同步刷新。点击任意已上传文件名均可打开在线预览弹窗：图片直接展示、PDF 内嵌查看、Markdown 安全渲染（原文先 HTML 转义，仅允许安全链接协议，禁用脚本注入）、CSV 表格预览、文本/旧版 doc 文本展示、docx 输出保留标题/段落/列表/表格的安全 HTML、xls/xlsx 按工作表只读表格展示、zip/rar 展示压缩包条目清单（名称/类型/大小）；预览解析带行列/条目/文本长度上限并标记截断，解析失败提供可读提示且仍可下载文件。

### 8.2 业务对象关联 `/api/system/biz-associations`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/{bizType}/{bizId}` | 登录（由 `IBizObjectResolver` 解析器校验来源业务对象访问权限） | 按 `biz_type + biz_id` 聚合查询业务对象摘要及其关联审批实例、附件、支付订单、站内消息与打印记录；支持 `form_data`、`pay_order`、`approval_instance`、`notice`，来源不存在返回 404，越权返回 403 |

该接口不依赖统一单据主表，而是按多态关联字段跨模块查找：审批实例、文件、支付订单、消息与打印记录只需写入对应的 `biz_type`/`biz_id` 即可被业务对象详情页一次性聚合展示；响应包含来源对象的 `creatorId`/`creatorOrgId` 创建人快照与 `approvals`/`files`/`payOrders`/`messages`/`prints` 列表（各类关联最多返回最近 100 条，非超级管理员仅返回本人接收或发送的关联消息）。业务对象类型通过 `IBizObjectResolver` 解析器扩展注册，新增模块实现接口并自动扫描即可接入；表单/支付解析器在数据范围之外，还允许该业务对象关联审批实例的申请人或审批任务处理人读取来源单据摘要。

### 8.3 租户品牌配置 `/api/system/branding`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `` | `system:config:list` | 获取当前租户唯一品牌配置（不存在时自动创建默认品牌记录） |
| PUT | `` | `system:config:update` | 保存当前租户品牌配置（每个租户只维护一条记录，重复保存覆盖）：品牌名称必填，副标题可选；Logo 支持 data:image 常见格式 Base64（≤512KB）、http(s) 地址或以 `/` 开头的站内路径；并保存水印开关与水印文本 |

原先分散在系统配置表的 `system.name`、`system.watermark.enabled`、`system.watermark.text` 已由 V035 迁移合并为租户品牌配置并软删除旧配置行，个人资料水印字段与文本/CSV 文件下载水印统一读取当前租户品牌配置。

## 9. 日志管理 `/api/system/logs`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/login` | `system:log:login` | 登录日志分页 |
| DELETE | `/login` | `system:log:clear` | 清空登录日志 |
| GET | `/operation` | `system:log:operation` | 操作日志分页 |
| DELETE | `/operation` | `system:log:clear` | 清空操作日志 |
| POST | `/archive` | `system:log:archive` | 按日志类型与天数归档为 JSON 文件并从数据库删除，返回归档记录 |
| GET | `/archives` | `system:log:archive` | 归档记录分页，支持 `logType`、`keyword` 筛选 |
| GET | `/archives/{id}/download` | `system:log:archive` | 下载归档 JSON 文件（路径越界校验） |

## 10. 首页 `/api/dashboard`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/summary` | `dashboard:view` | 统计卡片（含 positionCount）与最近登录日志 |

## 11. 系统

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/health` | 匿名 | 健康检查 |

## 12. 代码生成器 `/api/codegen`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/tables` | `system:codegen:list` | 查询当前数据库的数据表列表（表名、列数、实体名建议） |
| GET | `/tables/{tableName}/columns` | `system:codegen:list` | 查询指定表的字段元数据；表不存在返回 404 |
| GET | `/history` | `system:codegen:list` | 查询代码生成历史记录 |
| POST | `/generate` | `system:codegen:generate` | 按配置生成实体、DTO、服务、控制器、前端 API、前端页面和菜单 SQL，并记录历史 |

生成配置字段：`tableName`、`entityName`（PascalCase）、`moduleName`（小写/下划线）、`menuName`、`parentMenuId`（可选）。响应返回 `entityName`、`files`（路径、语言、内容）、`menuSql`、`historyId`、`filesWritten`、`outputRoot`、`menuId`、`menuCreated`；`CodeGen:WriteFiles=true` 时同时按真实项目源码路径写入 `CodeGen:OutputPath` 指定项目根目录（默认 `../../..` 相对后端项目目录指向仓库根目录，带路径越界校验），生成文件分别落在 Core 实体/DTO、Application 服务、Api 控制器、前端 API/Vue 页面与 Api/Data/generated-sql，并在同一事务中自动化创建或更新页面菜单、新增/编辑/删除按钮权限并授权给 `super_admin` 角色。

## 13. 平台工具 `/api/system/platform`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/id?count=N` | `system:platform:id` | 生成 N 个雪花 ID（1-100），返回字符串数组与 workerId/datacenterId，避免 JS 精度丢失 |
| POST | `/remote-http/test` | `system:platform:remote-http` | 测试远程 HttpClient 封装，请求体 `{ path, method, body? }`；仅允许相对路径且 Host 命中 `RemoteHttp:AllowedHosts` 白名单 |

## 14. 公告管理 `/api/system/notices`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `` | `system:notice:list` | 公告分页，支持 `keyword`、`type`、`status` 筛选，置顶优先；应用 `system:notice:list` 行级数据权限（按创建人/创建机构快照过滤） |
| GET | `/{id}` | `system:notice:list` | 公告详情（越权返回 403） |
| POST | `` | `system:notice:create` | 新增公告（草稿；写入创建人快照） |
| PUT | `/{id}` | `system:notice:update` | 编辑公告；已发布公告需先关闭（校验数据权限） |
| DELETE | `/{id}` | `system:notice:delete` | 软删除公告（校验数据权限） |
| POST | `/{id}/publish` | `system:notice:publish` | 发布公告：状态改为已发布，写入发布人/时间，向所有启用用户写入未读站内消息（`biz_type=notice`、`biz_id=公告主键`）并推送 `NoticePublished` 事件（校验数据权限） |
| POST | `/{id}/close` | `system:notice:publish` | 关闭已发布公告（状态改为已关闭；校验数据权限） |

## 15. 站内消息 `/api/system/messages`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/my` | 登录 | 我的消息分页，支持 `keyword`、`isRead`、`type` 以及 `bizType`/`bizId` 业务关联筛选；消息 DTO 含 `bizType`/`bizId` |
| GET | `/unread-count` | 登录 | 当前用户未读消息数 |
| POST | `/{id}/read` | 登录 | 标记单条消息已读（仅本人消息，重复标记幂等） |
| POST | `/read-all` | 登录 | 当前用户全部未读消息标记已读，返回更新条数 |
| DELETE | `/{id}` | 登录 | 删除我的消息（仅本人消息） |
| GET | `/receivers` | `system:message:send` | 查询可接收消息的启用用户（最多 50 条，支持 `keyword`） |
| POST | `/send` | `system:message:send` | 发送定向站内消息，接收用户最多 200 个，逐个推送 `MessageCreated` 事件；可选 `bizType`/`bizId` 关联业务对象并校验发送人对来源对象的访问权限 |
| POST | `/{id}/resend` | `system:message:send` | 重新发送本人历史消息：复制原消息内容、类型与业务关联（`bizType`/`bizId`）生成新的未读消息（`sourceType=resend`、`sourceId=原消息ID`），校验原接收用户启用状态与敏感词，并重新推送 `MessageCreated` 与 `MessageSentEvent`；前端点击需经二次确认 |

## 16. 在线用户 `/api/system/online`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `` | `monitor:online:list` | 会话分页，支持 `keyword` 匹配账号/姓名/IP/User-Agent；`status` 支持 `1` 当前在线（默认，未过期且最近活跃时间在 `Security:Online:IdleMinutes` 窗口内）、`0` 离线（会话过期或超过活跃窗口无心跳）、`-1` 全部；返回每条会话实时 `status` |
| DELETE | `/{sessionId}` | `monitor:online:force-logout` | 强制下线指定会话：写入撤销标记、撤销 Refresh Token、删除会话并推送 `ForceLogout` 事件 |
| GET | `/blacklist?keyword=` | `monitor:online:list` | 查询登录 IP 黑名单（支持按 IP/原因/操作人筛选，最多 500 条） |
| POST | `/blacklist` | `monitor:online:blacklist` | 拉黑指定 IP（`ip` 必填、`reason` 可选）：校验 IP 格式且禁止拉黑当前操作终端 IP，写入黑名单并立即强制下线该 IP 全部在线会话 |
| DELETE | `/blacklist?ip=` | `monitor:online:blacklist` | 取消拉黑指定 IP，物理删除黑名单记录后允许重新登录；记录不存在返回 404 |

## 17. 实时通知 Hub `/hubs/notifications`

- 基于 ASP.NET Core SignalR，要求登录（JWT）。WebSocket 握手支持查询参数 `access_token`，也支持 `Authorization: Bearer`。
- 服务端通过 `IUserIdProvider` 使用 JWT `sub` 声明映射用户；连接建立后加入 `session:{sid}` 分组，用于按会话推送强制下线。
- 鉴权阶段（`OnTokenValidated`）校验会话：JWT `sid` 对应的在线会话必须存在、未过期且未被撤销，否则返回 401。
- 服务端推送事件：

| 事件 | 目标 | 负载 |
| --- | --- | --- |
| `NoticePublished` | 所有连接 | `{ noticeId, title, type, content, isPinned, publishTime }` |
| `MessageCreated` | 指定接收用户 | `{ title, content, type, senderName, createTime }` |
| `ForceLogout` | 指定会话分组 | `{ reason }` |

## 18. 定时任务 `/api/system/jobs`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `` | `system:job:list` | 任务分页，支持 `keyword`、`status` 筛选；应用 `system:job:list` 行级数据权限（按创建人/创建机构快照过滤） |
| GET | `/handlers` | `system:job:list` | 查询可用任务处理器元数据（内置+插件+页面自定义），含分类、风险等级、参数示例、动态表单字段定义与 `isCustom` 标记 |
| POST | `/cron/preview` | `system:job:list` | 校验 Cron 表达式并返回未来 5 次执行时间 |
| GET | `/logs` | `system:job:list` | 执行日志分页，支持 `jobId`、`status`、`keyword`；非全部数据范围时仅返回可见任务（创建人/创建机构快照范围内）的日志 |
| GET | `/{id}` | `system:job:list` | 任务详情（越权返回 403） |
| POST | `` | `system:job:create` | 新增任务；校验 Cron 与处理器，启用时计算下次执行时间 |
| PUT | `/{id}` | `system:job:update` | 编辑任务并重算下次执行时间 |
| DELETE | `/{id}` | `system:job:delete` | 软删除任务并停止调度 |
| POST | `/{id}/run` | `system:job:run` | 立即执行任务并写入执行日志，返回日志 DTO |
| POST | `/{id}/pause` | `system:job:update` | 暂停任务，清空下次执行时间 |
| POST | `/{id}/resume` | `system:job:update` | 恢复任务并重新计算下次执行时间 |

V034 起定时任务的详情、编辑、删除、启停与手动执行统一校验任务数据权限，越权返回 403；后台调度服务扫描到期任务不依赖登录用户上下文，不受数据权限过滤影响。

任务调度支持两种方式：`scheduleType=cron`（默认，5 段 Cron）与 `scheduleType=interval`（固定间隔 `intervalSeconds` 1-86400 秒）。固定间隔任务按“当前时间 + 间隔秒数”推进下次执行时间，上一轮未结束时不会并发执行也不会补跑错过的周期；调度后台服务默认每 1 秒扫描一次，可通过配置 `JobScheduler:ScanIntervalMs`（500-60000）调整。到期任务在执行前以原 `NextRunTime` 为条件原子更新下一次计划，多实例部署时只有抢占成功的实例执行本次任务。

自定义任务处理器 `/api/system/jobs/custom-handlers`（页面“处理器管理”，零代码配置任务类型）：

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `` | `system:job:list` | 查询全部未删除自定义处理器配置，支持 `keyword` 过滤 |
| GET | `/{id}` | `system:job:list` | 查询自定义处理器详情 |
| POST | `` | `system:job:create` | 新增自定义处理器：校验编码唯一、基础执行器存在、字段与 JSON 模板合法；高风险基础执行器需 `system:job:advanced` |
| PUT | `/{id}` | `system:job:update` | 编辑自定义处理器（编码不可修改），重新校验基础执行器、字段与模板 |
| DELETE | `/{id}` | `system:job:delete` | 删除自定义处理器配置（物理删除以释放编码） |

后台 `JobSchedulerHostedService` 每 5 秒扫描到期任务，串行执行并写入 `sys_job_log`，同时更新 `last_run_time`、`run_count` 与 `next_run_time`。

配置化任务处理器（定时任务与后台任务共用，前端按处理器 `fields` 元数据动态渲染参数表单）：

- `http-request`（高风险）：参数 JSON `{method,url,headers,query,body,contentType,timeoutSeconds,expectStatus}`，发送 HTTP 请求，支持 `{{secret.键名}}` 解析密钥；不自动跟随重定向、响应体最多读取 64KB；关闭 `job.security.allow-private-network` 时拒绝回环、私有、链路本地地址。
- `sql`（高风险）：参数 JSON `{sql,parameters,timeoutSeconds,allowWrite,allowDdl}`，一次只能执行一条 SQL，参数通过 `@名称` 绑定；仅 SELECT 默认可用，写语句需 `allowWrite=true` 且 `job.security.allow-sql-write=true`，DDL 需 `allowDdl=true` 且 `job.security.allow-sql-ddl=true`，禁止 ATTACH/PRAGMA 等多语句或危险语句；SQL 在任务执行时的当前租户上下文数据库上执行，后台调度默认租户 1，独立租户数据库如需定时执行需按租户扩展任务定义。
- `workflow`（高风险）：参数 JSON `{steps,stopOnError}`，最多 20 步顺序执行其他处理器（禁止嵌套 workflow），每步支持 `name`、`handler`、`payload`、`when(contains/notContains/equals)` 条件与 `continueOnError`，返回各步骤结果汇总。
- `plugin`（中风险）：参数 JSON `{code,action,payload}`，调用已加载外部插件的 `ILunarPlugin.Execute(action, payload)`；插件程序集中实现 `ITaskHandler` 且带公共无参构造函数的类型会自动注册为 `plugin-{插件编码}-{处理器名称}`，停用、升级或卸载插件时自动移除。
- `shell-command`（高风险）：参数 JSON `{executable,arguments,workingDirectory,timeoutSeconds}`，启动本机程序或脚本并收集标准输出/错误；超时终止整个进程树，输出截断展示；受系统配置 `job.security.allow-shell-command` 与 `system:job:advanced` 权限控制。
- 自定义任务处理器（`sys_job_handler`）：`code` 作为任务处理器名，配置 `baseHandler`（必须是内置或插件处理器，禁止自定义互相嵌套）、`payloadTemplate`（JSON 对象，支持 `{{字段名}}` 占位符：整值占位保留数字/布尔/对象/数组类型，字符串内嵌占位替换为字段文本；留空时直接把任务参数原样传给基础执行器）与 `fields`（字段键、显示名称、类型 `string/textarea/number/boolean/select/json`、是否必填、占位提示、下拉选项）。新建任务时按字段动态渲染表单与校验必填项，执行时渲染模板后调用基础处理器；风险等级继承基础执行器，`workflow` 步骤不允许引用自定义处理器。
- 高风险处理器使用及手动执行需要 `system:job:advanced` 权限；`workflow` 子步骤在创建、编辑、手动执行时递归校验权限；执行日志的 `requestSummary` 记录脱敏参数摘要；`send-email`、`send-email-template` 也已声明动态表单字段。

## 19. 后台任务 `/api/monitor/tasks`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `` | `monitor:task:list` | 任务分页，支持 `keyword`、`status`、`taskType` 筛选 |
| GET | `/handlers` | `monitor:task:list` | 查询可用任务处理器元数据（内置 `noop`、`cleanup-online-sessions`、`cleanup-finished-tasks`、`simulate-error`、`send-email`、`send-email-template`、`http-request`、`sql`、`workflow`、`plugin`、`shell-command`、插件动态登记处理器及页面自定义处理器），含风险等级与字段定义 |
| GET | `/{id}` | `monitor:task:list` | 任务详情 |
| POST | `` | `monitor:task:create` | 创建任务并写入内存队列；未知任务类型返回 400 |
| POST | `/{id}/cancel` | `monitor:task:cancel` | 取消排队中的任务；执行中或已结束返回 400 |
| POST | `/{id}/retry` | `monitor:task:retry` | 失败或已取消任务重新入队 |

`BackgroundTaskWorker` 启动时恢复数据库中排队中的任务，按配置 `BackgroundTask:Concurrency`（默认 2，限制 1-16）启动多个并发消费循环执行并持久化 `status`、`result`、`error`、`started_at`、`finished_at`、`retry_count`；排队中或执行中的任务均可取消，执行中任务通过进程内 `BackgroundTaskCancellationRegistry` 发送取消令牌中断处理器（如 `shell-command` 会终止进程树），写入状态 4（已取消）。

## 20. 服务监控 `/api/monitor/server`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `` | `monitor:server:view` | 返回主机名、操作系统、运行时、CPU 使用率、工作集/私有/GC 内存、线程数、运行时长与磁盘使用情况 |

## 21. 敏感词 `/api/system/sensitive-words`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `` | `system:sensitive:list` | 敏感词分页，支持 `keyword`、`status`、`category` 筛选 |
| GET | `/{id}` | `system:sensitive:list` | 敏感词详情 |
| POST | `` | `system:sensitive:create` | 新增敏感词；重复词返回 400 |
| PUT | `/{id}` | `system:sensitive:update` | 编辑敏感词 |
| DELETE | `/{id}` | `system:sensitive:delete` | 软删除敏感词 |
| POST | `/check` | `system:sensitive:check` | 检测文本是否命中敏感词，返回命中词列表与脱敏文本 |

公告新增/编辑与站内消息发送时会校验启用中的敏感词，命中时返回 400。

## 22. 小工具 `/api/tools`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| POST | `/base64/encode` | `tools:use` | Base64 编码 |
| POST | `/base64/decode` | `tools:use` | Base64 解码；非法输入返回 400 |
| POST | `/url/encode` | `tools:use` | URL 编码 |
| POST | `/url/decode` | `tools:use` | URL 解码 |
| POST | `/hash` | `tools:use` | 计算 MD5、SHA1、SHA256、SHA512 十六进制摘要 |
| POST | `/sm3` | `tools:use` | 计算国密 SM3 十六进制摘要 |
| POST | `/sm4/encrypt` | `tools:use` | 国密 SM4 加密（ECB/CBC + PKCS7，密钥/Iv 支持 16 字节文本或 32 位十六进制） |
| POST | `/sm4/decrypt` | `tools:use` | 国密 SM4 解密（输入十六进制密文），失败返回 400 |
| POST | `/sm2/keypair` | `tools:use` | 生成 SM2 密钥对（私钥 64 位、公钥 128 位十六进制） |
| POST | `/sm2/sign` | `tools:use` | SM2 签名（SM3 + 默认用户标识 1234567812345678，返回 r||s 十六进制） |
| POST | `/sm2/verify` | `tools:use` | SM2 验签，返回布尔值 |
| POST | `/sm2/encrypt` | `tools:use` | SM2 加密（C1C3C2 十六进制密文） |
| POST | `/sm2/decrypt` | `tools:use` | SM2 解密，C3 校验失败或密钥错误返回 400 |
| GET | `/uuid?count=N` | `tools:use` | 批量生成 UUID，1-100 个 |
| GET | `/snowflake?count=N` | `tools:use` | 批量生成雪花 ID，1-100 个 |

## 23. 邮件发送 `/api/system/emails`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/config` | `system:email:list` | 查询当前邮件发送模式、SMTP 主机/端口与发件人（不返回密码） |
| GET | `` | `system:email:list` | 邮件发送日志分页，支持 `keyword`、`status` 筛选 |
| GET | `/{id}` | `system:email:list` | 邮件日志详情 |
| POST | `/send` | `system:email:send` | 发送邮件；`Email:Mode=Log` 记录模拟成功，`Smtp` 通过 SMTP 发送；结果写入 `sys_email_log` 并发布 `EmailSentEvent` |
| POST | `/send-template` | `system:email:send` | 按模板编码发送邮件，渲染 `{{变量}}` 占位符并写入发送日志 |

## 24. 邮件模板 `/api/system/email-templates`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `` | `system:email-template:list` | 模板分页，支持 `keyword`、`status` 筛选 |
| GET | `/{id}` | `system:email-template:list` | 模板详情 |
| POST | `` | `system:email-template:create` | 新增模板；编码需匹配 `^[a-zA-Z0-9_-]{2,64}$` 且不可重复 |
| PUT | `/{id}` | `system:email-template:update` | 编辑模板 |
| DELETE | `/{id}` | `system:email-template:delete` | 软删除模板 |
| POST | `/preview` | `system:email-template:list` | 按变量字典渲染主题与正文 |

## 25. IP 归属地 `/api/system/ip-locations`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `` | `system:ip-location:list` | CIDR 网段分页，支持 `keyword`、`status` 筛选 |
| GET | `/{id}` | `system:ip-location:list` | 网段详情 |
| POST | `` | `system:ip-location:create` | 新增 IPv4 CIDR 网段并计算起止 IP；重复或非法 CIDR 返回 400 |
| PUT | `/{id}` | `system:ip-location:update` | 编辑网段并重算起止 IP |
| DELETE | `/{id}` | `system:ip-location:delete` | 软删除网段 |
| GET | `/lookup?ip=...` | `system:ip-location:list` | 查询 IP 归属地，优先返回范围最小（最长前缀）的匹配网段 |

在线用户接口会为会话 IP 匹配归属地并返回 `ipLocation` 字段。

## 26. 事件日志 `/api/monitor/events`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `` | `monitor:event:list` | 领域事件分页，支持 `keyword`、`eventName`、`status` 筛选 |

事件总线当前覆盖事件：`LoginSucceededEvent`、`NoticePublishedEvent`、`MessageSentEvent`、`BackgroundTaskFinishedEvent`、`JobExecutedEvent`、`EmailSentEvent`；发布时写入 `sys_domain_event` 并分发给注册的 `IEventHandler<TEvent>` 订阅者，订阅者异常不会影响主流程。

## 27. 数据备份 `/api/monitor/backups`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `` | `monitor:backup:list` | 备份记录分页，支持 `keyword` 筛选 |
| POST | `` | `monitor:backup:create` | 创建 SQLite 在线备份并写入 `Data/backups`（可通过 `Backup:OutputPath` 配置），返回备份记录 |
| GET | `/{id}/download` | `monitor:backup:list` | 下载备份文件 |
| POST | `/{id}/restore` | `monitor:backup:restore` | 使用备份文件恢复当前 SQLite 数据库 |
| DELETE | `/{id}` | `monitor:backup:delete` | 软删除备份记录并清理备份文件 |

## 28. 平台扩展 `/api/system/extensions`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET/POST/PUT/DELETE | `/tenants` | `system:tenant:list/manage` | 租户分页、新增、编辑、删除；新增租户默认使用共享库；机构是租户绑定载体（根机构必选租户、子机构继承上级租户），用户必须选择机构并由机构确定租户 |
| GET/POST/PUT/DELETE | `/packages` | `system:tenant:list/manage` | 租户套餐列表、新增、编辑、删除（被租户使用不可删） |
| GET | `/plugins` | `system:plugin:list` | 内置插件自动注册与列表查询 |
| POST | `/plugins/{id}/toggle` | `system:plugin:update` | 启用/禁用插件 |
| GET/POST/PUT/DELETE | `/integrations` | `system:integration:list/manage` | 对象存储/MQ/Elasticsearch 集成配置 CRUD，校验 JSON 与分类；同一分类启用新配置时自动停用旧配置，运行时适配器动态读取生效配置 |

## 29. 动态 API `/api/dynamic`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/catalog` | 登录 | 自动扫描应用层 `[DynamicApi]` 服务与 `[DynamicApiMethod]` 方法，并按当前用户权限过滤方法（没有可见方法的服务不返回） |
| POST | `/{service}/{methodName}` | 登录 + 方法权限码 | 反射调用标记方法，JSON 请求体按参数名绑定；方法通过 `[DynamicApiMethod(权限码)]` 声明所需权限，超级管理员放行、缺权限返回 403；业务异常转为 BusinessException |

内置真实业务动态 API：`dashboard`（`GetSummaryAsync`，需要 `dashboard:view`）、`screen`（`GetOverviewAsync`，需要 `screen:view`）；已移除仅用于演示的 `demo` 服务。

## 30. 审批流 `/api/approval`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/flows` | `approval:flow:list` | 流程定义分页（关键字、状态） |
| GET | `/flows/enabled` | `approval:instance:create` | 已启用流程列表（发起申请用） |
| GET | `/flows/{id}` | `approval:flow:list` | 流程定义详情 |
| POST | `/flows` | `approval:flow:create` | 新增流程，校验节点 JSON 与用户有效性 |
| PUT | `/flows/{id}` | `approval:flow:update` | 编辑流程 |
| DELETE | `/flows/{id}` | `approval:flow:delete` | 删除流程 |
| POST | `/instances` | `approval:instance:create` | 发起申请，创建首节点任务并发送站内消息；可选 `bizType`/`bizId` 成对提供并校验当前用户对来源业务对象的访问权限 |
| GET | `/instances/mine` | `approval:instance:list` | 我发起的申请分页（含 `bizType`/`bizId` 关联字段；产生的审批通知消息同样继承该业务关联） |
| GET | `/instances/{id}` | `approval:instance:list` | 申请详情（任务与流转记录；仅申请人、审批人或超管可查看；实例 DTO 含 `bizType`/`bizId`） |
| POST | `/instances/{id}/withdraw` | `approval:instance:create` | 撤回进行中的申请（仅申请人） |
| GET | `/tasks/mine` | `approval:approve` | 我的待办任务分页（返回所属实例关联的 `bizType`/`bizId`） |
| POST | `/tasks/{id}/handle` | `approval:approve` | 通过/驳回任务；或签任一通过推进节点，会签需全部通过，比例通过达到阈值即推进，驳回结束流程，节点完成后自动进入下一节点并通知审批人/抄送人/申请人 |
| POST | `/tasks/{id}/transfer` | `approval:approve` | 转交当前待办任务给目标用户并发送待办通知 |
| POST | `/tasks/{id}/add-sign` | `approval:approve` | 为当前节点加签一名审批人并发送待办通知 |

节点定义示例：`[{"name":"部门审批","mode":"all","approvers":[1],"cc":[2]},{"name":"比例审批","mode":"ratio","approveRatio":0.6,"approvers":[1,2],"condition":{"field":"days","operator":"gte","value":3}}]`。条件运算符支持 `eq/ne/gt/gte/lt/lte/contains/in`，不满足条件的节点自动跳过并记录 `skip`；发起申请可携带 `variablesJson` 作为条件变量；前端流程编辑采用可视化节点设计器（拖动排序、节点属性面板配置）。V031 起审批实例支持 `biz_type`/`biz_id` 多态关联来源业务单据，表单提交自动发起的审批会以表单数据作为变量并关联 `form_data`。审批自动通过、人工通过/驳回或申请人撤回后发布领域事件 `ApprovalStatusChangedEvent`（含实例、流程快照、最终状态与业务关联），供订阅方幂等推进业务状态；审批通知失败只记录告警，不影响已提交审批结果。

## 31. 在线表单 `/api/system/forms`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `` | `system:form:list` | 表单定义分页（关键字、状态） |
| GET | `/enabled` | `system:form:submit` | 已启用表单列表 |
| GET | `/{id}` | `system:form:list` | 表单定义详情 |
| POST | `` | `system:form:create` | 新增表单，校验字段定义（text/textarea/number/select/date/switch）；可选 `approvalFlowId` 绑定提交后自动发起的审批流程 |
| PUT | `/{id}` | `system:form:update` | 编辑表单（可更新或清空 `approvalFlowId` 绑定） |
| DELETE | `/{id}` | `system:form:delete` | 删除表单（已有提交数据时需改为停用） |
| POST | `/{id}/data` | `system:form:submit` | 提交表单数据，按字段定义校验必填、类型、下拉选项与日期；配置了 `approvalFlowId` 时自动发起审批（`biz_type=form_data`）并回写 `approvalInstanceId`，审批失败自动补偿删除本次提交 |
| GET | `/data` | `system:form:data` | 表单提交数据分页（按 formId、关键字筛选；应用当前用户对 `system:form:data` 的行级数据权限，返回 `approvalInstanceId`、`approvalStatus` 与中文 `approvalStatusText`） |
| PUT | `/data/{id}` | `system:form:update` | 编辑表单提交数据（按表单定义重新校验，并校验当前用户对目标数据的数据权限） |
| DELETE | `/data/{id}` | `system:form:delete` | 删除表单提交数据（软删除，并校验当前用户对目标数据的数据权限） |
| GET | `/data/export?formId=` | `system:form:data` | 导出表单提交数据为带 UTF-8 BOM 的 CSV（表头为字段名称，最多 5000 条；与列表一致应用行级数据权限） |

## 32. 微信登录与公众号校验 `/api/auth/wechat`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/config` | 匿名 | 返回微信登录启用状态、模式（Mock/Real）与 AppId 配置状态 |
| POST | `/login` | 匿名（限流） | 小程序登录：Mock 模式根据 code 生成 mock openid，Real 模式调用 `jscode2session`；自动绑定/创建本地用户并返回 JWT |
| GET | `/verify` | 匿名 | 微信公众号服务器接入校验（sha1(token,timestamp,nonce)），校验通过原样返回 `echostr`，否则 400 |

## 33. 支付 `/api/pay`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/config` | `pay:order:list` | 微信支付/支付宝渠道启用状态、模式与配置状态 |
| GET | `/orders` | `pay:order:list` | 支付订单分页（关键字、渠道、状态；应用 `pay:order:list` 行级数据权限） |
| GET | `/orders/{id}` | `pay:order:list` | 订单详情（含支付参数与 `bizType`/`bizId` 关联字段；越权返回 403） |
| POST | `/orders` | `pay:order:manage` | 创建订单：微信支付 V3 Native 下单（RSA-SHA256 签名）/ 支付宝 RSA2 `alipay.trade.precreate`；Mock 模式生成 `mockpay://` 参数；可选 `bizType`/`bizId` 关联来源业务单据并校验访问权限 |
| POST | `/orders/{id}/mock-pay` | `pay:order:manage` | Mock 模式模拟支付成功（校验订单数据权限） |
| POST | `/orders/{id}/refund` | `pay:order:manage` | 退款（微信支付 V3 退款 / 支付宝 `alipay.trade.refund`；Mock 模式直接标记已退款；校验订单数据权限） |
| POST | `/notify/wechat` | 匿名 | 微信支付回调：Real 模式校验平台签名并用 ApiV3Key AES-256-GCM 解密 resource；Mock 模式接受 `{outTradeNo, transactionId}` |
| POST | `/notify/alipay` | 匿名 | 支付宝回调：Real 模式 RSA2 验签并校验 `trade_status`；Mock 模式直接按订单号完成支付 |

## 34. 打印模板 `/api/system/print-templates`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `` | `system:print:list` | 打印模板分页 |
| GET | `/{id}` | `system:print:list` | 模板详情 |
| POST | `` | `system:print:create` | 新增模板：兼容旧版 HTML 或结构化布局（`menuId` + `layoutConfig`，校验绑定菜单数据源与字段存在） |
| PUT | `/{id}` | `system:print:update` | 编辑模板（旧版 HTML 或结构化布局） |
| DELETE | `/{id}` | `system:print:delete` | 删除模板 |
| POST | `/render` | `system:print:render` | 旧版模板按 `variables` 替换占位符并 HTML 转义；结构化模板按 `recordId` 或前 50 条查询主表数据，并按 `layoutConfig.tableBinding` 选择主表或表体作为明细表格数据源（表体按关联字段查询）生成打印 HTML；请求可选 `bizType`/`bizId` 关联业务对象，渲染前校验来源对象访问权限，成功后写入 `sys_print_record` 打印记录（format=html）；前端在 iframe 中预览并调用浏览器打印/另存为 PDF |
| POST | `/render-pdf` | `system:print:render` | 服务端渲染 PDF 并下载；同样支持可选 `bizType`/`bizId` 业务关联校验与打印记录（format=pdf） |
| GET | `/printable-menus` | `system:print:list` | 查询已绑定数据表/视图的页面菜单清单（含绑定数量），供打印模板设计器选择绑定菜单 |
| GET | `/menu-source/{menuId}` | `system:print:list` | 查询指定菜单主表与全部表体绑定的字段元数据与最多 3 条示例数据（`bindings` 分组，顶层字段保留主表兼容），供设计器字段面板与预览 |
| POST | `/design-preview` | `system:print:render` | 设计器即时预览：不保存模板，按绑定菜单与布局配置渲染结构化打印 HTML |
| GET | `/by-menu/{menuId}` | 登录 | 查询指定菜单已绑定的启用打印模板摘要列表（`id/name/code/menuId`），供业务列表 vxe 表格打印弹窗的“使用打印模板”下拉选择 |
| POST | `/render-by-menu/{menuId}` | 登录 | 按当前菜单渲染绑定打印模板并返回打印 HTML；服务端校验模板未删除、已启用且 `menuId` 与请求菜单一致，防止跨菜单或停用模板渲染 |

## 35. MQTT `/api/system/mqtt`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/status` | `system:integration:list` | MQTT 启用状态、模式、Broker、发布/订阅主题 |
| POST | `/publish` | `system:integration:manage` | 发布消息：Log 模式写入领域事件模拟发布；Real 模式通过自研 MQTT 3.1.1 客户端连接 Broker 发布并记录事件 |

配置：`Mqtt:Enabled / Mode(Log|Real) / Host / Port / ClientId / Username / Password / PublishTopic / SubscribeTopic`。Real 模式下后台 `MqttConsumerHostedService` 订阅 `SubscribeTopic` 并将消息写入 `sys_domain_event`。

## 36. 生态集成 `/api/system/k3cloud`、`/api/system/reports`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/k3cloud/status` | `system:integration:list` | 金蝶 K3Cloud 启用状态、模式与配置状态 |
| POST | `/k3cloud/test` | `system:integration:manage` | K3Cloud 登录验证（Mock 模拟成功 / Real 调用 `AuthService.ValidateUser`） |
| POST | `/k3cloud/execute` | `system:integration:manage` | 调用 K3Cloud 业务服务（`ServiceName` + `ParametersJson`；Real 模式先登录并携带会话 Cookie） |
| GET | `/reports/status` | `system:integration:list` | ReZero 报表插件状态 |
| GET | `/reports/list` | `system:integration:list` | 报表列表（Mock 内置 user_stats/login_trend/approval_overview；Real 请求配置的 ListPath） |
| POST | `/reports/render` | `system:integration:list` | 渲染报表（Mock 基于本地数据生成表格；Real 代理 RenderPath 并返回原始结果） |

## 37. 数据大屏 `/api/screen`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/overview` | `screen:view` | 用户数、角色数、在线用户、今日登录、累计登录、公告数、待处理任务数、最近 7 天登录趋势、`screen.goview.url` 配置 |

前端 `/screen` 为内置数据大屏页面（统计卡片 + ECharts 趋势图）；配置 `screen.goview.url` 后额外嵌入 GoView 大屏 iframe。

## 38. 开放平台 API Key 管理与开放接口

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/api/system/api-keys` | `system:apikey:list` | API Key 分页（关键字、状态；SecretKey 仅脱敏展示） |
| POST | `/api/system/api-keys` | `system:apikey:manage` | 创建 API Key，返回一次完整 AccessKey/SecretKey |
| PUT | `/api/system/api-keys/{id}` | `system:apikey:manage` | 编辑名称、启用/停用、过期时间、备注 |
| POST | `/api/system/api-keys/{id}/reset-secret` | `system:apikey:manage` | 重置 SecretKey，旧密钥立即失效 |
| DELETE | `/api/system/api-keys/{id}` | `system:apikey:manage` | 删除 API Key |

开放接口签名鉴权（`/api/open/*`，匿名路由由 `ApiKeyAuthMiddleware` 校验）：

- 请求头：`X-Api-Key`、`X-Timestamp`（Unix 秒，±300 秒有效）、`X-Nonce`（1-64 字符，缓存 300 秒防重放）、`X-Signature`
- 待签名串：`METHOD + "\n" + pathAndQuery + "\n" + timestamp + "\n" + nonce + "\n" + sha256Hex(body)`
- 签名算法：HMAC-SHA256（密钥为 SecretKey），输出小写十六进制；常量时间比较
- 校验通过后将租户上下文绑定为 API Key 所属租户，并更新最近使用时间

| 方法 | 路径 | 说明 |
| --- | --- | --- |
| GET | `/api/open/ping` | 连通性测试，返回 API Key 名称、租户 ID、服务器时间 |
| GET | `/api/open/summary` | 当前租户用户数、角色数、在线用户数、已发布公告数 |
| GET | `/api/open/notices` | 当前租户最新 10 条已发布公告摘要 |

## 39. 插件市场 `/api/system/plugin-market`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `` | `system:plugin:list` | 市场插件分页（关键字、分类），返回最新版本、已安装版本、是否可升级 |
| GET | `/{code}/versions` | `system:plugin:list` | 插件版本历史（当前版本/历史版本、变更说明） |
| POST | `/{code}/install` | `system:plugin:update` | 从市场安装插件（写入 `sys_plugin` 基线版本并记录版本历史） |
| POST | `/{code}/upgrade` | `system:plugin:update` | 升级插件到最新版本并记录版本历史 |
| DELETE | `/{code}` | `system:plugin:update` | 卸载市场插件（软删除，不影响内置插件） |

内置插件在 `PluginService.SyncAsync` 时自动补全当前版本记录到 `sys_plugin_version`。

## 40. 租户独立数据库管理

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| POST | `/api/system/extensions/tenants/{id}/database/init` | `system:tenant:manage` | 初始化租户独立 SQLite 数据库（迁移 + 完整种子），写入 `sys_tenant.db_path` 并切换为独立库模式 |
| DELETE | `/api/system/extensions/tenants/{id}/database` | `system:tenant:manage` | 关闭独立库配置（数据文件保留） |

账号密码登录 `/api/auth/login` 无需选择租户：后端按账号跨共享库与独立库检索候选并匹配密码，唯一确定所属租户后写入 `TenantContext` 并签发含 `tid` 的 JWT，登录响应返回 `tenantId`/`tenantName`；兼容显式 `X-Tenant-Id` 请求头。独立库刷新 Token、验证码等匿名请求仍可携带 `X-Tenant-Id`（前端使用登录返回的 `tenantId`）；登录后 JWT `tid` 声明为租户 ID，后续请求由 `SqlSugarSetup` 按租户路由到独立数据库。超级管理员切换租户后，`GET /api/auth/profile` 与 `/api/auth/menus` 会从默认主库读取超管本人账号并返回当前目标租户菜单，避免跨租户切换时报“用户不存在或已删除”。机构接口 `/api/system/orgs` 中根机构（`parentId=0`）创建必须提交 `tenantId`，子机构强制继承父机构租户且不能修改，编辑机构不能修改租户；用户接口 `/api/system/users` 中 `orgId` 必填，用户所属租户由所选机构自动确定，不能单独指定/修改租户；平台超级管理员可通过 `X-Tenant-Id` 切换到目标租户后创建该租户的根机构与用户；独立库初始化接口额外返回 `initialAdminAccount` 与 `initialAdminPassword`。默认 `TenantDatabase:RootPath` 为空时独立库文件位于内容根目录 `Data/tenants/`。

## 41. 领域事件分表状态

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/api/monitor/events/sharding` | `monitor:event:list` | 返回分表开关、策略（Monthly）、当前月分表名与已存在表列表 |

配置：`Sharding:Enabled`（默认 `true`）。未开启分表时事件写入基础表 `sys_domain_event`；开启后写入 `sys_domain_event_yyyyMM`，查询自动合并基础表与所有月分表。移动端 uni-app 工程位于仓库 `mobile/` 目录，结构校验脚本为 `scripts/check-mobile-project.cjs`（已接入全量回归）。

## 42. 扫码登录、接口脱敏与密码策略

### 42.1 扫码登录 `/api/auth/qr*`

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| POST | `/api/auth/qr` | 匿名（登录限流） | 生成二维码票据（默认 180 秒有效），返回 `ticket` 与二维码内容（`QrLogin:ConfirmBaseUrl` 配置） |
| GET | `/api/auth/qr/{ticket}/status` | 匿名 | 轮询状态：`pending` 待确认 / `confirmed` 返回 JWT（一次性消费后失效）/ `expired` 已过期 |
| POST | `/api/auth/qr/{ticket}/confirm` | 登录 | 已登录用户确认扫码登录；确认后 PC 端轮询获取 Token |

配置：`QrLogin:ConfirmBaseUrl`、`QrLogin:ExpireSeconds`。前端 `/qr-confirm?ticket=` 为确认页，登录页「扫码登录」弹窗展示二维码并自动轮询；移动端 `mobile/pages/qr-confirm` 支持票据确认。

### 42.2 脱敏与密码过期

- `Security:Masking:Enabled`（默认 `true`）：用户列表、用户 Excel 导出、短信日志列表对手机号/邮箱进行脱敏（如 `138****5678`、`m***@example.com`）；用户详情接口保持完整值用于编辑回填
- `Security:Password:ExpireDays`（默认 `0` 关闭）：新建/重置/修改密码记录 `password_changed_time`；登录返回 `passwordExpired`，前端提示并自动弹出修改密码窗口
- 租户套餐菜单授权：租户绑定启用套餐且 `menu_ids` 非空时，非平台租户的 `/api/auth/menus` 与权限码按套餐菜单集合过滤（自动包含祖先目录）；套餐/租户变更后权限缓存整体失效；平台租户（租户 1）与平台超级管理员不受套餐菜单限制
- 短信厂商模式 `Sms:Mode` 新增 `Aliyun`（阿里云 RPC HMAC-SHA1 签名）与 `Tencent`（腾讯云 TC3-HMAC-SHA256 签名）；`SendSmsRequest.TemplateParams` 传递模板参数

## 43. V5.5 扩展能力

### 43.1 LDAP / AD 登录

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/api/auth/ldap/config` | 匿名 | 返回 LDAP 登录是否启用 |
| POST | `/api/auth/ldap/login` | 匿名（登录限流） | 真实 LDAPv3 认证：服务账号绑定后搜索用户 DN，再用用户 DN + 密码二次 Bind 验证；`AutoCreateUser=true` 时首次登录自动创建本地用户并签发 JWT |

配置：`Ldap:Enabled / Host / Port / UseSsl / BaseDn / BindDn / BindPassword / UserSearchFilter / UserDnTemplate / AutoCreateUser`。前端登录页启用后展示「LDAP / AD 登录」按钮。

### 43.2 钉钉 / 企业微信通讯录

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/api/system/contacts/status` | `system:integration:list` | 钉钉/企业微信启用与凭证配置状态 |
| GET | `/api/system/contacts/dingtalk` | `system:integration:list` | 真实调用钉钉 gettoken、部门 listsub（递归）与用户列表接口 |
| GET | `/api/system/contacts/wecom` | `system:integration:list` | 真实调用企业微信 gettoken、department/list、user/list 接口 |
| POST | `/api/system/contacts/{provider}/sync` | `system:integration:manage` | 将通讯录同步为本地机构（`dd_{id}` / `wc_{id}`）与用户（`dd_{userid}` / `wc_{userid}`） |

配置节：`DingTalk`（AppKey/AppSecret/BaseUrl）、`WeCom`（CorpId/Secret/AgentId/BaseUrl）。前端页面 `/system/contacts`。

### 43.3 二维码小工具

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/api/tools/qrcode?text=&size=` | `tools:use` | QRCoder 生成 SVG 二维码，text ≤1000 字符，size 80-800 |

小工具页面新增二维码生成卡片（SVG 预览）。

### 43.4 数据库视图

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET/POST/PUT/DELETE | `/api/system/db-views` | `system:dbview:list/manage` | 视图定义分页、新增（真实 CREATE VIEW）、编辑（重建视图）、删除（DROP VIEW + 软删除） |
| POST | `/api/system/db-views/{id}/preview` | `system:dbview:execute` | 查询视图数据，最多返回 100 行并返回列名与行数据 |

SQL 校验：仅允许单条 `SELECT`/`WITH`，禁止分号、注释及 insert/update/delete/drop/alter/create/attach/pragma 等关键字；视图编码正则校验，实际名称固定 `view_{code}`。前端 `/system/db-view`。

### 43.5 APIJSON 兼容查询

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| GET | `/api/apijson/schema` | 登录 | 返回 APIJSON 白名单元数据 `{ tables: [{ name, label, columns: [{ name, label }] }] }`，其中表名与列名为白名单标识、`label` 为中文显示名称，供前端可视化查询构造器加载下拉选项 |
| POST | `/api/apijson` | 登录 | 轻量 APIJSON 查询：单对象（`{"sys_notice":{"id":1}}`）与列表（`{"[]":{"count":10,"page":0,"sys_account":{...}}}`），支持 `@column`、`@order`（字段+/-）、条件后缀 `> >= < <= ! $` |

白名单表：`sys_notice`、`sys_user`、`sys_role`、`sys_org`、`sys_dict_type`、`sys_dict_data`；列白名单限制，所有值参数化，手机号/邮箱按脱敏配置返回；表/列不在白名单返回 400。当前为受限单表查询实现，不支持多表关联、嵌套子查询与写入，每次请求只能包含一个白名单业务表对象（包含多个表对象返回 400）。小工具页面提供受限查询面板，已改为可视化查询构造器（选择查询方式、每页条数、页码、返回列、排序字段与方向、条件过滤行），仅底部展示自动生成的请求 JSON 只读预览，用户无需手写 JSON。

### 43.6 服务端 PDF

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| POST | `/api/system/print-templates/render-pdf` | `system:print:render` | 渲染打印模板并通过 PDFsharp 生成服务端 PDF；旧版模板按 A4 文本分页，结构化模板按纸张/方向/边距绘制标题、信息网格、表头重复的明细表格与页脚页码，返回 `application/pdf` |

配置：`Pdf:FontPath`（可选；为空时自动查找 Windows `simhei.ttf`/`simsun.ttf` 等中文字体）。打印模板预览弹窗新增「导出 PDF」按钮。

### 43.7 外部插件包

| 方法 | 路径 | 权限 | 说明 |
| --- | --- | --- | --- |
| POST | `/api/system/plugin-packages/install` | `system:plugin:update` | 接收 Base64 ZIP 包（`plugin.json` + DLL），校验后解压到 `Plugins:RootPath/{code}/{version}`，通过可回收 `AssemblyLoadContext` 加载 `ILunarPlugin` 实现 |
| GET | `/api/system/plugin-packages/loaded` | `system:plugin:list` | 当前已加载的插件运行时列表 |
| POST | `/{code}/invoke` | `system:plugin:list` | 调用已加载插件的 `Execute(action, payload)` |
| DELETE | `/{code}` | `system:plugin:update` | 卸载插件包：卸载 AssemblyLoadContext、软删除插件记录、清理目录 |

插件包 `plugin.json` 必填 `code`（小写字母/数字/短横线）、`name`、`version`（x.y.z）、`entryType`（实现 `LunarXanadu.Core.Abstractions.ILunarPlugin` 的类全名）、可选 `assembly`、`description`、`changelog`。压缩包校验文件类型（仅 `.dll/.json/.pdb/.deps/.xml`）、解压总大小与路径穿越；插件启停通过既有 `/api/system/extensions/plugins/{id}/toggle` 触发运行时加载/卸载。示例插件工程：`src/backend/LunarXanadu.SamplePlugin`。

## 44. 后续阶段模块

- V5：独立库多租户、分库分表、开放平台 API Key/签名、工作流可视化设计器、移动端、插件市场、性能压测与安全加固
- 真实微信/支付宝/K3Cloud/ReZero/MQTT 联调需在部署环境配置厂商凭证与网络后验证；本地默认 Mock/Log 模式可完成全流程回归
