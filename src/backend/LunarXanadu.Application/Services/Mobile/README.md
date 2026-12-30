# 手机端服务目录（Mobile）

当前移动端 uni-app 复用本框架通用服务，暂无移动端独占服务；对应服务位置如下：

- 登录认证与个人资料：`Services/Framework/Auth/AuthService.cs`
- 微信登录：`Services/Framework/Auth/WechatService.cs`
- 扫码登录票据：`Services/Framework/Auth/LoginQrService.cs`
- 公告与站内消息：`Services/Framework/SystemManagement/NoticeService.cs`、`MessageService.cs`
- 首页概览统计：`Services/Framework/Dashboard/DashboardService.cs`

后续新增仅手机端使用的业务服务（设备管理、消息推送绑定、移动端专属聚合等）时，请在本目录按业务细分并保持命名空间 `LunarXanadu.Application.Services.Mobile.<业务>`。
