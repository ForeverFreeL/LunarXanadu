using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using LunarXanadu.Core.Abstractions;

namespace LunarXanadu.Infrastructure.Security;

public class HttpContextCurrentUser : ICurrentUser
{
    private readonly IHttpContextAccessor _httpContextAccessor;

    public HttpContextCurrentUser(IHttpContextAccessor httpContextAccessor)
    {
        _httpContextAccessor = httpContextAccessor;
    }

    private ClaimsPrincipal? Principal => _httpContextAccessor.HttpContext?.User;

    public long? UserId
    {
        get
        {
            var value = Principal?.FindFirst("sub")?.Value;
            return long.TryParse(value, out var id) ? id : null;
        }
    }

    public string Account => Principal?.FindFirst("account")?.Value ?? string.Empty;

    public string Name => Principal?.FindFirst("name")?.Value ?? string.Empty;

    public bool IsSuperAdmin => string.Equals(Principal?.FindFirst("super")?.Value, "true", StringComparison.OrdinalIgnoreCase);

    public string? SessionId => Principal?.FindFirst("sid")?.Value;
}
