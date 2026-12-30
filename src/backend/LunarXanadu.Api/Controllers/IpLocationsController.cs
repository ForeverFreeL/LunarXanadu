// ------------------------------------------------------------
// IP 归属地模块 API 控制器（路由前缀：api/system/ip-locations）。
// 负责 IPv4 CIDR 归属地段的维护与查询，以及按 IP 地址匹配已启用归地段、返回归属地和运营商。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// IP 归属地模块的控制器，维护用于解析访问来源的 IPv4 归属地 CIDR 段。
/// 提供归地段分页查询、单条查看、新增、编辑、删除接口，以及按 IP 查询归属地的 Lookup 接口；
/// 归地段按归一化后的 CIDR 保持唯一，启用后可供登录日志等场景解析 IP 归属地。
/// 管理类接口按 IP 归属地权限码授权，增删改操作会记录操作日志。
/// </summary>
[ApiController]
[Route("api/system/ip-locations")]
[Authorize]
public class IpLocationsController : ControllerBase
{
    /// <summary>
    /// IP 归属地业务服务：负责 CIDR 解析与归一化、归地段唯一性校验、持久化，以及按 IP 在启用归地段中匹配归属地和运营商。
    /// </summary>
    private readonly IpLocationService _ipLocationService;

    /// <summary>
    /// 当前请求的登录用户信息：新增、编辑或删除 IP 归地段时提供操作账号，写入创建人或修改人字段。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：注入 IP 归属地业务服务（CIDR 解析、归地段存取与 IP 匹配逻辑）和当前用户上下文（获取增删改操作账号）。
    /// </summary>
    public IpLocationsController(IpLocationService ipLocationService, ICurrentUser currentUser)
    {
        _ipLocationService = ipLocationService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询未删除的 IP 归属地段。query 可按启用状态 Status 过滤，并可用 Keyword 匹配 CIDR、归属地、运营商或备注；
    /// 结果按 ID 倒序返回，包含规范化后的 CIDR、归属地、运营商、启停状态和创建/更新时间，用于后台归地段列表。
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.IpLocation.List)]
    public async Task<ApiResult<PageResult<IpLocationDto>>> GetPage([FromQuery] IpLocationQuery query)
        => ApiResult<PageResult<IpLocationDto>>.Ok(await _ipLocationService.GetPageAsync(query));

    /// <summary>
    /// 按 ID 查询单条未删除的 IP 归属地记录，返回 CIDR、归属地、运营商、状态和备注等完整信息；
    /// 记录不存在或已删除时由服务层抛出 404 业务异常，供编辑弹窗回显。
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.IpLocation.List)]
    public async Task<ApiResult<IpLocationDto>> Get(long id)
        => ApiResult<IpLocationDto>.Ok(await _ipLocationService.GetAsync(id));

    /// <summary>
    /// 新增一条 IPv4 归属地 CIDR 段。request.Cidr 必须为“IP/前缀长度”格式，服务层会解析并归一化为网络起始地址与结束地址范围，
    /// 校验归一化后的 CIDR 未重复，再保存归属地、运营商、启停状态和备注，同时记录创建账号与时间。
    /// 成功后返回新记录 ID，并写入“IP 归属地/新增 IP 段”操作日志。
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.IpLocation.Create)]
    [OperationLog("IP 归属地", "新增 IP 段")]
    public async Task<ApiResult<long>> Create([FromBody] SaveIpLocationRequest request)
        => ApiResult<long>.Ok(await _ipLocationService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑指定 ID 的 IP 归属地段。服务层会重新解析并归一化 request.Cidr，校验归一化后的 CIDR 不与其它未删除记录重复，
    /// 然后更新归属地、运营商、启停状态、备注以及修改账号与时间；记录不存在时抛出 404 业务异常。
    /// 成功后返回修改成功，并写入“IP 归属地/编辑 IP 段”操作日志。
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.IpLocation.Update)]
    [OperationLog("IP 归属地", "编辑 IP 段")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] SaveIpLocationRequest request)
    {
        await _ipLocationService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 软删除指定的 IP 归属地段。服务层先确认记录存在（不存在则抛出 404 业务异常），再写入删除标记、操作账号与更新时间；
    /// 删除后该 CIDR 不再参与 IP 归属地匹配，操作成功后返回删除成功并写入“IP 归属地/删除 IP 段”操作日志。
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.IpLocation.Delete)]
    [OperationLog("IP 归属地", "删除 IP 段")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _ipLocationService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 按传入的 IP 地址查询归属地。空值、无法解析的地址或非 IPv4 地址（::ffff: 形式的 IPv4 映射地址会先去掉前缀再解析）会返回 Found = false；
    /// 对有效 IPv4 地址，服务层在未删除且启用的归地段中查找包含该地址的 CIDR，并优先选择范围最窄（最具体）的一段。
    /// 返回是否命中、归属地、运营商和命中的 CIDR；需要 IP 归属地列表权限，供页面或排查工具快速验证归地段配置。
    /// </summary>
    [HttpGet("lookup")]
    [Permission(PermissionCodes.IpLocation.List)]
    public async Task<ApiResult<IpLookupResultDto>> Lookup([FromQuery] string? ip)
        => ApiResult<IpLookupResultDto>.Ok(await _ipLocationService.LookupAsync(ip));
}
