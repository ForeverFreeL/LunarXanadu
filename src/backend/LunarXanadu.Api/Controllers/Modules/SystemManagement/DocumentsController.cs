// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/Modules/SystemManagement/DocumentsController.cs（文档中心控制器）
// 主要职责：提供文档分类树/修改记录、标签、文档列表/创建/编辑/回收站/批量操作/下载、
//           文档权限、分享管理、统计报表与公开分享访问接口，按权限码与登录状态进行访问控制。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Application.Services.Modules.SystemManagement;
using LunarXanadu.Application.Services.Framework.SystemManagement;

namespace LunarXanadu.Api.Controllers.Modules.SystemManagement;

/// <summary>
/// 文档中心控制器，挂载在 api/doc 路由下；管理接口要求登录并按权限码校验，公开分享查看/下载接口允许匿名访问。
/// </summary>
[ApiController]
[Route("api/doc")]
[Authorize]
public class DocumentsController : ControllerBase
{
    /// <summary>文档中心应用服务。</summary>
    private readonly DocumentService _documentService;
    /// <summary>当前登录用户上下文。</summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>构造函数：注入文档中心服务与当前用户上下文。</summary>
    public DocumentsController(DocumentService documentService, ICurrentUser currentUser)
    {
        _documentService = documentService;
        _currentUser = currentUser;
    }

    /// <summary>查询文档分类树（含分类下文档数量）。</summary>
    [HttpGet("categories")]
    [Permission(PermissionCodes.Document.List)]
    public async Task<ApiResult<List<DocCategoryDto>>> GetCategories()
        => ApiResult<List<DocCategoryDto>>.Ok(await _documentService.GetCategoryTreeAsync());

    /// <summary>新增文档分类。</summary>
    [HttpPost("categories")]
    [Permission(PermissionCodes.Document.Create)]
    [OperationLog("文档中心", "新增分类")]
    public async Task<ApiResult<long>> CreateCategory([FromBody] SaveDocCategoryRequest request)
        => ApiResult<long>.Ok(await _documentService.CreateCategoryAsync(request), "新增成功");

    /// <summary>编辑文档分类。</summary>
    [HttpPut("categories/{id:long}")]
    [Permission(PermissionCodes.Document.Update)]
    [OperationLog("文档中心", "编辑分类")]
    public async Task<ApiResult<object?>> UpdateCategory(long id, [FromBody] SaveDocCategoryRequest request)
    {
        await _documentService.UpdateCategoryAsync(id, request);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>删除文档分类。</summary>
    [HttpDelete("categories/{id:long}")]
    [Permission(PermissionCodes.Document.Delete)]
    [OperationLog("文档中心", "删除分类")]
    public async Task<ApiResult<object?>> DeleteCategory(long id)
    {
        await _documentService.DeleteCategoryAsync(id);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>查询分类修改记录。</summary>
    [HttpGet("categories/{id:long}/logs")]
    [Permission(PermissionCodes.Document.List)]
    public async Task<ApiResult<List<DocCategoryLogDto>>> GetCategoryLogs(long id)
        => ApiResult<List<DocCategoryLogDto>>.Ok(await _documentService.GetCategoryLogsAsync(id));

    /// <summary>查询文档标签列表。</summary>
    [HttpGet("tags")]
    [Permission(PermissionCodes.Document.List)]
    public async Task<ApiResult<List<DocTagDto>>> GetTags()
        => ApiResult<List<DocTagDto>>.Ok(await _documentService.GetTagsAsync());

    /// <summary>新增文档标签。</summary>
    [HttpPost("tags")]
    [Permission(PermissionCodes.Document.Create)]
    [OperationLog("文档中心", "新增标签")]
    public async Task<ApiResult<long>> CreateTag([FromBody] SaveDocTagRequest request)
        => ApiResult<long>.Ok(await _documentService.CreateTagAsync(request), "新增成功");

    /// <summary>编辑文档标签。</summary>
    [HttpPut("tags/{id:long}")]
    [Permission(PermissionCodes.Document.Update)]
    [OperationLog("文档中心", "编辑标签")]
    public async Task<ApiResult<object?>> UpdateTag(long id, [FromBody] SaveDocTagRequest request)
    {
        await _documentService.UpdateTagAsync(id, request);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>删除文档标签。</summary>
    [HttpDelete("tags/{id:long}")]
    [Permission(PermissionCodes.Document.Delete)]
    [OperationLog("文档中心", "删除标签")]
    public async Task<ApiResult<object?>> DeleteTag(long id)
    {
        await _documentService.DeleteTagAsync(id);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>分页查询文档（支持回收站模式、分类、标签、状态、类型与关键字筛选）。</summary>
    [HttpGet("documents")]
    [Permission(PermissionCodes.Document.List)]
    public async Task<ApiResult<PageResult<DocItemDto>>> GetDocuments([FromQuery] DocItemQuery query)
        => ApiResult<PageResult<DocItemDto>>.Ok(await _documentService.GetDocumentsAsync(query));

    /// <summary>查询单个文档详情并记录查看日志。</summary>
    [HttpGet("documents/{id:long}")]
    [Permission(PermissionCodes.Document.List)]
    public async Task<ApiResult<DocItemDto>> GetDocument(long id)
        => ApiResult<DocItemDto>.Ok(await _documentService.GetDocumentAsync(id));

    /// <summary>上传文件后创建文档元数据。</summary>
    [HttpPost("documents")]
    [Permission(PermissionCodes.Document.Create)]
    [OperationLog("文档中心", "上传文档")]
    public async Task<ApiResult<long>> CreateDocument([FromBody] SaveDocItemRequest request)
        => ApiResult<long>.Ok(await _documentService.CreateDocumentAsync(request), "新增成功");

    /// <summary>编辑文档元数据、标签与分类。</summary>
    [HttpPut("documents/{id:long}")]
    [Permission(PermissionCodes.Document.Update)]
    [OperationLog("文档中心", "编辑文档")]
    public async Task<ApiResult<object?>> UpdateDocument(long id, [FromBody] SaveDocItemRequest request)
    {
        await _documentService.UpdateDocumentAsync(id, request);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>删除文档进入回收站。</summary>
    [HttpDelete("documents/{id:long}")]
    [Permission(PermissionCodes.Document.Delete)]
    [OperationLog("文档中心", "删除文档")]
    public async Task<ApiResult<object?>> DeleteDocument(long id)
    {
        await _documentService.DeleteDocumentAsync(id);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>从回收站恢复文档。</summary>
    [HttpPost("documents/{id:long}/restore")]
    [Permission(PermissionCodes.Document.Delete)]
    [OperationLog("文档中心", "恢复文档")]
    public async Task<ApiResult<object?>> RestoreDocument(long id)
    {
        await _documentService.RestoreDocumentAsync(id);
        return ApiResult.Ok(null, "已恢复");
    }

    /// <summary>彻底删除回收站文档。</summary>
    [HttpDelete("documents/{id:long}/purge")]
    [Permission(PermissionCodes.Document.Delete)]
    [OperationLog("文档中心", "彻底删除文档")]
    public async Task<ApiResult<object?>> PurgeDocument(long id)
    {
        await _documentService.PurgeDocumentAsync(id);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>批量删除（移入回收站）。</summary>
    [HttpPost("documents/batch/delete")]
    [Permission(PermissionCodes.Document.Delete)]
    [OperationLog("文档中心", "批量删除文档")]
    public async Task<ApiResult<object?>> BatchDelete([FromBody] DocBatchRequest request)
    {
        await _documentService.BatchDeleteAsync(request.Ids ?? []);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>批量恢复回收站文档。</summary>
    [HttpPost("documents/batch/restore")]
    [Permission(PermissionCodes.Document.Delete)]
    [OperationLog("文档中心", "批量恢复文档")]
    public async Task<ApiResult<object?>> BatchRestore([FromBody] DocBatchRequest request)
    {
        await _documentService.BatchRestoreAsync(request.Ids ?? []);
        return ApiResult.Ok(null, "恢复成功");
    }

    /// <summary>批量彻底删除回收站文档。</summary>
    [HttpPost("documents/batch/purge")]
    [Permission(PermissionCodes.Document.Delete)]
    [OperationLog("文档中心", "批量彻底删除文档")]
    public async Task<ApiResult<object?>> BatchPurge([FromBody] DocBatchRequest request)
    {
        await _documentService.BatchPurgeAsync(request.Ids ?? []);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>批量转移文档分类。</summary>
    [HttpPost("documents/batch/move")]
    [Permission(PermissionCodes.Document.Update)]
    [OperationLog("文档中心", "批量转移文档")]
    public async Task<ApiResult<object?>> BatchMove([FromBody] DocBatchRequest request)
    {
        await _documentService.BatchMoveAsync(request.Ids ?? [], request.CategoryId);
        return ApiResult.Ok(null, "转移成功");
    }

    /// <summary>批量下载文档为 ZIP 压缩包。</summary>
    [HttpPost("documents/batch/download")]
    [Permission(PermissionCodes.Document.List)]
    public async Task<IActionResult> BatchDownload([FromBody] DocBatchRequest request)
    {
        var (content, fileName) = await _documentService.BatchDownloadAsync(request.Ids ?? []);
        return File(content, "application/zip", fileName);
    }

    /// <summary>下载单个文档内容。</summary>
    [HttpGet("documents/{id:long}/download")]
    [Permission(PermissionCodes.Document.List)]
    public async Task<IActionResult> DownloadDocument(long id)
    {
        var info = await _documentService.DownloadDocumentAsync(id);
        return File(info.Stream, info.ContentType, info.DownloadName);
    }

    /// <summary>查询文档权限列表。</summary>
    [HttpGet("documents/{id:long}/permissions")]
    [Permission(PermissionCodes.Document.List)]
    public async Task<ApiResult<List<DocPermissionDto>>> GetPermissions(long id)
        => ApiResult<List<DocPermissionDto>>.Ok(await _documentService.GetPermissionsAsync(id));

    /// <summary>新增或更新文档权限项。</summary>
    [HttpPost("documents/{id:long}/permissions")]
    [Permission(PermissionCodes.Document.Permission)]
    [OperationLog("文档中心", "保存文档权限")]
    public async Task<ApiResult<long>> SavePermission(long id, [FromBody] SaveDocPermissionRequest request)
        => ApiResult<long>.Ok(await _documentService.SavePermissionAsync(id, request), "保存成功");

    /// <summary>删除文档权限项。</summary>
    [HttpDelete("permissions/{permissionId:long}")]
    [Permission(PermissionCodes.Document.Permission)]
    [OperationLog("文档中心", "删除文档权限")]
    public async Task<ApiResult<object?>> DeletePermission(long permissionId)
    {
        await _documentService.DeletePermissionAsync(permissionId);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>查询文档分享列表。</summary>
    [HttpGet("documents/{id:long}/shares")]
    [Permission(PermissionCodes.Document.List)]
    public async Task<ApiResult<List<DocShareDto>>> GetShares(long id)
        => ApiResult<List<DocShareDto>>.Ok(await _documentService.GetSharesAsync(id));

    /// <summary>创建文档分享链接。</summary>
    [HttpPost("documents/{id:long}/shares")]
    [Permission(PermissionCodes.Document.Share)]
    [OperationLog("文档中心", "创建文档分享")]
    public async Task<ApiResult<DocShareDto>> CreateShare(long id, [FromBody] SaveDocShareRequest request)
        => ApiResult<DocShareDto>.Ok(await _documentService.CreateShareAsync(id, request), "分享成功");

    /// <summary>取消文档分享。</summary>
    [HttpDelete("shares/{shareId:long}")]
    [Permission(PermissionCodes.Document.Share)]
    [OperationLog("文档中心", "取消文档分享")]
    public async Task<ApiResult<object?>> CancelShare(long shareId)
    {
        await _documentService.CancelShareAsync(shareId);
        return ApiResult.Ok(null, "已取消");
    }

    /// <summary>查询文档统计报表。</summary>
    [HttpGet("stats")]
    [Permission(PermissionCodes.Document.List)]
    public async Task<ApiResult<DocStatsDto>> GetStats()
        => ApiResult<DocStatsDto>.Ok(await _documentService.GetStatsAsync());

    /// <summary>公开分享信息查询（匿名）：按分享码返回文档标题、权限与是否需要密码。</summary>
    [HttpGet("public/{code}")]
    [AllowAnonymous]
    public async Task<ApiResult<DocSharePublicDto>> GetPublicShare(string code)
        => ApiResult<DocSharePublicDto>.Ok(await _documentService.GetPublicShareInfoAsync(code));

    /// <summary>公开分享在线预览（匿名）：校验访问密码后以内联方式返回文件流。</summary>
    [HttpGet("public/{code}/preview")]
    [AllowAnonymous]
    public async Task<IActionResult> PreviewPublicShare(string code, [FromQuery] string? password)
    {
        var info = await _documentService.OpenPublicShareAsync(code, password, download: false);
        return File(info.Stream, info.ContentType);
    }

    /// <summary>公开分享下载（匿名）：校验访问密码与下载权限后返回文件流。</summary>
    [HttpGet("public/{code}/download")]
    [AllowAnonymous]
    public async Task<IActionResult> DownloadPublicShare(string code, [FromQuery] string? password)
    {
        var info = await _documentService.OpenPublicShareAsync(code, password, download: true);
        return File(info.Stream, info.ContentType, info.DownloadName);
    }
}
