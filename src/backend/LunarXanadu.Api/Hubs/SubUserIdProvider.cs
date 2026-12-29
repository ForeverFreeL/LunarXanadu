using Microsoft.AspNetCore.SignalR;

namespace LunarXanadu.Api.Hubs;

/// <summary>使用 JWT sub 声明作为 SignalR 用户标识，便于按接收用户定向推送。</summary>
public class SubUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection)
        => connection.User?.FindFirst("sub")?.Value;
}
