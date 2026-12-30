// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/FormsController.cs（Web API 控制器、中间件、过滤器与后台服务）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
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
/// FormsController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/FormsController.cs）
/// </summary>
[ApiController]
[Route("api/system/forms")]
[Authorize]
public class FormsController : ControllerBase
{
    private readonly FormService _formService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 FormsController 实例及其依赖
    /// </summary>
    public FormsController(FormService formService, ICurrentUser currentUser)
    {
        _formService = formService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询（FormsController.GetPage）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Form.List)]
    public async Task<ApiResult<PageResult<FormDefDto>>> GetPage([FromQuery] FormDefQuery query)
        => ApiResult<PageResult<FormDefDto>>.Ok(await _formService.GetFormsPageAsync(query));

    /// <summary>
    /// 获取已启用（FormsController.GetEnabled）
    /// </summary>
    [HttpGet("enabled")]
    [Permission(PermissionCodes.Form.Submit)]
    public async Task<ApiResult<List<FormDefDto>>> GetEnabled()
        => ApiResult<List<FormDefDto>>.Ok(await _formService.GetEnabledFormsAsync());

    /// <summary>
    /// 获取（FormsController.Get）
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Form.List)]
    public async Task<ApiResult<FormDefDto>> Get(long id)
        => ApiResult<FormDefDto>.Ok(await _formService.GetFormAsync(id));

    /// <summary>
    /// 创建（FormsController.Create）
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.Form.Create)]
    [OperationLog("在线表单", "新增表单")]
    public async Task<ApiResult<long>> Create([FromBody] SaveFormDefRequest request)
        => ApiResult<long>.Ok(await _formService.CreateFormAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 更新（FormsController.Update）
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
    /// 删除（FormsController.Delete）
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
    /// 处理 Submit 相关业务逻辑（FormsController.Submit）
    /// </summary>
    [HttpPost("{id:long}/data")]
    [Permission(PermissionCodes.Form.Submit)]
    [OperationLog("在线表单", "提交表单数据")]
    public async Task<ApiResult<FormDataDto>> Submit(long id, [FromBody] SubmitFormDataRequest request)
        => ApiResult<FormDataDto>.Ok(
            await _formService.SubmitAsync(id, request.Data, _currentUser.Account, _currentUser.Name),
            "提交成功");

    /// <summary>
    /// 获取数据（FormsController.GetData）
    /// </summary>
    [HttpGet("data")]
    [Permission(PermissionCodes.Form.Data)]
    public async Task<ApiResult<PageResult<FormDataDto>>> GetData([FromQuery] FormDataQuery query)
        => ApiResult<PageResult<FormDataDto>>.Ok(await _formService.GetDataPageAsync(query));

    /// <summary>
    /// 更新数据（FormsController.UpdateData）
    /// </summary>
    [HttpPut("data/{id:long}")]
    [Permission(PermissionCodes.Form.Update)]
    [OperationLog("在线表单", "编辑表单数据")]
    public async Task<ApiResult<FormDataDto>> UpdateData(long id, [FromBody] SubmitFormDataRequest request)
        => ApiResult<FormDataDto>.Ok(await _formService.UpdateDataAsync(id, request.Data, _currentUser.Account), "修改成功");

    /// <summary>
    /// 删除数据（FormsController.DeleteData）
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
    /// 导出数据（FormsController.ExportData）
    /// </summary>
    [HttpGet("data/export")]
    [Permission(PermissionCodes.Form.Data)]
    public async Task<IActionResult> ExportData([FromQuery] FormDataQuery query)
    {
        var (fileName, content) = await _formService.ExportDataCsvAsync(query);
        return File(content, "text/csv; charset=utf-8", fileName);
    }
}
