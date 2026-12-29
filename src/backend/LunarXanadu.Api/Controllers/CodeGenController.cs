using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/codegen")]
[Authorize]
public class CodeGenController : ControllerBase
{
    private readonly CodeGenService _codeGenService;
    private readonly ICurrentUser _currentUser;

    public CodeGenController(CodeGenService codeGenService, ICurrentUser currentUser)
    {
        _codeGenService = codeGenService;
        _currentUser = currentUser;
    }

    [HttpGet("tables")]
    [Permission(PermissionCodes.CodeGen.List)]
    public async Task<ApiResult<List<CodeGenTableDto>>> GetTables()
        => ApiResult<List<CodeGenTableDto>>.Ok(await _codeGenService.GetTablesAsync());

    [HttpGet("tables/{tableName}/columns")]
    [Permission(PermissionCodes.CodeGen.List)]
    public async Task<ApiResult<List<CodeGenColumnDto>>> GetColumns(string tableName)
        => ApiResult<List<CodeGenColumnDto>>.Ok(await _codeGenService.GetColumnsAsync(tableName));

    [HttpGet("history")]
    [Permission(PermissionCodes.CodeGen.List)]
    public async Task<ApiResult<List<CodeGenHistoryDto>>> GetHistory()
        => ApiResult<List<CodeGenHistoryDto>>.Ok(await _codeGenService.GetHistoryAsync());

    [HttpPost("generate")]
    [Permission(PermissionCodes.CodeGen.Generate)]
    [OperationLog("代码生成", "生成代码")]
    public async Task<ApiResult<CodeGenResultDto>> Generate([FromBody] CodeGenRequest request)
        => ApiResult<CodeGenResultDto>.Ok(
            await _codeGenService.GenerateAsync(request, _currentUser.Account),
            "代码生成成功");
}
