// ------------------------------------------------------------
// 系统管理 · 敏感词管理控制器
// 负责敏感词词库的分页与详情查询、新增、编辑、逻辑删除，以及基于已启用词库的文本命中检测与替换。
// 路由前缀：api/system/sensitive-words；所有接口要求登录并校验 Sensitive 权限点，写操作记录操作日志。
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
/// 敏感词管理控制器（系统管理模块）。
/// 面向后台内容安全配置页面，提供未删除敏感词的分页检索、单条详情、新增、编辑和逻辑删除接口，
/// 并提供对任意文本的敏感词命中检测与掩码替换接口；词库数据由 SensitiveWordService 操作 SysSensitiveWord 表。
/// </summary>
[ApiController]
[Route("api/system/sensitive-words")]
[Authorize]
public class SensitiveWordsController : ControllerBase
{
    /// <summary>敏感词业务服务：负责词库查询、词条唯一性校验、增删改持久化，以及按启用词条进行不区分大小写的命中检测和“***”替换。</summary>
    private readonly SensitiveWordService _sensitiveWordService;

    /// <summary>当前登录用户访问器：提供操作人账号，用于写入敏感词记录的创建人、修改人以及逻辑删除审计信息。</summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入敏感词业务服务与当前登录用户访问器：前者完成词库增删改查和文本检测，
    /// 后者提供当前账号用于记录创建、修改和删除操作的审计字段。
    /// </summary>
    public SensitiveWordsController(SensitiveWordService sensitiveWordService, ICurrentUser currentUser)
    {
        _sensitiveWordService = sensitiveWordService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询未删除的敏感词列表。
    /// 支持按关键字（模糊匹配敏感词、分类或备注）、分类精确匹配和启用状态（0 禁用、1 启用）筛选，
    /// 按主键倒序分页返回敏感词条目及其创建、更新时间。
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Sensitive.List)]
    public async Task<ApiResult<PageResult<SensitiveWordDto>>> GetPage([FromQuery] SensitiveWordQuery query)
        => ApiResult<PageResult<SensitiveWordDto>>.Ok(await _sensitiveWordService.GetPageAsync(query));

    /// <summary>
    /// 按主键查询单条未删除敏感词的详细信息（词条、分类、状态、备注及审计时间）。
    /// 记录不存在或已被逻辑删除时，由业务服务抛出 404 业务异常。
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Sensitive.List)]
    public async Task<ApiResult<SensitiveWordDto>> Get(long id)
        => ApiResult<SensitiveWordDto>.Ok(await _sensitiveWordService.GetAsync(id));

    /// <summary>
    /// 新增一条敏感词。
    /// 请求体包含词条文本、可选分类、启用状态（0 禁用、1 启用）和备注；
    /// 服务会去除词条首尾空白并校验非空、不与现有未删除词条重复，以当前登录账号写入创建人，返回新记录主键。
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.Sensitive.Create)]
    [OperationLog("敏感词管理", "新增敏感词")]
    public async Task<ApiResult<long>> Create([FromBody] SaveSensitiveWordRequest request)
        => ApiResult<long>.Ok(await _sensitiveWordService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑指定主键的敏感词内容、分类、启用状态和备注。
    /// 服务会校验记录存在、词条非空且不与其它未删除词条重复（排除自身），并记录当前登录账号为修改人；
    /// 无返回数据，成功后提示“修改成功”。
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Sensitive.Update)]
    [OperationLog("敏感词管理", "编辑敏感词")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] SaveSensitiveWordRequest request)
    {
        await _sensitiveWordService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 对指定敏感词执行逻辑删除（置 IsDeleted 标记并记录修改账号和时间），不物理清除数据。
    /// 服务会先确认记录存在，无返回数据，成功后提示“删除成功”。
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Sensitive.Delete)]
    [OperationLog("敏感词管理", "删除敏感词")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _sensitiveWordService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 检测一段文本是否命中敏感词。
    /// 请求体中的 Text 为待检测文本（必填，最长 10000 字符）；服务加载全部启用且未删除的敏感词做不区分大小写的包含匹配，
    /// 返回原文、是否命中、命中的去重词条列表，以及将命中词按长度从长到短替换为“***”后的过滤文本。
    /// </summary>
    [HttpPost("check")]
    [Permission(PermissionCodes.Sensitive.Check)]
    public async Task<ApiResult<SensitiveCheckResultDto>> Check([FromBody] SensitiveCheckRequest request)
        => ApiResult<SensitiveCheckResultDto>.Ok(await _sensitiveWordService.CheckAsync(request.Text));
}
