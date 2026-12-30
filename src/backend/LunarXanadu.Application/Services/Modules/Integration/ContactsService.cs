// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Modules/Integration/ContactsService.cs
// 主要职责：企业通讯录集成与组织用户同步服务。对接钉钉开放平台与企业微信通讯录接口，
//           探测渠道启用/凭据配置状态、实时拉取远端部门与用户，并以 dd_/wc_ 前缀映射编码/账号，
//           将远端部门树与用户增量同步（upsert）到本地 SysOrg、SysUser 表。
// ------------------------------------------------------------
using System.Text;
using System.Text.Json;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Modules.Integration;

/// <summary>
/// 企业通讯录应用服务：封装钉钉开放平台（gettoken、部门 listsub 广度遍历、用户分页列表）
/// 和企业微信（gettoken、department/list、user/list 全量递归）两套协议适配。
/// 拉取结果可只读返回，也可通过同步流程把远端部门父子关系与用户资料以幂等 upsert 方式写入本地
/// <c>SysOrg</c>、<c>SysUser</c>：钉钉使用 <c>dd_</c> 前缀、企业微信使用 <c>wc_</c> 前缀隔离两渠道数据。
/// 同步只新增和更新，不会清理远端已删除但在本地仍存在的部门或用户。
/// </summary>
public class ContactsService
{
    /// <summary>钉钉通讯录配置：启用开关、AppKey/AppSecret 与应用基础地址。</summary>
    private readonly DingTalkSettings _dingTalk;
    /// <summary>企业微信通讯录配置：启用开关、CorpId/Secret/AgentId 与基础地址。</summary>
    private readonly WeComSettings _weCom;
    /// <summary>SqlSugar 数据库客户端：查询和写入本地组织、用户记录并执行软删除过滤。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>密码哈希器：为通讯录同步新建的本地用户生成随机初始密码哈希，避免留空或明文密码。</summary>
    private readonly IPasswordHasher _passwordHasher;

    /// <summary>
    /// 注入钉钉与企业微信通讯录配置、数据库客户端和密码哈希器，供远端拉取与本地组织用户同步使用。
    /// </summary>
    public ContactsService(DingTalkSettings dingTalk, WeComSettings weCom, ISqlSugarClient db, IPasswordHasher passwordHasher)
    {
        _dingTalk = dingTalk;
        _weCom = weCom;
        _db = db;
        _passwordHasher = passwordHasher;
    }

    /// <summary>
    /// 返回通讯录渠道状态摘要：分别给出钉钉和企业微信的启用开关，以及“已启用且必填凭据齐全”才算配置完成的标记
    /// （钉钉需 AppKey/AppSecret，企业微信需 CorpId/Secret）。不会调用外部接口，也不返回任何密钥内容。
    /// </summary>
    public ContactsStatusDto GetStatus() => new()
    {
        DingTalkEnabled = _dingTalk.Enabled,
        DingTalkConfigured = _dingTalk.Enabled && !string.IsNullOrWhiteSpace(_dingTalk.AppKey) && !string.IsNullOrWhiteSpace(_dingTalk.AppSecret),
        WeComEnabled = _weCom.Enabled,
        WeComConfigured = _weCom.Enabled && !string.IsNullOrWhiteSpace(_weCom.CorpId) && !string.IsNullOrWhiteSpace(_weCom.Secret)
    };

    /// <summary>
    /// 按渠道实时拉取远端通讯录：provider 去除空白并转小写后仅接受 dingtalk 或 wecom，
    /// 分别委托 <see cref="FetchDingTalkAsync"/> 或 <see cref="FetchWeComAsync"/> 获取部门和用户列表；
    /// 仅返回外部通讯录数据，不写入本地数据库，渠道不支持时抛出业务异常。
    /// </summary>
    public async Task<ExternalContactsDto> GetContactsAsync(string provider)
    {
        var normalized = provider.Trim().ToLowerInvariant();
        return normalized switch
        {
            "dingtalk" => await FetchDingTalkAsync(),
            "wecom" => await FetchWeComAsync(),
            _ => throw new BusinessException("通讯录渠道仅支持 dingtalk 或 wecom")
        };
    }

    /// <summary>
    /// 将指定渠道的远端通讯录同步到本地组织和用户：先拉取远端数据，再以渠道前缀加远端 ID 生成稳定业务键
    /// （钉钉 <c>dd_</c>、企业微信 <c>wc_</c>）执行增量 upsert。
    /// 部门按编码查重，不存在则新建（默认根节点、启用），存在则同步名称，随后第二遍按远端父部门 ID 映射回填本地 ParentId；
    /// 用户按账号查重，账号超长截断至 64 字符，新建时写入随机初始密码哈希、启用状态、首个可映射的部门 ID，
    /// 已存在时仅用远端非空值更新姓名、邮箱、手机号和归属部门。所有变更均写入操作人审计字段；
    /// 返回渠道、远端部门/用户总数、新增与更新用户数及中文摘要，不删除本地已有但远端缺失的数据。
    /// </summary>
    public async Task<ContactsSyncResultDto> SyncAsync(string provider, string account)
    {
        var normalized = provider.Trim().ToLowerInvariant();
        var contacts = await GetContactsAsync(normalized);
        // 前缀隔离两个渠道的远端 ID 空间：dd_ 对应钉钉，wc_ 对应企业微信，同时复用为本地账号和部门编码前缀。
        var prefix = normalized == "dingtalk" ? "dd_" : "wc_";
        var orgMap = new Dictionary<string, long>();
        var createdOrgs = 0;
        foreach (var dept in contacts.Departments)
        {
            var code = $"{prefix}{dept.Id}";
            var entity = await _db.Queryable<SysOrg>().Where(x => x.Code == code && !x.IsDeleted).FirstAsync();
            if (entity is null)
            {
                entity = new SysOrg
                {
                    // 父级关系留到第二遍统一回填，避免远端部门列表顺序导致父节点尚未创建时无法解析本地 ParentId。
                    ParentId = 0, Name = dept.Name, Code = code, Sort = 0, Status = 1,
                    Remark = $"{(normalized == "dingtalk" ? "钉钉" : "企业微信")}通讯录同步",
                    CreateBy = account, CreateTime = DateTime.Now
                };
                entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
                createdOrgs++;
            }
            else if (entity.Name != dept.Name)
            {
                // 已存在部门只在名称变化时更新，避免无意义的数据库写入和审计时间漂移。
                entity.Name = dept.Name;
                entity.UpdateBy = account;
                entity.UpdateTime = DateTime.Now;
                await _db.Updateable(entity).ExecuteCommandAsync();
            }

            // 记录远端部门 ID 到本地主键的映射，供父子关系回填与用户归属部门使用。
            orgMap[dept.Id] = entity.Id;
        }

        // 第二遍建立部门父子关系：父部门 ID 未出现或未映射（如根部门 parent_id 为 0）时保持原 ParentId 为 0。
        foreach (var dept in contacts.Departments)
        {
            if (string.IsNullOrWhiteSpace(dept.ParentId) || !orgMap.TryGetValue(dept.ParentId, out var parentLocalId)) continue;
            if (!orgMap.TryGetValue(dept.Id, out var localId)) continue;
            // 条件更新仅在 ParentId 实际变化时执行，减少重复同步时的无效写操作。
            await _db.Updateable<SysOrg>().SetColumns(x => new SysOrg { ParentId = parentLocalId }).Where(x => x.Id == localId && x.ParentId != parentLocalId).ExecuteCommandAsync();
        }

        var createdUsers = 0;
        var updatedUsers = 0;
        foreach (var remoteUser in contacts.Users)
        {
            var userAccount = (prefix + remoteUser.UserId).Trim();
            // SysUser.Account 列长度上限为 64，超长远端 ID 直接截断，保证同步不因字段长度失败。
            if (userAccount.Length > 64) userAccount = userAccount[..64];
            // 取用户所属部门中第一个能映射到本地部门的值作为主归属部门；无法映射时 OrgId 置空表示未分配部门。
            long? orgId = remoteUser.DepartmentIds.Select(id => orgMap.TryGetValue(id, out var value) ? value : 0).FirstOrDefault(x => x > 0);
            if (orgId == 0) orgId = null;
            var user = await _db.Queryable<SysUser>().Where(x => x.Account == userAccount && !x.IsDeleted).FirstAsync();
            if (user is null)
            {
                user = new SysUser
                {
                    Account = userAccount,
                    // 远端用户不携带可用密码，使用随机 GUID 加强密码复杂度要求后哈希，并要求尽快/不可直接猜测登录。
                    PasswordHash = _passwordHasher.Hash(Guid.NewGuid().ToString("N") + "Aa1!"),
                    PasswordChangedTime = DateTime.Now,
                    Name = string.IsNullOrWhiteSpace(remoteUser.Name) ? userAccount : remoteUser.Name,
                    Email = string.IsNullOrWhiteSpace(remoteUser.Email) ? null : remoteUser.Email,
                    Phone = string.IsNullOrWhiteSpace(remoteUser.Mobile) ? null : remoteUser.Mobile,
                    Gender = 0,
                    Status = 1,
                    OrgId = orgId,
                    Remark = $"{(normalized == "dingtalk" ? "钉钉" : "企业微信")}通讯录同步",
                    CreateBy = account,
                    CreateTime = DateTime.Now
                };
                await _db.Insertable(user).ExecuteCommandAsync();
                createdUsers++;
            }
            else
            {
                var changed = false;
                // 增量更新只覆盖远端返回的非空字段，避免远端资料缺省（如未授权手机号）时清空本地已维护数据。
                if (!string.IsNullOrWhiteSpace(remoteUser.Name) && user.Name != remoteUser.Name) { user.Name = remoteUser.Name; changed = true; }
                if (!string.IsNullOrWhiteSpace(remoteUser.Email) && user.Email != remoteUser.Email) { user.Email = remoteUser.Email; changed = true; }
                if (!string.IsNullOrWhiteSpace(remoteUser.Mobile) && user.Phone != remoteUser.Mobile) { user.Phone = remoteUser.Mobile; changed = true; }
                if (orgId.HasValue && user.OrgId != orgId) { user.OrgId = orgId; changed = true; }
                if (changed)
                {
                    user.UpdateBy = account;
                    user.UpdateTime = DateTime.Now;
                    await _db.Updateable(user).ExecuteCommandAsync();
                    updatedUsers++;
                }
            }
        }

        return new ContactsSyncResultDto
        {
            Provider = normalized,
            DepartmentCount = contacts.Departments.Count,
            UserCount = contacts.Users.Count,
            CreatedUsers = createdUsers,
            UpdatedUsers = updatedUsers,
            Message = $"同步完成：部门 {createdOrgs} 新建，用户新增 {createdUsers}、更新 {updatedUsers}"
        };
    }

    /// <summary>
    /// 拉取钉钉全量通讯录：校验渠道已启用且 AppKey/AppSecret 非空，先调用 gettoken 换取 access_token；
    /// 再从根部门 1 开始以队列广度优先调用 department/listsub 逐层查询子部门（visited 去重防环），
    /// 随后对包含根部门在内的去重部门列表逐个调用 user/list，按 cursor/size=100 翻页直至 has_more 为 false，
    /// 并按 userid 全局去重；用户归属部门优先取 dept_id_list，缺失时退回当前查询部门。
    /// 钉钉返回 errcode 非 0、HTTP 失败或缺少 access_token 时抛出业务异常。
    /// </summary>
    private async Task<ExternalContactsDto> FetchDingTalkAsync()
    {
        if (!_dingTalk.Enabled) throw new BusinessException("钉钉通讯录未启用");
        if (string.IsNullOrWhiteSpace(_dingTalk.AppKey) || string.IsNullOrWhiteSpace(_dingTalk.AppSecret))
            throw new BusinessException("钉钉通讯录未配置 AppKey / AppSecret");
        var baseUrl = _dingTalk.BaseUrl.TrimEnd('/');
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        // 使用企业应用 AppKey/AppSecret 获取服务端调用凭证，参数做 URL 转义防止特殊字符破坏查询串。
        var tokenDoc = await GetJsonAsync(client, $"{baseUrl}/gettoken?appkey={Uri.EscapeDataString(_dingTalk.AppKey)}&appsecret={Uri.EscapeDataString(_dingTalk.AppSecret)}");
        var token = tokenDoc.RootElement.TryGetProperty("access_token", out var tokenEl) ? tokenEl.GetString() : null;
        if (string.IsNullOrWhiteSpace(token)) throw new BusinessException($"钉钉获取 access_token 失败：{tokenDoc.RootElement.GetRawText()}");

        var departments = new List<ExternalDepartmentDto>();
        // 从根部门 1 开始广度优先遍历子部门树：listsub 只返回直接子部门，需要继续入队递归查询。
        var deptIds = new Queue<string>();
        deptIds.Enqueue("1");
        var visited = new HashSet<string>();
        while (deptIds.Count > 0)
        {
            var deptId = deptIds.Dequeue();
            // 防止异常数据形成父子环导致无限拉取。
            if (!visited.Add(deptId)) continue;
            var doc = await PostJsonAsync(client, $"{baseUrl}/topapi/v2/department/listsub?access_token={Uri.EscapeDataString(token)}", new { dept_id = long.TryParse(deptId, out var d) ? d : 1 });
            if (doc.RootElement.TryGetProperty("errcode", out var errEl) && errEl.GetInt32() != 0)
                throw new BusinessException($"钉钉部门查询失败：{doc.RootElement.GetRawText()}");
            if (!doc.RootElement.TryGetProperty("result", out var resultEl) || resultEl.ValueKind != JsonValueKind.Array) continue;
            foreach (var item in resultEl.EnumerateArray())
            {
                var id = JsonText(item, "dept_id") ?? string.Empty;
                if (id.Length == 0) continue;
                var parent = JsonText(item, "parent_id") ?? "0";
                departments.Add(new ExternalDepartmentDto { Id = id, Name = JsonText(item, "name") ?? id, ParentId = parent });
                deptIds.Enqueue(id);
            }
        }

        var users = new List<ExternalContactUserDto>();
        // 部门列表通常不包含根部门 1 本身，这里 Prepend 根部门以拉取直属根部门的用户，并按部门 ID 去重避免重复查询。
        foreach (var dept in departments.Prepend(new ExternalDepartmentDto { Id = "1", Name = "根部门" }).DistinctBy(x => x.Id))
        {
            long cursor = 0;
            while (true)
            {
                var doc = await PostJsonAsync(client, $"{baseUrl}/topapi/v2/user/list?access_token={Uri.EscapeDataString(token)}", new { dept_id = long.TryParse(dept.Id, out var did) ? did : 1, cursor, size = 100 });
                if (doc.RootElement.TryGetProperty("errcode", out var errEl) && errEl.GetInt32() != 0)
                    throw new BusinessException($"钉钉用户查询失败：{doc.RootElement.GetRawText()}");
                if (!doc.RootElement.TryGetProperty("result", out var resultEl)) break;
                if (resultEl.TryGetProperty("list", out var listEl) && listEl.ValueKind == JsonValueKind.Array)
                {
                    foreach (var item in listEl.EnumerateArray())
                    {
                        var userId = JsonText(item, "userid") ?? string.Empty;
                        // 同一用户可能挂在多个部门下，按 userid 全局去重，只保留首次出现的记录。
                        if (userId.Length == 0 || users.Any(x => x.UserId == userId)) continue;
                        var deptIdsOfUser = new List<string> { dept.Id };
                        if (item.TryGetProperty("dept_id_list", out var deptListEl) && deptListEl.ValueKind == JsonValueKind.Array)
                            deptIdsOfUser = deptListEl.EnumerateArray().Select(x => x.ToString()).Distinct().ToList();
                        users.Add(new ExternalContactUserDto
                        {
                            UserId = userId,
                            Name = JsonText(item, "name") ?? userId,
                            Mobile = JsonText(item, "mobile"),
                            Email = JsonText(item, "email"),
                            DepartmentIds = deptIdsOfUser
                        });
                    }
                }

                // 根据 has_more 决定是否继续翻页，next_cursor 缺失时回退 0 以防御异常响应。
                if (!resultEl.TryGetProperty("has_more", out var moreEl) || !moreEl.GetBoolean()) break;
                cursor = resultEl.TryGetProperty("next_cursor", out var cursorEl) ? cursorEl.GetInt64() : 0;
            }
        }

        return new ExternalContactsDto { Provider = "dingtalk", Departments = departments, Users = users };
    }

    /// <summary>
    /// 拉取企业微信全量通讯录：校验渠道已启用且 CorpId/Secret 非空，先调用 gettoken 获取 access_token；
    /// 调用 department/list 获取全部部门（含 parentid），再调用 user/list 以 department_id=1、fetch_child=1
    /// 一次拉取根部门及所有子部门下的成员，提取 userid、姓名、手机、邮箱与 department 列表。
    /// 凭据未配置、获取 token 失败或 HTTP 非成功状态时抛出业务异常。
    /// </summary>
    private async Task<ExternalContactsDto> FetchWeComAsync()
    {
        if (!_weCom.Enabled) throw new BusinessException("企业微信通讯录未启用");
        if (string.IsNullOrWhiteSpace(_weCom.CorpId) || string.IsNullOrWhiteSpace(_weCom.Secret))
            throw new BusinessException("企业微信通讯录未配置 CorpId / Secret");
        var baseUrl = _weCom.BaseUrl.TrimEnd('/');
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        // 企业微信通过 corpid + corpsecret 换取临时 access_token，后续通讯录接口均需携带该凭证。
        var tokenDoc = await GetJsonAsync(client, $"{baseUrl}/cgi-bin/gettoken?corpid={Uri.EscapeDataString(_weCom.CorpId)}&corpsecret={Uri.EscapeDataString(_weCom.Secret)}");
        var token = tokenDoc.RootElement.TryGetProperty("access_token", out var tokenEl) ? tokenEl.GetString() : null;
        if (string.IsNullOrWhiteSpace(token)) throw new BusinessException($"企业微信获取 access_token 失败：{tokenDoc.RootElement.GetRawText()}");

        var deptDoc = await GetJsonAsync(client, $"{baseUrl}/cgi-bin/department/list?access_token={Uri.EscapeDataString(token)}");
        var departments = new List<ExternalDepartmentDto>();
        if (deptDoc.RootElement.TryGetProperty("department", out var deptArray) && deptArray.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in deptArray.EnumerateArray())
            {
                var id = JsonText(item, "id");
                if (id is null) continue;
                departments.Add(new ExternalDepartmentDto
                {
                    Id = id,
                    Name = JsonText(item, "name") ?? id,
                    ParentId = JsonText(item, "parentid")
                });
            }
        }

        // fetch_child=1 递归包含子部门，无需逐个部门查询用户；department_id=1 为根部门。
        var userDoc = await GetJsonAsync(client, $"{baseUrl}/cgi-bin/user/list?access_token={Uri.EscapeDataString(token)}&department_id=1&fetch_child=1");
        var users = new List<ExternalContactUserDto>();
        if (userDoc.RootElement.TryGetProperty("userlist", out var userArray) && userArray.ValueKind == JsonValueKind.Array)
        {
            foreach (var item in userArray.EnumerateArray())
            {
                var userId = JsonText(item, "userid") ?? string.Empty;
                if (userId.Length == 0) continue;
                var deptIds = new List<string>();
                if (item.TryGetProperty("department", out var deptEl) && deptEl.ValueKind == JsonValueKind.Array)
                    deptIds = deptEl.EnumerateArray().Select(x => x.ToString()).ToList();
                users.Add(new ExternalContactUserDto
                {
                    UserId = userId,
                    Name = JsonText(item, "name") ?? userId,
                    Mobile = JsonText(item, "mobile"),
                    Email = JsonText(item, "email"),
                    DepartmentIds = deptIds
                });
            }
        }

        return new ExternalContactsDto { Provider = "wecom", Departments = departments, Users = users };
    }

    /// <summary>
    /// 向外部通讯录接口发起 HTTP GET 并解析 JSON：HTTP 非成功状态码时抛出包含状态码与响应体的业务异常，
    /// 成功则解析响应文本为 <see cref="JsonDocument"/> 交由调用方读取业务字段并校验 errcode。
    /// </summary>
    private static async Task<JsonDocument> GetJsonAsync(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new BusinessException($"外部接口请求失败：HTTP {(int)response.StatusCode} {text}");
        return JsonDocument.Parse(text);
    }

    /// <summary>
    /// 向外部通讯录接口发起 HTTP POST JSON 请求并解析响应为 <see cref="JsonDocument"/>：
    /// 请求体使用 UTF-8 application/json 序列化，HTTP 非成功状态码时抛出包含状态码与响应体的业务异常。
    /// 用于钉钉 department/listsub 与 user/list 等需要 JSON 请求体的接口。
    /// </summary>
    private static async Task<JsonDocument> PostJsonAsync(HttpClient client, string url, object body)
    {
        var content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json");
        using var response = await client.PostAsync(url, content);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new BusinessException($"外部接口请求失败：HTTP {(int)response.StatusCode} {text}");
        return JsonDocument.Parse(text);
    }

    /// <summary>
    /// 以大小写不敏感方式读取 JSON 对象的指定属性并转换为字符串：非对象返回 null，字符串返回原值，
    /// 数字（如钉钉/企业微信部门 ID）等非字符串值返回其 JSON 文本表示，属性缺失返回 null。
    /// </summary>
    private static string? JsonText(JsonElement element, string name)
    {
        if (element.ValueKind != JsonValueKind.Object) return null;
        foreach (var property in element.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value.ValueKind == JsonValueKind.String ? property.Value.GetString() : property.Value.ToString();
            }
        }

        return null;
    }
}
