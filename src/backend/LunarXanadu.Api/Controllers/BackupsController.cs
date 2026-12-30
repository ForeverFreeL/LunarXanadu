// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/BackupsController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// BackupsController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/BackupsController.cs）
/// </summary>
[ApiController]
[Route("api/monitor/backups")]
[Authorize]
public class BackupsController : ControllerBase
{
    private readonly BackupService _backupService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 BackupsController 实例及其依赖
    /// </summary>
    public BackupsController(BackupService backupService, ICurrentUser currentUser)
    {
        _backupService = backupService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询（BackupsController.GetPage）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.Backup.List)]
    public async Task<ApiResult<PageResult<DbBackupDto>>> GetPage([FromQuery] DbBackupQuery query)
        => ApiResult<PageResult<DbBackupDto>>.Ok(await _backupService.GetPageAsync(query));

    /// <summary>
    /// 创建（BackupsController.Create）
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.Backup.Create)]
    [OperationLog("数据备份", "创建数据库备份")]
    public async Task<ApiResult<DbBackupDto>> Create([FromBody] CreateDbBackupRequest request)
        => ApiResult<DbBackupDto>.Ok(await _backupService.CreateAsync(request, _currentUser.Account), "备份成功");

    /// <summary>
    /// 下载（BackupsController.Download）
    /// </summary>
    [HttpGet("{id:long}/download")]
    [Permission(PermissionCodes.Backup.List)]
    public async Task<IActionResult> Download(long id)
    {
        var (filePath, fileName) = await _backupService.GetDownloadAsync(id);
        return PhysicalFile(filePath, "application/octet-stream", fileName);
    }

    /// <summary>
    /// 处理 Restore 相关业务逻辑（BackupsController.Restore）
    /// </summary>
    [HttpPost("{id:long}/restore")]
    [Permission(PermissionCodes.Backup.Restore)]
    [OperationLog("数据备份", "恢复数据库备份")]
    public async Task<ApiResult<object?>> Restore(long id)
    {
        await _backupService.RestoreAsync(id);
        return ApiResult.Ok(null, "恢复成功");
    }

    /// <summary>
    /// 删除（BackupsController.Delete）
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Backup.Delete)]
    [OperationLog("数据备份", "删除数据库备份")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _backupService.DeleteAsync(id);
        return ApiResult.Ok(null, "删除成功");
    }
}
