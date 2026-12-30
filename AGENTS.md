# AGENTS.md — LunarXanadu 开发与注释强制约定

> 本文件是仓库级强制约定，面向后续所有参与者（包括 AI 编码代理）。任何新增或修改代码前必须先阅读并遵守。配套详细规范见 `docs/05-后端开发规范.md`、`docs/06-前端开发规范.md`、`docs/09-安全与许可证合规.md`。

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
- [ ] Swagger 注释合法且接口文档可正常打开
- [ ] `dotnet build src/backend/LunarXanadu.sln -c Release` 通过且 0 warning
- [ ] 前端 `npm run build` 通过
- [ ] 涉及新依赖已登记 `docs/09-安全与许可证合规.md`（禁止 Furlex/ImageSharp 等限制性许可依赖）
- [ ] 新增接口/表/功能已同步 `docs/03`、`docs/07`、`docs/08`、`docs/10` 等文档
- [ ] 已执行 `powershell -NoProfile -ExecutionPolicy Bypass -File scripts/full-regression.ps1` 且全部通过
- [ ] 未提交未授权 `launchSettings.json` 变更

## 4. 技术与回归基线

- 后端：.NET 10 + SqlSugar + SQLite；前端：Vue 3 + Ant Design Vue + Vite + JavaScript；移动端：uni-app。
- 全量回归命令：`powershell -NoProfile -ExecutionPolicy Bypass -File scripts/full-regression.ps1`（当前基线：接口冒烟 454 项、安全基线 19 项、移动端结构校验 24 项、浏览器 E2E 186 项，以后续实际回归文档为准）。
- 外部集成（LDAP、钉钉/企业微信、支付、短信、MQTT、K3Cloud、ReZero 等）真实协议代码已实现，回归采用配置校验/本地 mock；生产部署需配置真实凭证与字体/证书路径。
