// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/ContactsService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Text;
using System.Text.Json;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>钉钉 / 企业微信真实通讯录接口适配与本地组织用户同步。</summary>
public class ContactsService
{
    private readonly DingTalkSettings _dingTalk;
    private readonly WeComSettings _weCom;
    private readonly ISqlSugarClient _db;
    private readonly IPasswordHasher _passwordHasher;

    /// <summary>
    /// 构造函数：初始化 ContactsService 实例及其依赖
    /// </summary>
    public ContactsService(DingTalkSettings dingTalk, WeComSettings weCom, ISqlSugarClient db, IPasswordHasher passwordHasher)
    {
        _dingTalk = dingTalk;
        _weCom = weCom;
        _db = db;
        _passwordHasher = passwordHasher;
    }

    /// <summary>
    /// 获取状态（ContactsService.GetStatus）
    /// </summary>
    public ContactsStatusDto GetStatus() => new()
    {
        DingTalkEnabled = _dingTalk.Enabled,
        DingTalkConfigured = _dingTalk.Enabled && !string.IsNullOrWhiteSpace(_dingTalk.AppKey) && !string.IsNullOrWhiteSpace(_dingTalk.AppSecret),
        WeComEnabled = _weCom.Enabled,
        WeComConfigured = _weCom.Enabled && !string.IsNullOrWhiteSpace(_weCom.CorpId) && !string.IsNullOrWhiteSpace(_weCom.Secret)
    };

    /// <summary>
    /// 获取通讯录（ContactsService.GetContactsAsync）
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
    /// 同步（ContactsService.SyncAsync）
    /// </summary>
    public async Task<ContactsSyncResultDto> SyncAsync(string provider, string account)
    {
        var normalized = provider.Trim().ToLowerInvariant();
        var contacts = await GetContactsAsync(normalized);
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
                    ParentId = 0, Name = dept.Name, Code = code, Sort = 0, Status = 1,
                    Remark = $"{(normalized == "dingtalk" ? "钉钉" : "企业微信")}通讯录同步",
                    CreateBy = account, CreateTime = DateTime.Now
                };
                entity.Id = await _db.Insertable(entity).ExecuteReturnBigIdentityAsync();
                createdOrgs++;
            }
            else if (entity.Name != dept.Name)
            {
                entity.Name = dept.Name;
                entity.UpdateBy = account;
                entity.UpdateTime = DateTime.Now;
                await _db.Updateable(entity).ExecuteCommandAsync();
            }

            orgMap[dept.Id] = entity.Id;
        }

        foreach (var dept in contacts.Departments)
        {
            if (string.IsNullOrWhiteSpace(dept.ParentId) || !orgMap.TryGetValue(dept.ParentId, out var parentLocalId)) continue;
            if (!orgMap.TryGetValue(dept.Id, out var localId)) continue;
            await _db.Updateable<SysOrg>().SetColumns(x => new SysOrg { ParentId = parentLocalId }).Where(x => x.Id == localId && x.ParentId != parentLocalId).ExecuteCommandAsync();
        }

        var createdUsers = 0;
        var updatedUsers = 0;
        foreach (var remoteUser in contacts.Users)
        {
            var userAccount = (prefix + remoteUser.UserId).Trim();
            if (userAccount.Length > 64) userAccount = userAccount[..64];
            long? orgId = remoteUser.DepartmentIds.Select(id => orgMap.TryGetValue(id, out var value) ? value : 0).FirstOrDefault(x => x > 0);
            if (orgId == 0) orgId = null;
            var user = await _db.Queryable<SysUser>().Where(x => x.Account == userAccount && !x.IsDeleted).FirstAsync();
            if (user is null)
            {
                user = new SysUser
                {
                    Account = userAccount,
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
    /// 拉取 Ding Talk（ContactsService.FetchDingTalkAsync）
    /// </summary>
    private async Task<ExternalContactsDto> FetchDingTalkAsync()
    {
        if (!_dingTalk.Enabled) throw new BusinessException("钉钉通讯录未启用");
        if (string.IsNullOrWhiteSpace(_dingTalk.AppKey) || string.IsNullOrWhiteSpace(_dingTalk.AppSecret))
            throw new BusinessException("钉钉通讯录未配置 AppKey / AppSecret");
        var baseUrl = _dingTalk.BaseUrl.TrimEnd('/');
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        var tokenDoc = await GetJsonAsync(client, $"{baseUrl}/gettoken?appkey={Uri.EscapeDataString(_dingTalk.AppKey)}&appsecret={Uri.EscapeDataString(_dingTalk.AppSecret)}");
        var token = tokenDoc.RootElement.TryGetProperty("access_token", out var tokenEl) ? tokenEl.GetString() : null;
        if (string.IsNullOrWhiteSpace(token)) throw new BusinessException($"钉钉获取 access_token 失败：{tokenDoc.RootElement.GetRawText()}");

        var departments = new List<ExternalDepartmentDto>();
        var deptIds = new Queue<string>();
        deptIds.Enqueue("1");
        var visited = new HashSet<string>();
        while (deptIds.Count > 0)
        {
            var deptId = deptIds.Dequeue();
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

                if (!resultEl.TryGetProperty("has_more", out var moreEl) || !moreEl.GetBoolean()) break;
                cursor = resultEl.TryGetProperty("next_cursor", out var cursorEl) ? cursorEl.GetInt64() : 0;
            }
        }

        return new ExternalContactsDto { Provider = "dingtalk", Departments = departments, Users = users };
    }

    /// <summary>
    /// 拉取 We Com（ContactsService.FetchWeComAsync）
    /// </summary>
    private async Task<ExternalContactsDto> FetchWeComAsync()
    {
        if (!_weCom.Enabled) throw new BusinessException("企业微信通讯录未启用");
        if (string.IsNullOrWhiteSpace(_weCom.CorpId) || string.IsNullOrWhiteSpace(_weCom.Secret))
            throw new BusinessException("企业微信通讯录未配置 CorpId / Secret");
        var baseUrl = _weCom.BaseUrl.TrimEnd('/');
        using var client = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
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
    /// 获取 json（ContactsService.GetJsonAsync）
    /// </summary>
    private static async Task<JsonDocument> GetJsonAsync(HttpClient client, string url)
    {
        using var response = await client.GetAsync(url);
        var text = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new BusinessException($"外部接口请求失败：HTTP {(int)response.StatusCode} {text}");
        return JsonDocument.Parse(text);
    }

    /// <summary>
    /// 处理 PostJsonAsync 相关业务逻辑（ContactsService.PostJsonAsync）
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
    /// 处理 JsonText 相关业务逻辑（ContactsService.JsonText）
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
