# 后端应用服务目录结构

应用服务按“顶层业务域 → 业务功能”两级目录组织，命名空间与目录保持一致：

```text
Services/
├─ Framework/               本框架：通用权限管理框架核心能力
│  ├─ Auth/                 认证、验证码、Token/权限/数据范围、OAuth/LDAP/微信、扫码登录、TOTP 与短信验证码、登录租户解析与账号密码全局唯一校验
│  ├─ Identity/             用户、角色、菜单、机构、职位业务规则
│  ├─ SystemManagement/ 配置、字典、公告、消息、文件存储、邮件、敏感词、IP 归属地
│  ├─ Security/             国密 SM2/SM3/SM4 与 PII 脱敏
│  ├─ Monitor/              日志、日志归档、在线会话、服务器监控、定时任务、后台任务、备份、领域事件分表
│  ├─ Dashboard/            仪表盘与数据大屏聚合统计
│  ├─ Support/              Excel 导入导出等辅助能力
│  └─ Common/               事件处理器、后台任务处理器等公共处理逻辑
├─ Mobile/                  手机端：移动端专属服务，目前移动端复用 Framework 共享服务
└─ Modules/                 其他业务模块
   ├─ Workflow/             审批流程与在线表单
   ├─ Payment/              支付下单、模拟支付、退款与回调验签
   ├─ Print/                打印模板渲染与服务端 PDF
   ├─ Tools/                工具集、APIJSON、数据库视图、代码生成、动态 API
   ├─ Platform/             开放平台 API Key、租户/插件/集成配置服务
   ├─ Plugin/               插件市场与外部插件包加载运行时
   └─ Integration/          钉钉/企业微信通讯录、K3Cloud/ReZero、RabbitMQ/ES、MQTT、机器人通知
```

约定：

- 新增业务服务必须放入对应模块目录并同步新增命名空间，控制器通过全局 using 或显式 using 引用。
- 服务文件头、类与每个方法必须写明真实业务职责、校验规则与副作用。
- 仅移动端使用的新服务放入 `Mobile/<业务>/`，命名空间使用 `LunarXanadu.Application.Services.Mobile.<业务>`。
- 自动注册约定：位于 `LunarXanadu.Application.Services` 命名空间（含子命名空间）、类名以 `Service`、`Handler`、`Resolver`、`Registry`、`Publisher`、`Catalog` 结尾的公共非抽象类，会由 `src/backend/LunarXanadu.Api/DependencyInjection/ServiceCollectionExtensions.cs` 中的 Scrutor 扫描自动注册为自身与所实现全部接口，默认生命周期为 `Scoped`，新增服务无需修改 `Program.cs`。
- 生命周期覆盖：需要单例或瞬时的服务必须在类上标注 `[AutoService(AutoServiceLifetime.Singleton)]` 或 `[AutoService(AutoServiceLifetime.Transient)]`（定义于 `Core/Abstractions/AutoServiceAttribute.cs`），禁止在 `Program.cs` 再次手工注册同一服务。
- 处理器自动发现：实现 `ITaskHandler` 的任务处理器与实现 `IEventHandler<T>` 的事件处理器按上述约定自动注册为对应接口的 `Scoped` 实现，任务注册表、事件总线与后台任务服务会通过 `IEnumerable<ITaskHandler>` / `IEnumerable<IEventHandler<T>>` 自动发现。
- 例外约定：按运行配置动态切换实现的接口（如 `IFileStorageProvider`）、基础设施工厂（`ISqlSugarClient`、缓存、`HttpClient`）、事件总线/任务队列接口映射、HostedService 与 SignalR 映射仍在 `Program.cs` 显式注册；配置对象通过 `AddLunarXanaduSettings(...)` 批量注册。
