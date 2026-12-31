// ------------------------------------------------------------
// 文件说明：租户单据流程配置与触发服务（DocApprovalFlowService.cs）
// 主要职责：维护按租户隔离的单据流程配置（单据类型、单据标识、审批流程、启用状态、字段来源菜单与发起条件），
//           校验同一租户同一单据仅一条启用配置、条件字段必须来自菜单绑定表/视图真实字段；
//           提供单据提交时的触发判断——仅当前租户存在启用配置、流程启用且发起条件满足时才发起审批，
//           并支持在线表单提交后同步生成租户级表单流程配置。
// ------------------------------------------------------------
using System.Data;
using System.Text.Json;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Modules.Workflow;

/// <summary>
/// 系统菜单单据新增审批命中的流程匹配结果：包含单据流程配置、目标审批流程与菜单主键，供业务新增拦截创建待生效记录与审批实例。
/// </summary>
public sealed class SystemMenuDocFlowMatch
{
    /// <summary>命中的租户单据流程配置主键（SysDocApprovalFlow.Id）。</summary>
    public long DocFlowId { get; set; }
    /// <summary>命中的审批流程主键（SysApprovalFlow.Id）。</summary>
    public long FlowId { get; set; }
    /// <summary>命中的系统页面菜单主键（SysMenu.Id）。</summary>
    public long MenuId { get; set; }
    /// <summary>命中审批流程名称快照。</summary>
    public string FlowName { get; set; } = string.Empty;
}

/// <summary>
/// 租户单据流程服务：按租户配置“单据 → 审批流程”映射与发起条件，并在单据提交时按当前租户配置判断是否发起审批。
/// 配置表 sys_doc_approval_flow 继承全局实体并显式保存 TenantId，超级管理员可跨租户维护，普通租户管理员只能维护当前租户。
/// </summary>
public class DocApprovalFlowService
{
    /// <summary>JSON 序列化选项：Web 默认 camelCase 命名并忽略属性名大小写。</summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>系统菜单单据类型标识：单据标识对应菜单管理里的页面菜单主键，用于将菜单页面绑定到审批流程。</summary>
    public const string SystemMenuBizType = "sys_menu";

    /// <summary>数据库表名/列名安全格式：字母或下划线开头，仅字母、数字、下划线。</summary>
    private static readonly Regex IdentifierPattern = new("^[A-Za-z_][A-Za-z0-9_]*$", RegexOptions.Compiled);

    /// <summary>单据标识格式：* 或字母数字下划线短横线，最长 128。</summary>
    private static readonly Regex DocKeyPattern = new("^(\\*|[A-Za-z0-9_-]{1,128})$", RegexOptions.Compiled);

    /// <summary>SqlSugar 数据库客户端：读写单据流程配置、租户/表单/流程信息，并读取菜单绑定表/视图列与数据行。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>审批服务：单据触发命中启用配置且条件满足时发起审批实例。</summary>
    private readonly ApprovalService _approvalService;
    /// <summary>业务对象关联服务：校验当前用户对来源业务单据具有访问权限。</summary>
    private readonly BizAssociationService _bizAssociationService;
    /// <summary>当前登录用户上下文：提供是否超级管理员及当前租户范围判断。</summary>
    private readonly ICurrentUser _currentUser;
    /// <summary>日志记录器：回调、字段读取与自动发起失败时记录告警，不阻断主流程。</summary>
    private readonly ILogger<DocApprovalFlowService> _logger;
    /// <summary>已注册的业务对象解析器映射：键为 BizType（忽略大小写），用于校验单据类型并生成选项。</summary>
    private readonly Dictionary<string, string> _supportedBizTypes;

    /// <summary>
    /// 构造函数：注入数据库客户端、审批服务、业务对象关联服务、当前用户上下文、日志与全部业务对象解析器，
    /// 构建支持的单据类型字典（BizType → 中文标签），供配置保存校验与单据流程页面选项使用。
    /// </summary>
    public DocApprovalFlowService(
        ISqlSugarClient db,
        ApprovalService approvalService,
        BizAssociationService bizAssociationService,
        ICurrentUser currentUser,
        ILogger<DocApprovalFlowService> logger,
        IEnumerable<IBizObjectResolver> resolvers)
    {
        _db = db;
        _approvalService = approvalService;
        _bizAssociationService = bizAssociationService;
        _currentUser = currentUser;
        _logger = logger;
        _supportedBizTypes = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var resolver in resolvers)
        {
            var bizType = resolver.BizType?.Trim().ToLowerInvariant();
            if (!string.IsNullOrEmpty(bizType)) _supportedBizTypes[bizType] = BizTypeLabel(bizType);
        }
        // 系统菜单作为内置单据类型加入：不需要业务对象解析器，单据标识对应菜单管理中的具体页面菜单。
        _supportedBizTypes.TryAdd(SystemMenuBizType, BizTypeLabel(SystemMenuBizType));
    }

    /// <summary>
    /// 获取单据类型中文展示名称：对已知业务对象类型返回中文标签，未登记类型回退为原类型标识。
    /// </summary>
    /// <param name="bizType">业务对象类型标识。</param>
    /// <returns>中文标签或原标识。</returns>
    private static string BizTypeLabel(string bizType) => bizType switch
    {
        "form_data" => "在线表单",
        "pay_order" => "支付订单",
        "approval_instance" => "审批实例",
        "notice" => "系统公告",
        "sys_menu" => "系统菜单",
        _ => bizType
    };

    /// <summary>分页查询单据流程配置。非超级管理员强制只查询当前租户；超级管理员可按租户、单据类型、启用状态与关键字筛选。</summary>
    /// <param name="query">分页与筛选条件。</param>
    /// <returns>配置分页结果，附带租户、流程、菜单与单据类型展示名称。</returns>
    public async Task<PageResult<DocApprovalFlowDto>> GetPageAsync(DocApprovalFlowQuery query)
    {
        var keyword = query.Keyword?.Trim();
        var currentTenantId = TenantContext.CurrentTenantId;
        var filterTenantId = _currentUser.IsSuperAdmin ? query.TenantId : currentTenantId;
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysDocApprovalFlow>()
            .Where(x => !x.IsDeleted)
            .WhereIF(filterTenantId.HasValue, x => x.TenantId == filterTenantId!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(query.DocType), x => x.DocType == query.DocType!.Trim().ToLower())
            .WhereIF(query.Enabled.HasValue, x => x.Enabled == query.Enabled!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.DocName.Contains(keyword!) || x.DocType.Contains(keyword!) ||
                x.Remark != null && x.Remark.Contains(keyword!))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);
        return new PageResult<DocApprovalFlowDto>
        {
            Items = await ToDtosAsync(list),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 查询单据流程页面选项：返回可配置租户、单据类型、指定租户下在线表单与审批流程列表、可选字段来源菜单。
    /// 非超级管理员只能查看本租户；超级管理员可按传入租户查看，未传默认当前租户。
    /// </summary>
    /// <param name="tenantId">超级管理员选择的租户主键，可为空。</param>
    /// <returns>配置页面选项集合。</returns>
    public async Task<DocApprovalFlowOptionsDto> GetOptionsAsync(long? tenantId)
    {
        var currentTenantId = TenantContext.CurrentTenantId;
        var canSelectTenant = _currentUser.IsSuperAdmin;
        var effectiveTenantId = canSelectTenant ? tenantId ?? currentTenantId : currentTenantId;
        var result = new DocApprovalFlowOptionsDto
        {
            CanSelectTenant = canSelectTenant,
            CurrentTenantId = currentTenantId
        };

        var tenants = canSelectTenant
            ? await _db.Queryable<SysTenant>().Where(x => !x.IsDeleted).OrderBy(x => x.Id).ToListAsync()
            : await _db.Queryable<SysTenant>().Where(x => !x.IsDeleted && x.Id == currentTenantId).ToListAsync();
        if (tenants.Count == 0 && !canSelectTenant)
        {
            result.Tenants.Add(new DocApprovalTenantOptionDto { Id = currentTenantId, Name = $"租户 {currentTenantId}", Code = string.Empty, Status = 1 });
        }
        else
        {
            result.Tenants = tenants.Select(x => new DocApprovalTenantOptionDto
            {
                Id = x.Id,
                Name = x.Name,
                Code = x.Code,
                Status = x.Status
            }).ToList();
        }

        result.DocTypes = _supportedBizTypes.OrderBy(x => x.Key)
            .Select(x => new DocApprovalBizTypeOptionDto { BizType = x.Key, Label = x.Value })
            .ToList();

        var tenantParam = new { tenantId = effectiveTenantId };
        result.Forms = (await _db.Ado.SqlQueryAsync<FormLookupRow>(
                "SELECT id AS Id, name AS Name, code AS Code, status AS Status, tenant_id AS TenantId FROM sys_form_def WHERE tenant_id = @tenantId AND is_deleted = 0 ORDER BY id DESC",
                tenantParam))
            .Select(x => new DocApprovalFormOptionDto { Id = x.Id, Name = x.Name, Code = x.Code, Status = x.Status })
            .ToList();
        result.Flows = (await _db.Ado.SqlQueryAsync<FlowLookupRow>(
                "SELECT id AS Id, tenant_id AS TenantId, name AS Name, code AS Code, status AS Status FROM sys_approval_flow WHERE tenant_id = @tenantId AND is_deleted = 0 ORDER BY id DESC",
                tenantParam))
            .Select(x => new DocApprovalFlowOptionDto { Id = x.Id, Name = x.Name, Code = x.Code, Status = x.Status })
            .ToList();

        var bindingMenuIds = await _db.Queryable<SysMenuDataBinding>()
            .Where(x => !x.IsDeleted)
            .Select(x => x.MenuId)
            .Distinct()
            .ToListAsync();
        var menus = await _db.Queryable<SysMenu>()
            .Where(x => !x.IsDeleted && x.Type == 2 && x.Status == 1)
            .OrderBy(x => x.Sort)
            .OrderBy(x => x.Id)
            .ToListAsync();
        result.Menus = menus
            .Where(x => !string.IsNullOrWhiteSpace(x.DataSourceName) || bindingMenuIds.Contains(x.Id))
            .Select(x => new DocApprovalMenuOptionDto
            {
                Id = x.Id,
                Name = x.Name,
                Path = x.Path ?? string.Empty,
                DataSourceType = x.DataSourceType,
                DataSourceName = x.DataSourceName
            })
            .ToList();
        // 系统菜单单据类型可选菜单：列出菜单管理里的全部未删除页面菜单（含隐藏菜单与停用菜单），不受字段来源过滤限制。
        var allPageMenus = await _db.Queryable<SysMenu>()
            .Where(x => !x.IsDeleted && x.Type == 2)
            .OrderBy(x => x.Sort)
            .OrderBy(x => x.Id)
            .ToListAsync();
        result.DocMenus = allPageMenus
            .Select(x => new DocApprovalMenuOptionDto
            {
                Id = x.Id,
                Name = x.Name,
                Path = x.Path ?? string.Empty,
                DataSourceType = x.DataSourceType,
                DataSourceName = x.DataSourceName
            })
            .ToList();
        return result;
    }

    /// <summary>
    /// 查询菜单字段目录：读取页面菜单主表数据源与数据绑定表体（表/视图）对应的真实列，
    /// 供单据流程配置的发起条件字段下拉选择，禁止凭空输入字段名。
    /// </summary>
    /// <param name="menuId">菜单主键。</param>
    /// <returns>菜单名称及其绑定字段组列表。</returns>
    public async Task<DocApprovalMenuFieldsDto> GetMenuFieldsAsync(long menuId)
    {
        var (menu, bindings) = await LoadMenuBindingsAsync(menuId);
        if (menu is null) throw new BusinessException("菜单不存在", 404);
        return new DocApprovalMenuFieldsDto
        {
            MenuId = menu.Id,
            MenuName = menu.Name,
            Bindings = bindings.Select(x => new DocApprovalBindingFieldsDto
            {
                Key = x.Key,
                Name = x.Name,
                IsMaster = x.IsMaster,
                DataSourceType = x.DataSourceType,
                DataSourceName = x.DataSourceName,
                Columns = x.Columns
            }).ToList()
        };
    }

    /// <summary>
    /// 新增单据流程配置：解析校验租户范围、单据类型与标识、审批流程归属、字段来源菜单与发起条件，
    /// 校验同租户同单据不存在其他启用配置后保存，返回新配置主键。
    /// </summary>
    /// <param name="request">配置请求体。</param>
    /// <param name="account">操作账号。</param>
    /// <returns>新配置主键。</returns>
    public async Task<long> CreateAsync(SaveDocApprovalFlowRequest request, string account)
    {
        var input = await ValidateSaveRequestAsync(request, 0, null);
        if (input.Enabled == 1)
        {
            await EnsureNoEnabledConflictAsync(input.TenantId, input.DocType, input.DocKey, 0);
        }

        var entity = new SysDocApprovalFlow
        {
            TenantId = input.TenantId,
            DocType = input.DocType,
            DocKey = input.DocKey,
            DocName = input.DocName,
            FlowId = input.FlowId,
            Enabled = input.Enabled,
            MenuId = input.MenuId,
            ConditionJson = input.ConditionJson,
            Remark = request.Remark?.Trim(),
            CreateBy = account,
            CreateTime = DateTime.Now
        };
        return await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
    }

    /// <summary>
    /// 编辑单据流程配置：校验记录存在且当前用户有权限操作该租户配置，重新校验请求内容与启用冲突后覆盖保存。
    /// </summary>
    /// <param name="id">配置主键。</param>
    /// <param name="request">配置请求体。</param>
    /// <param name="account">操作账号。</param>
    public async Task UpdateAsync(long id, SaveDocApprovalFlowRequest request, string account)
    {
        var entity = await _db.Queryable<SysDocApprovalFlow>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("单据流程配置不存在", 404);
        if (!_currentUser.IsSuperAdmin && entity.TenantId != TenantContext.CurrentTenantId)
            throw new BusinessException("只能配置本租户的单据流程", 403);
        var input = await ValidateSaveRequestAsync(request, id, entity);
        if (input.Enabled == 1)
        {
            await EnsureNoEnabledConflictAsync(input.TenantId, input.DocType, input.DocKey, id);
        }

        entity.TenantId = input.TenantId;
        entity.DocType = input.DocType;
        entity.DocKey = input.DocKey;
        entity.DocName = input.DocName;
        entity.FlowId = input.FlowId;
        entity.Enabled = input.Enabled;
        entity.MenuId = input.MenuId;
        entity.ConditionJson = input.ConditionJson;
        entity.Remark = request.Remark?.Trim();
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
    }

    /// <summary>
    /// 逻辑删除单据流程配置：确认记录存在且当前用户可操作该租户配置后标记删除并写入审计字段。
    /// </summary>
    /// <param name="id">配置主键。</param>
    /// <param name="account">操作账号。</param>
    public async Task DeleteAsync(long id, string account)
    {
        var entity = await _db.Queryable<SysDocApprovalFlow>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("单据流程配置不存在", 404);
        if (!_currentUser.IsSuperAdmin && entity.TenantId != TenantContext.CurrentTenantId)
            throw new BusinessException("只能配置本租户的单据流程", 403);
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysDocApprovalFlow>().Where(x => x.Id == id).ExecuteCommandAsync();
            return;
        }
        await _db.Updateable<SysDocApprovalFlow>()
            .SetColumns(x => new SysDocApprovalFlow { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 内置系统管理菜单路径到数据表名的映射：菜单未配置数据源绑定（如系统初始化生成的“用户管理”菜单）时，
    /// 仍可按菜单路径/权限码识别其对应业务表，使绑定到内置用户管理等菜单的单据流程能够正常触发审批。
    /// </summary>
    private static readonly Dictionary<string, string> SystemMenuRouteTables = new(StringComparer.OrdinalIgnoreCase)
    {
        ["/system/user"] = "sys_user",
        ["/system/role"] = "sys_role",
        ["/system/org"] = "sys_org",
        ["/system/position"] = "sys_position",
        ["/system/menu"] = "sys_menu"
    };

    /// <summary>
    /// 解析内置系统菜单对应的业务表名：优先使用菜单数据源/编码规则表，其次按菜单路径与权限码第二段映射
    /// （如 /system/user 或 system:user:list 映射为 sys_user）；无法识别时返回 null。
    /// </summary>
    /// <param name="menu">系统菜单实体。</param>
    /// <returns>业务表名或 null。</returns>
    private static string? ResolveSystemMenuTableName(SysMenu menu)
    {
        var path = (menu.Path ?? string.Empty).Trim().TrimEnd('/').ToLowerInvariant();
        if (SystemMenuRouteTables.TryGetValue(path, out var routeTable)) return routeTable;
        if (!string.IsNullOrWhiteSpace(menu.CodeTable)) return menu.CodeTable.Trim();
        var permission = (menu.PermissionCode ?? string.Empty).Trim().ToLowerInvariant();
        var parts = permission.Split(':', StringSplitOptions.RemoveEmptyEntries);
        if (parts.Length >= 2 && parts[0] == "system")
        {
            return parts[1] switch
            {
                "user" => "sys_user",
                "role" => "sys_role",
                "org" => "sys_org",
                "position" => "sys_position",
                "menu" => "sys_menu",
                _ => null
            };
        }
        return null;
    }

    /// <summary>
    /// 按业务表名查找当前租户启用的“系统菜单”单据流程配置：遍历当前租户启用的 sys_menu 配置，
    /// 通过配置菜单自身数据源、菜单数据绑定（主表/表体）或内置菜单路径映射匹配数据表名；命中后校验目标流程存在、同租户且启用，
    /// 返回配置与流程信息供菜单页面新增操作拦截使用；未命中返回 null。
    /// </summary>
    /// <param name="tableName">业务数据表名（例如 sys_user）。</param>
    /// <returns>命中的单据流程配置信息，未启用时返回 null。</returns>
    public async Task<SystemMenuDocFlowMatch?> FindEnabledSystemMenuFlowByTableAsync(string tableName)
    {
        if (string.IsNullOrWhiteSpace(tableName)) return null;
        var normalizedTable = tableName.Trim();
        var tenantId = TenantContext.CurrentTenantId;
        var configs = await _db.Queryable<SysDocApprovalFlow>()
            .Where(x => !x.IsDeleted && x.TenantId == tenantId && x.Enabled == 1 && x.DocType == SystemMenuBizType)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToListAsync();
        foreach (var config in configs)
        {
            if (!long.TryParse(config.DocKey, out var menuId) || menuId <= 0) continue;
            var (menu, bindings) = await LoadMenuBindingsAsync(menuId);
            if (menu is null) continue;
            var matched = string.Equals(menu.DataSourceName?.Trim(), normalizedTable, StringComparison.OrdinalIgnoreCase)
                || bindings.Any(b => string.Equals(b.DataSourceName?.Trim(), normalizedTable, StringComparison.OrdinalIgnoreCase))
                || string.Equals(ResolveSystemMenuTableName(menu), normalizedTable, StringComparison.OrdinalIgnoreCase);
            if (!matched) continue;
            var flow = await FindFlowAnyTenantAsync(config.FlowId);
            if (flow is null || flow.IsDeleted || flow.TenantId != tenantId) continue;
            if (flow.Status != 1) throw new BusinessException("流程已停用，无法发起申请");
            return new SystemMenuDocFlowMatch
            {
                DocFlowId = config.Id,
                FlowId = config.FlowId,
                MenuId = menuId,
                FlowName = flow.Name
            };
        }

        return null;
    }

    /// <summary>
    /// 在线表单保存绑定审批流程时同步生成本租户的单据流程配置：
    /// 同一租户该表单若不存在配置则新增一条启用配置；已存在配置（含单据流程页面停用的配置）时保持不动，避免覆盖管理员在单据流程页面的启停控制。
    /// </summary>
    /// <param name="formId">表单定义主键。</param>
    /// <param name="formName">表单名称。</param>
    /// <param name="approvalFlowId">表单配置的审批流程主键，可为空。</param>
    /// <param name="account">操作账号。</param>
    public async Task SyncFormApprovalFlowAsync(long formId, string formName, long? approvalFlowId, string account)
    {
        if (!approvalFlowId.HasValue || approvalFlowId.Value <= 0) return;
        var tenantId = TenantContext.CurrentTenantId;
        var docKey = formId.ToString();
        var exists = await _db.Queryable<SysDocApprovalFlow>()
            .AnyAsync(x => !x.IsDeleted && x.TenantId == tenantId && x.DocType == "form_data" && x.DocKey == docKey);
        if (exists) return;
        await _db.Insertable(new SysDocApprovalFlow
        {
            TenantId = tenantId,
            DocType = "form_data",
            DocKey = docKey,
            DocName = formName,
            FlowId = approvalFlowId.Value,
            Enabled = 1,
            ConditionJson = null,
            Remark = "在线表单绑定审批流程自动生成",
            CreateBy = account,
            CreateTime = DateTime.Now
        }).ExecuteCommandAsync();
    }

    /// <summary>
    /// 尝试按当前租户的单据流程配置发起审批：先按当前租户查找该单据启用配置（具体单据优先于 * 通配），
    /// 未配置或配置停用直接返回不启动；配置流程不存在/停用不启动；配置了发起条件时按菜单绑定表/视图字段读取业务行数据比较，
    /// 不满足不启动；全部满足时调用审批服务发起实例并关联来源单据。
    /// </summary>
    /// <param name="docType">单据业务对象类型标识。</param>
    /// <param name="docKey">单据定义标识（在线表单为表单主键字符串，其他类型可用 *）。</param>
    /// <param name="bizId">业务单据记录主键。</param>
    /// <param name="title">申请标题。</param>
    /// <param name="content">申请说明，可为空。</param>
    /// <param name="variablesJson">申请变量 JSON 对象，可为空（为空时使用主表行字段组装）。</param>
    /// <param name="userId">发起人用户主键。</param>
    /// <param name="account">发起人账号。</param>
    /// <param name="userName">发起人显示姓名。</param>
    /// <returns>发起结果：实例、原因、命中配置与流程主键。</returns>
    public async Task<(ApprovalInstanceDto? Instance, string? Reason, long? DocFlowId, long? FlowId)> TryStartAsync(
        string docType,
        string docKey,
        long bizId,
        string title,
        string? content,
        string? variablesJson,
        long userId,
        string account,
        string userName)
    {
        var normalizedDocType = (docType ?? string.Empty).Trim().ToLowerInvariant();
        var normalizedDocKey = string.IsNullOrWhiteSpace(docKey) ? "*" : docKey.Trim();
        if (!_supportedBizTypes.ContainsKey(normalizedDocType))
            return (null, $"不支持的单据类型：{docType}", null, null);
        var tenantId = TenantContext.CurrentTenantId;
        var candidates = await _db.Queryable<SysDocApprovalFlow>()
            .Where(x => !x.IsDeleted && x.TenantId == tenantId && x.Enabled == 1 && x.DocType == normalizedDocType)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToListAsync();
        var config = candidates.FirstOrDefault(x => string.Equals(x.DocKey, normalizedDocKey, StringComparison.OrdinalIgnoreCase))
            ?? candidates.FirstOrDefault(x => x.DocKey == "*");
        if (config is null)
            return (null, "当前租户未配置启用的单据审批流程", null, null);

        // 系统菜单不是多态业务对象，跳过业务对象访问校验；其他单据类型继续校验来源单据访问权限。
        if (!string.Equals(normalizedDocType, SystemMenuBizType, StringComparison.OrdinalIgnoreCase))
        {
            await _bizAssociationService.EnsureAccessAsync(normalizedDocType, bizId);
        }

        var flow = await FindFlowAnyTenantAsync(config.FlowId);
        if (flow is null || flow.IsDeleted || flow.TenantId != tenantId)
            throw new BusinessException("单据流程配置的审批流程不存在");
        if (flow.Status != 1)
            throw new BusinessException("流程已停用，无法发起申请");

        var conditions = ParseConditions(config.ConditionJson);
        Dictionary<string, JsonElement>? masterVariables = null;
        if (conditions.Count > 0)
        {
            if (!config.MenuId.HasValue)
                return (null, "单据流程配置了发起条件但未指定字段来源菜单", config.Id, config.FlowId);
            var (_, bindings) = await LoadMenuBindingsAsync(config.MenuId.Value);
            if (bindings.Count == 0)
                return (null, "发起条件来源菜单未绑定数据表或视图", config.Id, config.FlowId);
            var loaded = await LoadBizConditionValuesAsync(bindings, bizId);
            masterVariables = loaded.MasterVariables;
            foreach (var condition in conditions)
            {
                var source = string.IsNullOrWhiteSpace(condition.Source) ? "master" : condition.Source.Trim();
                var binding = bindings.FirstOrDefault(x => string.Equals(x.Key, source, StringComparison.OrdinalIgnoreCase));
                if (binding is null)
                    return (null, $"发起条件来源 {source} 不在菜单绑定数据源中", config.Id, config.FlowId);
                var key = $"{binding.Key}:{condition.Field}";
                if (!loaded.Values.TryGetValue(key, out var actual))
                    return (null, $"发起条件不满足：字段 {binding.Name}.{condition.Field} 无数据", config.Id, config.FlowId);
                var scoped = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase) { [key] = actual };
                if (!ApprovalConditionEvaluator.IsSatisfied(key, condition.Operator, condition.Value, scoped))
                    return (null, $"发起条件不满足：{binding.Name}.{condition.Field} {OperatorLabel(condition.Operator)} {ConditionValueText(condition.Value)}", config.Id, config.FlowId);
            }
        }

        var effectiveVariables = variablesJson;
        if (string.IsNullOrWhiteSpace(effectiveVariables) && masterVariables is { Count: > 0 })
        {
            effectiveVariables = JsonSerializer.Serialize(masterVariables, JsonOptions);
        }

        // 系统菜单单据不挂接多态业务关联（菜单本身无业务解析器），其余单据类型保留来源业务对象关联。
        var isSystemMenuDoc = string.Equals(normalizedDocType, SystemMenuBizType, StringComparison.OrdinalIgnoreCase);
        var instance = await _approvalService.StartAsync(new StartApprovalRequest
        {
            FlowId = config.FlowId,
            Title = title,
            Content = content,
            VariablesJson = effectiveVariables,
            BizType = isSystemMenuDoc ? null : normalizedDocType,
            BizId = isSystemMenuDoc ? null : bizId
        }, userId, account, userName, allowExtraVariables: true);
        return (instance, null, config.Id, config.FlowId);
    }

    /// <summary>
    /// 校验并规范化新增/编辑请求：解析目标租户与权限范围，校验单据类型与标识（在线表单校验同租户表单存在）、
    /// 审批流程存在且归属目标租户、字段来源菜单与发起条件字段必须存在于菜单绑定表/视图真实列中。
    /// </summary>
    /// <param name="request">请求体。</param>
    /// <param name="excludeId">编辑时排除的当前记录主键（新增传 0）。</param>
    /// <param name="existing">编辑时的既有实体，可为空。</param>
    /// <returns>规范化后的保存内容。</returns>
    private async Task<ValidatedSaveInput> ValidateSaveRequestAsync(SaveDocApprovalFlowRequest request, long excludeId, SysDocApprovalFlow? existing)
    {
        var currentTenantId = TenantContext.CurrentTenantId;
        long tenantId;
        if (_currentUser.IsSuperAdmin)
        {
            tenantId = request.TenantId ?? existing?.TenantId ?? currentTenantId;
            var tenant = await _db.Queryable<SysTenant>().Where(x => x.Id == tenantId && !x.IsDeleted).FirstAsync();
            if (tenant is null) throw new BusinessException("目标租户不存在");
        }
        else
        {
            if (request.TenantId.HasValue && request.TenantId.Value != currentTenantId)
                throw new BusinessException("普通租户管理员只能配置本租户的单据流程", 403);
            if (existing is not null && existing.TenantId != currentTenantId)
                throw new BusinessException("只能配置本租户的单据流程", 403);
            tenantId = currentTenantId;
        }

        var docType = (request.DocType ?? string.Empty).Trim().ToLowerInvariant();
        if (!_supportedBizTypes.ContainsKey(docType))
            throw new BusinessException($"不支持的单据类型：{request.DocType}");

        var docKey = (request.DocKey ?? string.Empty).Trim();
        string? docName = string.IsNullOrWhiteSpace(request.DocName) ? null : request.DocName.Trim();
        if (docType == "form_data")
        {
            if (!long.TryParse(docKey, out var formId) || formId <= 0)
                throw new BusinessException("在线表单单据需要选择具体表单");
            var form = await FindFormAnyTenantAsync(formId);
            if (form is null || form.TenantId != tenantId)
                throw new BusinessException("所选表单不存在或不属于目标租户");
            docKey = formId.ToString();
            docName ??= form.Name;
        }
        else if (docType == SystemMenuBizType)
        {
            if (!long.TryParse(docKey, out var menuDocId) || menuDocId <= 0)
                throw new BusinessException("系统菜单单据需要选择具体菜单");
            var menuDoc = await _db.Queryable<SysMenu>()
                .Where(x => x.Id == menuDocId && !x.IsDeleted && x.Type == 2)
                .FirstAsync();
            if (menuDoc is null)
                throw new BusinessException("所选系统菜单不存在");
            docKey = menuDocId.ToString();
            docName ??= menuDoc.Name;
        }
        else
        {
            if (docKey.Length == 0) docKey = "*";
            if (!DocKeyPattern.IsMatch(docKey))
                throw new BusinessException("单据标识格式不正确，仅支持 * 或字母、数字、下划线、短横线");
            docName ??= $"{_supportedBizTypes[docType]}{(docKey == "*" ? "全部" : " " + docKey)}";
        }

        if (request.FlowId <= 0) throw new BusinessException("审批流程不能为空");
        var flow = await FindFlowAnyTenantAsync(request.FlowId);
        if (flow is null || flow.IsDeleted) throw new BusinessException("审批流程不存在");
        if (flow.TenantId != tenantId) throw new BusinessException("审批流程不属于目标租户");

        string? conditionJson = null;
        long? menuId = null;
        if (!string.IsNullOrWhiteSpace(request.ConditionJson) && request.ConditionJson.Trim() is not ("[]" or "null"))
        {
            List<DocApprovalConditionDto>? inputConditions;
            try
            {
                inputConditions = JsonSerializer.Deserialize<List<DocApprovalConditionDto>>(request.ConditionJson, JsonOptions);
            }
            catch (JsonException)
            {
                throw new BusinessException("发起条件 JSON 格式不正确");
            }

            if (inputConditions is { Count: > 10 }) throw new BusinessException("发起条件数量不能超过 10 条");
            if (inputConditions is { Count: > 0 })
            {
                if (!request.MenuId.HasValue) throw new BusinessException("配置发起条件前需要选择字段来源菜单");
                var (menu, bindings) = await LoadMenuBindingsAsync(request.MenuId.Value);
                if (menu is null || bindings.Count == 0)
                    throw new BusinessException("所选菜单未绑定数据表或视图，无法作为条件字段来源");
                var normalized = new List<DocApprovalConditionDto>();
                foreach (var condition in inputConditions)
                {
                    var source = string.IsNullOrWhiteSpace(condition.Source) ? "master" : condition.Source.Trim();
                    var binding = bindings.FirstOrDefault(x => string.Equals(x.Key, source, StringComparison.OrdinalIgnoreCase))
                        ?? throw new BusinessException($"条件来源 {source} 不在菜单绑定数据源中");
                    var field = (condition.Field ?? string.Empty).Trim();
                    var column = binding.Columns.FirstOrDefault(x => string.Equals(x.Name, field, StringComparison.OrdinalIgnoreCase))
                        ?? throw new BusinessException($"条件字段 {field} 不存在于数据源 {binding.Name} 的列中");
                    var op = string.IsNullOrWhiteSpace(condition.Operator) ? "eq" : condition.Operator.Trim().ToLowerInvariant();
                    if (!ApprovalConditionEvaluator.Operators.Contains(op))
                        throw new BusinessException($"条件运算符不支持：{condition.Operator}");
                    if (condition.Value is null || condition.Value.Value.ValueKind is JsonValueKind.Undefined or JsonValueKind.Null)
                        throw new BusinessException($"条件字段 {field} 的比较值不能为空");
                    if (op == "in" && condition.Value.Value.ValueKind != JsonValueKind.Array)
                        throw new BusinessException($"条件字段 {field} 使用 in 运算符时比较值必须是数组");
                    normalized.Add(new DocApprovalConditionDto
                    {
                        Source = binding.Key,
                        Field = column.Name,
                        Operator = op,
                        Value = condition.Value.Value.Clone()
                    });
                }

                menuId = request.MenuId;
                conditionJson = JsonSerializer.Serialize(normalized, JsonOptions);
            }
        }

        return new ValidatedSaveInput
        {
            TenantId = tenantId,
            DocType = docType,
            DocKey = docKey,
            DocName = docName ?? string.Empty,
            FlowId = request.FlowId,
            Enabled = request.Enabled,
            MenuId = menuId,
            ConditionJson = conditionJson
        };
    }

    /// <summary>
    /// 校验同一租户、同一单据类型与标识下是否已存在其他启用配置，存在时拒绝保存。
    /// </summary>
    /// <param name="tenantId">租户主键。</param>
    /// <param name="docType">单据类型。</param>
    /// <param name="docKey">单据标识。</param>
    /// <param name="excludeId">排除的当前记录主键。</param>
    private async Task EnsureNoEnabledConflictAsync(long tenantId, string docType, string docKey, long excludeId)
    {
        var exists = await _db.Queryable<SysDocApprovalFlow>()
            .AnyAsync(x => !x.IsDeleted && x.TenantId == tenantId && x.DocType == docType && x.DocKey == docKey && x.Enabled == 1 && x.Id != excludeId);
        if (exists) throw new BusinessException("该租户下此单据已存在启用的单据流程配置，请先停用原配置");
    }

    /// <summary>
    /// 读取菜单的数据绑定定义并根据绑定数据源（或菜单主表数据源兜底）加载真实列信息。
    /// 主表绑定统一以 master 作为来源标识，其余表体使用绑定名称；无法读取列时该绑定返回空列集合。
    /// </summary>
    /// <param name="menuId">菜单主键。</param>
    /// <returns>菜单实体与字段绑定列表；菜单不存在时两者均为空。</returns>
    private async Task<(SysMenu? Menu, List<MenuFieldBinding> Bindings)> LoadMenuBindingsAsync(long menuId)
    {
        var menu = await _db.Queryable<SysMenu>().Where(x => x.Id == menuId && !x.IsDeleted).FirstAsync();
        if (menu is null) return (null, []);
        var dataBindings = await _db.Queryable<SysMenuDataBinding>()
            .Where(x => x.MenuId == menuId && !x.IsDeleted)
            .OrderBy(x => x.Sort)
            .OrderBy(x => x.Id)
            .ToListAsync();
        var result = new List<MenuFieldBinding>();
        if (dataBindings.Count == 0)
        {
            if (!string.IsNullOrWhiteSpace(menu.DataSourceName))
            {
                var tableName = menu.DataSourceName.Trim();
                result.Add(new MenuFieldBinding
                {
                    Key = "master",
                    Name = "主表",
                    IsMaster = true,
                    DataSourceType = string.IsNullOrWhiteSpace(menu.DataSourceType) ? "table" : menu.DataSourceType!,
                    DataSourceName = tableName,
                    Columns = await LoadColumnsAsync(tableName)
                });
            }

            return (menu, result);
        }

        var usedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var binding in dataBindings)
        {
            var isMaster = binding.IsMaster;
            var key = isMaster ? "master" : (string.IsNullOrWhiteSpace(binding.Name) ? $"detail{result.Count}" : binding.Name.Trim());
            if (!usedKeys.Add(key)) key = $"{key}_{binding.Id}";
            result.Add(new MenuFieldBinding
            {
                Key = key,
                Name = string.IsNullOrWhiteSpace(binding.Name) ? (isMaster ? "主表" : key) : binding.Name.Trim(),
                IsMaster = isMaster,
                DataSourceType = binding.DataSourceType,
                DataSourceName = binding.DataSourceName,
                MasterField = binding.MasterField,
                DetailField = binding.DetailField,
                Columns = await LoadColumnsAsync(binding.DataSourceName)
            });
        }

        // 保证存在主表标识，便于运行时按 id 读取业务主记录；若绑定配置缺少主表则取第一条作为主表。
        if (!result.Any(x => x.IsMaster) && result.Count > 0)
        {
            result[0].IsMaster = true;
            result[0].Key = "master";
            result[0].Name = "主表";
        }

        return (menu, result);
    }

    /// <summary>
    /// 读取指定数据表或视图的真实列信息：先校验标识符格式防止 SQL 注入，再通过 SqlSugar 数据库元数据读取列名与类型，
    /// 元数据读取失败时回退为执行 SELECT * WHERE 1=0 读取列架构；表不存在或不可读时返回空列集合。
    /// </summary>
    /// <param name="tableName">表名或视图名。</param>
    /// <returns>列信息列表。</returns>
    private async Task<List<DocApprovalColumnDto>> LoadColumnsAsync(string tableName)
    {
        var name = (tableName ?? string.Empty).Trim();
        if (!IdentifierPattern.IsMatch(name)) return [];
        try
        {
            var columns = await Task.Run(() => _db.DbMaintenance.GetColumnInfosByTableName(name, false));
            if (columns is { Count: > 0 })
            {
                return columns.Select(x => new DocApprovalColumnDto
                {
                    Name = x.DbColumnName,
                    DataType = x.DataType,
                    Label = x.DbColumnName
                }).ToList();
            }
        }
        catch
        {
            // 元数据接口在部分方言下不支持视图，继续走查询架构兜底。
        }

        try
        {
            var quoted = QuoteIdentifier(name);
            var table = await _db.Ado.GetDataTableAsync($"SELECT * FROM {quoted} WHERE 1 = 0");
            return table.Columns.Cast<DataColumn>().Select(x => new DocApprovalColumnDto
            {
                Name = x.ColumnName,
                DataType = x.DataType.Name,
                Label = x.ColumnName
            }).ToList();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "读取数据源字段失败 Table={Table}", name);
            return [];
        }
    }

    /// <summary>
    /// 安全引用数据库标识符：校验标识符格式后按数据库方言使用双引号、方括号或反引号包裹，避免拼接注入。
    /// </summary>
    /// <param name="identifier">表名或列名。</param>
    /// <returns>带引号的标识符。</returns>
    private string QuoteIdentifier(string identifier)
    {
        if (!IdentifierPattern.IsMatch(identifier)) throw new BusinessException($"数据源标识不合法：{identifier}");
        return _db.CurrentConnectionConfig.DbType switch
        {
            SqlSugar.DbType.SqlServer => $"[{identifier}]",
            SqlSugar.DbType.MySql => $"`{identifier}`",
            _ => $"\"{identifier}\""
        };
    }

    /// <summary>
    /// 按主键或列值查询绑定数据源单行数据并转为列名到值的字典：表名/列名经标识符校验，值通过参数传入防止注入；
    /// 查询不到或异常时返回 null。
    /// </summary>
    /// <param name="tableName">表名或视图名。</param>
    /// <param name="whereColumn">过滤列名。</param>
    /// <param name="value">过滤值。</param>
    /// <returns>第一行数据字典或 null。</returns>
    private async Task<Dictionary<string, object?>?> QueryBindingRowAsync(string tableName, string whereColumn, object value)
    {
        if (!IdentifierPattern.IsMatch(tableName) || !IdentifierPattern.IsMatch(whereColumn)) return null;
        try
        {
            var sql = $"SELECT * FROM {QuoteIdentifier(tableName)} WHERE {QuoteIdentifier(whereColumn)} = @value";
            var table = await _db.Ado.GetDataTableAsync(sql, new { value });
            if (table.Rows.Count == 0) return null;
            var row = table.Rows[0];
            var result = new Dictionary<string, object?>(StringComparer.OrdinalIgnoreCase);
            foreach (DataColumn column in table.Columns) result[column.ColumnName] = row[column];
            return result;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "读取单据数据行失败 Table={Table} Column={Column}", tableName, whereColumn);
            return null;
        }
    }

    /// <summary>
    /// 加载业务单据在菜单绑定数据源中的字段值：主表按 id = bizId 读取；表体依据绑定配置的关联字段（主表字段 → 表体字段）读取首行；
    /// 返回以“来源标识:字段名”为键的 JSON 值字典，并输出主表行字段字典作为默认申请变量。
    /// </summary>
    /// <param name="bindings">菜单字段绑定列表。</param>
    /// <param name="bizId">业务单据主键。</param>
    /// <returns>条件值字典与主表变量字典。</returns>
    private async Task<(Dictionary<string, JsonElement> Values, Dictionary<string, JsonElement> MasterVariables)> LoadBizConditionValuesAsync(List<MenuFieldBinding> bindings, long bizId)
    {
        var values = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        var masterVariables = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        var master = bindings.FirstOrDefault(x => x.IsMaster) ?? bindings.First();
        var masterRow = await QueryBindingRowAsync(master.DataSourceName, "id", bizId);
        if (masterRow is null) return (values, masterVariables);
        foreach (var entry in masterRow)
        {
            var json = ApprovalConditionEvaluator.FromObject(entry.Value);
            values[$"{master.Key}:{entry.Key}"] = json;
            masterVariables[entry.Key] = json;
        }

        foreach (var detail in bindings.Where(x => !ReferenceEquals(x, master) && !x.IsMaster))
        {
            if (string.IsNullOrWhiteSpace(detail.MasterField) || string.IsNullOrWhiteSpace(detail.DetailField)) continue;
            if (!masterRow.TryGetValue(detail.MasterField, out var masterValue) || masterValue is null or DBNull) continue;
            var detailRow = await QueryBindingRowAsync(detail.DataSourceName, detail.DetailField, masterValue);
            if (detailRow is null) continue;
            foreach (var entry in detailRow)
            {
                values[$"{detail.Key}:{entry.Key}"] = ApprovalConditionEvaluator.FromObject(entry.Value);
            }
        }

        return (values, masterVariables);
    }

    /// <summary>
    /// 解析存储的发起条件 JSON：空或格式异常时返回空列表，避免异常历史配置阻断单据提交；
    /// 每条条件保留来源、字段、运算符与比较值。
    /// </summary>
    /// <param name="conditionJson">存储的条件 JSON 文本。</param>
    /// <returns>条件列表。</returns>
    private static List<DocApprovalConditionDto> ParseConditions(string? conditionJson)
    {
        if (string.IsNullOrWhiteSpace(conditionJson)) return [];
        try
        {
            return JsonSerializer.Deserialize<List<DocApprovalConditionDto>>(conditionJson, JsonOptions) ?? [];
        }
        catch (JsonException)
        {
            return [];
        }
    }

    /// <summary>
    /// 将配置实体集合转换为 DTO 集合：批量补充租户名称、流程名称、菜单名称、单据类型中文标签与条件中文摘要。
    /// </summary>
    /// <param name="entities">配置实体列表。</param>
    /// <returns>对外响应 DTO 列表。</returns>
    private async Task<List<DocApprovalFlowDto>> ToDtosAsync(List<SysDocApprovalFlow> entities)
    {
        if (entities.Count == 0) return [];
        var tenantIds = entities.Select(x => x.TenantId).Distinct().ToList();
        var tenants = await _db.Queryable<SysTenant>().Where(x => tenantIds.Contains(x.Id)).ToListAsync();
        var tenantMap = tenants.ToDictionary(x => x.Id, x => x.Name);
        var allFlows = await _db.Ado.SqlQueryAsync<FlowLookupRow>(
            "SELECT id AS Id, tenant_id AS TenantId, name AS Name, code AS Code, status AS Status FROM sys_approval_flow WHERE is_deleted = 0");
        var flowMap = allFlows.ToDictionary(x => x.Id, x => x.Name);
        var menuIds = entities.Where(x => x.MenuId.HasValue).Select(x => x.MenuId!.Value).Distinct().ToList();
        var menus = menuIds.Count == 0 ? [] : await _db.Queryable<SysMenu>().Where(x => menuIds.Contains(x.Id)).ToListAsync();
        var menuMap = menus.ToDictionary(x => x.Id, x => x.Name);
        return entities.Select(x =>
        {
            var conditions = ParseConditions(x.ConditionJson);
            return new DocApprovalFlowDto
            {
                Id = x.Id,
                TenantId = x.TenantId,
                TenantName = tenantMap.TryGetValue(x.TenantId, out var tenantName) ? tenantName : $"租户 {x.TenantId}",
                DocType = x.DocType,
                DocTypeLabel = BizTypeLabel(x.DocType),
                DocKey = x.DocKey,
                DocName = x.DocName,
                FlowId = x.FlowId,
                FlowName = flowMap.TryGetValue(x.FlowId, out var flowName) ? flowName : $"流程 {x.FlowId}",
                Enabled = x.Enabled,
                MenuId = x.MenuId,
                MenuName = x.MenuId.HasValue && menuMap.TryGetValue(x.MenuId.Value, out var menuName) ? menuName : null,
                ConditionJson = conditions.Count == 0 ? "[]" : JsonSerializer.Serialize(conditions, JsonOptions),
                ConditionText = BuildConditionSummary(conditions),
                Remark = x.Remark,
                CreateBy = x.CreateBy,
                CreateTime = x.CreateTime,
                UpdateTime = x.UpdateTime
            };
        }).ToList();
    }

    /// <summary>
    /// 生成发起条件中文摘要：将每条条件按“来源.字段 运算符 值”拼接并以“且”连接；无条件时返回“无条件”。
    /// </summary>
    /// <param name="conditions">条件列表。</param>
    /// <returns>中文摘要文本。</returns>
    private static string BuildConditionSummary(List<DocApprovalConditionDto> conditions)
    {
        if (conditions.Count == 0) return "无条件";
        var parts = conditions.Select(c =>
        {
            var source = string.IsNullOrWhiteSpace(c.Source) || string.Equals(c.Source, "master", StringComparison.OrdinalIgnoreCase) ? string.Empty : c.Source + ".";
            return $"{source}{c.Field} {OperatorLabel(c.Operator)} {ConditionValueText(c.Value)}";
        });
        return string.Join(" 且 ", parts);
    }

    /// <summary>
    /// 将运算符编码转换为中文符号：用于条件摘要展示，未知运算符原样返回。
    /// </summary>
    /// <param name="op">运算符编码。</param>
    /// <returns>中文或符号表示。</returns>
    private static string OperatorLabel(string? op) => (op ?? "eq").Trim().ToLowerInvariant() switch
    {
        "eq" => "等于",
        "ne" => "不等于",
        "gt" => "大于",
        "gte" => "大于等于",
        "lt" => "小于",
        "lte" => "小于等于",
        "contains" => "包含",
        "in" => "属于",
        _ => op ?? string.Empty
    };

    /// <summary>
    /// 将条件比较值 JSON 转为展示文本：字符串输出原文、数组以逗号连接、其他输出原始 JSON。
    /// </summary>
    /// <param name="value">条件比较值。</param>
    /// <returns>展示文本。</returns>
    private static string ConditionValueText(JsonElement? value)
    {
        if (value is null) return string.Empty;
        var element = value.Value;
        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString() ?? string.Empty,
            JsonValueKind.Array => string.Join(",", element.EnumerateArray().Select(x => ApprovalConditionEvaluator.ScalarText(x))),
            _ => ApprovalConditionEvaluator.ScalarText(element)
        };
    }

    /// <summary>
    /// 跨租户查询审批流程基础信息（仅返回未删除记录），用于超级管理员配置其他租户流程及触发时校验归属。
    /// </summary>
    /// <param name="flowId">流程主键。</param>
    /// <returns>流程基础信息或 null。</returns>
    private async Task<FlowLookupRow?> FindFlowAnyTenantAsync(long flowId)
    {
        var rows = await _db.Ado.SqlQueryAsync<FlowLookupRow>(
            "SELECT id AS Id, tenant_id AS TenantId, name AS Name, code AS Code, status AS Status FROM sys_approval_flow WHERE id = @id AND is_deleted = 0",
            new { id = flowId });
        return rows.FirstOrDefault();
    }

    /// <summary>
    /// 跨租户查询在线表单基础信息（仅返回未删除记录），用于在线表单单据配置校验表单存在与租户归属。
    /// </summary>
    /// <param name="formId">表单定义主键。</param>
    /// <returns>表单基础信息或 null。</returns>
    private async Task<FormLookupRow?> FindFormAnyTenantAsync(long formId)
    {
        var rows = await _db.Ado.SqlQueryAsync<FormLookupRow>(
            "SELECT id AS Id, name AS Name, code AS Code, status AS Status, tenant_id AS TenantId FROM sys_form_def WHERE id = @id AND is_deleted = 0",
            new { id = formId });
        return rows.FirstOrDefault();
    }

    /// <summary>菜单字段绑定运行时模型：包含来源标识、显示名称、数据源类型与名称、主从关联字段及列集合。</summary>
    private sealed class MenuFieldBinding
    {
        /// <summary>来源标识：主表固定 master，表体为绑定名称。</summary>
        public string Key { get; set; } = "master";
        /// <summary>绑定显示名称。</summary>
        public string Name { get; set; } = "主表";
        /// <summary>是否主表绑定。</summary>
        public bool IsMaster { get; set; }
        /// <summary>数据源类型（table/view）。</summary>
        public string DataSourceType { get; set; } = "table";
        /// <summary>数据源名称（表名或视图名）。</summary>
        public string DataSourceName { get; set; } = string.Empty;
        /// <summary>表体关联的主表字段名。</summary>
        public string? MasterField { get; set; }
        /// <summary>表体关联字段名。</summary>
        public string? DetailField { get; set; }
        /// <summary>数据源真实列集合。</summary>
        public List<DocApprovalColumnDto> Columns { get; set; } = [];
    }

    /// <summary>校验后的保存输入：保存服务内部使用的规范化配置字段。</summary>
    private sealed class ValidatedSaveInput
    {
        /// <summary>目标租户主键。</summary>
        public long TenantId { get; set; }
        /// <summary>单据类型标识。</summary>
        public string DocType { get; set; } = string.Empty;
        /// <summary>单据标识。</summary>
        public string DocKey { get; set; } = "*";
        /// <summary>单据显示名称。</summary>
        public string DocName { get; set; } = string.Empty;
        /// <summary>审批流程主键。</summary>
        public long FlowId { get; set; }
        /// <summary>启用状态。</summary>
        public int Enabled { get; set; }
        /// <summary>条件来源菜单主键。</summary>
        public long? MenuId { get; set; }
        /// <summary>规范化条件 JSON。</summary>
        public string? ConditionJson { get; set; }
    }

    /// <summary>跨租户查询审批流程的原始行模型。</summary>
    private sealed class FlowLookupRow
    {
        /// <summary>流程主键。</summary>
        public long Id { get; set; }
        /// <summary>流程所属租户主键。</summary>
        public long TenantId { get; set; }
        /// <summary>流程名称。</summary>
        public string Name { get; set; } = string.Empty;
        /// <summary>流程编码。</summary>
        public string Code { get; set; } = string.Empty;
        /// <summary>流程状态：1 启用、0 停用。</summary>
        public int Status { get; set; }
        /// <summary>是否已逻辑删除（此处查询仅返回未删除记录，默认 false）。</summary>
        public bool IsDeleted { get; set; }
    }

    /// <summary>跨租户查询在线表单的原始行模型。</summary>
    private sealed class FormLookupRow
    {
        /// <summary>表单定义主键。</summary>
        public long Id { get; set; }
        /// <summary>表单名称。</summary>
        public string Name { get; set; } = string.Empty;
        /// <summary>表单编码。</summary>
        public string Code { get; set; } = string.Empty;
        /// <summary>表单状态：1 启用、0 停用。</summary>
        public int Status { get; set; }
        /// <summary>表单所属租户主键。</summary>
        public long TenantId { get; set; }
    }
}
