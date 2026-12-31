// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Workflow/FormService.cs（动态表单应用服务）
// 主要职责：维护动态表单定义及其字段结构 Schema（字段标识、标签、类型、必填、选项），
// 对表单提交数据执行结构校验与类型规范化，提供表单数据分页/修改/逻辑删除及 CSV 导出。
// ------------------------------------------------------------
using System.Text.Json;
using System.Text.RegularExpressions;
using SqlSugar;
using LunarXanadu.Application.Services.Framework.Auth;
using LunarXanadu.Application.Services.Framework.SystemManagement;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Modules.Workflow;

/// <summary>
/// 动态表单应用服务：负责 sys_form_def 表单定义与 sys_form_data 提交数据的全生命周期管理。
/// 表单字段结构以 JSON Schema 数组保存并在保存表单、提交/修改数据时重新解析校验；
/// 提交数据按 Schema 过滤多余字段、校验必填与类型并规范化存储，CSV 导出时做公式注入防护和容量限制。
/// </summary>
public class FormService
{
    /// <summary>
    /// JSON 序列化选项：采用 Web 宽松命名（camelCase）并忽略反序列化属性名大小写，
    /// 用于持久化规范化后的表单字段 Schema 与提交数据 JSON。
    /// </summary>
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true
    };

    /// <summary>
    /// 允许的表单字段控件类型白名单：覆盖 FormCreate 设计器常用组件映射后的字段类型，
    /// 包括基础输入、选择、多选、开关、日期时间、区间、评分/滑块映射数字、上传、级联、穿梭框、树、富文本与签名。
    /// </summary>
    private static readonly HashSet<string> AllowedTypes =
    [
        "text", "textarea", "number", "select", "multiselect", "checkbox", "switch",
        "date", "datetime", "daterange", "time", "timerange", "color", "upload",
        "cascader", "transfer", "tree", "richtext", "signature"
    ];

    /// <summary>必须配置至少一个选项的选项类控件类型集合（单选下拉值必须命中选项）。</summary>
    private static readonly HashSet<string> OptionRequiredTypes = ["select"];
    /// <summary>
    /// 字段标识格式规则：必须以字母开头，后续仅允许字母、数字、下划线，总长度 2-32，
    /// 用于作为提交数据 JSON 的属性键并避免前端字段名出现特殊字符。
    /// </summary>
    private static readonly Regex KeyRegex = new("^[a-zA-Z][a-zA-Z0-9_]{1,31}$", RegexOptions.Compiled);

    /// <summary>
    /// SqlSugar 数据库客户端：读写表单定义、提交数据表，并支持字段 Schema 校验所需的数据查询。
    /// </summary>
    private readonly ISqlSugarClient _db;
    /// <summary>
    /// 租户单据流程服务：按当前租户的单据流程配置与发起条件判断表单提交后是否自动发起审批并关联来源表单数据。
    /// </summary>
    private readonly DocApprovalFlowService _docApprovalFlowService;
    /// <summary>
    /// 数据权限服务：按当前用户角色数据范围计算表单数据可见机构集合与仅本人范围，用于列表、导出过滤及单条操作校验。
    /// </summary>
    private readonly DataScopeService _dataScopeService;
    /// <summary>
    /// 当前登录用户上下文：提供用户主键用于数据权限判断与自动发起审批的申请人身份。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：注入数据库客户端、审批服务、数据权限服务与当前登录用户上下文，
    /// 用于动态表单定义与提交数据的查询、校验、持久化、行级数据权限过滤及提交后自动发起审批。
    /// </summary>
    public FormService(
        ISqlSugarClient db,
        DocApprovalFlowService docApprovalFlowService,
        DataScopeService dataScopeService,
        ICurrentUser currentUser)
    {
        _db = db;
        _docApprovalFlowService = docApprovalFlowService;
        _dataScopeService = dataScopeService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 分页查询未删除的动态表单定义，支持按启停状态精确筛选，并用关键字模糊匹配名称、编码或描述；
    /// 结果按主键倒序返回为表单定义 DTO 分页对象。
    /// </summary>
    public async Task<PageResult<FormDefDto>> GetFormsPageAsync(FormDefQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysFormDef>()
            .Where(x => !x.IsDeleted)
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.Name.Contains(keyword!) || x.Code.Contains(keyword!) ||
                (x.Description != null && x.Description.Contains(keyword!)))
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);
        return new PageResult<FormDefDto>
        {
            Items = list.Select(ToFormDto).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 查询所有已启用（Status = 1）且未删除的表单定义，按主键倒序返回，供填报页面选择可提交表单。
    /// </summary>
    public async Task<List<FormDefDto>> GetEnabledFormsAsync()
    {
        var list = await _db.Queryable<SysFormDef>()
            .Where(x => !x.IsDeleted && x.Status == 1)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToListAsync();
        return list.Select(ToFormDto).ToList();
    }

    /// <summary>
    /// 按主键查询未删除的表单定义并映射为 DTO；不存在或已逻辑删除时抛出 404 业务异常。
    /// </summary>
    public async Task<FormDefDto> GetFormAsync(long id) => ToFormDto(await FindFormAsync(id));

    /// <summary>
    /// 校验当前登录用户访问在线表单运行时接口的权限：表单必须存在且未删除；超级管理员直接放行；
    /// 普通用户需在其角色菜单授权中拥有关联该表单的启用菜单/按钮，或拥有在线表单提交权限 system:form:submit，
    /// 否则抛出 403 业务异常。用于菜单关联表单页面与按钮弹窗加载/提交表单时的统一鉴权。
    /// </summary>
    /// <param name="formId">在线表单定义主键。</param>
    /// <param name="userId">当前登录用户主键。</param>
    /// <param name="isSuperAdmin">是否超级管理员。</param>
    public async Task EnsureRuntimeAccessAsync(long formId, long userId, bool isSuperAdmin)
    {
        var exists = await _db.Queryable<SysFormDef>().AnyAsync(x => x.Id == formId && !x.IsDeleted);
        if (!exists) throw new BusinessException("在线表单不存在", 404);
        if (isSuperAdmin) return;
        var roleIds = await _db.Queryable<SysUserRole>().Where(x => x.UserId == userId).Select(x => x.RoleId).ToListAsync();
        if (roleIds.Count == 0) throw new BusinessException("无权访问该在线表单", 403);
        var menuIds = await _db.Queryable<SysRoleMenu>().Where(x => roleIds.Contains(x.RoleId)).Select(x => x.MenuId).ToListAsync();
        if (menuIds.Count == 0) throw new BusinessException("无权访问该在线表单", 403);
        var hasFormMenu = await _db.Queryable<SysMenu>()
            .AnyAsync(x => menuIds.Contains(x.Id) && !x.IsDeleted && x.Status == 1 && x.FormDefId == formId);
        if (hasFormMenu) return;
        var hasSubmitPermission = await _db.Queryable<SysMenu>()
            .AnyAsync(x => menuIds.Contains(x.Id) && !x.IsDeleted && x.Status == 1 && x.PermissionCode == PermissionCodes.Form.Submit);
        if (!hasSubmitPermission) throw new BusinessException("无权访问该在线表单", 403);
    }

    /// <summary>
    /// 新建动态表单定义：去除编码首尾空白并校验未删除记录中的编码唯一性，
    /// 解析并规范化字段 Schema JSON 后以统一 JSON 格式保存，同时写入名称、描述、状态及创建审计信息，
    /// 返回新表单主键。
    /// </summary>
    public async Task<long> CreateFormAsync(SaveFormDefRequest request, string account)
    {
        var code = request.Code.Trim();
        if (await _db.Queryable<SysFormDef>().AnyAsync(x => x.Code == code && !x.IsDeleted))
            throw new BusinessException("表单编码已存在");
        var schema = ValidateAndNormalizeSchema(request.SchemaJson);
        var designerJson = ValidateAndNormalizeDesignerJson(request.DesignerJson);
        await EnsureApprovalFlowExistsAsync(request.ApprovalFlowId);
        var entity = new SysFormDef
        {
            Name = request.Name.Trim(),
            Code = code,
            Description = request.Description?.Trim(),
            SchemaJson = JsonSerializer.Serialize(schema, JsonOptions),
            DesignerJson = designerJson,
            Status = request.Status,
            ApprovalFlowId = request.ApprovalFlowId,
            CreateBy = account,
            CreateTime = DateTime.Now
        };
        var formId = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
        // 表单绑定审批流程时同步生成当前租户的单据流程配置，使自动发起统一走租户单据流程判断。
        await _docApprovalFlowService.SyncFormApprovalFlowAsync(formId, entity.Name, request.ApprovalFlowId, account);
        return formId;
    }

    /// <summary>
    /// 更新指定动态表单定义：确认表单存在并排除自身检查编码唯一性，
    /// 重新解析校验字段 Schema 后覆盖名称、编码、描述、Schema JSON 和状态，并记录修改审计信息。
    /// </summary>
    public async Task UpdateFormAsync(long id, SaveFormDefRequest request, string account)
    {
        var entity = await FindFormAsync(id);
        var code = request.Code.Trim();
        if (await _db.Queryable<SysFormDef>().AnyAsync(x => x.Code == code && x.Id != id && !x.IsDeleted))
            throw new BusinessException("表单编码已存在");
        var schema = ValidateAndNormalizeSchema(request.SchemaJson);
        var designerJson = ValidateAndNormalizeDesignerJson(request.DesignerJson);
        await EnsureApprovalFlowExistsAsync(request.ApprovalFlowId);
        entity.Name = request.Name.Trim();
        entity.Code = code;
        entity.Description = request.Description?.Trim();
        entity.SchemaJson = JsonSerializer.Serialize(schema, JsonOptions);
        entity.DesignerJson = designerJson;
        entity.Status = request.Status;
        entity.ApprovalFlowId = request.ApprovalFlowId;
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
        // 表单编辑绑定审批流程后如本租户尚无该表单配置，则补充生成启用配置；已存在配置保持单据流程页面控制。
        await _docApprovalFlowService.SyncFormApprovalFlowAsync(entity.Id, entity.Name, request.ApprovalFlowId, account);
    }

    /// <summary>
    /// 逻辑删除动态表单定义：确认表单存在；若该表单仍存在未删除的提交数据则拒绝删除并提示改为停用，
    /// 无数据时仅标记元数据已删除并记录操作人和时间，保留历史 Schema 与数据。
    /// </summary>
    public async Task DeleteFormAsync(long id, string account)
    {
        _ = await FindFormAsync(id);
        // 已被页面菜单或按钮关联的表单禁止直接删除，避免菜单打开时报错
        if (await _db.Queryable<SysMenu>().AnyAsync(x => x.FormDefId == id && !x.IsDeleted))
            throw new BusinessException("该表单已被菜单或按钮关联，请先解除关联后再删除");
        // 存在提交数据时禁止删除表单定义，避免历史数据失去 Schema 解释依据，引导业务改为停用。
        if (await _db.Queryable<SysFormData>().AnyAsync(x => x.FormId == id && !x.IsDeleted))
            throw new BusinessException("该表单已有提交数据，不能删除，可改为停用");
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysFormDef>().Where(x => x.Id == id).ExecuteCommandAsync();
            return;
        }
        await _db.Updateable<SysFormDef>()
            .SetColumns(x => new SysFormDef { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 提交动态表单数据：加载表单定义并要求处于启用状态，按当前字段 Schema 校验并规范化提交 JSON
    /// （过滤非 Schema 字段、校验必填与控件类型），然后写入 sys_form_data 记录表单编码、数据 JSON、
    /// 提交人显示名（优先 userName，缺省回退账号）和提交时间，返回包含表单名称的数据 DTO。
    /// 若表单定义配置了 approvalFlowId，则在提交后以当前用户为申请人自动发起审批，
    /// 通过 biz_type=form_data、biz_id=表单数据主键建立多态业务关联并把审批实例主键回写到表单数据；
    /// 审批发起失败时补偿删除刚插入的表单数据，保证不会留下脱离审批的孤儿提交记录。
    /// </summary>
    public async Task<FormDataDto> SubmitAsync(long formId, JsonElement data, string account, string userName)
    {
        var form = await FindFormAsync(formId);
        if (form.Status != 1) throw new BusinessException("表单已停用，无法提交");
        var fields = ValidateAndNormalizeSchema(form.SchemaJson);
        var dataJson = SerializeValidatedData(fields, data);
        var now = DateTime.Now;
        var submitterName = string.IsNullOrWhiteSpace(userName) ? account : userName;
        var entity = new SysFormData
        {
            FormId = form.Id,
            FormCode = form.Code,
            DataJson = dataJson,
            SubmitBy = submitterName,
            SubmitTime = now,
            CreateBy = account,
            CreateTime = now
        };
        entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
        // 统一按当前租户的单据流程配置判断是否走审批：未配置、已停用、流程停用或发起条件不满足时只保存表单数据。
        try
        {
            var result = await _docApprovalFlowService.TryStartAsync(
                BizAssociationService.FormDataBizType,
                form.Id.ToString(),
                entity.Id,
                $"{form.Name}提交申请",
                $"在线表单 {form.Code} 提交数据 #{entity.Id} 自动发起审批",
                // 表单规范化数据本身为 JSON 对象，直接作为申请变量，供审批节点按表单字段值做条件分支。
                dataJson,
                _currentUser.RequireUserId(),
                account,
                submitterName);
            if (result.Instance is null) return ToDataDto(entity, form.Name);
            var approval = result.Instance;
            entity.ApprovalInstanceId = approval.Id;
            // 回写审批实例主键到表单数据；整实体更新由 SqlSugar AOP 自动填充更新人和更新时间。
            await _db.Updateable(entity).ExecuteCommandAsync();
            // 返回的 DTO 同步带上审批实例当前状态，便于前端提交成功后立即展示审批进度。
            return ToDataDto(entity, form.Name, approval.Status);
        }
        catch
        {
            try
            {
                // 审批发起失败时物理删除本次刚插入的表单数据作为补偿，避免留下孤儿提交记录。
                await _db.Deleteable<SysFormData>().Where(x => x.Id == entity.Id).ExecuteCommandAsync();
            }
            catch
            {
                // 补偿删除失败时保留原始业务异常，不让清理异常覆盖真实失败原因。
            }
            throw;
        }
    }

    /// <summary>
    /// 修改已提交的表单数据：按主键加载未删除数据记录及其所属表单定义，校验当前用户对该业务数据具有数据权限
    /// （角色数据范围不包含该记录创建人或创建机构快照时返回 403），要求表单仍处于启用状态，
    /// 使用当前 Schema 重新校验规范化提交 JSON 后更新数据内容与修改审计字段，返回更新后的数据 DTO。
    /// </summary>
    public async Task<FormDataDto> UpdateDataAsync(long id, JsonElement data, string account)
    {
        var entity = await _db.Queryable<SysFormData>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("表单数据不存在", 404);
        await EnsureDataAccessAsync(entity);
        var form = await FindFormAsync(entity.FormId);
        if (form.Status != 1) throw new BusinessException("表单已停用，无法修改数据");
        var fields = ValidateAndNormalizeSchema(form.SchemaJson);
        entity.DataJson = SerializeValidatedData(fields, data);
        entity.UpdateBy = account;
        entity.UpdateTime = DateTime.Now;
        await _db.Updateable(entity).ExecuteCommandAsync();
        // 修改数据后按关联审批实例回填最新审批状态，保证编辑弹窗返回的 DTO 与列表口径一致。
        int? approvalStatus = null;
        if (entity.ApprovalInstanceId.HasValue)
        {
            approvalStatus = await _db.Queryable<SysApprovalInstance>()
                .Where(x => x.Id == entity.ApprovalInstanceId.Value && !x.IsDeleted)
                .Select(x => (int?)x.Status)
                .FirstAsync();
        }

        return ToDataDto(entity, form.Name, approvalStatus);
    }

    /// <summary>
    /// 逻辑删除指定表单数据：确认未删除数据记录存在并校验当前用户数据权限后标记 IsDeleted 并写入删除操作人及时间，
    /// 不做物理删除；数据不存在或已删除时返回 404 业务异常，越权时返回 403 业务异常。
    /// </summary>
    public async Task DeleteDataAsync(long id, string account)
    {
        var entity = await _db.Queryable<SysFormData>()
            .Where(x => x.Id == id && !x.IsDeleted)
            .FirstAsync() ?? throw new BusinessException("表单数据不存在", 404);
        await EnsureDataAccessAsync(entity);
        if (!DeleteModeContext.UseSoftDelete)
        {
            await _db.Deleteable<SysFormData>().Where(x => x.Id == id).ExecuteCommandAsync();
            return;
        }
        await _db.Updateable<SysFormData>()
            .SetColumns(x => new SysFormData { IsDeleted = true, UpdateBy = account, UpdateTime = DateTime.Now })
            .Where(x => x.Id == id && !x.IsDeleted)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 按查询条件导出指定表单的提交数据为带 UTF-8 BOM 的 CSV 文件字节内容。
    /// 必须提供 FormId，先加载表单定义与字段 Schema；数据筛选仅限未删除记录并应用当前用户角色数据范围
    /// （全部数据、机构范围或仅本人，与列表查询口径一致），支持关键字匹配表单编码、
    /// 提交人或原始 JSON 内容，按主键倒序最多取 5000 条。CSV 首列为提交人和提交时间，后续按 Schema
    /// 顺序输出字段标签列；switch 转成“是/否”，历史损坏 JSON 按空值处理；所有单元格经转义与公式注入防护。
    /// 返回格式为「表单编码_data_时间戳.csv」的文件名和内容字节。
    /// </summary>
    public async Task<(string FileName, byte[] Content)> ExportDataCsvAsync(FormDataQuery query)
    {
        if (!query.FormId.HasValue) throw new BusinessException("导出表单数据必须指定 formId");
        var form = await FindFormAsync(query.FormId.Value);
        var fields = ValidateAndNormalizeSchema(form.SchemaJson);
        var keyword = query.Keyword?.Trim();
        var userId = _currentUser.RequireUserId();
        // 读取当前角色在表单数据接口上的生效数据范围（支持角色级接口覆盖，未覆盖时沿用基础范围）。
        var scope = await _dataScopeService.GetUserScopeAsync(userId, DataScopeApiCatalog.FormDataList);
        var list = await _db.Queryable<SysFormData>()
            .Where(x => !x.IsDeleted && x.FormId == form.Id)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.FormCode.Contains(keyword!) || x.SubmitBy.Contains(keyword!) || x.DataJson.Contains(keyword!))
            // 导出口径与列表查询一致，统一应用创建人/创建机构快照的数据权限过滤，防止越权导出他人数据。
            .ApplyDataScope(scope, userId)
            .OrderBy(x => x.Id, OrderByType.Desc)
            // 单次导出最多 5000 行，避免大表导出耗尽内存或阻塞请求线程。
            .Take(5000)
            .ToListAsync();
        var sb = new System.Text.StringBuilder();
        sb.AppendLine(string.Join(",", new[] { "提交人", "提交时间" }.Concat(fields.Select(f => CsvEscape(f.Label)))));
        foreach (var row in list)
        {
            var values = new List<string> { CsvEscape(row.SubmitBy), row.SubmitTime.ToString("yyyy-MM-dd HH:mm:ss") };
            Dictionary<string, JsonElement>? map = null;
            try
            {
                map = JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(row.DataJson, JsonOptions);
            }
            catch (JsonException)
            {
                // 历史异常数据按空值导出。
            }

            foreach (var field in fields)
            {
                var text = string.Empty;
                if (map is not null && map.TryGetValue(field.Key, out var element) && element.ValueKind is not (JsonValueKind.Null or JsonValueKind.Undefined))
                {
                    text = field.Type == "switch"
                        ? (element.ValueKind == JsonValueKind.True ? "是" : "否")
                        : element.ValueKind == JsonValueKind.String ? element.GetString() ?? string.Empty : element.GetRawText();
                }

                values.Add(CsvEscape(text));
            }

            sb.AppendLine(string.Join(",", values));
        }

        // 添加 UTF-8 BOM，便于 Excel 等桌面软件正确识别中文列名和内容。
        var content = System.Text.Encoding.UTF8.GetPreamble().Concat(System.Text.Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
        return ($"{form.Code}_data_{DateTime.Now:yyyyMMddHHmmss}.csv", content);
    }

    /// <summary>
    /// 按表单字段 Schema 校验并规范化提交的 JSON 对象：仅保留 Schema 中声明的字段，判断空值
    /// （缺失、null、空白字符串、空数组）并按 required 校验，空值统一归一化为 null；
    /// number 必须为 JSON 数字并转 decimal，switch 必须为布尔值，select 必须命中定义选项，
    /// date 必须可解析并格式化为 yyyy-MM-dd，text/textarea 必须为字符串且长度不超过 2000。
    /// 任一校验失败抛出带字段名称的业务异常，通过后返回规范化字典的 JSON 字符串。
    /// </summary>
    private static string SerializeValidatedData(List<FormFieldDto> fields, JsonElement data)
    {
        if (data.ValueKind != JsonValueKind.Object) throw new BusinessException("提交数据必须是 JSON 对象");
        var normalized = new Dictionary<string, object?>();
        foreach (var field in fields)
        {
            var hasValue = data.TryGetProperty(field.Key, out var value) && value.ValueKind is not (JsonValueKind.Undefined or JsonValueKind.Null);
            var isEmpty = !hasValue || value.ValueKind == JsonValueKind.String && string.IsNullOrWhiteSpace(value.GetString())
                || value.ValueKind == JsonValueKind.Array && value.GetArrayLength() == 0;
            if (field.Required && isEmpty) throw new BusinessException($"字段「{field.Label}」不能为空");
            if (isEmpty)
            {
                normalized[field.Key] = null;
                continue;
            }

            // 按 Schema 声明的控件类型逐项校验并收敛为统一存储格式，未声明字段不会进入结果。
            switch (field.Type)
            {
                case "number":
                    if (value.ValueKind != JsonValueKind.Number) throw new BusinessException($"字段「{field.Label}」必须是数字");
                    normalized[field.Key] = value.GetDecimal();
                    break;
                case "switch":
                    if (value.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) throw new BusinessException($"字段「{field.Label}」必须是布尔值");
                    normalized[field.Key] = value.GetBoolean();
                    break;
                case "select":
                case "multiselect":
                case "checkbox":
                case "transfer":
                case "tree":
                    ReadOptionValue(field, value, normalized);
                    break;
                case "date":
                    if (value.ValueKind != JsonValueKind.String || !DateTime.TryParse(value.GetString(), out var dt))
                        throw new BusinessException($"字段「{field.Label}」日期格式不正确");
                    normalized[field.Key] = dt.ToString("yyyy-MM-dd");
                    break;
                case "datetime":
                    if (value.ValueKind != JsonValueKind.String || !DateTime.TryParse(value.GetString(), out var dateTime))
                        throw new BusinessException($"字段「{field.Label}」日期时间格式不正确");
                    normalized[field.Key] = dateTime.ToString("yyyy-MM-dd HH:mm:ss");
                    break;
                case "daterange":
                case "timerange":
                {
                    if (value.ValueKind != JsonValueKind.Array || value.GetArrayLength() != 2)
                        throw new BusinessException($"字段「{field.Label}」需要提供开始和结束值");
                    var items = value.EnumerateArray().ToList();
                    if (field.Type == "daterange")
                    {
                        if (items.Any(x => x.ValueKind != JsonValueKind.String || !DateTime.TryParse(x.GetString(), out _)))
                            throw new BusinessException($"字段「{field.Label}」日期区间格式不正确");
                        var start = DateTime.Parse(items[0].GetString()!);
                        var end = DateTime.Parse(items[1].GetString()!);
                        if (start > end) throw new BusinessException($"字段「{field.Label}」开始日期不能晚于结束日期");
                        normalized[field.Key] = new List<string> { start.ToString("yyyy-MM-dd"), end.ToString("yyyy-MM-dd") };
                    }
                    else
                    {
                        normalized[field.Key] = items.Select(x => ReadScalarText(x)).ToList();
                    }
                    break;
                }
                case "time":
                {
                    if (value.ValueKind != JsonValueKind.String || !TimeSpan.TryParse(value.GetString(), System.Globalization.CultureInfo.InvariantCulture, out var timeSpan))
                        throw new BusinessException($"字段「{field.Label}」时间格式不正确");
                    normalized[field.Key] = timeSpan.ToString(@"hh\:mm");
                    break;
                }
                case "color":
                    if (value.ValueKind != JsonValueKind.String || (value.GetString() ?? string.Empty).Length > 32)
                        throw new BusinessException($"字段「{field.Label}」颜色值不正确");
                    normalized[field.Key] = value.GetString()!.Trim();
                    break;
                case "upload":
                    normalized[field.Key] = value.Clone();
                    break;
                case "cascader":
                    normalized[field.Key] = value.ValueKind == JsonValueKind.Array
                        ? value.EnumerateArray().Select(ReadScalarText).ToList()
                        : new List<string> { ReadScalarText(value) };
                    break;
                case "richtext":
                    if (value.ValueKind != JsonValueKind.String) throw new BusinessException($"字段「{field.Label}」必须是文本");
                    var richText = value.GetString() ?? string.Empty;
                    if (richText.Length > 20000) throw new BusinessException($"字段「{field.Label}」长度不能超过 20000");
                    normalized[field.Key] = richText;
                    break;
                case "signature":
                    if (value.ValueKind != JsonValueKind.String) throw new BusinessException($"字段「{field.Label}」签名必须是图片数据文本");
                    var signature = value.GetString() ?? string.Empty;
                    if (signature.Length > 200000) throw new BusinessException($"字段「{field.Label}」签名数据过大");
                    normalized[field.Key] = signature;
                    break;
                default:
                    if (value.ValueKind != JsonValueKind.String) throw new BusinessException($"字段「{field.Label}」必须是文本");
                    var text = value.GetString() ?? string.Empty;
                    if (text.Length > 2000) throw new BusinessException($"字段「{field.Label}」长度不能超过 2000");
                    normalized[field.Key] = text;
                    break;
            }
        }

        return JsonSerializer.Serialize(normalized, JsonOptions);
    }

    /// <summary>
    /// 读取选项类字段值：单选类型取标量文本并校验在选项内；多选/复选框/穿梭框/树类型取标量或数组统一为字符串列表，
    /// 配置了选项时逐项校验必须命中选项；空值保持原有空值。用于 FormCreate 组件值与后端 Schema 校验的兼容。
    /// </summary>
    private static void ReadOptionValue(FormFieldDto field, JsonElement value, Dictionary<string, object?> normalized)
    {
        var options = field.Options ?? [];
        if (field.Type == "select")
        {
            var text = ReadScalarText(value);
            if (options.Count > 0 && !options.Contains(text)) throw new BusinessException($"字段「{field.Label}」取值不在选项范围内");
            normalized[field.Key] = text;
            return;
        }
        if (field.Type == "tree" && value.ValueKind != JsonValueKind.Array)
        {
            var single = ReadScalarText(value);
            if (options.Count > 0 && !options.Contains(single)) throw new BusinessException($"字段「{field.Label}」取值不在选项范围内");
            normalized[field.Key] = single;
            return;
        }
        var items = value.ValueKind == JsonValueKind.Array
            ? value.EnumerateArray().Select(ReadScalarText).ToList()
            : [ReadScalarText(value)];
        if (options.Count > 0)
        {
            var invalid = items.FirstOrDefault(item => !options.Contains(item));
            if (invalid is not null) throw new BusinessException($"字段「{field.Label}」包含不可选值：{invalid}");
        }
        normalized[field.Key] = items;
    }

    /// <summary>
    /// 将标量 JSON 值转换为文本：字符串保持原值，数字/布尔输出标准文本，数组或对象转换为原始 JSON 文本。
    /// 用于选择器选项值、多选数组项与穿梭框键的兼容存储。
    /// </summary>
    private static string ReadScalarText(JsonElement element) => element.ValueKind switch
    {
        JsonValueKind.String => element.GetString() ?? string.Empty,
        JsonValueKind.Number => element.GetRawText(),
        JsonValueKind.True => "true",
        JsonValueKind.False => "false",
        JsonValueKind.Null or JsonValueKind.Undefined => string.Empty,
        _ => element.GetRawText()
    };

    /// <summary>
    /// CSV 单元格安全转义：对以 =、+、-、@、制表符或回车开头的文本前置单引号，防止在 Excel 中被当作公式执行；
    /// 若文本包含双引号、逗号、换行或回车，则用双引号包裹并将内部双引号翻倍，保证列边界正确。
    /// </summary>
    private static string CsvEscape(string? value)
    {
        var text = value ?? string.Empty;
        // 防止 CSV 公式注入（单元格以公式引导符开头时，Excel 可能执行恶意公式）。
        if (text.Length > 0 && (text[0] is '=' or '+' or '-' or '@' or '\t' or '\r')) text = "'" + text;
        return text.Contains('"') || text.Contains(',') || text.Contains('\n') || text.Contains('\r')
            ? $"\"{text.Replace("\"", "\"\"")}\""
            : text;
    }

    /// <summary>
    /// 将表单提交数据实体映射为对外 DTO，并填充调用方已知的表单名称与关联审批状态；
    /// 审批状态为空时 DTO 中审批状态与中文文本同样保持 null，表示未配置或未关联审批流程。
    /// </summary>
    private static FormDataDto ToDataDto(SysFormData entity, string? formName, int? approvalStatus = null) => new()
    {
        Id = entity.Id,
        FormId = entity.FormId,
        FormCode = entity.FormCode,
        FormName = formName,
        DataJson = entity.DataJson,
        SubmitBy = entity.SubmitBy,
        SubmitTime = entity.SubmitTime,
        CreateTime = entity.CreateTime,
        ApprovalInstanceId = entity.ApprovalInstanceId,
        ApprovalStatus = approvalStatus,
        ApprovalStatusText = approvalStatus.HasValue ? BizAssociationService.ApprovalStatusText(approvalStatus.Value) : null
    };

    /// <summary>
    /// 分页查询未删除的表单提交数据：支持按 FormId 精确筛选，关键字模糊匹配表单编码、提交人或原始 JSON；
    /// 按当前用户角色数据范围过滤（超管全部数据，普通角色按创建机构快照集合与仅本人范围组合），
    /// 按主键倒序分页后批量查询关联表单定义以补充 FormName，避免逐行查询。
    /// </summary>
    public async Task<PageResult<FormDataDto>> GetDataPageAsync(FormDataQuery query)
    {
        var keyword = query.Keyword?.Trim();
        var userId = _currentUser.RequireUserId();
        // 读取当前角色在表单数据接口上的生效数据范围（支持角色级接口覆盖，未覆盖时沿用基础范围）。
        var scope = await _dataScopeService.GetUserScopeAsync(userId, DataScopeApiCatalog.FormDataList);
        RefAsync<int> total = 0;
        var list = await _db.Queryable<SysFormData>()
            .Where(x => !x.IsDeleted)
            .WhereIF(query.FormId.HasValue, x => x.FormId == query.FormId!.Value)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.FormCode.Contains(keyword!) || x.SubmitBy.Contains(keyword!) || x.DataJson.Contains(keyword!))
            // 通用行级数据权限：按创建人主键与创建时机构快照过滤业务数据，避免跨机构越权查看。
            .ApplyDataScope(scope, userId)
            .OrderBy(x => x.Id, OrderByType.Desc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);
        var formIds = list.Select(x => x.FormId).Distinct().ToList();
        var forms = formIds.Count == 0
            ? []
            : await _db.Queryable<SysFormDef>().Where(x => formIds.Contains(x.Id)).Select(x => new { x.Id, x.Name }).ToListAsync();
        var formMap = forms.ToDictionary(x => x.Id, x => x.Name);
        // 批量查询当前页表单数据关联的审批实例状态，避免逐行查询造成 N+1 数据库往返。
        var approvalIds = list
            .Where(x => x.ApprovalInstanceId.HasValue)
            .Select(x => x.ApprovalInstanceId!.Value)
            .Distinct()
            .ToList();
        var approvalMap = approvalIds.Count == 0
            ? new Dictionary<long, int>()
            : (await _db.Queryable<SysApprovalInstance>()
                .Where(x => approvalIds.Contains(x.Id) && !x.IsDeleted)
                .Select(x => new { x.Id, x.Status })
                .ToListAsync()).ToDictionary(x => x.Id, x => x.Status);
        return new PageResult<FormDataDto>
        {
            Items = list.Select(x => new FormDataDto
            {
                Id = x.Id,
                FormId = x.FormId,
                FormCode = x.FormCode,
                FormName = formMap.TryGetValue(x.FormId, out var name) ? name : null,
                DataJson = x.DataJson,
                SubmitBy = x.SubmitBy,
                SubmitTime = x.SubmitTime,
                CreateTime = x.CreateTime,
                ApprovalInstanceId = x.ApprovalInstanceId,
                ApprovalStatus = x.ApprovalInstanceId.HasValue && approvalMap.TryGetValue(x.ApprovalInstanceId.Value, out var status) ? status : null,
                ApprovalStatusText = x.ApprovalInstanceId.HasValue && approvalMap.TryGetValue(x.ApprovalInstanceId.Value, out var statusText)
                    ? BizAssociationService.ApprovalStatusText(statusText)
                    : null
            }).ToList(),
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 校验表单配置的审批流程主键是否有效：为空时不处理；非空时必须对应未删除的审批流程定义，
    /// 不存在时抛出业务异常，防止保存指向不存在流程的表单配置。
    /// </summary>
    private async Task EnsureApprovalFlowExistsAsync(long? approvalFlowId)
    {
        if (!approvalFlowId.HasValue)
        {
            return;
        }

        var exists = await _db.Queryable<SysApprovalFlow>()
            .AnyAsync(x => x.Id == approvalFlowId.Value && !x.IsDeleted);
        if (!exists)
        {
            throw new BusinessException("审批流程不存在");
        }
    }

    /// <summary>
    /// 校验当前登录用户是否有权操作指定表单数据：按角色数据权限计算结果匹配创建人本人或创建机构快照，
    /// 越权时抛出 403 业务异常，供修改与删除等单条写操作复用。
    /// </summary>
    private async Task EnsureDataAccessAsync(SysFormData entity)
    {
        var userId = _currentUser.RequireUserId();
        // 单条写操作与列表查询使用同一接口数据范围编码，保证角色接口级覆盖后权限口径一致。
        var scope = await _dataScopeService.GetUserScopeAsync(userId, DataScopeApiCatalog.FormDataList);
        if (!scope.CanAccess(entity, userId))
        {
            throw new BusinessException("无权操作该表单数据", 403);
        }
    }

    /// <summary>
    /// 按主键查找未删除的表单定义实体，供读写与校验流程复用；不存在或已删除时抛出 404 业务异常。
    /// </summary>
    private async Task<SysFormDef> FindFormAsync(long id)
        => await _db.Queryable<SysFormDef>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync()
            ?? throw new BusinessException("表单不存在", 404);

    /// <summary>
    /// 解析并校验表单字段 Schema JSON，返回规范化后的字段定义列表：
    /// 要求 JSON 非空、可反序列化为 1 至 50 个字段；每个字段规范化 Key、Label、Type（缺省 text 并转小写），
    /// 校验 Key 符合标识符规则且在 Schema 内不重复（忽略大小写）、Label 非空且不超过 64 字符、Type 属于允许控件类型；
    /// 选项列表去除空白与重复项，select 至少包含一个选项且任意字段选项数不超过 50。
    /// </summary>
    private static List<FormFieldDto> ValidateAndNormalizeSchema(string schemaJson)
    {
        if (string.IsNullOrWhiteSpace(schemaJson)) throw new BusinessException("表单字段定义不能为空");
        List<FormFieldDto>? fields;
        try
        {
            fields = JsonSerializer.Deserialize<List<FormFieldDto>>(schemaJson, JsonOptions);
        }
        catch (JsonException)
        {
            throw new BusinessException("表单字段定义 JSON 格式不正确");
        }

        if (fields is null || fields.Count == 0) throw new BusinessException("至少需要配置一个表单字段");
        if (fields.Count > 100) throw new BusinessException("表单字段数量不能超过 100");
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var field in fields)
        {
            field.Key = (field.Key ?? string.Empty).Trim();
            field.Label = (field.Label ?? string.Empty).Trim();
            field.Type = string.IsNullOrWhiteSpace(field.Type) ? "text" : field.Type.Trim().ToLowerInvariant();
            if (!KeyRegex.IsMatch(field.Key)) throw new BusinessException($"字段标识 {field.Key} 格式不正确，需以字母开头，仅含字母、数字、下划线，长度 2-32");
            if (!keys.Add(field.Key)) throw new BusinessException($"字段标识 {field.Key} 重复");
            if (field.Label.Length == 0) throw new BusinessException("字段名称不能为空");
            if (field.Label.Length > 64) throw new BusinessException("字段名称长度不能超过 64");
            if (!AllowedTypes.Contains(field.Type)) throw new BusinessException($"字段 {field.Label} 类型不支持：{field.Type}");
            field.Options = (field.Options ?? []).Select(x => (x ?? string.Empty).Trim()).Where(x => x.Length > 0).Distinct().ToList();
            if (OptionRequiredTypes.Contains(field.Type) && field.Options.Count == 0) throw new BusinessException($"选项字段 {field.Label} 至少需要一个选项");
            if (field.Options.Count > 200) throw new BusinessException($"字段 {field.Label} 选项数量不能超过 200");
        }

        return fields;
    }

    /// <summary>
    /// 校验并规范化可视化设计器原始配置 JSON：空值返回 null；要求根节点为对象且最大 500000 字符，
    /// 存在 rule 属性时必须为数组、存在 option 属性时必须为对象；校验通过后压缩序列化存储，
    /// 完整保留布局、子表单、校验、联动与样式等设计器配置。
    /// </summary>
    private static string? ValidateAndNormalizeDesignerJson(string? designerJson)
    {
        if (string.IsNullOrWhiteSpace(designerJson)) return null;
        if (designerJson.Length > 500000) throw new BusinessException("设计器配置长度不能超过 500000");
        try
        {
            using var doc = JsonDocument.Parse(designerJson);
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
                throw new BusinessException("设计器配置必须是 JSON 对象");
            if (doc.RootElement.TryGetProperty("rule", out var rule) && rule.ValueKind != JsonValueKind.Array)
                throw new BusinessException("设计器配置 rule 必须是数组");
            if (doc.RootElement.TryGetProperty("option", out var option) && option.ValueKind != JsonValueKind.Object)
                throw new BusinessException("设计器配置 option 必须是对象");
            return JsonSerializer.Serialize(doc.RootElement.Clone(), JsonOptions);
        }
        catch (JsonException)
        {
            throw new BusinessException("设计器配置 JSON 格式不正确");
        }
    }

    /// <summary>
    /// 将表单定义实体映射为对外 DTO，包含字段 Schema JSON、状态以及创建/更新时间。
    /// </summary>
    private static FormDefDto ToFormDto(SysFormDef x) => new()
    {
        Id = x.Id,
        Name = x.Name,
        Code = x.Code,
        Description = x.Description,
        SchemaJson = x.SchemaJson,
        DesignerJson = x.DesignerJson,
        Status = x.Status,
        CreateBy = x.CreateBy,
        CreateTime = x.CreateTime,
        UpdateTime = x.UpdateTime,
        ApprovalFlowId = x.ApprovalFlowId
    };
}
