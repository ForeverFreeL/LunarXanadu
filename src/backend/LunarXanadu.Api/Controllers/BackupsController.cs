// 数据备份控制器：提供 SQLite 数据库备份记录分页查询、手动创建备份、备份文件下载、从指定备份恢复数据库以及删除备份等接口。
// 控制器只负责权限控制、当前操作账号传递与文件响应适配；实际的 SQLite 在线备份、路径越界防护、恢复覆盖与文件清理由 BackupService 完成。
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 数据库备份控制器，挂载在 <c>api/monitor/backups</c> 路由下，所有接口要求登录。
/// 面向系统监控与运维场景管理 SQLite 数据库备份：查看历史备份列表、手动发起数据库文件备份并返回元数据、
/// 下载 .db3 备份文件、将数据库恢复到指定备份时间点，以及软删除备份记录并清理物理文件；
/// 恢复与删除属于高风险操作，分别需要独立权限并记录“数据备份”操作日志。
/// </summary>
[ApiController]
[Route("api/monitor/backups")]
[Authorize]
public class BackupsController : ControllerBase
{
    // 数据库备份应用服务：仅支持 SQLite，负责生成带时间戳和随机后缀的备份文件、校验备份根目录路径、执行在线备份与恢复以及清理文件。
    private readonly BackupService _backupService;
    // 当前登录用户上下文：为创建备份提供操作人账号，写入备份记录的 CreateBy 字段。
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入数据库备份应用服务与当前登录用户上下文：备份服务承担 SQLite 备份文件读写和恢复逻辑，用户上下文提供创建备份所需的操作人账号。
    /// </summary>
    /// <param name="backupService">SQLite 数据库备份、下载路径解析与恢复应用服务。</param>
    /// <param name="currentUser">当前请求用户上下文，提供操作人账号。</param>
    public BackupsController(BackupService backupService, ICurrentUser currentUser)
    {
        _backupService = backupService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询数据库备份记录，支持按关键字匹配备份文件名、备注或创建人，结果按编号倒序返回备份文件名、大小、备注及创建信息。
    /// 需要备份列表权限。
    /// </summary>
    /// <param name="query">分页与关键字查询参数。</param>
    /// <returns>数据库备份记录分页结果。</returns>
    [HttpGet]
    [Permission(PermissionCodes.Backup.List)]
    public async Task<ApiResult<PageResult<DbBackupDto>>> GetPage([FromQuery] DbBackupQuery query)
        => ApiResult<PageResult<DbBackupDto>>.Ok(await _backupService.GetPageAsync(query));

    /// <summary>
    /// 手动创建一次 SQLite 数据库备份：在配置的备份输出目录下生成带时间戳和随机后缀的 .db3 文件，通过 SQLite 在线备份接口复制当前数据库，
    /// 成功后保存文件大小与备注；失败时会回滚备份记录并清理残留文件。当前登录账号记为创建人，需要备份创建权限并记录“数据备份/创建数据库备份”操作日志。
    /// </summary>
    /// <param name="request">备份参数，包含可选的备注说明。</param>
    /// <returns>新创建备份的元数据，包含文件名、大小、备注和创建时间。</returns>
    [HttpPost]
    [Permission(PermissionCodes.Backup.Create)]
    [OperationLog("数据备份", "创建数据库备份")]
    public async Task<ApiResult<DbBackupDto>> Create([FromBody] CreateDbBackupRequest request)
        => ApiResult<DbBackupDto>.Ok(await _backupService.CreateAsync(request, _currentUser.Account), "备份成功");

    /// <summary>
    /// 下载指定数据库备份文件：校验备份记录存在、文件位于允许的备份根目录且物理文件仍存在后，
    /// 以 application/octet-stream 附件形式返回原始 .db3 文件内容。需要备份列表权限。
    /// </summary>
    /// <param name="id">备份记录主键。</param>
    /// <returns>备份文件的二进制下载响应；文件不存在或路径非法时由服务抛出业务异常。</returns>
    [HttpGet("{id:long}/download")]
    [Permission(PermissionCodes.Backup.List)]
    public async Task<IActionResult> Download(long id)
    {
        var (filePath, fileName) = await _backupService.GetDownloadAsync(id);
        return PhysicalFile(filePath, "application/octet-stream", fileName);
    }

    /// <summary>
    /// 使用指定备份恢复当前 SQLite 数据库：校验备份文件存在且在备份根目录内，通过 SQLite 备份接口将备份内容覆盖回当前数据库连接，
    /// 该操作会覆盖现有业务数据，仅支持 SQLite 数据库。需要备份恢复权限并记录“数据备份/恢复数据库备份”操作日志。
    /// </summary>
    /// <param name="id">用于恢复的备份记录主键。</param>
    /// <returns>统一成功响应，无返回数据。</returns>
    [HttpPost("{id:long}/restore")]
    [Permission(PermissionCodes.Backup.Restore)]
    [OperationLog("数据备份", "恢复数据库备份")]
    public async Task<ApiResult<object?>> Restore(long id)
    {
        await _backupService.RestoreAsync(id);
        return ApiResult.Ok(null, "恢复成功");
    }

    /// <summary>
    /// 删除指定数据库备份：服务先将备份记录软删除（标记 IsDeleted 并更新时间），再尽力删除备份根目录内的物理 .db3 文件，
    /// 物理文件清理失败不影响记录删除结果。需要备份删除权限并记录“数据备份/删除数据库备份”操作日志。
    /// </summary>
    /// <param name="id">待删除的备份记录主键。</param>
    /// <returns>统一成功响应，无返回数据。</returns>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Backup.Delete)]
    [OperationLog("数据备份", "删除数据库备份")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _backupService.DeleteAsync(id);
        return ApiResult.Ok(null, "删除成功");
    }
}
