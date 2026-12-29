using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

[ApiController]
[Route("api/system/files")]
[Authorize]
public class FilesController : ControllerBase
{
    private readonly FileService _fileService;
    private readonly ICurrentUser _currentUser;

    public FilesController(FileService fileService, ICurrentUser currentUser)
    {
        _fileService = fileService;
        _currentUser = currentUser;
    }

    [HttpGet]
    [Permission(PermissionCodes.File.List)]
    public async Task<ApiResult<PageResult<FileDto>>> GetPage([FromQuery] FileQuery query)
        => ApiResult<PageResult<FileDto>>.Ok(await _fileService.GetPageAsync(query));

    [HttpPost("upload")]
    [Permission(PermissionCodes.File.Upload)]
    [OperationLog("文件管理", "上传文件")]
    public async Task<ApiResult<FileDto>> Upload([FromForm] IFormFile? file)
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

    [HttpGet("{id:long}/download")]
    [Permission(PermissionCodes.File.List)]
    public async Task<IActionResult> Download(long id)
    {
        var info = await _fileService.GetDownloadAsync(id);
        return PhysicalFile(info.FilePath, info.ContentType, info.DownloadName);
    }

    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.File.Delete)]
    [OperationLog("文件管理", "删除文件")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _fileService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }
}
