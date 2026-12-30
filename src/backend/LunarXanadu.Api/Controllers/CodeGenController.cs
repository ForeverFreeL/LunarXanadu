// 代码生成控制器：基于当前 SQLite 数据库表结构，提供可生成表清单、表字段元数据、最近生成历史和单表代码生成等接口。
// 控制器负责权限校验、获取当前操作账号并包装结果；表结构读取、命名转换与实体/DTO/服务/控制器/前端页面/菜单 SQL 的模板生成由 CodeGenService 完成。
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 单表代码生成控制器，挂载在 <c>api/codegen</c> 路由下，所有接口要求登录。
/// 面向开发效率平台：枚举数据库表并给出 PascalCase 实体名建议、读取指定表字段类型与主键/可空信息、查看最近 20 条生成历史，
/// 以及按表名、实体名、模块名和菜单名一次生成后端实体/DTO/服务/控制器、前端 API 与 Vue 页面及菜单 SQL，并按配置决定是否写入输出目录。
/// </summary>
[ApiController]
[Route("api/codegen")]
[Authorize]
public class CodeGenController : ControllerBase
{
    // 代码生成应用服务：读取 SQLite 表与字段元数据，校验命名规范和整型主键限制，生成多端代码文件与菜单 SQL，并记录生成历史。
    private readonly CodeGenService _codeGenService;
    // 当前登录用户上下文：为代码生成操作提供操作人账号，写入生成历史记录的 CreateBy 字段。
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入代码生成应用服务与当前登录用户上下文：代码生成服务负责表结构探查、模板渲染与历史记录落库，用户上下文提供生成操作的操作人账号。
    /// </summary>
    /// <param name="codeGenService">单表代码生成、字段读取与生成历史应用服务。</param>
    /// <param name="currentUser">当前请求用户上下文，提供操作人账号。</param>
    public CodeGenController(CodeGenService codeGenService, ICurrentUser currentUser)
    {
        _codeGenService = codeGenService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 获取可用于代码生成的数据表清单：枚举当前 SQLite 数据库中除系统表（sqlite_ 前缀）和迁移历史表以外的普通表，
    /// 返回表名、字段数量以及按表名推导的 PascalCase 实体名建议。需要代码生成列表权限。
    /// </summary>
    /// <returns>可生成表信息列表。</returns>
    [HttpGet("tables")]
    [Permission(PermissionCodes.CodeGen.List)]
    public async Task<ApiResult<List<CodeGenTableDto>>> GetTables()
        => ApiResult<List<CodeGenTableDto>>.Ok(await _codeGenService.GetTablesAsync());

    /// <summary>
    /// 查询指定数据表的字段结构：先确认表存在，再通过 SQLite PRAGMA 读取字段名、声明数据类型、是否可为空以及是否为主键，
    /// 供代码生成配置页面预览字段映射。需要代码生成列表权限。
    /// </summary>
    /// <param name="tableName">目标数据表名称，按大小写不敏感方式匹配实际表名。</param>
    /// <returns>目标表的字段元数据列表。</returns>
    [HttpGet("tables/{tableName}/columns")]
    [Permission(PermissionCodes.CodeGen.List)]
    public async Task<ApiResult<List<CodeGenColumnDto>>> GetColumns(string tableName)
        => ApiResult<List<CodeGenColumnDto>>.Ok(await _codeGenService.GetColumnsAsync(tableName));

    /// <summary>
    /// 获取最近 20 条代码生成历史记录，按编号倒序返回每次生成的数据表、实体名、模块名、生成文件数量及操作人/时间。
    /// 需要代码生成列表权限。
    /// </summary>
    /// <returns>代码生成历史记录列表。</returns>
    [HttpGet("history")]
    [Permission(PermissionCodes.CodeGen.List)]
    public async Task<ApiResult<List<CodeGenHistoryDto>>> GetHistory()
        => ApiResult<List<CodeGenHistoryDto>>.Ok(await _codeGenService.GetHistoryAsync());

    /// <summary>
    /// 为指定单表生成整套代码：校验实体名（PascalCase）、模块名（小写字母开头且仅含小写字母、数字、下划线）与菜单名，确认目标表存在且主键为整型后，
    /// 生成实体、DTO、服务、控制器、前端 API、Vue 页面和菜单 SQL，保存生成历史并在开启 WriteFiles 时写入配置的输出目录；
    /// 当前登录账号记为操作人。需要代码生成权限并记录“代码生成/生成代码”操作日志。
    /// </summary>
    /// <param name="request">生成参数，包含表名、实体名、模块名、菜单名及可选父级菜单编号。</param>
    /// <returns>生成结果，包含表名、实体名、模块名、生成文件内容列表、菜单 SQL 与历史记录编号。</returns>
    [HttpPost("generate")]
    [Permission(PermissionCodes.CodeGen.Generate)]
    [OperationLog("代码生成", "生成代码")]
    public async Task<ApiResult<CodeGenResultDto>> Generate([FromBody] CodeGenRequest request)
        => ApiResult<CodeGenResultDto>.Ok(
            await _codeGenService.GenerateAsync(request, _currentUser.Account),
            "代码生成成功");
}
