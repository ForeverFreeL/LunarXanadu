using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/forms")]
[Authorize]
public class FormsController : ControllerBase
{
    private readonly FormService _formService;
    private readonly ICurrentUser _currentUser;

    public FormsController(FormService formService, ICurrentUser currentUser)
    {
        _formService = formService;
        _currentUser = currentUser;
    }

    [HttpGet]
    [Permission(PermissionCodes.Form.List)]
    public async Task<ApiResult<PageResult<FormDefDto>>> GetPage([FromQuery] FormDefQuery query)
        => ApiResult<PageResult<FormDefDto>>.Ok(await _formService.GetFormsPageAsync(query));

    [HttpGet("enabled")]
    [Permission(PermissionCodes.Form.Submit)]
    public async Task<ApiResult<List<FormDefDto>>> GetEnabled()
        => ApiResult<List<FormDefDto>>.Ok(await _formService.GetEnabledFormsAsync());

    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Form.List)]
    public async Task<ApiResult<FormDefDto>> Get(long id)
        => ApiResult<FormDefDto>.Ok(await _formService.GetFormAsync(id));

    [HttpPost]
    [Permission(PermissionCodes.Form.Create)]
    [OperationLog("在线表单", "新增表单")]
    public async Task<ApiResult<long>> Create([FromBody] SaveFormDefRequest request)
        => ApiResult<long>.Ok(await _formService.CreateFormAsync(request, _currentUser.Account), "新增成功");

    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Form.Update)]
    [OperationLog("在线表单", "编辑表单")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] SaveFormDefRequest request)
    {
        await _formService.UpdateFormAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Form.Delete)]
    [OperationLog("在线表单", "删除表单")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _formService.DeleteFormAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    [HttpPost("{id:long}/data")]
    [Permission(PermissionCodes.Form.Submit)]
    [OperationLog("在线表单", "提交表单数据")]
    public async Task<ApiResult<FormDataDto>> Submit(long id, [FromBody] SubmitFormDataRequest request)
        => ApiResult<FormDataDto>.Ok(
            await _formService.SubmitAsync(id, request.Data, _currentUser.Account, _currentUser.Name),
            "提交成功");

    [HttpGet("data")]
    [Permission(PermissionCodes.Form.Data)]
    public async Task<ApiResult<PageResult<FormDataDto>>> GetData([FromQuery] FormDataQuery query)
        => ApiResult<PageResult<FormDataDto>>.Ok(await _formService.GetDataPageAsync(query));

    [HttpPut("data/{id:long}")]
    [Permission(PermissionCodes.Form.Update)]
    [OperationLog("在线表单", "编辑表单数据")]
    public async Task<ApiResult<FormDataDto>> UpdateData(long id, [FromBody] SubmitFormDataRequest request)
        => ApiResult<FormDataDto>.Ok(await _formService.UpdateDataAsync(id, request.Data, _currentUser.Account), "修改成功");

    [HttpDelete("data/{id:long}")]
    [Permission(PermissionCodes.Form.Delete)]
    [OperationLog("在线表单", "删除表单数据")]
    public async Task<ApiResult<object?>> DeleteData(long id)
    {
        await _formService.DeleteDataAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    [HttpGet("data/export")]
    [Permission(PermissionCodes.Form.Data)]
    public async Task<IActionResult> ExportData([FromQuery] FormDataQuery query)
    {
        var (fileName, content) = await _formService.ExportDataCsvAsync(query);
        return File(content, "text/csv; charset=utf-8", fileName);
    }
}
