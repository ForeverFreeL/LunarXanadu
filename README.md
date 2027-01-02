# LunarXanadu

一个自研、轻量、许可证可控的通用权限开发框架，功能规划对标 Admin.NET，采用分阶段迭代方式开发。

## 技术栈

- 后端：.NET 10 + ASP.NET Core + SqlSugar + SignalR
- 数据库：默认 SQLite（零配置），架构支持切换 MySQL / PostgreSQL / SQL Server
- 前端：Vue 3 + Ant Design Vue + Vite + JavaScript + @microsoft/signalr + Apache ECharts + vxe-table
- 认证：JWT Access Token + Refresh Token + 会话级撤销
- 授权：RBAC（用户、角色、菜单、按钮权限）
- 明确不使用：Furion、SixLabors.ImageSharp 等存在额外授权注意事项的依赖

## 目录结构

```text
D:\LunarXanadu
├─ docs\                       全量对标文档与开发规范
├─ src\backend\                .NET 10 后端
│  ├─ LunarXanadu.Core\            实体、DTO、公共模型、抽象接口
│  ├─ LunarXanadu.Application\     业务服务
│  ├─ LunarXanadu.Infrastructure\  SqlSugar、JWT、密码哈希、种子数据
│  └─ LunarXanadu.Api\             Web API、控制器、过滤器、中间件
├─ src\LunarXanadu.Frontend\    Vue 3 管理端
└─ scripts\                    验证脚本
```

## 快速开始

### 1. 启动后端

```powershell
cd D:\LunarXanadu\src\backend\LunarXanadu.Api
dotnet run
```

- 默认监听：`http://localhost:5080`
- 首次启动会执行内嵌 SQL 迁移脚本（`V001`-`V030`）创建 SQLite 数据库结构并写入种子数据，迁移历史记录在 `sys_migration_history`；生产环境 Swagger 默认关闭，可通过 `Swagger:Enabled=true` 显式开启
- 多租户登录与账号规则：机构是租户与用户的绑定载体——根机构创建时必须选择所属租户（超级管理员可选择目标租户并支持独立库路由，普通管理员只能选当前租户），子机构默认继承上级机构租户且不可修改，机构所属租户创建后不可变更；用户必须选择所属机构，用户租户由所选机构 `tenant_id` 自动确定；登录无需选择租户，后端按账号+密码跨共享库/独立库解析唯一所属租户并写入 JWT `tid` 与登录结果 `tenantId`；账号同租户内唯一、跨租户可重名，但“账号+密码”组合全租户唯一（新增/重置/修改密码均校验）；独立库租户初始化会生成专属初始管理员密码并在初始化接口返回，刷新令牌由前端携带登录返回的 `tenantId` 作为 `X-Tenant-Id` 请求头；租户独立库：`TenantDatabase:RootPath` 可配置独立库文件根目录（默认内容根目录 `Data/tenants/`）
- 默认数据库文件：`src\backend\LunarXanadu.Api\Data\lunarxanadu.db`
- 生产环境保持 `Database:UseMigrations=true`；仅开发调试可设为 `false` 回退 CodeFirst
- Swagger UI 接口文档：`http://localhost:5080/swagger`
- 健康检查：`http://localhost:5080/health`

可选配置（`appsettings.json` 或环境变量）：

- `Cache:Provider`：`Memory`（默认）或 `Redis`，Redis 连接串为 `Cache:RedisConfiguration`
- `FileStorage:Provider`：`Local`（默认）或 `Minio/S3/Oss/Cos`（S3 兼容端点）；连接参数为 `MinioEndpoint`、`MinioAccessKey`、`MinioSecretKey`、`MinioBucket`、`MinioUseSsl`
- 集成配置（对象存储 / RabbitMQ / Elasticsearch）支持在「系统管理 → 平台扩展 → 集成配置」前端页面直接维护并启用；启用后运行时动态读取数据库配置，无需重启：
  - 对象存储：Storage 配置（Local/MinIO/S3/OSS/COS S3兼容端点）
  - RabbitMQ：Host/Port/UserName/Password/VirtualHost/Exchange/Queue，领域事件实时发布
  - Elasticsearch：Url/Index/UserName/Password/ApiKey，登录/操作日志写入与 `/api/monitor/elasticsearch/search` 检索
- `RabbitMQ:*`、`Elasticsearch:*`、`FileStorage:*` 仍保留 appsettings/环境变量默认值作为未配置时的兜底
- `RemoteHttp:BaseAddress`、`RemoteHttp:AllowedHosts`：远程请求封装的基地址与 Host 白名单
- `Snowflake:WorkerId`、`Snowflake:DatacenterId`、`Snowflake:EpochUtc`：雪花 ID 参数
- `CodeGen:WriteFiles`、`CodeGen:OutputPath`：代码生成是否落盘及真实项目根目录（默认 `../../..`，相对后端项目目录指向仓库根目录；独立部署可用绝对路径覆盖）

默认管理员：

```text
账号：admin
密码：Admin@123456
```

> 生产环境必须修改默认密码、JWT 密钥和 CORS 配置。

### 2. 启动前端

需要 Node.js（建议 22.12+ / 24 LTS）。

```powershell
cd D:\LunarXanadu\src\LunarXanadu.Frontend
npm install
npm run dev
```

- 默认地址：`http://localhost:5173`
- 开发代理：`/api`、`/hubs`（WebSocket）-> `http://localhost:5080`
- 构建验证：`npm run build`

## 已实现功能（V1 + V2 全部完成，V3 实时通信、运维与集成能力已交付）

- 登录、刷新 Token、退出登录、个人资料
- 登录页 WebGL 流动丝绸渐变背景与磨砂玻璃卡片（参考 GitHub 高质量动态渐变项目 ShaderGradient 的流体网格渐变与 WebGL Fluid Simulation 的指针流体扰动，并结合 soybean-admin / vue-pure-admin / vue3-element-admin 的清爽品牌登录页布局；WebGL 片元着色器实时绘制多层噪声域扭曲色带、丝绸高光、暗角与胶片颗粒，支持鼠标涡旋/涟漪交互、亮暗主题配色切换、手机端像素预算、减弱动画静态降级与 CSS 兜底渐变；登录卡片、输入框、复选框、渐变主按钮与次级磨砂按钮统一为与流体背景相呼应的半透明玻璃风格，保持表单结构与交互逻辑不变）
- JWT 认证 + 后端按钮权限校验
- 动态菜单路由
- 图形验证码（可配置开关）
- 安全策略中心：`Security:Password` 配置密码最小长度、大小写字母/数字/特殊字符复杂度、密码历史防重复次数、有效期与首次登录/重置密码强制改密；支持运行配置中心可视化调整并热生效、公开密码策略提示接口、修改密码弹窗动态规则提示，新建/重置/修改三条链路统一执行策略校验
- 登录失败次数锁定（默认 5 次 / 15 分钟）
- 登录接口按 IP 限流
- 安全响应头（CSP、X-Frame-Options 等）
- 用户自行修改密码（成功后强制重新登录，并校验密码复杂度、历史防复用与首次登录强制改密）
- 用户管理（分页、新增、编辑、删除、重置密码、分配角色、分配职位、启用/停用、数据范围过滤、Excel 导出导入）
- 角色管理（新增、编辑、删除、分配菜单权限、角色数据范围与自定义机构）
- 职位管理（新增、编辑、删除）
- 文件管理（存储 Provider 抽象、本地/MinIO S3 兼容对象存储、单文件与文件夹上传、下载列表删除；左侧多级目录树按相对目录分级展示并可点击按目录及子目录筛选，点击文件名在线预览全部可上传类型：图片/PDF/Markdown/CSV/文本/旧版 doc 文本/docx 文档/xls·xlsx 工作表/zip·rar 压缩包目录，文件夹上传保留相对目录并可检索）
- 代码生成器（表/字段浏览、生成后端 + 前端代码与菜单 SQL、文件预览、生成历史、真实写入项目源码目录并自动创建菜单与按钮权限）
- 菜单管理（目录、菜单、按钮三级类型，树形结构；页面选项支持显示、缓存、外链与是否软删除）
- 机构管理（树形结构）
- 字典管理（字典类型、字典数据）
- 系统配置
- 登录日志、操作日志
- 首页统计（Apache ECharts 数据概览图表、vxe-table 最近登录表格）
- 前端主题设置（14 种主题色预设、菜单栏背景色与字体颜色预设/自定义、暗色模式、紧凑模式，本地持久化；左侧菜单固定不随内容滚动）
- 中英文多语言基础框架（导航、登录、用户、代码生成、主题设置等）
- 平台能力：数据库迁移脚本体系（`V001`-`V030`）、通用缓存抽象（内存/Redis）、HttpClient 远程请求封装（Host 白名单）、雪花 ID、对象映射封装
- 公告管理：草稿/编辑/发布/关闭/删除、置顶、类型与状态筛选，发布时向启用用户写入站内消息并实时推送
- 站内消息：个人消息分页、未读数、标记已读、全部已读、删除、定向发送（最多 200 人）
- SignalR 实时通知：`/hubs/notifications`，顶栏未读徽标、消息抽屉、公告与定向消息实时弹窗
- 在线用户与强制下线：在线会话列表、强制下线实时通知，会话级撤销使 Access/Refresh Token 立即失效；支持按 IP 拉黑与取消拉黑（拉黑立即撤销该 IP 全部在线会话，并在登录/刷新入口拦截该 IP）
- 定时任务：5 段 Cron 校验与预览、固定间隔秒级调度（1-86400 秒）、任务 CRUD、暂停/恢复、立即执行、执行日志与升级调度器（默认 1 秒扫描、到期计划原子抢占防多实例重复执行）；内置配置化处理器（`http-request`、`sql`、`workflow`、`plugin`、`shell-command`）与动态参数表单，支持页面“处理器管理”零代码新增自定义任务类型（基础执行器 + 字段表单 + `{{字段}}` 参数模板，模板通过结构化表单填写并只读预览生成结果）、高风险权限、安全开关、参数摘要脱敏与插件任务处理器自动注册；任务参数中的对象/步骤分别使用键值对编辑器与步骤编排器，普通用户无需手写 JSON
- 后台任务队列：持久化状态、并发消费（`BackgroundTask:Concurrency` 默认 2）、排队与执行中任务均可取消并中断运行、失败重试、启动恢复与内置处理器，共用配置化任务处理器与字段元数据
- 接口级数据权限：角色除基础数据范围外，还可在“接口权限”中按接口（用户列表与导出、组织机构树）单独覆盖数据范围；动态 API 方法支持权限码校验与目录按权限过滤
- 依赖注入约定：采用开源库 Scrutor（MIT）按程序集扫描 `LunarXanadu.Application.Services` 下的服务类，按命名后缀自动注册为自身与接口（默认 Scoped），单例通过 `[AutoService]` 标注声明；配置对象批量单例注册，新增服务无需逐行修改 Program.cs
- 服务监控：CPU、内存、磁盘、进程与运行时信息
- 敏感词管理：词库 CRUD、文本检测/脱敏，公告与站内消息内容校验拦截
- 小工具集：Base64/URL 编解码、MD5/SHA1/SHA256/SHA512、UUID 与雪花 ID、国密 SM2（密钥对/签名验签/加解密）、SM3 摘要与 SM4（ECB/CBC）加解密
- 进程内事件总线：登录、公告、消息、任务、邮件等事件持久化与订阅分发，事件日志页面可查
- 邮件发送：SMTP/Log 模拟双模式、发送记录与页面发送/查询
- 邮件模板：模板 CRUD、`{{变量}}` 占位符预览渲染与按模板发送
- IP 归属地：自研 CIDR 网段库 CRUD、IP 查询、内置私有/回环段，并在在线用户列表展示归属地
- 页面水印：系统配置开关与文本，叠加当前用户信息
- 日志归档：登录/操作日志按天归档为 JSON 文件，归档列表与下载
- 数据备份恢复：SQLite 在线备份、下载、删除与恢复
- 平台扩展：租户与套餐管理（套餐菜单授权）、租户字段级全局隔离（`tenant_id` 过滤器 + AOP 写入 + JWT `tid`），超级管理员可在顶栏选择租户并通过 `X-Tenant-Id` 切换
- V4 集成与安全：短信发送（Log/HTTP 网关模式、发送日志、前端页面）、TOTP 双因素认证（密钥生成、otpauth URI、启用/关闭、登录动态验证码校验）
- OAuth2 第三方登录（GitHub/Gitee 通用授权码流程、State 防重放、自动注册与绑定、前端回调页与登录按钮，`OAuth:Providers` 配置启用）
- 审计与异步任务增强：登录/操作日志 CSV 导出（前端按钮）；后台任务内置 `send-email` 与 `send-email-template` 邮件异步发送处理器（支持模板变量渲染）
- 机器人通知：钉钉/企业微信 Webhook（Log/Http 模式、钉钉加签、前端测试页面，`RobotNotify` 配置）、内置插件自动发现与启停、对象存储/MQ/ES 集成配置中心、动态 API 目录与调用（`/api/dynamic`）
- 菜单与按钮关联在线表单：菜单管理支持页面菜单与按钮直接选择关联在线表单，页面菜单打开后直接渲染表单填写界面，页面顶部动态按钮点击以弹窗打开对应表单；运行时接口按角色菜单授权控制访问；
- 在线表单设计器：接入 FormCreate（Ant Design Vue）可视化设计器，支持 39 个表单/布局/辅助组件、拖拽排序、大纲树、撤销重做、校验/事件/样式/联动配置、多端预览与 JSON 预览、设计 JSON 导出，填写与编辑弹窗统一由 FormCreate 渲染；
- 审批流：图形化流程设计器（基于 `@vue-flow/core`，开始/审批/条件网关/并行网关/结束节点拖拽连线、节点属性面板）、流程草稿/发布/有更新未发布状态与版本历史/回滚（`sys_approval_flow_version` 不可变快照、实例 `flow_version_no` 固定版本执行）、流程分类与可见角色范围（`sys_approval_category`）、流程固定申请变量定义与发起页固定中文控件、条件网关分支、并行网关分叉与汇聚、审批模式（单人/或签/会签/比例通过）、审批人类型（成员/角色/发起人）、驳回终止、待办提醒、节点超时处理（仅提醒/自动通过/自动驳回，后台定时扫描与手动扫描接口）、节点字段级权限（隐藏/只读，详情按节点脱敏）、抄送、审批完成回调（HTTP 与变量替换）、发起申请、待办审批（通过/驳回/意见）、转交/加签、撤回、暂停/恢复/取消/删除、催办（5 分钟冷却）、审批委托代理（`sys_approval_delegation`，有效期内自动改派代理并记录委托来源）、流转记录与站内消息通知、审批评论与附件（`sys_approval_comment`）、审批人解析扩展（部门主管/发起人上级/表单变量/发起人自选审批人、依次审批、无审批人自动通过或指定兜底审批人）、流程绑定在线表单（`form_id`）、独立“发起流程”中心（统计卡片、分类/表单类型筛选、流程卡片、按绑定表单 schema 与流程变量动态渲染发起弹窗）、“我发起的/待办任务/已办任务/抄送我的”独立菜单页面与聚合统计卡片（`sys_approval_cc` 抄送记录，实例/任务补充流程分类、当前步骤、发起部门、优先级与处理意见等字段）；审批实例支持 `biz_type`/`biz_id` 多态关联来源业务单据；新增租户级“单据流程”配置页面（`sys_doc_approval_flow`，超管可配置任意租户、普通管理员仅本租户、同租户同单据仅一条启用配置，单据类型包含系统菜单并列出菜单管理中的全部页面菜单，发起条件字段来自菜单绑定表/视图真实列）；系统菜单绑定的单据页（如用户管理）新增数据先进入审批待生效，审批通过后写入生效、驳回/撤回/取消不生效，其他单据提交仅当前租户启用配置且条件满足时自动发起审批，未配置或停用不走审批；移动端审批页已接入详情、评论、催办、撤回、恢复与取消闭环
- 在线表单构建器：字段定义（单行/多行/数字/下拉/日期/开关与必填）、动态填写提交、表单数据分页查看/编辑/删除/CSV 导出；可绑定审批流程，提交后自动发起审批并回写关联审批实例
- 文档中心：无限层级文档分类树（默认分类、颜色/排序/描述、修改记录）、标签与多标签归类、文档编号 `DOC-yyyyMMdd-流水`、草稿/发布状态、列表/卡片视图、全选批量下载（ZIP）/删除/恢复/彻底删除/转移分类、图片/PDF/文本在线预览、回收站、按用户/角色/组织授权（未授权不可见）、分享链接（密码/有效期/仅查看或可下载/访问次数/取消即失效/复制链接）与免登录公开分享页、统计卡片与按类型/分类分布
- 生产级业务底座：`BusinessEntityBase` 业务单据基类（创建人用户/创建机构快照由 AOP 自动填充）、JWT `org` 声明、通用行级数据权限（`DataScopeQueryExtensions` 已接入表单数据、支付订单、系统公告与定时任务，支持角色接口级覆盖）、基于 `biz_type`/`biz_id` 的多态业务关联（不新增统一单据表；审批、附件、支付订单、站内消息、打印记录可挂接任意业务对象并通过 `/api/system/biz-associations` 聚合查询，非超管仅见本人相关消息）；业务对象类型通过 `IBizObjectResolver` 解析器插件化扩展（已内置 `form_data`/`pay_order`/`approval_instance`/`notice`）；表单数据列表与详情返回关联审批状态，审批通知与公告推送消息自动继承业务关联，公告支持挂接附件；关联文件筛选/下载/删除与打印渲染复核来源业务对象权限，跨机构审批人可按审批参与关系读取来源单据摘要，审批最终状态发布 `ApprovalStatusChangedEvent` 领域事件，打印模板渲染支持业务关联并记录 `sys_print_record` 历史打印轨迹；前端提供通用业务关联详情弹窗并在表单数据、支付订单、公告、审批申请/待办页面提供关联入口与打印记录展示；每租户唯一品牌配置 `sys_tenant_brand` 合并 Logo、品牌文字与水印设置；迁移脚本增加 `MigrationSqlDialect` 方言适配层与四数据库静态兼容性检查
- 微信生态与支付宝：小程序登录（Mock/Real `jscode2session`、自动注册绑定）、公众号服务器 sha1 签名校验、微信支付 V3 Native 下单/退款/回调验签解密、支付宝 RSA2 `precreate`/退款/回调验签；Mock 模式可在本地完成下单-支付-退款全流程
- MQTT：自研 MQTT 3.1.1 客户端（CONNECT/PUBLISH/SUBSCRIBE/PUBACK），Log 模拟与 Real Broker 后台消费写入领域事件
- 打印模板 / PDF：兼容 HTML 模板（`{{变量}}` 渲染与 HTML 转义）与可视化结构化设计器（菜单支持绑定一张主表与多张表体明细表并配置关联字段、字段面板按绑定分组、明细表格可选择主表/表体数据源、纸张/信息区/页脚配置、实时预览、浏览器打印与服务端 PDF 分页导出）
- 生态集成：金蝶 K3Cloud WebAPI 登录验证与业务服务调用适配、ReZero 报表列表/渲染代理（Mock 内置用户统计、登录趋势、审批概览报表）
- 数据大屏：用户/角色/在线/登录/公告/任务统计、ECharts 最近 7 天登录趋势、GoView 大屏 URL 嵌入（系统配置 `screen.goview.url`）
- 系统配置新增：`Payment`（微信支付/支付宝）、`WeChat`、`Mqtt`、`K3Cloud`、`ReZero` 配置节，默认 Mock/Log 模式，切换 `Mode=Real` 并配置凭证后启用真实对接
- V5 企业级：开放平台 API Key 管理（`/system/api-key`）与 `/api/open/*` HMAC-SHA256 签名鉴权（时间戳 ±300 秒 + Nonce 防重放 + 租户绑定）
- 插件市场（`/system/plugin-market`）：内置市场目录、安装/升级/卸载、版本历史、内置插件版本同步
- 安全加固：CSV 导出公式注入防护、Swagger 生产环境默认关闭、安全响应头增强（X-Permitted-Cross-Domain-Policies / HTTPS HSTS）、`scripts/security-scan.ps1` 安全基线扫描已纳入全量回归
- 性能与移动端：`scripts/load-test.cjs` 并发压测脚本与 `docs/11-性能压测与容量规划.md`；PC 后台管理系统支持手机端自适应（≤768px 抽屉式导航菜单、顶栏精简、卡片/筛选栏/表单/分页/弹窗响应式、表格业务列默认自适应宽度并按最小宽度保护、操作列统一收敛为 108px 紧凑宽度并允许按钮换行、设计器手机端适配），由 `scripts/mobile-responsive.cjs` 在 390×844 与 360×740 视口下执行 160 项全站回归验证
- 独立库多租户：`sys_tenant.db_path` 记录独立 SQLite 数据库路径，`/api/system/extensions/tenants/{id}/database/init` 在线初始化（完整迁移 + 完整种子，管理员初始密码按 `Admin@{租户Id}123456` 唯一生成并在响应返回），独立租户按账号+密码自动解析登录（刷新令牌由前端携带 `tenantId` 作为 `X-Tenant-Id`），JWT `tid` 决定请求数据库路由，已通过独立租户登录、数据写入与共享租户不可见隔离验证
- 多租户可见性：平台超级管理员账号（`admin`）与超级管理员角色（`super_admin`）在每个租户的用户管理与角色管理中只读可见（跨租户全局行不提供编辑、分配、重置密码、删除操作），其他租户数据与数据范围隔离规则保持不变
- 水平分表：领域事件按月分表 `sys_domain_event_yyyyMM`（`Sharding:Enabled` 默认开启），首次写入自动建表，查询自动合并基础表与所有月分表，`/api/monitor/events/sharding` 查看分表状态
- 移动端 uni-app：仓库 `mobile/` 为 uni-app Vue3 工程（登录/工作台/公告/个人中心，支持 JWT、独立库租户头、401 跳转），`scripts/check-mobile-project.cjs` 结构校验已接入全量回归
- 安全合规：安全基线扫描扩展至 19 项，新增 `docs/12-安全渗透测试与合规加固报告.md`（OWASP Top 10 对照、发现与整改跟踪、合规加固清单）
- V5 收尾增强：租户套餐菜单授权生效（菜单树/权限码按套餐过滤及缓存失效）、接口脱敏（用户列表/导出/短信日志）、密码过期策略（`Security:Password:ExpireDays`）、扫码登录（登录页二维码 + 移端确认页 + 一次性票据）、阿里云/腾讯云短信真实签名协议（`Sms:Mode=Aliyun/Tencent`）
- V5.5 扩展：LDAP/AD 登录（`/api/auth/ldap/login`，真实 LDAPv3 Bind/Search）、钉钉/企业微信通讯录拉取与本地同步（`/system/contacts`）、二维码小工具（QRCoder SVG）、数据库视图管理（`/system/db-view`，安全 SQL 校验/预览）、APIJSON 查询（`/api/apijson`，白名单表与字段 + 参数化，小工具页改为可视化查询构造器并从 `/api/apijson/schema` 读取表列中文标签）、拖拽式在线表单设计器、服务端 PDF 导出（PDFsharp + 中文字体）、外部插件包真实加载（ZIP + `AssemblyLoadContext`，示例插件 `src/backend/LunarXanadu.SamplePlugin`）
- 结构化参数表单：面向用户的页面全部移除原始 JSON 文本输入，统一使用 `KeyValueEditor`（键值对/变量/参数）、`StepsEditor`（工作流步骤编排）、`TaskPayloadFields`（任务动态参数）与 `ApiJsonQueryBuilder`（APIJSON 查询构造器）；覆盖审批申请变量（按流程固定变量定义渲染中文控件并校验必填/类型/选项，历史条件流程自动推导兼容字段）、邮件模板测试变量、打印模板变量、MQTT/K3 生态参数、自定义处理器参数模板与后台任务参数，底部仅保留自动生成结果的只读预览，提交时仍按既有接口契约组装 JSON
- 审计与文件增强：登录日志展示 IP 归属地；开启页面水印后文本/CSV 文件下载附加水印
- 登录体验：登录页支持“记住密码”，勾选后登录成功使用 Web Crypto AES-GCM 加密（不可导出设备密钥存于 IndexedDB）保存账号密码，下次打开自动回填；不提供明文降级，修改密码后自动清除本地凭据；图形验证码服务改为单例跨请求共享存储，正确验证码可正常登录并一次性核销
- 租户品牌配置：每个租户唯一一条 `sys_tenant_brand` 记录（系统配置页“租户品牌配置”卡片），统一配置品牌名称、登录页副标题、Logo 图片（Base64/外链/站内路径）或 Logo 文字标记、页面/文件水印开关与水印文本，合并替代原 `system.name`、`system.watermark.enabled`、`system.watermark.text` 三条分散配置；登录页与后台左上角动态渲染租户品牌，提供匿名公开品牌接口与租户隔离保存接口
- Swagger UI：`/swagger` 与 `/swagger/v1/swagger.json`，启动配置自动打开文档页
- 统一响应、全局异常、参数校验、TraceId
- SQLite 迁移脚本建库与幂等种子数据

## 文档

- [AGENTS.md](AGENTS.md)（仓库级强制约定：后续所有新增代码必须编写详细中文注释及提交检查清单）
- [00-项目总览与范围](docs/00-项目总览与范围.md)
- [01-Admin.NET全量功能对标清单](docs/01-Admin.NET全量功能对标清单.md)
- [02-总体架构与技术选型](docs/02-总体架构与技术选型.md)
- [03-数据库设计](docs/03-数据库设计.md)
- [04-权限与多租户设计](docs/04-权限与多租户设计.md)
- [05-后端开发规范](docs/05-后端开发规范.md)
- [06-前端开发规范](docs/06-前端开发规范.md)
- [07-API与模块清单](docs/07-API与模块清单.md)
- [08-分阶段开发计划](docs/08-分阶段开发计划.md)
- [09-安全与许可证合规](docs/09-安全与许可证合规.md)
- [10-测试与验收清单](docs/10-测试与验收清单.md)
- [11-性能压测与容量规划](docs/11-性能压测与容量规划.md)
- [12-安全渗透测试与合规加固报告](docs/12-安全渗透测试与合规加固报告.md)
- [13-全功能使用与调用链路手册](docs/13-全功能使用与调用链路手册.md)（面向普通用户与开发运维的全功能操作步骤、关联功能与完整前后端调用链路；每次功能变更必须同步更新）
- [14-页面功能与上下游关联覆盖矩阵](docs/14-页面功能与上下游关联覆盖矩阵.md)（按 42 个后台页面逐项标注浏览器交互、上下游联动、接口冒烟覆盖与尚未自动化穷尽的缺口）
- [15-前端公共组件使用说明](docs/15-前端公共组件使用说明.md)（AuthButton 权限按钮、FormModal 表单弹窗、TableActions 表格操作列与 usePermission 的完整属性、示例、接入步骤与注意事项）

## 许可证

本项目自研代码采用 MIT License。第三方依赖均选择 MIT / Apache-2.0 / BSD / ISC 等宽松许可证，详见 `docs/09-安全与许可证合规.md`。

## 全量回归验证

每次开发完成后执行统一回归脚本（自动构建、启动临时数据库、接口冒烟、浏览器 E2E、手机端响应式回归、清理环境）：

```powershell
powershell -ExecutionPolicy Bypass -File D:\LunarXanadu\scripts\full-regression.ps1
```

- 接口冒烟：875 项全部通过
- 安全基线扫描：19 项全部通过
- 移动端 uni-app 工程结构校验：29 项全部通过
- 浏览器 E2E：395 项全部通过，无控制台报错
- 手机端响应式回归：172 项全部通过（390×844 与 360×740 视口，全站 48 个页面、标签页、弹窗与设计器）
- 迁移脚本方言静态检查：SQLite / PostgreSQL / MySQL / SQL Server 全部通过（50 个迁移脚本）
- 合计 1490 项断言全部通过
- 后端 Release 构建与前端生产构建通过
- 源码注释（强制约定见 `AGENTS.md`、`docs/05`、`docs/06`）：后续所有新增/修改代码必须手写说明真实业务含义的中文注释，禁止批量模板占位注释；控制器须说明模块职责与每个接口的业务动作，服务/前端页面须说明职责、状态与方法的具体业务作用；Swagger 已接入 XML 注释展示；提交前执行 `node scripts/check-code-comments.cjs` 审计缺失职责说明或占位注释（只检查不改写）
- 详细测试说明见 `docs/10-测试与验收清单.md`

## 验证状态

- 后端 Debug/Release 构建：0 error，0 warning
- 后端 NuGet 漏洞检查：无已知漏洞
- 前端 `npm run build`：通过
- `scripts/smoke-test.ps1`：875 项接口冒烟测试全部通过
- `scripts/security-scan.ps1`：19 项安全基线扫描全部通过
- `scripts/check-mobile-project.cjs`：29 项移动端工程结构校验全部通过
- `scripts/e2e-regression.cjs`：395 项浏览器回归全部通过
- `scripts/mobile-responsive.cjs`：172 项手机端响应式回归全部通过（390×844 与 360×740 视口）
- SQL Server 独立租户库真实实例浏览器点击联调：10 项全部通过（界面配置 SQLServer 连接→测试连接→一键初始化基础表→独立库管理员登录→新增/发布公告→主库数据隔离，SQL Server 侧核验表与数据写入成功）
- 真实数据库/缓存与运行配置深度补测：170 项全部通过（便携 MySQL 8.0.28、PostgreSQL 16.4、Redis 5.0.14 真实实例独立租户库/独立缓存联调，以及本地模拟服务验证 SMTP 真实发信、短信 HTTP 网关、钉钉/企业微信机器人、OAuth、MQTT、LDAP、钉钉与企业微信通讯录、K3Cloud、ReZero、微信支付/支付宝 Real 模式、安全策略、扫码登录、文件存储 MinIO Provider、领域事件分表与 Elasticsearch）
- `LunarXanadu.Api.dll --check-migration-dialects`：四种数据库方言迁移脚本静态检查全部通过
- 全量回归合计 1490 项断言全部通过
- `scripts/full-regression.ps1`：全流程通过

> 前端开发服务器首次启动会因 Ant Design Vue 表格的 ResizeObserver 产生一条无害日志，不影响功能；浏览器控制台无应用错误。
