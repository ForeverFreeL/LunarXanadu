using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/monitor/backups")]
[Authorize]
public class BackupsController : ControllerBase
{
    private readonly BackupService _backupService;
    private readonly ICurrentUser _currentUser;

    public BackupsController(BackupService backupService, ICurrentUser currentUser)
    {
        _backupService = backupService;
        _currentUser = currentUser;
    }

    [HttpGet]
    [Permission(PermissionCodes.Backup.List)]
    public async Task<ApiResult<PageResult<DbBackupDto>>> GetPage([FromQuery] DbBackupQuery query)
        => ApiResult<PageResult<DbBackupDto>>.Ok(await _backupService.GetPageAsync(query));

    [HttpPost]
    [Permission(PermissionCodes.Backup.Create)]
    [OperationLog("数据备份", "创建数据库备份")]
    public async Task<ApiResult<DbBackupDto>> Create([FromBody] CreateDbBackupRequest request)
        => ApiResult<DbBackupDto>.Ok(await _backupService.CreateAsync(request, _currentUser.Account), "备份成功");

    [HttpGet("{id:long}/download")]
    [Permission(PermissionCodes.Backup.List)]
    public async Task<IActionResult> Download(long id)
    {
        var (filePath, fileName) = await _backupService.GetDownloadAsync(id);
        return PhysicalFile(filePath, "application/octet-stream", fileName);
    }

    [HttpPost("{id:long}/restore")]
    [Permission(PermissionCodes.Backup.Restore)]
    [OperationLog("数据备份", "恢复数据库备份")]
    public async Task<ApiResult<object?>> Restore(long id)
    {
        await _backupService.RestoreAsync(id);
        return ApiResult.Ok(null, "恢复成功");
    }

    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Backup.Delete)]
    [OperationLog("数据备份", "删除数据库备份")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _backupService.DeleteAsync(id);
        return ApiResult.Ok(null, "删除成功");
    }
}
