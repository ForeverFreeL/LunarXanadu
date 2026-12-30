# 后端控制器目录结构

控制器按“顶层业务域 → 业务功能”两级目录组织，命名空间与目录保持一致：

```text
Controllers/
├─ Framework/               本框架：通用权限管理框架核心能力
│  ├─ Auth/                 认证、验证码、扫码登录、微信/OAuth/LDAP 登录
│  ├─ Identity/             用户、角色、菜单、机构、职位
│  ├─ SystemManagement/ 配置、字典、公告、消息、文件、邮件、敏感词、IP 归属地、租户与扩展配置
│  ├─ Monitor/              日志、在线用户、服务器监控、定时任务、后台任务、备份、领域事件、ES 检索
│  └─ Dashboard/            仪表盘与数据大屏统计概览
├─ Mobile/                  手机端：移动端专属接口，目前移动端复用 Framework 共享接口
└─ Modules/                 其他业务模块
   ├─ Workflow/             审批流程与在线表单
   ├─ Payment/              支付管理
   ├─ Print/                打印模板与服务端 PDF
   ├─ Tools/                小工具、APIJSON、数据库视图、代码生成、动态 API
   ├─ Platform/             开放平台 API Key、开放接口、平台工具
   ├─ Plugin/               插件市场与外部插件包运行时
   └─ Integration/          钉钉/企业微信通讯录、生态集成、MQTT、机器人通知、短信
```

约定：

- 新增控制器必须放入对应顶层业务域和业务功能子目录，并在类注释中说明业务模块职责。
- 仅移动端使用的新接口放入 `Mobile/<业务>/`，命名空间使用 `LunarXanadu.Api.Controllers.Mobile.<业务>`。
- 控制器只负责参数接收、权限特性标注与响应封装，具体业务逻辑放入 `Application/Services/` 对应业务模块。
- 路由（`[Route]`/`[HttpGet]` 等）与前端调用路径保持稳定，目录调整不改变对外 API 地址。
