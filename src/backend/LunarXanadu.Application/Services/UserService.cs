using SqlSugar;
using LunarXanadu.Application.Common;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services;

public class UserService
{
    private readonly ISqlSugarClient _db;
    private readonly IPasswordHasher _passwordHasher;
    private readonly PermissionService _permissionService;
    private readonly PasswordPolicyService _passwordPolicy;
    private readonly DataScopeService _dataScopeService;
    private readonly ICurrentUser _currentUser;

    public UserService(
        ISqlSugarClient db,
        IPasswordHasher passwordHasher,
        PermissionService permissionService,
        PasswordPolicyService passwordPolicy,
        DataScopeService dataScopeService,
        ICurrentUser currentUser)
    {
        _db = db;
        _passwordHasher = passwordHasher;
        _permissionService = permissionService;
        _passwordPolicy = passwordPolicy;
        _dataScopeService = dataScopeService;
        _currentUser = currentUser;
    }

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

        var items = users.Select(u => ToDto(
            u,
            u.OrgId.HasValue && orgNames.TryGetValue(u.OrgId.Value, out var orgName) ? orgName : null,
            userRoles.TryGetValue(u.Id, out var roles) ? roles : [],
            userPositions.TryGetValue(u.Id, out var positions) ? positions : [])).ToList();

        return new PageResult<UserDto>
        {
            Items = items,
            Total = total,
            PageIndex = query.NormalizedPageIndex,
            PageSize = query.NormalizedPageSize
        };
    }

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

        _permissionService.InvalidateUser(id);
    }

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

        _permissionService.InvalidateUser(id);
    }

    public async Task ResetPasswordAsync(long id, ResetPasswordRequest request, string currentAccount)
    {
        var user = await GetEntityAsync(id);
        await EnsureUserAccessAsync(user);
        _passwordPolicy.ValidateOrThrow(request.NewPassword);

        user.PasswordHash = _passwordHasher.Hash(request.NewPassword);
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

    public async Task AssignRolesAsync(long id, AssignRolesRequest request)
    {
        var user = await GetEntityAsync(id);
        await EnsureUserAccessAsync(user);
        var roleIds = await NormalizeRoleIdsAsync(request.RoleIds);
        await _db.ExecuteInTransactionAsync(async () => await ReplaceUserRolesAsync(user.Id, roleIds));
        _permissionService.InvalidateUser(id);
    }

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

        _permissionService.InvalidateUser(id);
    }

    private async Task<SysUser> GetEntityAsync(long id)
    {
        var user = await _db.Queryable<SysUser>().Where(x => x.Id == id && !x.IsDeleted).FirstAsync();
        if (user is null)
        {
            throw new BusinessException("用户不存在", 404);
        }

        return user;
    }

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

    private async Task RevokeUserTokensAsync(long userId)
    {
        await _db.Updateable<SysRefreshToken>()
            .SetColumns(x => new SysRefreshToken { IsRevoked = true, RevokedAt = DateTime.Now })
            .Where(x => x.UserId == userId && !x.IsRevoked)
            .ExecuteCommandAsync();
    }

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

    private async Task<List<RoleSimpleDto>> LoadRolesOfUserAsync(long userId)
    {
        var map = await LoadUserRolesAsync([userId]);
        return map.TryGetValue(userId, out var roles) ? roles : [];
    }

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

    private async Task<List<PositionSimpleDto>> LoadPositionsOfUserAsync(long userId)
    {
        var map = await LoadUserPositionsAsync([userId]);
        return map.TryGetValue(userId, out var positions) ? positions : [];
    }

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

    private static string? TrimToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
