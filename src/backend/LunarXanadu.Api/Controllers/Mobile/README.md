# 手机端控制器目录（Mobile）

当前移动端 uni-app 复用本框架通用接口，暂无移动端独占控制器；对应接口位置如下：

- 登录、个人资料、扫码确认：`Controllers/Framework/Auth/AuthController.cs`
- 公告列表：`Controllers/Framework/SystemManagement/NoticesController.cs`
- 站内消息：`Controllers/Framework/SystemManagement/MessagesController.cs`
- 首页概览：`Controllers/Framework/Dashboard/DashboardController.cs`

后续新增仅手机端使用的接口（如设备注册、推送绑定、移动端专属聚合接口）时，请在本目录按业务细分子目录存放，例如：

```text
Mobile/
├─ Auth/
├─ Message/
└─ Device/
```

命名空间使用 `LunarXanadu.Api.Controllers.Mobile.<业务>`，并遵循项目注释规范说明模块职责与每个接口的业务动作。
