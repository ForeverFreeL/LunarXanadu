// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/Framework/SystemManagement/BrandingController.cs
// 主要职责：提供当前租户品牌配置的查询与保存接口（路由 api/system/branding），
//           每个租户仅维护一条品牌记录，包含品牌名称、副标题、Logo 图片/文字标记与水印开关/文本；
//           查询需系统配置查看权限，保存需系统配置编辑权限并记录操作日志。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers.Framework.SystemManagement;

/// <summary>
/// 租户品牌配置控制器，挂载在 <c>api/system/branding</c> 路由下，所有接口要求登录。
/// 每个租户通过租户上下文唯一维护一条品牌记录，供系统配置页的品牌配置卡片读取与保存；
/// 登录页与后台布局通过匿名接口 <c>GET api/auth/branding</c> 获取品牌并渲染 Logo 与品牌文字。
/// </summary>
[ApiController]
[Route("api/system/branding")]
[Authorize]
public class BrandingController : ControllerBase
{
    /// <summary>租户品牌配置应用服务：读取当前租户唯一品牌记录并校验保存请求。</summary>
    private readonly BrandingService _brandingService;
    /// <summary>当前登录用户上下文：保存品牌配置时提供操作账号写入审计字段。</summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>注入品牌配置服务与当前登录用户上下文。</summary>
    /// <param name="brandingService">租户品牌配置应用服务。</param>
    /// <param name="currentUser">当前登录用户上下文。</param>
    public BrandingController(BrandingService brandingService, ICurrentUser currentUser)
    {
        _brandingService = brandingService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 查询当前租户的品牌配置：返回品牌名称、副标题、Logo 图片或文字标记、水印开关与水印文本；
    /// 当前租户尚无品牌记录时自动创建并返回默认品牌配置。需要系统配置查看权限。
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Config.List)]
    public async Task<ApiResult<BrandingDto>> Get()
        => ApiResult<BrandingDto>.Ok(await _brandingService.GetCurrentAsync());

    /// <summary>
    /// 保存当前租户品牌配置：每个租户只维护一条记录，重复保存覆盖原记录；
    /// 服务层校验品牌名称必填、Logo 图片 Base64/外链格式与长度限制，保存成功后返回最新品牌配置，
    /// 需要系统配置编辑权限并记录“系统品牌/保存品牌配置”操作日志。
    /// </summary>
    /// <param name="request">品牌配置保存请求体。</param>
    /// <returns>保存后的当前租户品牌配置。</returns>
    [HttpPut]
    [Permission(PermissionCodes.Config.Update)]
    [OperationLog("系统品牌", "保存品牌配置")]
    public async Task<ApiResult<BrandingDto>> Update([FromBody] SaveBrandingRequest request)
        => ApiResult<BrandingDto>.Ok(
            await _brandingService.UpdateAsync(request, _currentUser.Account),
            "保存成功");
}
