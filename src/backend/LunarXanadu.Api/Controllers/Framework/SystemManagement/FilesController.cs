// 文件管理控制器：提供系统文件的分页检索、上传、下载与软删除接口，下载时按系统水印配置决定是否为文本文件附加水印。
// 上传文件由 FileService 校验大小、扩展名与文件名，并以年度月份目录与随机存储名落到当前文件存储提供方。
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers.Framework.SystemManagement;

/// <summary>
/// 文件控制器，挂载在 <c>api/system/files</c> 路由下，属于系统管理模块的附件/文件中心。
/// 负责文件元数据的条件分页查询、通过 multipart 表单上传文件、按编号流式下载（对 .txt/.csv 文本可按水印配置追加水印标记）
/// 以及软删除文件并清理底层存储；上传、删除会记录操作人并写入“文件管理”操作日志。
/// </summary>
[ApiController]
[Route("api/system/files")]
[Authorize]
public class FilesController : ControllerBase
{
    // 文件应用服务：负责存储配置校验、上传落盘与元数据入库、下载读取与水印处理，以及软删除和物理文件清理。
    private readonly FileService _fileService;
    // 当前登录用户访问器：提供操作人账号，写入文件记录的创建人以及删除时的更新人，便于追溯文件来源。
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入文件控制器依赖：<paramref name="fileService"/> 承担文件上传、下载、查询与删除的全部业务逻辑，
    /// <paramref name="currentUser"/> 用于获取当前登录账号以记录文件创建/删除审计信息。
    /// </summary>
    public FilesController(FileService fileService, ICurrentUser currentUser)
    {
        _fileService = fileService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询文件列表：<paramref name="query"/> 支持按原始文件名与所在目录关键字模糊匹配、按目录层级筛选（含全部子目录）、
    /// 按扩展名精确筛选（忽略大小写与首尾空白），按编号倒序返回未删除文件的名称、所在目录、大小、类型、访问地址及上传信息。
    /// </summary>
    [HttpGet]
    [Permission(PermissionCodes.File.List)]
    public async Task<ApiResult<PageResult<FileDto>>> GetPage([FromQuery] FileQuery query)
        => ApiResult<PageResult<FileDto>>.Ok(await _fileService.GetPageAsync(query));

    /// <summary>
    /// 获取文件目录树总览：按 sys_file.relative_path 聚合出多级目录结构，每个目录节点返回直属文件数与累计文件数，
    /// 供文件管理页左侧目录树按层级展示与筛选；需文件列表权限。
    /// </summary>
    [HttpGet("directories")]
    [Permission(PermissionCodes.File.List)]
    public async Task<ApiResult<FileDirectoryOverviewDto>> GetDirectories()
        => ApiResult<FileDirectoryOverviewDto>.Ok(await _fileService.GetDirectoryOverviewAsync());

    /// <summary>
    /// 上传单个文件：通过表单字段 <paramref name="file"/> 接收文件流、原始文件名、内容类型与大小；
    /// 可选表单字段 <paramref name="bizType"/> 与 <paramref name="bizId"/> 用于把文件挂接到上游业务单据
    /// （如 form_data、pay_order、approval_instance），两者须同时提供并由服务层校验当前用户访问权限；
    /// 可选表单字段 <paramref name="relativePath"/> 用于文件夹上传时保留父级目录相对路径。
    /// 未选择文件或文件为空时直接抛出业务异常；服务层进一步校验最大体积、文件名长度、必须带扩展名以及扩展名白名单，
    /// 成功后保存到文件存储并生成 <c>/api/system/files/{id}/download</c> 访问地址，返回文件元数据。
    /// 该操作需要文件上传权限并记录“文件管理/上传文件”操作日志。
    /// </summary>
    [HttpPost("upload")]
    [Permission(PermissionCodes.File.Upload)]
    [OperationLog("文件管理", "上传文件")]
    public async Task<ApiResult<FileDto>> Upload(
        IFormFile? file,
        [FromForm] string? bizType = null,
        [FromForm] long? bizId = null,
        [FromForm] string? relativePath = null)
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
            _currentUser.Account,
            bizType,
            bizId,
            relativePath);
        return ApiResult<FileDto>.Ok(result, "上传成功");
    }

    /// <summary>
    /// 获取文件结构化预览内容：支持 doc/docx/xls/xlsx 文档与 zip/rar 压缩包目录解析，
    /// 返回统一预览模型供前端只读展示；同样需要文件列表权限并复核业务关联访问权限。
    /// 图片、PDF、文本、CSV、Markdown 由前端通过下载接口读取 Blob 直接渲染，无需调用本接口。
    /// </summary>
    [HttpGet("{id:long}/preview")]
    [Permission(PermissionCodes.File.List)]
    public async Task<ApiResult<FilePreviewDto>> Preview(long id)
        => ApiResult<FilePreviewDto>.Ok(await _fileService.GetPreviewAsync(id));

    /// <summary>
    /// 下载指定文件：根据 <paramref name="id"/> 查找未删除文件记录并从存储提供方打开读取流，以原始文件名和内容类型返回二进制文件响应。
    /// 若文件为 .txt 或 .csv 且系统配置启用了展示水印，会在文本末尾追加一行水印标记后再返回；文件不存在时抛出 404 业务异常。
    /// </summary>
    [HttpGet("{id:long}/download")]
    [Permission(PermissionCodes.File.List)]
    public async Task<IActionResult> Download(long id)
    {
        var info = await _fileService.GetDownloadAsync(id);
        return File(info.Stream, info.ContentType, info.DownloadName);
    }

    /// <summary>
    /// 删除指定文件：根据 <paramref name="id"/> 将文件记录标记为已删除并记录删除操作人，同时尝试清理底层存储中的物理文件；
    /// 物理文件删除失败只记录警告日志，不影响业务删除结果。该操作需要文件删除权限并记录“文件管理/删除文件”操作日志。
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
