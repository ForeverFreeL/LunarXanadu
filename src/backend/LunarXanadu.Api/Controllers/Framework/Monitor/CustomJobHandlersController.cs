// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Api/Controllers/Framework/Monitor/CustomJobHandlersController.cs
// 主要职责：自定义任务处理器配置接口（路由 api/system/jobs/custom-handlers），提供列表、详情、新增、编辑与删除；
//           自定义处理器绑定内置/插件基础执行器并配置参数字段与模板，使管理员零代码扩展定时/后台任务类型。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers.Framework.Monitor;

/// <summary>
/// 自定义任务处理器控制器：CRUD 接口要求登录并复用定时任务权限码（查看 system:job:list、新增 system:job:create、
/// 编辑 system:job:update、删除 system:job:delete）；高风险基础执行器（HTTP/SQL/workflow/shell）定义时由服务层额外校验
/// system:job:advanced 权限，防止普通账号通过自定义处理器绕过高级任务限制。
/// </summary>
[ApiController]
[Route("api/system/jobs/custom-handlers")]
[Authorize]
public class CustomJobHandlersController : ControllerBase
{
    /// <summary>自定义任务处理器应用服务，负责配置校验与持久化。</summary>
    private readonly CustomJobHandlerService _customJobHandlerService;
    /// <summary>当前登录用户上下文，用于写入创建人/更新人账号。</summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>注入自定义任务处理器服务与当前用户上下文。</summary>
    public CustomJobHandlersController(CustomJobHandlerService customJobHandlerService, ICurrentUser currentUser)
    {
        _customJobHandlerService = customJobHandlerService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 查询全部未删除自定义任务处理器，可按编码、名称、基础执行器或说明关键字模糊过滤；
    /// 返回包含基础执行器、风险等级与字段定义的配置列表，供管理页面展示。
    /// </summary>
    /// <param name="keyword">可选关键字，匹配编码、名称、基础执行器或说明。</param>
    [HttpGet]
    [Permission(PermissionCodes.Job.List)]
    public async Task<ApiResult<List<CustomJobHandlerDto>>> GetList([FromQuery] string? keyword = null)
        => ApiResult<List<CustomJobHandlerDto>>.Ok(await _customJobHandlerService.GetAllAsync(keyword));

    /// <summary>按主键查询自定义任务处理器配置详情；不存在或已删除时返回 404 业务异常。</summary>
    /// <param name="id">自定义任务处理器主键。</param>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Job.List)]
    public async Task<ApiResult<CustomJobHandlerDto>> Get(long id)
        => ApiResult<CustomJobHandlerDto>.Ok(await _customJobHandlerService.GetAsync(id));

    /// <summary>
    /// 新增自定义任务处理器：校验编码唯一性、基础执行器存在性、参数模板与字段定义合法性；
    /// 高风险基础执行器同时校验高级任务权限；成功后返回新建处理器主键并写入操作日志。
    /// </summary>
    /// <param name="request">自定义任务处理器保存请求。</param>
    [HttpPost]
    [Permission(PermissionCodes.Job.Create)]
    [OperationLog("任务处理器", "新增处理器")]
    public async Task<ApiResult<long>> Create([FromBody] CustomJobHandlerSaveRequest request)
        => ApiResult<long>.Ok(await _customJobHandlerService.CreateAsync(request, _currentUser.Account), "创建成功");

    /// <summary>
    /// 编辑指定自定义任务处理器：编码创建后不可修改，重新校验基础执行器、风险权限、参数模板与字段定义，
    /// 成功后写入操作日志。
    /// </summary>
    /// <param name="id">自定义任务处理器主键。</param>
    /// <param name="request">自定义任务处理器保存请求。</param>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Job.Update)]
    [OperationLog("任务处理器", "编辑处理器")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] CustomJobHandlerSaveRequest request)
    {
        await _customJobHandlerService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>删除指定自定义任务处理器配置并写入操作日志；历史任务将因找不到处理器而执行失败。</summary>
    /// <param name="id">自定义任务处理器主键。</param>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Job.Delete)]
    [OperationLog("任务处理器", "删除处理器")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _customJobHandlerService.DeleteAsync(id);
        return ApiResult.Ok(null, "删除成功");
    }
}
