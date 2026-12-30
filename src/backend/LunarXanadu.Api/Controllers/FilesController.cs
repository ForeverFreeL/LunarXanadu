// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/FilesController.cs（Web API 控制器、中间件、过滤器与后台服务）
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
/// FilesController：Web API 控制器（src/backend/LunarXanadu.Api/Controllers/FilesController.cs）
/// </summary>
[ApiController]
[Route("api/system/files")]
[Authorize]
public class FilesController : ControllerBase
{
    private readonly FileService _fileService;
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：初始化 FilesController 实例及其依赖
    /// </summary>
    public FilesController(FileService fileService, ICurrentUser currentUser)
    {
        _fileService = fileService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询（FilesController.GetPage）
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.File.List)]
    public async Task<ApiResult<PageResult<FileDto>>> GetPage([FromQuery] FileQuery query)
        => ApiResult<PageResult<FileDto>>.Ok(await _fileService.GetPageAsync(query));

    /// <summary>
    /// 上传（FilesController.Upload）
    /// </summary>
    [HttpPost("upload")]
    [Permission(PermissionCodes.File.Upload)]
    [OperationLog("文件管理", "上传文件")]
    public async Task<ApiResult<FileDto>> Upload(IFormFile? file)
    {
        if (file is null || file.Length == 0)
        {
            throw new BusinessException("请选择要上传的文件");
        }

        await using var stream = file.OpenReadStream();
        var result = await _fileService.UploadAsync(
            stream,
            file.FileName,
            file.ContentType,
            file.Length,
            _currentUser.Account);
        return ApiResult<FileDto>.Ok(result, "上传成功");
    }

    /// <summary>
    /// 下载（FilesController.Download）
    /// </summary>
    [HttpGet("{id:long}/download")]
    [Permission(PermissionCodes.File.List)]
    public async Task<IActionResult> Download(long id)
    {
        var info = await _fileService.GetDownloadAsync(id);
        return File(info.Stream, info.ContentType, info.DownloadName);
    }

    /// <summary>
    /// 删除（FilesController.Delete）
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.File.Delete)]
    [OperationLog("文件管理", "删除文件")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _fileService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }
}
