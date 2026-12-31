// APIJSON 兼容查询控制器：为已登录用户提供基于 JSON 请求体的白名单数据表查询入口，支持单对象查询与列表分页查询。
// 控制器只负责接收原始 JSON 请求并包装统一响应；字段白名单、条件运算符解析、租户隔离、排序分页与手机号/邮箱脱敏均由 ApiJsonService 完成。
using System.Text.Json;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Core.Common;

namespace LunarXanadu.Api.Controllers.Modules.Tools;

/// <summary>
/// APIJSON 风格通用查询控制器，路由为 <c>api/apijson</c>，所有接口要求登录。
/// 暴露单一 POST 查询接口，允许前端以类 APIJSON 的 JSON 结构读取公告、用户、角色、机构、字典类型和字典数据等白名单表；
/// 查询条件、分页、列裁剪、排序以及敏感字段脱敏由应用服务统一处理。
/// </summary>
[ApiController]
[Route("api/apijson")]
[Authorize]
public class ApiJsonController : ControllerBase
{
    // APIJSON 查询服务：解析请求中的表名、过滤条件、@column 列选择、@order 排序及分页参数，执行参数化 SQL 查询并完成租户隔离与 PII 脱敏。
    private readonly ApiJsonService _service;

    /// <summary>
    /// 注入 APIJSON 查询应用服务；请求体的结构校验、白名单表与字段识别、查询构建及数据脱敏全部委托给该服务完成。
    /// </summary>
    /// <param name="service">APIJSON 兼容查询应用服务。</param>
    public ApiJsonController(ApiJsonService service) => _service = service;

    /// <summary>
    /// 执行 APIJSON 风格查询：请求体必须为 JSON 对象，可使用 "[]" 包装节点按 count/page 分页返回列表及总数，
    /// 或直接以白名单表名为键查询单条记录；条件键支持字段名及比较后缀，所有查询自动附加当前租户与未删除条件，
    /// 并按安全配置对手机号、邮箱做脱敏。返回统一 <c>ApiResult</c> 包装的查询结果或业务异常。
    /// </summary>
    /// <param name="request">原始 APIJSON 查询 JSON，例如 {"sys_notice":{"status":1}} 或 {"[]":{"sys_user":{"status":1},"count":10,"page":0}}。</param>
    /// <returns>统一响应结果，单表查询返回表名对应的对象，列表查询返回包含 "[]" 行集合和 total 总数的字典。</returns>
    [HttpPost]
    public async Task<ApiResult<object?>> Query([FromBody] JsonElement request)
        => ApiResult<object?>.Ok(await _service.ExecuteAsync(request));

    /// <summary>
    /// 获取 APIJSON 查询白名单元数据：返回允许查询的表名、中文名称以及每张表允许的列名与中文名称，
    /// 供管理端可视化查询构造器渲染表、列、排序字段与条件字段下拉，普通用户无需手写请求 JSON。
    /// 接口只读且要求登录，不返回任何业务数据。
    /// </summary>
    /// <returns>统一响应结果，data.tables 为白名单表元数据列表。</returns>
    [HttpGet("schema")]
    public ApiResult<object?> GetSchema()
        => ApiResult<object?>.Ok(_service.GetSchema());
}
