// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Hubs/SubUserIdProvider.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using Microsoft.AspNetCore.SignalR;

namespace LunarXanadu.Api.Hubs;

/// <summary>使用 JWT sub 声明作为 SignalR 用户标识，便于按接收用户定向推送。</summary>
public class SubUserIdProvider : IUserIdProvider
{
    /// <summary>
    /// 获取用户编号（SubUserIdProvider.GetUserId）
    /// </summary>
    public string? GetUserId(HubConnectionContext connection)
        => connection.User?.FindFirst("sub")?.Value;
}
