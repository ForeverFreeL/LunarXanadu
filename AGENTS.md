# AGENTS.md — LunarXanadu 开发与注释强制约定

> 本文件是仓库级强制约定，面向后续所有参与者（包括 AI 编码代理）。任何新增或修改代码前必须先阅读并遵守。**每次前端页面/样式改动前必须读取本文件第 5 节与 `docs/06-前端开发规范.md` 第 8.1 节“页面美观强制规范”，页面必须功能与美观同时达标，禁止只堆功能忽略视觉体验。** 配套详细规范见 `docs/05-后端开发规范.md`、`docs/06-前端开发规范.md`、`docs/09-安全与许可证合规.md`。

## 1. 强制注释要求（后续所有新增内容必须遵守）

**后续新增的逻辑代码、工具代码、Swagger 接口代码、前端组件代码、前端页面代码、移动端页面代码、SQL 迁移脚本和自动化测试脚本，全部必须编写详细中文注释。** 不允许只写标题式/一句话概括注释，更不允许无注释代码提交。

### 1.1 通用要求

- 所有源码文件顶部必须包含文件说明：路径/模块职责、主要功能、关键调用关系或数据流。
- 注释一律使用中文（专有名词、协议名、库名、字段名可保留英文）。
- 注释必须准确描述当前代码行为，不能复制粘贴无关说明，也不能只复述代码字面意思。
- 注释不得改变代码逻辑；不要删除已有有效注释。
- 修改既有逻辑时，同步更新对应注释，避免注释与实现不一致。

### 1.2 后端 C# 与 Swagger 接口

- 所有类、接口、枚举、record/struct、构造函数、方法（含 private 方法）、属性、公共字段、接口成员、枚举成员必须写 XML 文档注释 `/// <summary>`；参数/返回值复杂的补充 `<param>` / `<returns>`。
- Controller 及 Action 必须保留有效 XML 注释，Swagger 通过 XML 文档展示接口摘要；注释中的 `<`、`>`、`&` 必须正确转义。
- 以下关键位置必须有行内注释说明业务规则与“为什么”：
  - 参数/输入校验与长度/范围/格式限制；
  - 权限、多租户过滤与字段级隔离；
  - 事务边界、批量写入、软删除与级联关系；
  - 缓存读写/失效、分布式锁、限流、幂等；
  - 密码/Token/密钥/脱敏、加解密与国密算法；
  - 第三方协议（微信/支付宝/短信/钉钉/企业微信/LDAP/MQTT/K3Cloud/ReZero/打印/PDF/APIJSON/数据库视图/插件包）的签名、重试、超时、异常降级与安全校验；
  - 后台任务、SignalR 推送、迁移脚本执行与种子数据逻辑。
- 项目已启用 `GenerateDocumentationFile`，新增/修改注释后执行 `dotnet build src/backend/LunarXanadu.sln -c Release`，必须保持 **0 error、0 warning**；修改 Controller 后验证 Swagger JSON/UI 能正常加载注释。

### 1.3 前端 Vue / JS 与移动端

- 每个 `.vue` 页面/组件和 `.js` 模块顶部必须有文件头说明（模块职责、主要交互/数据流）。
- `<script setup>` 顶部补充脚本逻辑分区说明。
- 所有 `ref` / `reactive` / `computed` / `watch` / `watchEffect` 状态与监听必须注释业务含义。
- 所有函数、事件处理器、接口请求方法、状态仓库（Pinia）、路由守卫、请求/响应拦截器、i18n 与工具函数必须注释用途、关键参数、副作用与异常处理。
- 模板中复杂条件渲染、弹窗流程、拖拽设计器、审批流、大屏图表、二维码/PDF/插件包上传等交互需有说明性注释；复杂样式/主题变量覆盖补充注释。
- 移动端 `mobile/` 页面需注释 uni-app 生命周期、路由跳转、二维码确认登录与公共请求封装逻辑。
- 修改后执行 `npm run build`，并保证浏览器 E2E 无控制台报错。

### 1.4 工具脚本、SQL 迁移与测试脚本

- PowerShell / Node.js 工具脚本必须有文件头说明（用途、参数、前提条件、执行副作用、清理逻辑）及关键步骤注释。
- 自动化测试（`scripts/smoke-test.ps1`、`scripts/e2e-regression.cjs` 等）新增用例需注释测试场景、输入条件与预期结果。
- SQL 迁移脚本需说明迁移目的、涉及表/列/索引、兼容与回滚注意事项。
- 硬性约束：`scripts/smoke-test.ps1` 保持 UTF-8 BOM（`EF BB BF`）；`scripts/full-regression.ps1` 只允许 ASCII 字符；提交不得包含未授权的 `launchSettings.json` 变更。

### 1.5 后端目录与模块归属（强制）

- 后端控制器目录：`Controllers/Framework/{Auth,Identity,SystemManagement,Monitor,Dashboard}`（本框架）、`Controllers/Mobile/<业务>`（手机端专属）、`Controllers/Modules/{Workflow,Payment,Print,Tools,Platform,Plugin,Integration}`（其他业务模块）。
- 后端服务目录：`Application/Services/Framework/{Auth,Identity,SystemManagement,Security,Monitor,Dashboard,Support,Common}`、`Application/Services/Mobile/<业务>`、`Application/Services/Modules/{Workflow,Payment,Print,Tools,Platform,Plugin,Integration}`。
- 新增控制器或服务不得直接放在 `Controllers/`、`Services/` 根目录；必须归入对应顶层业务域与业务子目录，命名空间与目录保持一致。
- 手机端当前复用 Framework 共享接口/服务，仅移动端专属功能才放入 `Mobile/` 并按业务再细分。
- 详细目录职责见 `Controllers/README.md`、`Services/README.md` 与 `docs/05-后端开发规范.md`。

### 1.6 全功能使用与调用链路文档同步约定（强制）

- 仓库根目录 `docs/13-全功能使用与调用链路手册.md` 是面向普通用户与开发运维的全功能使用及前后端调用链路总文档。
- 任何新增、修改、删除功能、接口、页面、菜单、按钮权限、数据表、配置项、事件或外部集成的提交，必须同步更新该手册：对应功能操作步骤与字段说明、关联功能、前端页面/组件/API 函数到后端控制器/服务/数据表/副作用的完整链路、权限码、总览速查表、变更记录与回归基线。
- 新增独立功能必须在该手册新增完整章节并在目录/总览表登记；只改代码不更新该手册视为未完成，不得提交。
- 多环节重构若影响已有功能的调用链路或操作说明，需逐项核对并同步修订相关章节。

### 1.7 依赖注入强制约定

- 应用层服务采用 Scrutor 程序集扫描自动注册，`Program.cs` 不再逐行编写应用服务的 `AddScoped`/`AddSingleton`/`AddTransient`。
- 新增应用层服务必须放入 `Application/Services/{Framework|Mobile|Modules}/<业务>/` 对应目录并保持命名空间一致，类名以 `Service`、`Handler`、`Resolver`、`Registry`、`Publisher`、`Catalog` 结尾；扫描后默认按 `Scoped` 同时注册为自身类型和所实现的全部接口。
- 需要其他生命周期的应用层服务必须在类上标注 `[AutoService(AutoServiceLifetime.Singleton)]` 或 `[AutoService(AutoServiceLifetime.Transient)]`（定义于 `Core/Abstractions/AutoServiceAttribute.cs`），不得在 `Program.cs` 重复手工注册。
- 新增实现 `ITaskHandler` 的任务处理器、实现 `IEventHandler<T>` 的事件处理器或普通业务服务时，只需遵守命名与目录约定，无需修改 `Program.cs`；不符合约定的类型不会被自动注册。
- 仅基础设施工厂、按配置动态切换实现的接口/条件注册（如 `IFileStorageProvider`、`IEventBus`、`IBackgroundTaskQueue`、`ISqlSugarClient`、`HttpClient`、缓存提供者、HostedService、SignalR 映射）允许在 `Program.cs` 显式注册；配置对象统一通过 `AddLunarXanaduSettings(...)` 批量注册为单例。
- 扫描与生命周期解析实现位于 `src/backend/LunarXanadu.Api/DependencyInjection/ServiceCollectionExtensions.cs`，详细约定见 `docs/05-后端开发规范.md` 第 1.2 节与 `src/backend/LunarXanadu.Application/Services/README.md`。

## 2. 注释质量红线与审计流程

1. **禁止使用批量模板生成空泛注释**（如“XxxController：Web API 控制器（路径）”“获取 Xxx（Class.Method）”“处理 Xxx 相关业务逻辑”“构造函数：初始化 X 实例及其依赖”“方法说明：xxx —— xxx 的业务/交互处理”“功能概述：Vue 3 管理端页面、组件与接口封装”等）。这类注释没有说明业务含义，视为未完成注释。
2. 新增代码必须由开发者或编码代理**阅读对应业务逻辑、Service、DTO、权限和副作用之后手写具体中文注释**：
   - 控制器：必须写明该控制器负责的业务模块与整体能力，以及每个接口的业务动作、关键参数、权限与返回结果。
   - 服务：必须写明服务职责、每个方法的具体业务动作、校验规则、数据写入/缓存/事件等副作用。
   - 前端：必须写明页面/模块职责、核心交互流程、每个状态和方法在业务上做什么、为什么这样做。
3. 提交前执行注释质量审计脚本（只检查不改写）：

```powershell
node scripts/check-code-comments.cjs
```

4. 审计脚本发现缺失职责说明或占位模板时必须人工修正，不能通过删除注释规避检查。确认没有改动代码逻辑、字符串模板、编码格式或 BOM。

## 3. 提交前检查清单

- [ ] 所有新增/修改的 C#、Vue、JS、移动端、脚本、SQL 文件均有说明真实业务含义的详细中文注释（禁止模板占位注释）
- [ ] 控制器/服务/页面均有明确的模块职责说明，每个方法注释说明具体业务动作与副作用
- [ ] 已执行 `node scripts/check-code-comments.cjs` 且无占位注释问题
- [ ] 类/接口/枚举/方法/属性/字段/接口成员均有 XML 注释（后端）
- [ ] 前端响应式状态、方法、接口函数与拦截器均有注释
- [ ] 每次前端页面/样式改动前已读取本文件第 5 节与 `docs/06` 第 8.1 节页面美观规范，并在浏览器完成间距、对齐、留白、按钮主次、暗色模式、窄屏换行与空态/加载态视觉自检
- [ ] 面向用户的页面禁止暴露原始 JSON 文本输入框，对象/数组配置统一使用键值对编辑器、步骤编排器、参数表单或业务可视化构造器，仅在只读预览或排查场景展示生成的 JSON
- [ ] Swagger 注释合法且接口文档可正常打开
- [ ] `dotnet build src/backend/LunarXanadu.sln -c Release` 通过且 0 warning
- [ ] 前端 `npm run build` 通过
- [ ] 涉及新依赖已登记 `docs/09-安全与许可证合规.md`（禁止 Furlex/ImageSharp 等限制性许可依赖）
- [ ] 新增应用层服务遵守 Scrutor 命名约定与 `[AutoService]` 生命周期标注，未在 `Program.cs` 逐行手工注册（动态工厂与基础设施除外）
- [ ] 新增接口/表/功能已同步 `docs/03`、`docs/07`、`docs/08`、`docs/10` 等文档
- [ ] 新增/修改/删除任何功能均已同步更新 `docs/13-全功能使用与调用链路手册.md`（对应功能操作步骤、关联功能、完整前后端调用链路、权限码、数据表、总览速查表、变更记录与回归基线；新增独立功能须新增章节）
- [ ] 已执行 `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/full-regression.ps1` 且全部通过
- [ ] 未提交未授权 `launchSettings.json` 变更
- [ ] Git 提交信息使用中文描述本次改动内容，禁止使用英文提交信息或英文类型前缀

## 4. 技术与回归基线

- 后端：.NET 10 + SqlSugar + SQLite；前端：Vue 3 + Ant Design Vue + Vite + JavaScript；移动端：uni-app。
- 全量回归命令：`powershell -NoProfile -ExecutionPolicy Bypass -File scripts/full-regression.ps1`（当前基线：接口冒烟 632 项、安全基线 19 项、移动端结构校验 24 项、浏览器 E2E 300 项，合计 975 项，外加迁移脚本四数据库方言静态检查，以后续实际回归文档为准）。
- 外部集成（LDAP、钉钉/企业微信、支付、短信、MQTT、K3Cloud、ReZero 等）真实协议代码已实现，回归采用配置校验/本地 mock；生产部署需配置真实凭证与字体/证书路径。

## 5. 页面美观强制规范（每次前端页面/样式改动前必读）

> 强制要求：每次修改任何 Vue 页面、组件或样式前，先读取本节与 `docs/06-前端开发规范.md` 第 8.1 节；功能实现与视觉验收必须同时完成，不得出现按钮贴在一起、元素拥挤、主次不分、错位溢出等粗糙界面。

### 5.1 间距与呼吸感

- 按钮组必须留足间距：页面操作按钮组内使用 **12px** 间距，vxe 工具栏右侧图标组内使用 **8px** 间距，左右两组之间保留 **16px** 间隔；严禁按钮贴边或紧挨。
- 查询栏、工具栏、卡片之间保持统一留白：卡片纵向间距 **16px**，工具栏底部间距 **16px**，表格工具栏上下内边距不少于 **4px**，按钮组垂直居中对齐。
- 弹窗表单字段之间、按钮组之间保持统一间距；同一行按钮尺寸与高度一致，禁止大小混排导致参差不齐。

### 5.2 布局与按钮层级

- 查询栏只放筛选控件与“查询 / 重置”等查询操作；页面级操作按钮（新增、导入、导出、上传、清空、页面刷新等）统一放入 `AppDataTable` 的 `#toolbar-buttons` 插槽，显示在表格工具栏左侧；右侧保留 vxe 内置刷新、导入、导出、打印、放大还原与列设置图标。
- 每个操作区域最多突出一个主按钮（`type="primary"`）；次要操作使用默认按钮；危险操作使用 `danger`；表格行内操作统一使用 `type="link" size="small"`。
- 页面结构顺序统一为：页面卡片 → 查询/筛选栏 → 表格工具栏与表格 → 分页；多标签页、多表格页面每个表格拥有自己的工具栏操作按钮，避免按钮与表格错配。
- 筛选控件宽度合理且占位符明确，工具栏支持 `flex-wrap` 自动换行；禁止页面级横向溢出，只有数据表格内部允许按需横向滚动。

### 5.3 视觉质感与状态反馈

- 颜色优先使用主题变量 `--lx-*` 与 Ant Design Vue 语义色；主色只用于主操作、激活态和关键强调，避免大面积高饱和色块或多个主按钮抢焦点。
- 状态字段统一用 `a-tag` 语义色：启用/成功绿色、禁用/失败红色、警告/待处理橙色、普通信息蓝色或默认灰色；文字说明使用次级文字灰度体现层级。
- 加载中（loading/骨架屏/spin）、空数据（明确空态文案）、禁用（disabled 原因可感知）必须完整；长文本使用省略号或 Tooltip，关键列宽合理，操作列固定在右侧。
- 暗色模式必须使用主题变量与语义色，禁止写死浅色背景/黑色文字导致对比度不足；亮色与暗色下都要检查按钮、标签、边框与文字可读性。
- 弹窗宽度合理、表单标签与字段对齐，主操作带 `loading` 防重复提交；删除等不可逆操作必须二次确认。
- 结构化参数表单优先使用统一组件：键值对象用 `KeyValueEditor`、执行步骤用 `StepsEditor`、任务动态参数用 `TaskPayloadFields`、APIJSON 查询用 `ApiJsonQueryBuilder`，业务页面不得再让普通用户手写或编辑 JSON；只读预览必须明确标注为自动生成且不提供编辑入口。

### 5.4 每次改动后的美观自检清单

1. 按钮之间、工具栏左右分组、卡片与工具栏之间是否有足够且统一的间距，没有贴边或拥挤？
2. 按钮主次是否清晰，同一区域是否存在多个抢眼的主按钮？
3. 查询栏与表格工具栏职责是否分离，页面操作按钮是否位于表格工具栏左侧？
4. 窄屏/长文本下是否自动换行或省略，没有页面级横向溢出、遮挡或错位？
5. 暗色模式、空数据、加载中、禁用态、弹窗表单是否都检查过？
6. 浏览器实际渲染是否干净，E2E 是否无控制台报错并全部通过？
