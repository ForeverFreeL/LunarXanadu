// ------------------------------------------------------------
// 在线表单模块 API 控制器（路由前缀：api/system/forms）。
// 负责表单定义的维护与查询、启用表单列表、表单数据填报与维护，以及按表单导出 CSV 数据。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers.Modules.Workflow;

/// <summary>
/// 在线表单模块的控制器，对外提供表单定义与表单数据两类接口。
/// 表单定义侧包括分页查询、启用表单列表、单条查看、新增、编辑和删除；
/// 表单数据侧包括数据提交、分页查询、编辑、删除，以及按指定表单导出 CSV 数据。
/// 所有接口要求登录，并按表单权限码（查询、创建、编辑、删除、提交、数据）授权；写操作由操作日志过滤器记录审计信息。
/// </summary>
[ApiController]
[Route("api/system/forms")]
[Authorize]
public class FormsController : ControllerBase
{
    /// <summary>
    /// 在线表单业务服务：负责表单定义的编码唯一性与字段结构校验、表单数据提交与更新、CSV 导出内容生成。
    /// </summary>
    private readonly FormService _formService;

    /// <summary>
    /// 当前请求的登录用户信息：创建、编辑、删除与提交时提供操作账号，提交数据时另提供提交人姓名。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：注入在线表单业务服务（表单定义、表单数据及 CSV 导出逻辑）和当前请求用户上下文（读取操作账号与提交人姓名）。
    /// </summary>
    public FormsController(FormService formService, ICurrentUser currentUser)
    {
        _formService = formService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询未删除的在线表单定义。query 支持按状态 Status 过滤，并可用 Keyword 模糊匹配表单名称、编码或说明；
    /// 结果按 ID 倒序返回表单分页列表（含字段定义 SchemaJson、启停状态与创建/更新时间），用于后台表单管理列表。
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Form.List)]
    public async Task<ApiResult<PageResult<FormDefDto>>> GetPage([FromQuery] FormDefQuery query)
        => ApiResult<PageResult<FormDefDto>>.Ok(await _formService.GetFormsPageAsync(query));

    /// <summary>
    /// 查询所有处于启用状态（Status = 1）且未删除的表单定义，按 ID 倒序返回；
    /// 供前端表单填报页面列出当前可提交的表单，不包含已停用或已删除的表单。
    /// </summary>
    [HttpGet("enabled")]
    [Permission(PermissionCodes.Form.Submit)]
    public async Task<ApiResult<List<FormDefDto>>> GetEnabled()
        => ApiResult<List<FormDefDto>>.Ok(await _formService.GetEnabledFormsAsync());

    /// <summary>
    /// 运行时获取在线表单定义：供菜单关联的在线表单页面与按钮弹窗加载表单设计内容；
    /// 仅超级管理员、拥有该表单关联菜单/按钮授权的用户或拥有表单提交权限的用户可访问。
    /// </summary>
    [HttpGet("runtime/{formId:long}")]
    public async Task<ApiResult<FormDefDto>> GetRuntimeForm(long formId)
    {
        await _formService.EnsureRuntimeAccessAsync(formId, _currentUser.RequireUserId(), _currentUser.IsSuperAdmin);
        return ApiResult<FormDefDto>.Ok(await _formService.GetFormAsync(formId));
    }

    /// <summary>
    /// 运行时提交在线表单数据：供菜单关联的在线表单页面与按钮弹窗提交表单，校验访问权限后沿用普通表单提交校验与审批自动发起逻辑。
    /// </summary>
    [HttpPost("runtime/{formId:long}/data")]
    public async Task<ApiResult<FormDataDto>> SubmitRuntimeForm(long formId, [FromBody] SubmitFormDataRequest request)
    {
        await _formService.EnsureRuntimeAccessAsync(formId, _currentUser.RequireUserId(), _currentUser.IsSuperAdmin);
        return ApiResult<FormDataDto>.Ok(
            await _formService.SubmitAsync(formId, request.Data, _currentUser.Account, _currentUser.Name),
            "提交成功");
    }

    /// <summary>
    /// 按表单 ID 获取单个未删除表单定义的完整配置（名称、编码、说明、字段定义 JSON、启停状态等）；
    /// 记录不存在或已软删除时由服务层抛出 404 业务异常，前端据此展示表单设计或编辑详情。
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Form.List)]
    public async Task<ApiResult<FormDefDto>> Get(long id)
        => ApiResult<FormDefDto>.Ok(await _formService.GetFormAsync(id));

    /// <summary>
    /// 新增一张在线表单定义。request 包含表单名称、唯一编码、说明、字段定义 JSON 和启停状态；
    /// 服务层会校验编码未被占用，并校验字段定义的结构、字段标识格式与唯一性、字段类型及下拉选项；
    /// 成功后返回新表单 ID，并以当前登录账号记录创建人，同时写入“在线表单/新增表单”操作日志。
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.Form.Create)]
    [OperationLog("在线表单", "新增表单")]
    public async Task<ApiResult<long>> Create([FromBody] SaveFormDefRequest request)
        => ApiResult<long>.Ok(await _formService.CreateFormAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑指定表单定义，request 可更新名称、编码、说明、字段定义与状态；
    /// 服务层确认表单存在且编码未与其他表单冲突，并重新校验、规范化字段定义后更新修改人与修改时间。
    /// 操作成功后返回修改成功（不返回表单详情），并写入“在线表单/编辑表单”操作日志。
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Form.Update)]
    [OperationLog("在线表单", "编辑表单")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] SaveFormDefRequest request)
    {
        await _formService.UpdateFormAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除指定表单定义（软删除）。若该表单下仍存在未删除的提交数据，服务层会拒绝删除并提示改为停用，避免误删业务数据；
    /// 删除时记录当前操作账号与删除时间，成功后返回删除成功，并写入“在线表单/删除表单”操作日志。
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Form.Delete)]
    [OperationLog("在线表单", "删除表单")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _formService.DeleteFormAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 向指定表单提交一份新数据。id 为目标表单 ID，request.Data 为按字段标识组织的 JSON 对象；
    /// 仅启用状态的表单允许提交，服务层按表单字段定义校验必填项、字段类型、下拉选项与长度，规范化后保存数据，
    /// 提交人优先取当前用户姓名（缺失时回退账号），返回新生成的表单数据（含提交人、提交时间和数据 JSON）。
    /// 操作成功后写入“在线表单/提交表单数据”操作日志。
    /// </summary>
    [HttpPost("{id:long}/data")]
    [Permission(PermissionCodes.Form.Submit)]
    [OperationLog("在线表单", "提交表单数据")]
    public async Task<ApiResult<FormDataDto>> Submit(long id, [FromBody] SubmitFormDataRequest request)
        => ApiResult<FormDataDto>.Ok(
            await _formService.SubmitAsync(id, request.Data, _currentUser.Account, _currentUser.Name),
            "提交成功");

    /// <summary>
    /// 分页查询表单提交数据。query.FormId 可限定某一张表单，Keyword 可模糊匹配表单编码、提交人或数据 JSON；
    /// 返回分页数据列表，并补充每条数据所属表单的名称与字段值 JSON，供后台数据列表按表单查看。
    /// </summary>
    [HttpGet("data")]
    [Permission(PermissionCodes.Form.Data)]
    public async Task<ApiResult<PageResult<FormDataDto>>> GetData([FromQuery] FormDataQuery query)
        => ApiResult<PageResult<FormDataDto>>.Ok(await _formService.GetDataPageAsync(query));

    /// <summary>
    /// 编辑指定 ID 的已提交表单数据。request.Data 为新的完整表单数据 JSON；服务层要求数据未删除且所属表单仍为启用状态，
    /// 按当前表单字段定义重新校验并覆盖数据内容，同时记录修改账号与修改时间，返回更新后的表单数据 DTO。
    /// 操作成功后写入“在线表单/编辑表单数据”操作日志。
    /// </summary>
    [HttpPut("data/{id:long}")]
    [Permission(PermissionCodes.Form.Update)]
    [OperationLog("在线表单", "编辑表单数据")]
    public async Task<ApiResult<FormDataDto>> UpdateData(long id, [FromBody] SubmitFormDataRequest request)
        => ApiResult<FormDataDto>.Ok(await _formService.UpdateDataAsync(id, request.Data, _currentUser.Account), "修改成功");

    /// <summary>
    /// 软删除指定 ID 的表单提交数据，仅写入删除标记、操作账号与更新时间，不物理清除记录；
    /// 数据不存在或已删除时由服务层抛出 404 业务异常，成功后返回删除成功并写入“在线表单/删除表单数据”操作日志。
    /// </summary>
    [HttpDelete("data/{id:long}")]
    [Permission(PermissionCodes.Form.Delete)]
    [OperationLog("在线表单", "删除表单数据")]
    public async Task<ApiResult<object?>> DeleteData(long id)
    {
        await _formService.DeleteDataAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 按当前查询条件导出表单提交数据为 CSV 文件。必须通过 query.FormId 指定目标表单（未指定会抛业务异常），
    /// 可按 Keyword 过滤表单编码、提交人或数据内容；服务层按表单字段定义的标签生成中文表头，按 ID 倒序最多导出 5000 条，
    /// 开关字段转换为“是/否”，输出带 UTF-8 BOM 并做 CSV 转义与公式注入防护的内容。
    /// 返回 text/csv; charset=utf-8 文件下载，文件名由表单编码和时间戳组成。
    /// </summary>
    [HttpGet("data/export")]
    [Permission(PermissionCodes.Form.Data)]
    public async Task<IActionResult> ExportData([FromQuery] FormDataQuery query)
    {
        var (fileName, content) = await _formService.ExportDataCsvAsync(query);
        return File(content, "text/csv; charset=utf-8", fileName);
    }
}
