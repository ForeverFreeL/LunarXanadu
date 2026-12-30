// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/CodeGenController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// CodeGenController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/CodeGenController.cs）
/// </summary>
[ApiController]
[Route("api/codegen")]
[Authorize]
public class CodeGenController : ControllerBase
{
    private readonly CodeGenService _codeGenService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 CodeGenController 实例及其依赖
    /// </summary>
    public CodeGenController(CodeGenService codeGenService, ICurrentUser currentUser)
    {
        _codeGenService = codeGenService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 获取表（CodeGenController.GetTables）
    /// </summary>
    [HttpGet("tables")]
    [Permission(PermissionCodes.CodeGen.List)]
    public async Task<ApiResult<List<CodeGenTableDto>>> GetTables()
        => ApiResult<List<CodeGenTableDto>>.Ok(await _codeGenService.GetTablesAsync());

    /// <summary>
    /// 获取表格列（CodeGenController.GetColumns）
    /// </summary>
    [HttpGet("tables/{tableName}/columns")]
    [Permission(PermissionCodes.CodeGen.List)]
    public async Task<ApiResult<List<CodeGenColumnDto>>> GetColumns(string tableName)
        => ApiResult<List<CodeGenColumnDto>>.Ok(await _codeGenService.GetColumnsAsync(tableName));

    /// <summary>
    /// 获取历史（CodeGenController.GetHistory）
    /// </summary>
    [HttpGet("history")]
    [Permission(PermissionCodes.CodeGen.List)]
    public async Task<ApiResult<List<CodeGenHistoryDto>>> GetHistory()
        => ApiResult<List<CodeGenHistoryDto>>.Ok(await _codeGenService.GetHistoryAsync());

    /// <summary>
    /// 生成（CodeGenController.Generate）
    /// </summary>
    [HttpPost("generate")]
    [Permission(PermissionCodes.CodeGen.Generate)]
    [OperationLog("代码生成", "生成代码")]
    public async Task<ApiResult<CodeGenResultDto>> Generate([FromBody] CodeGenRequest request)
        => ApiResult<CodeGenResultDto>.Ok(
            await _codeGenService.GenerateAsync(request, _currentUser.Account),
            "代码生成成功");
}
