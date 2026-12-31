// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/Framework/SystemManagement/BizAssociationsController.cs
// 主要职责：提供基于 biz_type + biz_id 多态关联字段的通用业务对象聚合查询接口，
//           供任意业务单据详情页一次性获取来源摘要、关联审批实例、附件与支付订单；
//           不新增统一单据主表，租户隔离由全局过滤器保证，数据权限与参与关系由应用服务校验。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Application.Services.Framework.SystemManagement;

namespace LunarXanadu.Api.Controllers.Framework.SystemManagement;

/// <summary>
/// 业务对象关联查询控制器，挂载在 <c>api/system/biz-associations</c> 路由下，要求登录。
/// 仅负责接收业务对象类型与主键并委派给 BizAssociationService：服务层先校验目标对象存在
/// （不存在返回 404），再按当前用户数据权限或审批参与关系校验访问权限（越权返回 403），
/// 最后汇总通过 biz_type/biz_id 关联到该对象的审批、附件与支付订单。
/// </summary>
[ApiController]
[Route("api/system/biz-associations")]
[Authorize]
public class BizAssociationsController : ControllerBase
{
    /// <summary>
    /// 通用业务对象关联服务：解析受支持的 biz_type（form_data、pay_order、approval_instance），
    /// 校验当前登录用户访问权限并聚合关联的审批实例、文件与支付订单。
    /// </summary>
    private readonly BizAssociationService _bizAssociationService;

    /// <summary>
    /// 注入通用业务对象关联服务，用于执行来源业务对象权限校验与多模块关联数据聚合。
    /// </summary>
    /// <param name="bizAssociationService">业务对象关联应用服务。</param>
    public BizAssociationsController(BizAssociationService bizAssociationService)
    {
        _bizAssociationService = bizAssociationService;
    }

    /// <summary>
    /// 查询指定业务对象的关联聚合信息：路径参数 <paramref name="bizType"/> 为业务对象类型
    /// （支持 form_data、pay_order、approval_instance，忽略大小写并规范化为小写），
    /// <paramref name="bizId"/> 为业务对象主键。返回来源业务对象摘要及通过 biz_type/biz_id 关联的
    /// 审批实例列表、附件列表与支付订单列表；来源业务对象不存在返回 404，当前用户无权访问返回 403。
    /// </summary>
    /// <param name="bizType">业务对象类型标识，例如 form_data。</param>
    /// <param name="bizId">业务对象主键，必须大于 0。</param>
    /// <returns>包含业务对象摘要与关联审批、文件、支付订单的聚合结果。</returns>
    [HttpGet("{bizType}/{bizId:long}")]
    public async Task<ApiResult<BizAssociationDto>> Get(string bizType, long bizId)
        => ApiResult<BizAssociationDto>.Ok(await _bizAssociationService.GetAsync(bizType, bizId));
}
