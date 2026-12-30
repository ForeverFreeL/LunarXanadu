// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/UserService.cs（应用服务、业务逻辑与集成适配）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System.Globalization;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Application.Common;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

/// <summary>
/// UserService：应用服务/处理器（src/backend/LunarXanadu.Application/Services/UserService.cs）
/// </summary>
public class UserService
{
    private readonly ISqlSugarClient _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly PermissionService _permissionService;
    private readonly PasswordPolicyService _passwordPolicy;
    private readonly DataScopeService _dataScopeService;
    private readonly ICurrentUser _currentUser;
    private readonly ExcelService _excelService;
    private readonly ILogger<UserService> _logger;
    private readonly SecuritySettings _securitySettings;

    /// <summary>
    /// 构造函数：初始化 UserService 实例及其依赖
    /// </summary>
    public UserService(
        ISqlSugarClient db,
        IPasswordHasher passwordHasher,
        PermissionService permissionService,
        PasswordPolicyService passwordPolicy,
        DataScopeService dataScopeService,
        ICurrentUser currentUser,
        ExcelService excelService,
        ILogger<UserService> logger,
        SecuritySettings securitySettings)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _permissionService = permissionService;
        _passwordPolicy = passwordPolicy;
        _dataScopeService = dataScopeService;
        _currentUser = currentUser;
        _excelService = excelService;
        _logger = logger;
        _securitySettings = securitySettings;
    }

    /// <summary>
    /// 分页查询（UserService.GetPageAsync）
    /// </summary>
    public async Task<PageResult<UserDto>> GetPageAsync(UserQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;

        var scope = await _dataScopeService.GetUserScopeAsync(_currentUser.RequireUserId());
        var orgIds = scope.OrgIds.ToList();
        if (!scope.AllData && !scope.IncludeSelf && orgIds.Count == 0)
        {
            return new PageResult<UserDto>
            {
                Items = [],
                Total = 0,
                PageIndex = query.NormalizedPageIndex,
                PageSize = query.NormalizedPageSize
            };
        }

        var queryable = _db.Queryable<SysUser>()
            .Where(x => !x.IsDeleted)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.Account.Contains(keyword!) ||
                x.Name.Contains(keyword!) ||
                (x.Phone != null && x.Phone.Contains(keyword!)) ||
                (x.Email != null && x.Email.Contains(keyword!)))
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(query.OrgId.HasValue, x => x.OrgId == query.OrgId!.Value);

        var currentUserId = _currentUser.RequireUserId();
        if (!scope.AllData)
        {
            if (orgIds.Count > 0 && scope.IncludeSelf)
            {
                queryable = queryable.Where(x =>
                    x.Id == currentUserId || (x.OrgId != null && orgIds.Contains(x.OrgId.Value)));
            }
            else if (orgIds.Count > 0)
            {
                queryable = queryable.Where(x => x.OrgId != null && orgIds.Contains(x.OrgId.Value));
            }
            else
            {
                queryable = queryable.Where(x => x.Id == currentUserId);
            }
        }

        var users = await queryable
            .OrderBy(x => x.Id, OrderByType.Asc)
            .ToPageListAsync(query.NormalizedPageIndex, query.NormalizedPageSize, total);

        var userIds = users.Select(x => x.Id).ToList();
        var userRoles = await LoadUserRolesAsync(userIds);
        var userPositions = await LoadUserPositionsAsync(userIds);
        var orgNames = await LoadOrgNamesAsync(users.Where(x => x.OrgId.HasValue).Select(x => x.OrgId!.Value).ToList());

        var items = users.Select(u =>
        {
            var dto = ToDto(
                u,
                u.OrgId.HasValue && orgNames.TryGetValue(u.OrgId.Value, out var orgName) ? orgName : null,
                userRoles.TryGetValue(u.Id, out var roles) ? roles : [],
                userPositions.TryGetValue(u.Id, out var positions) ? positions : []);
            if (_securitySettings.Masking.Enabled)
            {
                dto.Phone = PiiMasker.MaskPhone(dto.Phone);
                dto.Email = PiiMasker.MaskEmail(dto.Email);
            }

            return dto;
        }).ToList();

        return new PageResult<UserDto>
        {
            Items = items,
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

    /// <summary>
    /// 获取（UserService.GetAsync）
    /// </summary>
    public async Task<UserDto> GetAsync(long id)
    {
        var user = await GetEntityAsync(id);
        await EnsureUserAccessAsync(user);
        var roles = await LoadRolesOfUserAsync(user.Id);
        var positions = await LoadPositionsOfUserAsync(user.Id);
        string? orgName = null;
        if (user.OrgId.HasValue)
        {
            var org = await _db.Queryable<SysOrg>().Where(x => x.Id == user.OrgId.Value && !x.IsDeleted).FirstAsync();
            orgName = org?.Name;
        }

        return ToDto(user, orgName, roles, positions);
    }

    /// <summary>
    /// 创建（UserService.CreateAsync）
    /// </summary>
    public async Task<long> CreateAsync(CreateUserRequest request, string currentAccount)
    {
        var account = request.Account.Trim();
        var exists = await _db.Queryable<SysUser>().AnyAsync(x => x.Account == account);
        if (exists)
        {
            throw new BusinessException("账号已存在", 409);
        }

        _passwordPolicy.ValidateOrThrow(request.Password);
        await ValidateOrgAsync(request.OrgId);
        await EnsureOrgAccessAsync(request.OrgId);
        var roleIds = await NormalizeRoleIdsAsync(request.RoleIds);
        var positionIds = await NormalizePositionIdsAsync(request.PositionIds);

        var user = new SysUser
        {
            Account = account,
            PasswordHash = _passwordHasher.Hash(request.Password),
            PasswordChangedTime = DateTime.Now,
            Name = request.Name.Trim(),
            Email = TrimToNull(request.Email),
            Phone = TrimToNull(request.Phone),
            Gender = request.Gender,
            Status = request.Status,
            OrgId = request.OrgId,
            Remark = TrimToNull(request.Remark),
            IsSuperAdmin = false,
            CreateBy = currentAccount,
            CreateTime = DateTime.Now
        };

        var userId = 0L;
        await _db.ExecuteInTransactionAsync(async () =>
        {
            userId = await _db.Insertable(user).ExecuteReturnBigIdentityAsync();
            await ReplaceUserRolesAsync(userId, roleIds);
            await ReplaceUserPositionsAsync(userId, positionIds);
        });

        return userId;
    }

    /// <summary>
    /// 更新（UserService.UpdateAsync）
    /// </summary>
    public async Task UpdateAsync(long id, UpdateUserRequest request, long currentUserId, string currentAccount)
    {
        var user = await GetEntityAsync(id);
        await EnsureUserAccessAsync(user);

        if (request.Status != 1 && user.IsSuperAdmin)
        {
            throw new BusinessException("不能禁用超级管理员");
        }

        if (request.Status != 1 && id == currentUserId)
        {
            throw new BusinessException("不能禁用当前登录用户");
        }

        await ValidateOrgAsync(request.OrgId);
        if (request.OrgId != user.OrgId)
        {
            await EnsureOrgAccessAsync(request.OrgId);
        }
        var roleIds = await NormalizeRoleIdsAsync(request.RoleIds);
        var positionIds = await NormalizePositionIdsAsync(request.PositionIds);

        user.Name = request.Name.Trim();
        user.Email = TrimToNull(request.Email);
        user.Phone = TrimToNull(request.Phone);
        user.Gender = request.Gender;
        user.Status = request.Status;
        user.OrgId = request.OrgId;
        user.Remark = TrimToNull(request.Remark);
        user.UpdateBy = currentAccount;
        user.UpdateTime = DateTime.Now;

        await _db.ExecuteInTransactionAsync(async () =>
        {
            await _db.Updateable(user).ExecuteCommandAsync();
            await ReplaceUserRolesAsync(user.Id, roleIds);
            await ReplaceUserPositionsAsync(user.Id, positionIds);
            if (user.Status != 1)
            {
                await RevokeUserTokensAsync(user.Id);
            }
        });

        await _permissionService.InvalidateUserAsync(id);
    }

    /// <summary>
    /// 删除（UserService.DeleteAsync）
    /// </summary>
    public async Task DeleteAsync(long id, long currentUserId, string currentAccount)
    {
        var user = await GetEntityAsync(id);
        await EnsureUserAccessAsync(user);
        if (id == currentUserId)
        {
            throw new BusinessException("不能删除当前登录用户");
        }

        if (user.IsSuperAdmin)
        {
            throw new BusinessException("不能删除超级管理员");
        }

        user.IsDeleted = true;
        user.UpdateBy = currentAccount;
        user.UpdateTime = DateTime.Now;

        await _db.ExecuteInTransactionAsync(async () =>
        {
            await _db.Updateable(user).ExecuteCommandAsync();
            await _db.Deleteable<SysUserRole>().Where(x => x.UserId == id).ExecuteCommandAsync();
            await _db.Deleteable<SysUserPosition>().Where(x => x.UserId == id).ExecuteCommandAsync();
            await RevokeUserTokensAsync(id);
        });

        await _permissionService.InvalidateUserAsync(id);
    }

    /// <summary>
    /// 重置密码（UserService.ResetPasswordAsync）
    /// </summary>
    public async Task ResetPasswordAsync(long id, ResetPasswordRequest request, string currentAccount)
    {
        var user = await GetEntityAsync(id);
        await EnsureUserAccessAsync(user);
        _passwordPolicy.ValidateOrThrow(request.NewPassword);

        user.PasswordHash = _passwordHasher.Hash(request.NewPassword);
        user.PasswordChangedTime = DateTime.Now;
        user.FailedLoginCount = 0;
        user.LockoutEndTime = null;
        user.UpdateBy = currentAccount;
        user.UpdateTime = DateTime.Now;

        await _db.ExecuteInTransactionAsync(async () =>
        {
            await _db.Updateable(user).ExecuteCommandAsync();
            await RevokeUserTokensAsync(id);
        });
    }

    /// <summary>
    /// Assign 角色（UserService.AssignRolesAsync）
    /// </summary>
    public async Task AssignRolesAsync(long id, AssignRolesRequest request)
    {
        var user = await GetEntityAsync(id);
        await EnsureUserAccessAsync(user);
        var roleIds = await NormalizeRoleIdsAsync(request.RoleIds);
        await _db.ExecuteInTransactionAsync(async () => await ReplaceUserRolesAsync(user.Id, roleIds));
        await _permissionService.InvalidateUserAsync(id);
    }

    /// <summary>
    /// 更新状态（UserService.UpdateStatusAsync）
    /// </summary>
    public async Task UpdateStatusAsync(long id, UpdateUserStatusRequest request, long currentUserId, string currentAccount)
    {
        var user = await GetEntityAsync(id);
        await EnsureUserAccessAsync(user);
        if (request.Status != 1 && user.IsSuperAdmin)
        {
            throw new BusinessException("不能禁用超级管理员");
        }

        if (request.Status != 1 && id == currentUserId)
        {
            throw new BusinessException("不能禁用当前登录用户");
        }

        user.Status = request.Status;
        user.UpdateBy = currentAccount;
        user.UpdateTime = DateTime.Now;

        await _db.ExecuteInTransactionAsync(async () =>
        {
            await _db.Updateable(user).ExecuteCommandAsync();
            if (request.Status != 1)
            {
                await RevokeUserTokensAsync(id);
            }
        });

        await _permissionService.InvalidateUserAsync(id);
    }

    /// <summary>
    /// 导出（UserService.ExportAsync）
    /// </summary>
    public async Task<byte[]> ExportAsync(UserQuery query)
    {
        var queryable = await BuildExportQueryableAsync(query);
        var users = await queryable
            .OrderBy(x => x.Id, OrderByType.Asc)
            .Take(5000)
            .ToListAsync();

        var userIds = users.Select(x => x.Id).ToList();
        var rolesMap = await LoadUserRolesAsync(userIds);
        var positionsMap = await LoadUserPositionsAsync(userIds);
        var orgNames = await LoadOrgNamesAsync(users
            .Where(x => x.OrgId.HasValue)
            .Select(x => x.OrgId!.Value)
            .Distinct()
            .ToList());

        var rows = new List<IDictionary<string, object?>>();
        foreach (var user in users)
        {
            var roles = rolesMap.TryGetValue(user.Id, out var userRoles) ? userRoles : [];
            var positions = positionsMap.TryGetValue(user.Id, out var userPositions) ? userPositions : [];
            var orgName = user.OrgId.HasValue && orgNames.TryGetValue(user.OrgId.Value, out var name) ? name : string.Empty;

            rows.Add(new Dictionary<string, object?>
            {
                ["账号"] = user.Account,
                ["姓名"] = user.Name,
                ["邮箱"] = _securitySettings.Masking.Enabled ? (PiiMasker.MaskEmail(user.Email) ?? string.Empty) : (user.Email ?? string.Empty),
                ["手机"] = _securitySettings.Masking.Enabled ? (PiiMasker.MaskPhone(user.Phone) ?? string.Empty) : (user.Phone ?? string.Empty),
                ["性别"] = GenderText(user.Gender),
                ["状态"] = user.Status == 1 ? "启用" : "禁用",
                ["所属机构"] = orgName,
                ["角色编码"] = string.Join(",", roles.Select(x => x.Code)),
                ["职位编码"] = string.Join(",", positions.Select(x => x.Code)),
                ["备注"] = user.Remark ?? string.Empty,
                ["创建时间"] = user.CreateTime.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture)
            });
        }

        return _excelService.ExportRows(rows);
    }

    /// <summary>
    /// 导入（UserService.ImportAsync）
    /// </summary>
    public async Task<UserImportResultDto> ImportAsync(Stream stream, string fileName, long length, string currentAccount)
    {
        ArgumentNullException.ThrowIfNull(stream);
        var extension = Path.GetExtension(fileName ?? string.Empty).ToLowerInvariant();
        if (extension != ".xlsx")
        {
            throw new BusinessException("仅支持导入 .xlsx 格式的 Excel 文件");
        }

        const int maxImportBytes = 5 * 1024 * 1024;
        if (length <= 0)
        {
            throw new BusinessException("导入文件不能为空");
        }

        if (length > maxImportBytes)
        {
            throw new BusinessException("导入文件不能超过 5 MB");
        }

        List<Dictionary<string, object?>> rows;
        try
        {
            rows = _excelService.ReadRows(stream, maxImportBytes);
        }
        catch (BusinessException)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "解析用户导入 Excel 失败 FileName={FileName}", fileName);
            throw new BusinessException("无法解析 Excel 文件，请使用用户导出模板");
        }

        if (rows.Count == 0)
        {
            throw new BusinessException("导入文件没有数据行");
        }

        if (rows.Count > 1000)
        {
            throw new BusinessException("单次最多导入 1000 行");
        }

        var orgs = await _db.Queryable<SysOrg>()
            .Where(x => !x.IsDeleted)
            .Select(x => new { x.Id, x.Code })
            .ToListAsync();
        var orgMap = orgs
            .GroupBy(x => x.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);

        var roles = await _db.Queryable<SysRole>()
            .Where(x => !x.IsDeleted)
            .Select(x => new { x.Id, x.Code })
            .ToListAsync();
        var roleMap = roles
            .GroupBy(x => x.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);

        var positions = await _db.Queryable<SysPosition>()
            .Where(x => !x.IsDeleted)
            .Select(x => new { x.Id, x.Code })
            .ToListAsync();
        var positionMap = positions
            .GroupBy(x => x.Code, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().Id, StringComparer.OrdinalIgnoreCase);

        var result = new UserImportResultDto { Total = rows.Count };
        for (var index = 0; index < rows.Count; index++)
        {
            var row = rows[index];
            var rowNumber = index + 2;
            var account = GetCell(row, "账号");
            try
            {
                var password = GetCell(row, "密码");
                var name = GetCell(row, "姓名");
                if (string.IsNullOrWhiteSpace(account))
                {
                    throw new BusinessException("账号不能为空");
                }

                if (string.IsNullOrWhiteSpace(password))
                {
                    throw new BusinessException("密码不能为空");
                }

                long? orgId = null;
                var orgCode = GetCell(row, "机构编码");
                if (!string.IsNullOrWhiteSpace(orgCode))
                {
                    if (!orgMap.TryGetValue(orgCode, out var resolvedOrgId))
                    {
                        throw new BusinessException($"机构编码不存在：{orgCode}");
                    }

                    orgId = resolvedOrgId;
                }

                var roleIds = ResolveCodeIds(GetCell(row, "角色编码"), roleMap, "角色编码");
                var positionIds = ResolveCodeIds(GetCell(row, "职位编码"), positionMap, "职位编码");
                var request = new CreateUserRequest
                {
                    Account = account,
                    Password = password,
                    Name = string.IsNullOrWhiteSpace(name) ? account : name,
                    Email = NullIfWhiteSpace(GetCell(row, "邮箱")),
                    Phone = NullIfWhiteSpace(GetCell(row, "手机")),
                    Gender = ParseGender(GetCell(row, "性别")),
                    Status = ParseStatus(GetCell(row, "状态")),
                    OrgId = orgId,
                    Remark = NullIfWhiteSpace(GetCell(row, "备注")),
                    RoleIds = roleIds,
                    PositionIds = positionIds
                };

                await CreateAsync(request, currentAccount);
                result.SuccessCount++;
            }
            catch (BusinessException ex)
            {
                result.FailedCount++;
                result.Errors.Add(new UserImportErrorDto
                {
                    RowNumber = rowNumber,
                    Account = account,
                    Message = ex.Message
                });
            }
        }

        return result;
    }

    /// <summary>
    /// 构建导出 Queryable（UserService.BuildExportQueryableAsync）
    /// </summary>
    private async Task<ISugarQueryable<SysUser>> BuildExportQueryableAsync(UserQuery query)
    {
        var keyword = query.Keyword?.Trim();
        var scope = await _dataScopeService.GetUserScopeAsync(_currentUser.RequireUserId());
        var orgIds = scope.OrgIds.ToList();
        var currentUserId = _currentUser.RequireUserId();

        var queryable = _db.Queryable<SysUser>()
            .Where(x => !x.IsDeleted && x.Id > 0)
            .WhereIF(!string.IsNullOrWhiteSpace(keyword), x =>
                x.Account.Contains(keyword!) ||
                x.Name.Contains(keyword!) ||
                (x.Phone != null && x.Phone.Contains(keyword!)) ||
                (x.Email != null && x.Email.Contains(keyword!)))
            .WhereIF(query.Status.HasValue, x => x.Status == query.Status!.Value)
            .WhereIF(query.OrgId.HasValue, x => x.OrgId == query.OrgId!.Value);

        if (scope.AllData)
        {
            return queryable;
        }

        if (orgIds.Count > 0 && scope.IncludeSelf)
        {
            return queryable.Where(x => x.Id == currentUserId || (x.OrgId != null && orgIds.Contains(x.OrgId.Value)));
        }

        if (orgIds.Count > 0)
        {
            return queryable.Where(x => x.OrgId != null && orgIds.Contains(x.OrgId.Value));
        }

        return queryable.Where(x => x.Id == currentUserId);
    }

    /// <summary>
    /// 获取 Cell（UserService.GetCell）
    /// </summary>
    private static string GetCell(IReadOnlyDictionary<string, object?> row, string key)
        => row.TryGetValue(key, out var value)
            ? Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim() ?? string.Empty
            : string.Empty;

    /// <summary>
    /// 处理 NullIfWhiteSpace 相关业务逻辑（UserService.NullIfWhiteSpace）
    /// </summary>
    private static string? NullIfWhiteSpace(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// 性别 Text（UserService.GenderText）
    /// </summary>
    private static string GenderText(int gender) => gender switch
    {
        1 => "男",
        2 => "女",
        _ => "未知"
    };

    /// <summary>
    /// 解析性别（UserService.ParseGender）
    /// </summary>
    private static int ParseGender(string value)
    {
        var text = value.Trim();
        if (string.IsNullOrEmpty(text))
        {
            return 0;
        }

        if (text is "男" or "1")
        {
            return 1;
        }

        if (text is "女" or "2")
        {
            return 2;
        }

        if (text is "未知" or "0")
        {
            return 0;
        }

        throw new BusinessException($"性别取值不正确：{text}（可选：未知/男/女 或 0/1/2）");
    }

    /// <summary>
    /// 解析状态（UserService.ParseStatus）
    /// </summary>
    private static int ParseStatus(string value)
    {
        var text = value.Trim();
        if (string.IsNullOrEmpty(text) || text is "启用" or "1")
        {
            return 1;
        }

        if (text is "禁用" or "0")
        {
            return 0;
        }

        throw new BusinessException($"状态取值不正确：{text}（可选：启用/禁用 或 1/0）");
    }

    /// <summary>
    /// 解析编码编号列表（UserService.ResolveCodeIds）
    /// </summary>
    private static List<long> ResolveCodeIds(string value, IReadOnlyDictionary<string, long> map, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return [];
        }

        var ids = new List<long>();
        foreach (var part in value.Split([',', '，', ';', '；'], StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (!map.TryGetValue(part, out var id))
            {
                throw new BusinessException($"{fieldName}不存在：{part}");
            }

            if (!ids.Contains(id))
            {
                ids.Add(id);
            }
        }

        return ids;
    }

    /// <summary>
    /// 获取实体（UserService.GetEntityAsync）
    /// </summary>
    private async Task<SysUser> GetEntityAsync(long id)
    {
        var user = await _db.Queryable<SysUser>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync();
        if (user is null)
        {
            throw new BusinessException("用户不存在", 404);
        }

        return user;
    }

    /// <summary>
    /// 确保用户 Access（UserService.EnsureUserAccessAsync）
    /// </summary>
    private async Task EnsureUserAccessAsync(SysUser target)
    {
        var currentUserId = _currentUser.RequireUserId();
        var scope = await _dataScopeService.GetUserScopeAsync(currentUserId);
        if (scope.AllData)
        {
            return;
        }

        if (scope.IncludeSelf && target.Id == currentUserId)
        {
            return;
        }

        if (target.OrgId.HasValue && scope.OrgIds.Contains(target.OrgId.Value))
        {
            return;
        }

        throw new BusinessException("无权操作该用户数据", 403);
    }

    /// <summary>
    /// 确保机构 Access（UserService.EnsureOrgAccessAsync）
    /// </summary>
    private async Task EnsureOrgAccessAsync(long? orgId)
    {
        var currentUserId = _currentUser.RequireUserId();
        var scope = await _dataScopeService.GetUserScopeAsync(currentUserId);
        if (scope.AllData)
        {
            return;
        }

        if (!orgId.HasValue || !scope.OrgIds.Contains(orgId.Value))
        {
            throw new BusinessException("无权将用户归属到该机构", 403);
        }
    }

    /// <summary>
    /// 校验机构（UserService.ValidateOrgAsync）
    /// </summary>
    private async Task ValidateOrgAsync(long? orgId)
    {
        if (!orgId.HasValue)
        {
            return;
        }

        var exists = await _db.Queryable<SysOrg>().AnyAsync(x => x.Id == orgId.Value && !x.IsDeleted);
        if (!exists)
        {
            throw new BusinessException("所属机构不存在");
        }
    }

    /// <summary>
    /// 规范化角色编号列表（UserService.NormalizeRoleIdsAsync）
    /// </summary>
    private async Task<List<long>> NormalizeRoleIdsAsync(List<long>? roleIds)
    {
        var ids = (roleIds ?? []).Where(x => x > 0).Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var existingIds = await _db.Queryable<SysRole>()
            .Where(x => ids.Contains(x.Id) && !x.IsDeleted)
            .Select(x => x.Id)
            .ToListAsync();

        if (existingIds.Count != ids.Count)
        {
            throw new BusinessException("包含无效的角色");
        }

        return ids;
    }

    /// <summary>
    /// 规范化 Position 编号列表（UserService.NormalizePositionIdsAsync）
    /// </summary>
    private async Task<List<long>> NormalizePositionIdsAsync(List<long>? positionIds)
    {
        var ids = (positionIds ?? []).Where(x => x > 0).Distinct().ToList();
        if (ids.Count == 0)
        {
            return [];
        }

        var existingIds = await _db.Queryable<SysPosition>()
            .Where(x => ids.Contains(x.Id) && !x.IsDeleted)
            .Select(x => x.Id)
            .ToListAsync();

        if (existingIds.Count != ids.Count)
        {
            throw new BusinessException("包含无效的职位");
        }

        return ids;
    }

    /// <summary>
    /// Replace 用户角色（UserService.ReplaceUserRolesAsync）
    /// </summary>
    private async Task ReplaceUserRolesAsync(long userId, List<long> roleIds)
    {
        await _db.Deleteable<SysUserRole>().Where(x => x.UserId == userId).ExecuteCommandAsync();
        if (roleIds.Count == 0)
        {
            return;
        }

        var now = DateTime.Now;
        var links = roleIds.Select(roleId => new SysUserRole
        {
            UserId = userId,
            RoleId = roleId,
            CreateTime = now
        }).ToList();

        await _db.Insertable(links).ExecuteCommandAsync();
    }

    /// <summary>
    /// Replace 用户 Positions（UserService.ReplaceUserPositionsAsync）
    /// </summary>
    private async Task ReplaceUserPositionsAsync(long userId, List<long> positionIds)
    {
        await _db.Deleteable<SysUserPosition>().Where(x => x.UserId == userId).ExecuteCommandAsync();
        if (positionIds.Count == 0)
        {
            return;
        }

        var now = DateTime.Now;
        var links = positionIds.Select(positionId => new SysUserPosition
        {
            UserId = userId,
            PositionId = positionId,
            CreateTime = now
        }).ToList();

        await _db.Insertable(links).ExecuteCommandAsync();
    }

    /// <summary>
    /// 撤销用户 Tokens（UserService.RevokeUserTokensAsync）
    /// </summary>
    private async Task RevokeUserTokensAsync(long userId)
    {
        await _db.Updateable<SysRefreshToken>()
            .SetColumns(x => new SysRefreshToken { IsRevoked = true, RevokedAt = DateTime.Now })
            .Where(x => x.UserId == userId && !x.IsRevoked)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 加载用户角色（UserService.LoadUserRolesAsync）
    /// </summary>
    private async Task<Dictionary<long, List<RoleSimpleDto>>> LoadUserRolesAsync(List<long> userIds)
    {
        if (userIds.Count == 0)
        {
            return [];
        }

        var links = await _db.Queryable<SysUserRole>()
            .Where(x => userIds.Contains(x.UserId))
            .ToListAsync();

        if (links.Count == 0)
        {
            return [];
        }

        var roleIds = links.Select(x => x.RoleId).Distinct().ToList();
        var roles = await _db.Queryable<SysRole>()
            .Where(x => roleIds.Contains(x.Id))
            .ToListAsync();
        var roleMap = roles.ToDictionary(x => x.Id);

        return links
            .GroupBy(x => x.UserId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(x => x.RoleId)
                    .Where(roleMap.ContainsKey)
                    .Distinct()
                    .Select(roleId =>
                    {
                        var role = roleMap[roleId];
                        return new RoleSimpleDto { Id = role.Id, Code = role.Code, Name = role.Name };
                    })
                    .ToList());
    }

    /// <summary>
    /// 加载角色的用户（UserService.LoadRolesOfUserAsync）
    /// </summary>
    private async Task<List<RoleSimpleDto>> LoadRolesOfUserAsync(long userId)
    {
        var map = await LoadUserRolesAsync([userId]);
        return map.TryGetValue(userId, out var roles) ? roles : [];
    }

    /// <summary>
    /// 加载用户 Positions（UserService.LoadUserPositionsAsync）
    /// </summary>
    private async Task<Dictionary<long, List<PositionSimpleDto>>> LoadUserPositionsAsync(List<long> userIds)
    {
        if (userIds.Count == 0)
        {
            return [];
        }

        var links = await _db.Queryable<SysUserPosition>()
            .Where(x => userIds.Contains(x.UserId))
            .ToListAsync();

        if (links.Count == 0)
        {
            return [];
        }

        var positionIds = links.Select(x => x.PositionId).Distinct().ToList();
        var positions = await _db.Queryable<SysPosition>()
            .Where(x => positionIds.Contains(x.Id))
            .ToListAsync();
        var positionMap = positions.ToDictionary(x => x.Id);

        return links
            .GroupBy(x => x.UserId)
            .ToDictionary(
                g => g.Key,
                g => g.Select(x => x.PositionId)
                    .Where(positionMap.ContainsKey)
                    .Distinct()
                    .Select(positionId =>
                    {
                        var position = positionMap[positionId];
                        return new PositionSimpleDto { Id = position.Id, Code = position.Code, Name = position.Name };
                    })
                    .ToList());
    }

    /// <summary>
    /// 加载 Positions 的用户（UserService.LoadPositionsOfUserAsync）
    /// </summary>
    private async Task<List<PositionSimpleDto>> LoadPositionsOfUserAsync(long userId)
    {
        var map = await LoadUserPositionsAsync([userId]);
        return map.TryGetValue(userId, out var positions) ? positions : [];
    }

    /// <summary>
    /// 加载机构 Names（UserService.LoadOrgNamesAsync）
    /// </summary>
    private async Task<Dictionary<long, string>> LoadOrgNamesAsync(List<long> orgIds)
    {
        if (orgIds.Count == 0)
        {
            return [];
        }

        var orgs = await _db.Queryable<SysOrg>()
            .Where(x => orgIds.Contains(x.Id) && !x.IsDeleted)
            .ToListAsync();

        return orgs.ToDictionary(x => x.Id, x => x.Name);
    }

    /// <summary>
    /// 转换为 DTO（UserService.ToDto）
    /// </summary>
    private static UserDto ToDto(
        SysUser user,
        string? orgName,
        List<RoleSimpleDto> roles,
        List<PositionSimpleDto> positions) => new()
    {
        Id = user.Id,
        Account = user.Account,
        Name = user.Name,
        Avatar = user.Avatar,
        Email = user.Email,
        Phone = user.Phone,
        Gender = user.Gender,
        Status = user.Status,
        OrgId = user.OrgId,
        OrgName = orgName,
        IsSuperAdmin = user.IsSuperAdmin,
        Remark = user.Remark,
        LastLoginTime = user.LastLoginTime,
        LastLoginIp = user.LastLoginIp,
        CreateTime = user.CreateTime,
        Roles = roles,
        RoleIds = roles.Select(x => x.Id).ToList(),
        Positions = positions,
        PositionIds = positions.Select(x => x.Id).ToList()
    };

    /// <summary>
    /// Trim 转 Null（UserService.TrimToNull）
    /// </summary>
    private static string? TrimToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
