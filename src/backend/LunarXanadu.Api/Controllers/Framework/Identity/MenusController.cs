// ------------------------------------------------------------
// 菜单管理模块 API 控制器（路由前缀：api/system/menus）。
// 负责系统菜单树与菜单节点的维护，覆盖目录、页面菜单和按钮权限码三种节点类型；配置变更后清理权限缓存。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers.Framework.Identity;

/// <summary>
/// 菜单管理模块的控制器，维护后台系统的目录、页面菜单和按钮权限码及其层级关系。
/// 提供菜单树查询、单节点查看、新增、编辑与删除接口；新增和编辑会校验父子关系、节点类型必填项（按钮权限码、菜单路由与组件路径），
/// 删除仅允许无子节点的菜单并同时清理角色菜单关联；所有写操作成功后都会使权限缓存失效，确保授权结果及时生效。
/// 接口按菜单管理权限码授权，增删改操作会记录操作日志。
/// </summary>
[ApiController]
[Route("api/system/menus")]
[Authorize]
public class MenusController : ControllerBase
{
    /// <summary>
    /// 菜单业务服务：负责菜单树组装、父子关系与节点类型字段校验、菜单持久化、角色菜单关联清理以及权限缓存失效。
    /// </summary>
    private readonly MenuService _menuService;

    /// <summary>
    /// 当前请求的登录用户信息：新增、编辑或删除菜单时提供操作账号，写入创建人或修改人字段。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 菜单编码规则服务：提供可选数据表/字段元数据、规则模板预览校验与业务数据编码生成能力。
    /// </summary>
    private readonly MenuCodeRuleService _codeRuleService;

    /// <summary>
    /// 打印数据源服务：提供菜单“数据绑定”标签页所需的数据表/数据库视图清单与字段元数据。
    /// </summary>
    private readonly LunarXanadu.Application.Services.Modules.Print.PrintDataSourceService _printDataSourceService;

    /// <summary>
    /// 构造函数：注入菜单业务服务、编码规则服务、打印数据源服务与当前用户上下文。
    /// </summary>
    public MenusController(
        MenuService menuService,
        ICurrentUser currentUser,
        MenuCodeRuleService codeRuleService,
        LunarXanadu.Application.Services.Modules.Print.PrintDataSourceService printDataSourceService)
    {
        _menuService = menuService;
        _currentUser = currentUser;
        _codeRuleService = codeRuleService;
        _printDataSourceService = printDataSourceService;
    }

    /// <summary>
    /// 查询未删除菜单并按父子关系组装为树返回。includeButtons 默认为 true，读取目录、菜单、按钮全部节点，
    /// 供角色授权与套餐授权选择使用；传 includeButtons=false 时过滤 Type=3 按钮节点，仅返回目录与页面菜单，
    /// 供菜单管理主列表减少数据量，按钮改由页面编辑弹窗通过 {id}/buttons 接口按页面单独加载。
    /// </summary>
    [HttpGet("tree")]
    [Permission(PermissionCodes.Menu.List)]
    public async Task<ApiResult<List<MenuDto>>> GetTree([FromQuery] bool includeButtons = true)
        => ApiResult<List<MenuDto>>.Ok(await _menuService.GetTreeAsync(includeButtons));

    /// <summary>
    /// 按 ID 查询单个未删除的菜单节点详情，返回该节点的父级、名称、类型（1 目录、2 菜单、3 按钮）、
    /// 路由、组件、权限码、图标、排序、显示与状态等配置；节点不存在或已删除时抛出 404 业务异常，供编辑表单回显。
    /// </summary>
    [HttpGet("{id:long}")]
    [Permission(PermissionCodes.Menu.List)]
    public async Task<ApiResult<MenuDto>> Get(long id)
        => ApiResult<MenuDto>.Ok(await _menuService.GetAsync(id));

    /// <summary>
    /// 查询指定页面菜单下的按钮权限列表。用于菜单管理页打开页面编辑弹窗时按需加载该页面的按钮配置，
    /// 返回按钮主键、名称、权限码、排序、状态与备注；页面菜单不存在或已删除时返回 404 业务异常。
    /// </summary>
    [HttpGet("{id:long}/buttons")]
    [Permission(PermissionCodes.Menu.List)]
    public async Task<ApiResult<List<MenuButtonDto>>> GetButtons(long id)
        => ApiResult<List<MenuButtonDto>>.Ok(await _menuService.GetButtonsAsync(id));

    /// <summary>
    /// 查询可关联的在线表单下拉选项（启用且未删除的表单），供菜单管理弹窗为页面菜单或按钮选择关联表单。
    /// 需要菜单列表查看权限。
    /// </summary>
    [HttpGet("form-options")]
    [Permission(PermissionCodes.Menu.List)]
    public async Task<ApiResult<List<MenuFormOptionDto>>> GetFormOptions()
        => ApiResult<List<MenuFormOptionDto>>.Ok(await _menuService.GetFormOptionsAsync());

    /// <summary>
    /// 查询当前页面菜单下已关联在线表单且当前用户有权操作的按钮，供布局顶部动态按钮栏渲染；
    /// 所有登录用户可访问，服务层按角色菜单授权过滤，未授权按钮不会返回。
    /// </summary>
    /// <param name="menuId">当前页面菜单主键。</param>
    [HttpGet("runtime-buttons")]
    public async Task<ApiResult<List<MenuButtonDto>>> GetRuntimeFormButtons([FromQuery] long menuId)
        => ApiResult<List<MenuButtonDto>>.Ok(await _menuService.GetRuntimeFormButtonsAsync(
            menuId, _currentUser.RequireUserId(), _currentUser.IsSuperAdmin));

    /// <summary>
    /// 新增菜单节点（目录、菜单或按钮）。request 包含父节点 ID、名称、类型、路由、组件、权限码、图标、排序、显示/缓存/外链/软删除、状态和备注；
    /// 页面菜单（Type=2）还可携带 Buttons 列表，服务端在同一事务中创建页面及其按钮权限节点；
    /// 校验通过并保存成功后使权限缓存失效，返回新菜单 ID，同时写入“菜单管理/新增菜单”操作日志。
    /// </summary>
    [HttpPost]
    [Permission(PermissionCodes.Menu.Create)]
    [OperationLog("菜单管理", "新增菜单")]
    public async Task<ApiResult<long>> Create([FromBody] CreateMenuRequest request)
        => ApiResult<long>.Ok(await _menuService.CreateAsync(request, _currentUser.Account), "新增成功");

    /// <summary>
    /// 编辑指定 ID 的菜单节点。服务层确认节点存在并校验父节点合法（不能选择自身或自己的子孙节点，父节点不能是按钮），
    /// 存在子菜单时不允许改为按钮类型且带按钮的页面不允许改为目录；页面菜单可在 Buttons 中携带内嵌按钮列表，
    /// 服务端按 Id 同步新增、修改与删除按钮并清理被删除按钮的角色授权；保存成功后使权限缓存失效，并写入编辑操作日志。
    /// </summary>
    [HttpPut("{id:long}")]
    [Permission(PermissionCodes.Menu.Update)]
    [OperationLog("菜单管理", "编辑菜单")]
    public async Task<ApiResult<object?>> Update(long id, [FromBody] UpdateMenuRequest request)
    {
        await _menuService.UpdateAsync(id, request, _currentUser.Account);
        return ApiResult.Ok(null, "修改成功");
    }

    /// <summary>
    /// 删除指定 ID 的菜单节点。存在未删除的目录/页面子菜单时服务层拒绝删除；页面下挂载的 Type=3 按钮随页面级联软删除；
    /// 删除采用软删除，并在同一数据库事务中清理菜单及其按钮对应的全部角色授权关联；
    /// 成功后使权限缓存失效，返回删除成功并写入“菜单管理/删除菜单”操作日志。
    /// </summary>
    [HttpDelete("{id:long}")]
    [Permission(PermissionCodes.Menu.Delete)]
    [OperationLog("菜单管理", "删除菜单")]
    public async Task<ApiResult<object?>> Delete(long id)
    {
        await _menuService.DeleteAsync(id, _currentUser.Account);
        return ApiResult.Ok(null, "删除成功");
    }

    /// <summary>
    /// 查询当前数据库可用于编码规则配置的数据表列表（排除 SQLite 内部表与迁移历史表），返回表名、字段数量与实体名建议。
    /// 用于菜单编辑弹窗“编码规则”标签页的数据表选择表格，要求具备菜单列表查看权限。
    /// </summary>
    [HttpGet("code-rule/tables")]
    [Permission(PermissionCodes.Menu.List)]
    public async Task<ApiResult<List<CodeGenTableDto>>> GetCodeRuleTables()
        => ApiResult<List<CodeGenTableDto>>.Ok(await _codeRuleService.GetTablesAsync());

    /// <summary>
    /// 查询菜单“数据绑定”标签可选的数据表或数据库视图清单：查询参数 type 取 table 或 view，
    /// 返回对象名称、类型与字段数量，供菜单选择打印数据源；要求具备菜单列表查看权限。
    /// </summary>
    [HttpGet("data-sources")]
    [Permission(PermissionCodes.Menu.List)]
    public async Task<ApiResult<List<PrintDataSourceObjectDto>>> GetDataSources([FromQuery] string type)
        => ApiResult<List<PrintDataSourceObjectDto>>.Ok(await _printDataSourceService.GetObjectsAsync(type));

    /// <summary>
    /// 查询指定数据表或数据库视图的字段元数据：type 为 table/view，name 为真实对象名；
    /// 返回字段名、类型、主键/可空、默认值与中文注释，用于菜单绑定后的字段预览与打印设计器字段面板。
    /// </summary>
    [HttpGet("data-sources/fields")]
    [Permission(PermissionCodes.Menu.List)]
    public async Task<ApiResult<List<PrintDataSourceFieldDto>>> GetDataSourceFields([FromQuery] string type, [FromQuery] string name)
        => ApiResult<List<PrintDataSourceFieldDto>>.Ok(await _printDataSourceService.GetFieldsAsync(type, name));

    /// <summary>
    /// 查询指定数据表的字段元数据（字段名、类型、可空、主键），供编码规则弹窗选择目标编码字段与规则参与字段。
    /// 表名按大小写不敏感匹配真实表，不存在时返回 404 业务异常；要求具备菜单列表查看权限。
    /// </summary>
    [HttpGet("code-rule/columns/{tableName}")]
    [Permission(PermissionCodes.Menu.List)]
    public async Task<ApiResult<List<CodeGenColumnDto>>> GetCodeRuleColumns(string tableName)
        => ApiResult<List<CodeGenColumnDto>>.Ok(await _codeRuleService.GetColumnsAsync(tableName));

    /// <summary>
    /// 按数据表与目标字段查询编码规则配置：供角色管理等业务表单打开新增/编辑弹窗时判断当前编码字段是否启用自动生成，
    /// 已配置时新增由后端生成编码、编辑时保持编码不变。所有登录用户可访问。
    /// </summary>
    [HttpGet("code-rule/config")]
    public async Task<ApiResult<CodeRuleConfigDto>> GetCodeRuleConfig([FromQuery] string tableName, [FromQuery] string fieldName)
        => ApiResult<CodeRuleConfigDto>.Ok(await _codeRuleService.GetRuleConfigAsync(tableName, fieldName));

    /// <summary>
    /// 预览编码规则：校验数据表、规则占位符合法性并渲染编码示例时不占用真实流水号，
    /// 供菜单编辑弹窗“测试生成”按钮实时校验规则格式。要求具备菜单列表查看权限。
    /// </summary>
    [HttpPost("code-rule/preview")]
    [Permission(PermissionCodes.Menu.List)]
    public async Task<ApiResult<CodeRulePreviewDto>> PreviewCodeRule([FromBody] CodeRulePreviewRequest request)
        => ApiResult<CodeRulePreviewDto>.Ok(await _codeRuleService.PreviewAsync(request));

    /// <summary>
    /// 按菜单配置的编码规则生成业务数据编码：新增场景渲染字段/日期/流水号占位符并递增当日流水号，
    /// 编辑场景原样返回 CurrentCode 不重新生成编码。供业务表单新增/编辑数据时调用，所有登录用户可访问。
    /// </summary>
    [HttpPost("{id:long}/code-rule/generate")]
    public async Task<ApiResult<CodeRuleGenerateDto>> GenerateMenuCode(long id, [FromBody] CodeRuleGenerateRequest request)
        => ApiResult<CodeRuleGenerateDto>.Ok(await _codeRuleService.GenerateAsync(id, request));
}
