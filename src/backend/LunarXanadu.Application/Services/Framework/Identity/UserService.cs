// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/Identity/UserService.cs
// 主要职责：系统用户（SysUser）全生命周期管理——分页查询、详情、新增、修改、软删除、
//           重置密码、分配角色、启停状态、Excel 导出与批量导入；
//           在查询/导出/写操作中统一执行数据范围过滤、机构归属校验、PII 脱敏、
//           密码策略校验、刷新令牌吊销与权限缓存失效。
// ------------------------------------------------------------
using System.Globalization;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Application.Common;
using LunarXanadu.Application.Services.Framework.Auth;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.Identity;

/// <summary>
/// 用户应用服务：面向系统管理端提供后台用户账号的查询、维护、授权与导入导出能力。
/// 核心业务约束：
/// 1. 数据权限：基于 DataScopeService 计算当前操作者的数据范围（全部/本机构及下级/本机构/仅本人/自定义机构），
///    列表与导出按范围过滤可见用户，详情与写操作通过 EnsureUserAccessAsync 校验目标用户是否在范围内，
///    新增/调整机构时通过 EnsureOrgAccessAsync 确保归属机构在可管理范围内；
/// 2. 账号安全：账号唯一（含已软删除记录）、密码须通过 PasswordPolicyService 策略校验并哈希存储，
///    不能禁用/删除当前登录用户与超级管理员；禁用、删除、重置密码时在同一事务内吊销全部未过期刷新令牌，
///    修改/删除/角色/状态变化后清除该用户的权限缓存；
/// 3. 敏感信息：列表与导出在 SecuritySettings.Masking.Enabled 开启时对手机号、邮箱做 PII 脱敏；
/// 4. 持久化：SysUser、SysRole、SysPosition、SysOrg 等均继承 EntityBase，默认受全局租户过滤器约束，
///    用户-角色、用户-职位为物理删除后重建的关联表；多表写入统一放在数据库事务内保证一致性。
/// </summary>
public class UserService
{
    /// <summary>SqlSugar 数据库访问客户端，用于用户、角色、职位、机构、关联表与刷新令牌的查询、写入及事务控制。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>密码哈希器，负责把明文密码单向哈希后存入 PasswordHash，永不保存明文。</summary>
    private readonly IPasswordHasher _passwordHasher;
    /// <summary>权限服务，仅用于在用户信息、角色或状态变更后清除该用户的权限缓存（perm:user:{id}）。</summary>
    private readonly PermissionService _permissionService;
    /// <summary>密码策略服务，新增用户与重置密码时校验密码长度、空白字符及大小写/数字/特殊字符要求。</summary>
    private readonly PasswordPolicyService _passwordPolicy;
    /// <summary>数据范围服务，按当前用户及其启用角色的 DataScope 计算 AllData/IncludeSelf/OrgIds 范围。</summary>
    private readonly DataScopeService _dataScopeService;
    /// <summary>当前登录用户访问接口，用于获取操作者用户 Id（未登录时 RequireUserId 会抛异常）。</summary>
    private readonly ICurrentUser _currentUser;
    /// <summary>Excel 服务，负责用户列表导出为字节流以及导入时按表头行解析 xlsx 为字典行。</summary>
    private readonly ExcelService _excelService;
    /// <summary>日志记录器，记录导入 Excel 解析失败等异常上下文（仅记录告警，不记录密码等敏感内容）。</summary>
    private readonly ILogger<UserService> _logger;
    /// <summary>安全配置，其中 Masking.Enabled 控制列表查询与导出时是否对手机号、邮箱进行脱敏展示。</summary>
    private readonly SecuritySettings _securitySettings;
    /// <summary>租户目录：查询租户名称/状态，并校验超级管理员修改用户所属租户时目标租户是否可用。</summary>
    private readonly ITenantDirectory _tenantDirectory;
    /// <summary>账号密码组合全局唯一校验服务：新增用户与重置密码前防止同账号跨租户使用相同密码。</summary>
    private readonly AccountUniquenessService _accountUniqueness;

    /// <summary>
    /// 构造函数：由依赖注入容器装配数据库客户端、密码哈希与策略、权限缓存服务、数据范围服务、
    /// 当前登录用户、Excel 导入导出服务、日志记录器、安全配置、租户目录及账号唯一性校验服务，
    /// 全部保存为只读字段供各业务方法复用。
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
        SecuritySettings securitySettings,
        ITenantDirectory tenantDirectory,
        AccountUniquenessService accountUniqueness)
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
        _tenantDirectory = tenantDirectory;
        _accountUniqueness = accountUniqueness;
    }

    /// <summary>
    /// 分页查询当前用户数据范围内的未删除用户：
    /// 先通过 DataScopeService 解析当前登录人的数据范围，若既无全部数据权限、无“仅本人”权限且无任何机构范围，
    /// 则直接返回空分页；否则在关键字模糊匹配账号/姓名/手机/邮箱、可选状态与机构筛选的基础上叠加范围条件
    /// （全部数据不过滤；含机构且包含本人时取“本人或机构集合内”；仅机构时取机构集合内；否则仅本人），
    /// 按 Id 升序分页。分页结果通过批量加载用户角色、职位与机构名称避免逐行查询，
    /// 最后在 Masking.Enabled 开启时对手机号与邮箱执行 PII 脱敏后返回。
    /// </summary>
    public async Task<PageResult<UserDto>> GetPageAsync(UserQuery query)
    {
        var keyword = query.Keyword?.Trim();
        RefAsync<int> total = 0;

        var scope = await _dataScopeService.GetUserScopeAsync(_currentUser.RequireUserId(), DataScopeApiCatalog.UserList);
        var orgIds = scope.OrgIds.ToList();
        // 无任何可见范围（如无角色且非超管）时直接短路返回空页，避免拼出无过滤条件的数据查询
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

        // 软删除用户一律排除；手机/邮箱为可空列，匹配前需判空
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
            // 数据范围并集规则：机构范围与“仅本人/含本人”同时生效时取两者并集，否则仅按机构或仅按本人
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

        // 批量装载当前页的关联数据，避免每行单独查询造成 N+1 与分页性能退化
        var userIds = users.Select(x => x.Id).ToList();
        var userRoles = await LoadUserRolesAsync(userIds);
        var userPositions = await LoadUserPositionsAsync(userIds);
        var orgNames = await LoadOrgNamesAsync(users.Where(x => x.OrgId.HasValue).Select(x => x.OrgId!.Value).ToList());
        var tenantNames = (await _tenantDirectory.GetAllTenantsAsync()).ToDictionary(x => x.Id, x => x.Name);

        var items = users.Select(u =>
        {
            var dto = ToDto(
                u,
                u.OrgId.HasValue && orgNames.TryGetValue(u.OrgId.Value, out var orgName) ? orgName : null,
                userRoles.TryGetValue(u.Id, out var roles) ? roles : [],
                userPositions.TryGetValue(u.Id, out var positions) ? positions : [],
                tenantNames.TryGetValue(u.TenantId, out var tenantName) ? tenantName : null);
            // 列表展示受安全脱敏开关控制，详情与导出另有各自策略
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
    /// 按主键查询单个未删除用户详情：先加载用户实体（不存在抛 404），再校验目标用户在
    /// 当前登录人的数据范围内（越权抛 403）；随后加载其角色列表与职位列表，并在用户归属机构时
    /// 查询未删除机构名称（机构已删除或不存在则 OrgName 为 null）。返回完整 UserDto，
    /// 本详情接口不对手机号/邮箱做脱敏处理。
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

        var tenantInfo = await _tenantDirectory.GetTenantAsync(user.TenantId);
        return ToDto(user, orgName, roles, positions, tenantInfo?.Name);
    }

    /// <summary>
    /// 新增用户：对账号 Trim 后校验唯一性（校验包含已软删除账号，与唯一索引口径一致，重复返回 409）；
    /// 调用密码策略校验明文密码；校验所属机构存在且未删除，并在当前操作者非全部数据权限时
    /// 要求必须指定且属于其数据范围内的机构；规范化角色/职位 Id 并确认均存在且未删除。
    /// 创建时密码经哈希写入并记录密码修改时间，邮箱/手机/备注空白归一为 null，IsSuperAdmin 强制为 false
    /// 防止通过新增接口提权。最后在同一事务内插入用户并写入角色、职位关联，返回新用户 Id。
    /// 本操作不会触发权限缓存清理（新用户尚无缓存）。
    /// </summary>
    public async Task<long> CreateAsync(CreateUserRequest request, string currentAccount)
    {
        // 租户归属规则：普通管理员创建账号只能归属当前登录账号租户（忽略请求体中的 TenantId）；
        // 超级管理员可手动选择租户，但请求已通过 X-Tenant-Id 切换到目标租户上下文，请求体 TenantId 只用于一致性校验。
        var tenantId = TenantContext.CurrentTenantId;
        if (_currentUser.IsSuperAdmin && request.TenantId is > 0 && request.TenantId.Value != tenantId)
        {
            throw new BusinessException("当前请求租户与目标租户不一致，请先切换到目标租户后再创建账号");
        }

        // 校验目标租户存在、启用且未过期，防止向已停用或已删除租户的数据库写入账号。
        var tenant = await _tenantDirectory.GetTenantAsync(tenantId);
        if (tenant is null || tenant.Status != 1 || (tenant.ExpireTime.HasValue && tenant.ExpireTime.Value <= DateTime.Now))
        {
            throw new BusinessException("目标租户不存在、已停用或已过期");
        }

        var account = request.Account.Trim();
        // 账号在同一租户内唯一（包含已软删除账号，与 (tenant_id, account) 唯一索引口径一致）；跨租户允许重复。
        var exists = await _db.Queryable<SysUser>().AnyAsync(x => x.Account == account);
        if (exists)
        {
            throw new BusinessException("账号已存在", 409);
        }

        _passwordPolicy.ValidateOrThrow(request.Password);
        // 账号可跨租户重名，但“账号+密码”组合必须在全租户范围内唯一，否则登录时无法通过账号密码唯一确定租户。
        await _accountUniqueness.EnsureUniqueAsync(account, request.Password);
        await ValidateOrgAsync(request.OrgId);
        await EnsureOrgAccessAsync(request.OrgId);
        var roleIds = await NormalizeRoleIdsAsync(request.RoleIds);
        var positionIds = await NormalizePositionIdsAsync(request.PositionIds);

        var user = new SysUser
        {
            TenantId = tenantId,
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

        // 用户主表与角色/职位关联必须同时成功，否则会留下缺少授权或职位的半成品账号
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
    /// 修改用户资料与授权：加载未删除用户并校验数据范围访问权；禁止将超级管理员或当前登录用户
    /// 改为非启用状态（Status 不等于 1）；校验新机构存在且未删除，且仅在机构发生变化时
    /// 校验当前操作者对新机构有管理权限（避免因原机构不在当前范围而无法编辑其他字段）；
    /// 规范化角色/职位列表后更新姓名、邮箱、手机、性别、状态、机构、备注及更新审计字段。
    /// 在同一事务内更新用户、整体替换角色与职位关联，若最终状态为非启用则吊销该用户全部
    /// 有效刷新令牌强制下线；事务提交后再清除该用户的权限缓存。本方法不修改账号、密码与超管标记。
    /// </summary>
    public async Task UpdateAsync(long id, UpdateUserRequest request, long currentUserId, string currentAccount)
    {
        var user = await GetEntityAsync(id);
        await EnsureUserAccessAsync(user);

        // 超级管理员是系统兜底账号，必须保持启用
        if (request.Status != 1 && user.IsSuperAdmin)
        {
            throw new BusinessException("不能禁用超级管理员");
        }

        // 防止操作者把自己禁用后立刻失去系统访问能力
        if (request.Status != 1 && id == currentUserId)
        {
            throw new BusinessException("不能禁用当前登录用户");
        }

        // 仅超级管理员可通过请求体 TenantId 修改用户所属租户；普通管理员提交的 TenantId 一律忽略，保持原租户不变。
        var targetTenantId = user.TenantId;
        if (_currentUser.IsSuperAdmin && request.TenantId is > 0 && request.TenantId.Value != user.TenantId)
        {
            targetTenantId = request.TenantId.Value;
            var targetTenant = await _tenantDirectory.GetTenantAsync(targetTenantId);
            if (targetTenant is null || targetTenant.Status != 1 || (targetTenant.ExpireTime.HasValue && targetTenant.ExpireTime.Value <= DateTime.Now))
            {
                throw new BusinessException("目标租户不存在、已停用或已过期");
            }
            var sourceTenant = await _tenantDirectory.GetTenantAsync(user.TenantId);
            // 跨独立库迁移用户会涉及用户主键、角色职位关联、第三方绑定与在线会话的跨库搬迁，当前明确拒绝并提示在目标租户新建账号；
            // 仅在源租户与目标租户都使用共享主库时允许直接调整 sys_user.tenant_id。
            if (targetTenant.IndependentDatabase || sourceTenant?.IndependentDatabase == true)
            {
                throw new BusinessException("独立库租户之间暂不支持直接迁移用户，请在目标租户下新建账号");
            }
        }
        var movingTenant = targetTenantId != user.TenantId;

        if (movingTenant)
        {
            List<long> targetRoleIds;
            List<long> targetPositionIds;
            // 仅在目标租户作用域内完成机构/角色/职位校验，离开作用域后恢复源租户，保证主表更新仍按源租户上下文执行。
            using (TenantContext.BeginScope(targetTenantId))
            {
                await ValidateOrgAsync(request.OrgId);
                await EnsureOrgAccessAsync(request.OrgId);
                // 目标租户内账号同样要求唯一（与 (tenant_id, account) 唯一索引口径一致），重复时提前拦截给出明确业务提示。
                if (await _db.Queryable<SysUser>().AnyAsync(x => x.Account == user.Account && x.Id != user.Id))
                {
                    throw new BusinessException("目标租户已存在相同账号，无法迁移", 409);
                }
                targetRoleIds = await NormalizeRoleIdsAsync(request.RoleIds);
                targetPositionIds = await NormalizePositionIdsAsync(request.PositionIds);
            }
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
                // 先按源租户上下文更新普通字段，再显式改写 tenant_id 完成归属迁移（AOP 会把实体 TenantId 维持为源租户，故用参数化 SQL 单独更新）。
                await _db.Updateable(user).ExecuteCommandAsync();
                await _db.Ado.ExecuteCommandAsync(
                    "UPDATE sys_user SET tenant_id = @tenantId WHERE id = @id",
                    new { tenantId = targetTenantId, id = user.Id });
                // 角色与职位关联按目标租户上下文重建，并吊销刷新令牌强制用户用原密码重新登录到新租户。
                using (TenantContext.BeginScope(targetTenantId))
                {
                    await ReplaceUserRolesAsync(user.Id, targetRoleIds);
                    await ReplaceUserPositionsAsync(user.Id, targetPositionIds);
                }
                await RevokeUserTokensAsync(user.Id);
            });

            await _permissionService.InvalidateUserAsync(id);
            return;
        }

        await ValidateOrgAsync(request.OrgId);
        // 仅机构变更时才校验新机构的管理权限；机构未变说明原本就在可管理范围内，不重复拦截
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
            // 禁用账号时同步吊销刷新令牌，与主表状态在同一事务提交，防止继续续期
            if (user.Status != 1)
            {
                await RevokeUserTokensAsync(user.Id);
            }
        });

        // 角色、状态变化会改变权限集合，清理该用户权限缓存确保下次鉴权重新加载
        await _permissionService.InvalidateUserAsync(id);
    }

    /// <summary>
    /// 软删除用户：加载用户并校验数据范围访问权；禁止删除当前登录用户，禁止删除超级管理员。
    /// 校验通过后标记 IsDeleted 并记录更新人/时间，并在同一事务内物理删除该用户的角色关联
    /// （SysUserRole）、职位关联（SysUserPosition）及吊销全部有效刷新令牌；事务提交后清除该用户
    /// 权限缓存。用户记录保留为软删除状态，因此其账号仍占用唯一索引，不可被重复注册。
    /// </summary>
    public async Task DeleteAsync(long id, long currentUserId, string currentAccount)
    {
        var user = await GetEntityAsync(id);
        await EnsureUserAccessAsync(user);
        if (id == currentUserId)
        {
            throw new BusinessException("不能删除当前登录用户");
        }

        // 防止误删内置超级管理员导致系统无人可管理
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
    /// 重置用户密码：加载用户并校验数据范围访问权，按密码策略校验新密码是否符合复杂度要求；
    /// 校验通过后写入新密码哈希并刷新 PasswordChangedTime，同时将登录失败次数清零、
    /// 解除账号锁定（LockoutEndTime 置空），记录更新人/时间。在同一事务内更新用户并吊销其全部
    /// 有效刷新令牌，使旧会话无法继续访问，需要以新密码重新登录。本方法不清理权限缓存
    /// （权限集合未变），也不会自动通知用户。
    /// </summary>
    public async Task ResetPasswordAsync(long id, ResetPasswordRequest request, string currentAccount)
    {
        var user = await GetEntityAsync(id);
        await EnsureUserAccessAsync(user);
        _passwordPolicy.ValidateOrThrow(request.NewPassword);
        // 重置密码后同样要保证“账号+密码”组合全租户唯一，排除当前用户自身后检查其他租户同名账号。
        await _accountUniqueness.EnsureUniqueAsync(user.Account, request.NewPassword, user.TenantId, user.Id);

        user.PasswordHash = _passwordHasher.Hash(request.NewPassword);
        user.PasswordChangedTime = DateTime.Now;
        // 管理员重置密码视为账号解锁：清空连续失败计数与锁定截止时间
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
    /// 为用户重新分配角色（全量覆盖）：加载用户并校验数据范围访问权，规范化并校验角色列表
    /// （过滤非正数、去重，且每个角色必须存在并未软删除，否则抛出“包含无效的角色”）；
    /// 在一个事务内删除旧 SysUserRole 关联并写入新关联；事务提交后清除该用户权限缓存，
    /// 使新角色对应的菜单权限立即生效。本方法不吊销刷新令牌，已登录会话继续有效。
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
    /// 单独修改用户启用状态：加载用户并校验数据范围访问权；与 UpdateAsync 相同保护规则：
    /// 禁止禁用超级管理员、禁止禁用当前登录用户。更新 Status 与审计字段后，在同一事务内
    /// 若状态为非启用（Status 不等于 1）则吊销该用户全部有效刷新令牌强制下线；事务提交后
    /// 清除该用户权限缓存（启用或禁用均清理，确保权限有效性即时刷新）。仅修改状态，不触碰其他资料。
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
    /// 导出用户 Excel：复用列表查询的关键字/状态/机构筛选与数据范围过滤（由
    /// BuildExportQueryableAsync 构建），按 Id 升序最多导出 5000 条，超过部分截断不报错。
    /// 批量加载角色、职位与去重后的机构名称，按固定中文表头（账号、姓名、邮箱、手机、性别、状态、
    /// 所属机构、角色编码、职位编码、备注、创建时间）组装行数据；Masking.Enabled 开启时
    /// 邮箱与手机号使用 PiiMasker 脱敏后再导出，避免明文 PII 落盘；性别与状态转为中文文本、
    /// 角色/职位编码以逗号拼接、时间按 yyyy-MM-dd HH:mm:ss 格式化，最终交给 ExcelService 生成字节流。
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
                // 导出文件会脱离系统界面流转，开启脱敏时同样不能输出明文邮箱与手机号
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
    /// 批量导入用户（逐行独立处理）：先校验流非空、扩展名必须为 .xlsx、声明长度大于 0 且不超过 5 MB；
    /// 调用 ExcelService.ReadRows 解析失败时仅把非业务异常记为告警日志并统一提示使用用户导出模板，
    /// 业务异常原样抛出；要求至少 1 行且不超过 1000 行数据。
    /// 随后预加载未删除机构、角色、职位并按编码建立不区分大小写的查找表（重复编码取首条）。
    /// 逐行读取“账号”“密码”“姓名”“机构编码”“角色编码”“职位编码”“邮箱”“手机”“性别”“状态”“备注”，
    /// 行号按 Excel 实际行号计算（首行表头，数据从第 2 行起）：账号/密码必填，姓名空白时回退为账号，
    /// 机构编码可选但填写时必须能解析到未删除机构，角色/职位编码支持中英文逗号与分号分隔并逐项校验存在；
    /// 组装 CreateUserRequest 后复用 CreateAsync 完成密码策略、机构数据权限、账号唯一性、角色/职位有效性校验
    /// 及用户与关联数据事务写入。仅捕获 BusinessException 记入失败明细（行号、账号、原因），
    /// 单行失败不影响其他行，整体无跨行事务、成功行会持久化；返回包含总数、成功数、失败数与错误列表的结果。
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
            // 业务异常（如格式/大小限制）保留原始提示，方便调用方定位
            throw;
        }
        catch (Exception ex)
        {
            // 底层解析异常记录完整堆栈到日志，但对前端返回统一可操作提示，不泄露内部细节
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

        // 预加载编码字典，避免逐行查库；编码按 OrdinalIgnoreCase 分组，重复编码取第一条记录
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
            // Excel 首行为表头，数据行号从 2 开始，与实际表格行号对应便于用户定位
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

                // 复用单用户创建流程，保证密码策略、数据权限、唯一性与关联写入规则与界面新增完全一致
                await CreateAsync(request, currentAccount);
                result.SuccessCount++;
            }
            catch (BusinessException ex)
            {
                // 仅业务校验失败记入错误明细；系统级异常直接上抛，避免把数据库故障误报为行数据问题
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
    /// 构建导出用 SysUser 查询：与列表查询共享关键字（账号/姓名/手机/邮箱）、状态、机构筛选口径，
    /// 额外限定 Id 大于 0 且未软删除；根据当前登录用户的数据范围追加可见性条件
    /// （全部数据不过滤；机构范围与本人并集；仅机构；否则仅本人）。注意本方法未做 GetPageAsync 中
    /// “无任何数据范围时直接返回空页”的短路，当用户既无机构范围也无 IncludeSelf 时会退化为仅导出本人；
    /// 查询不在数据库层分页或截断，由 ExportAsync 统一按 Id 排序并限制最多 5000 条。
    /// </summary>
    private async Task<ISugarQueryable<SysUser>> BuildExportQueryableAsync(UserQuery query)
    {
        var keyword = query.Keyword?.Trim();
        var scope = await _dataScopeService.GetUserScopeAsync(_currentUser.RequireUserId(), DataScopeApiCatalog.UserList);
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
    /// 从导入行字典中读取指定中文表头列的值：列不存在时返回空字符串；
    /// 存在时按 InvariantCulture 转为字符串并去除首尾空白，null 也归一为空字符串，便于后续判空。
    /// </summary>
    private static string GetCell(IReadOnlyDictionary<string, object?> row, string key)
        => row.TryGetValue(key, out var value)
            ? Convert.ToString(value, CultureInfo.InvariantCulture)?.Trim() ?? string.Empty
            : string.Empty;

    /// <summary>
    /// 将可选文本（导入行的邮箱、手机、备注等）空白归一为 null，否则返回去空白后的文本，
    /// 避免把仅含空格的单元格写入数据库。
    /// </summary>
    private static string? NullIfWhiteSpace(string value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    /// <summary>
    /// 将性别编码转换为导出文件使用的中文文本：1 映射为“男”，2 映射为“女”，
    /// 其余值（含 0 未知）统一映射为“未知”。
    /// </summary>
    private static string GenderText(int gender) => gender switch
    {
        1 => "男",
        2 => "女",
        _ => "未知"
    };

    /// <summary>
    /// 解析导入表格中的性别取值：去空白后空值视为 0（未知）；支持中文“男/女/未知”与数字“1/2/0”；
    /// 其它无法识别的取值抛出业务异常，并在提示中列明可选值，由导入逻辑记为该行失败原因。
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
    /// 解析导入表格中的账号状态：去空白后空值默认按启用处理；支持“启用/1”映射为 1、
    /// “禁用/0”映射为 0；其它取值抛出业务异常并提示可选值，由导入逻辑记为该行错误。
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
    /// 解析导入表格中逗号/分号分隔的编码列表为实体 Id 列表：空白输入返回空列表；
    /// 支持英文逗号/分号与中文逗号/分号分隔，自动去除各项首尾空白与空项；
    /// 任一项在编码查找表中不存在时抛出业务异常（含字段名与不存在的编码），
    /// 解析成功后按出现顺序去重返回，保留原始顺序。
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

            // 保持顺序去重，避免同一用户重复绑定同一角色/职位
            if (!ids.Contains(id))
            {
                ids.Add(id);
            }
        }

        return ids;
    }

    /// <summary>
    /// 按主键加载未软删除的用户实体，供详情与所有写操作复用；不存在或已删除时抛出 404 业务异常。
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
    /// 校验当前登录用户是否有权访问/操作目标用户：具备全部数据权限直接放行；
    /// 具备“仅本人”且目标就是自己放行；目标用户所属机构在当前用户可见机构集合内放行；
    /// 其余情况一律抛出 403 业务异常“无权操作该用户数据”。用于详情、修改、删除、重置密码、
    /// 分配角色与修改状态前的统一越权防护。
    /// </summary>
    private async Task EnsureUserAccessAsync(SysUser target)
    {
        var currentUserId = _currentUser.RequireUserId();
        var scope = await _dataScopeService.GetUserScopeAsync(currentUserId, DataScopeApiCatalog.UserList);
        if (scope.AllData)
        {
            return;
        }

        // “仅本人”范围仅允许操作自己，不包括同机构其他用户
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
    /// 校验当前登录用户是否有权把用户归属到指定机构：全部数据权限直接放行；
    /// 否则要求目标机构非空且位于当前用户可见机构集合 OrgIds 内，否则抛出 403 业务异常
    /// “无权将用户归属到该机构”。注意“仅本人（IncludeSelf）”不赋予任何机构归属权限，
    /// 因此非全部数据权限且未配置机构范围的用户无法新增/调整用户机构。
    /// </summary>
    private async Task EnsureOrgAccessAsync(long? orgId)
    {
        var currentUserId = _currentUser.RequireUserId();
        var scope = await _dataScopeService.GetUserScopeAsync(currentUserId, DataScopeApiCatalog.UserList);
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
    /// 校验用户所属机构有效性：机构 Id 为 null（不归属任何机构）时直接通过；
    /// 非空时要求 SysOrg 中存在对应记录且未被软删除（受全局租户过滤约束），
    /// 否则抛出业务异常“所属机构不存在”。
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
    /// 规范化并校验角色 Id 列表：过滤掉非正数（忽略非法 0/负数）并按原顺序去重；
    /// 空列表直接返回空；非空时校验每个角色在当前租户下存在且未被软删除
    /// （不校验角色启用状态），数量不一致说明含无效角色，抛出业务异常“包含无效的角色”。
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
    /// 规范化并校验职位 Id 列表：过滤非正数并去重，空列表返回空；非空时要求所有职位均存在
    /// 且未被软删除，否则抛出业务异常“包含无效的职位”。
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
    /// 全量替换用户的角色关联：先物理删除 SysUserRole 中该用户全部旧记录，
    /// 若新角色列表为空则直接结束（实现清空角色），否则按统一创建时间批量插入新关联。
    /// 本方法自身不开启事务，由调用方（Create/Update/AssignRoles）置于事务内以保证原子性。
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
    /// 全量替换用户的职位关联：先物理删除 SysUserPosition 中该用户全部旧记录，
    /// 新列表为空时直接结束，否则按统一创建时间批量写入新关联；
    /// 与角色替换一样要求调用方在外层事务中执行，保证与用户主表变更原子提交。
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
    /// 吊销指定用户全部尚未吊销的刷新令牌：条件更新 SysRefreshToken，将 IsRevoked 置为 true、
    /// RevokedAt 记为当前时间；历史已吊销记录保持不变。用于禁用、删除、重置密码及强制下线场景，
    /// 通常与用户主表更新放在同一事务内执行。
    /// </summary>
    private async Task RevokeUserTokensAsync(long userId)
    {
        await _db.Updateable<SysRefreshToken>()
            .SetColumns(x => new SysRefreshToken { IsRevoked = true, RevokedAt = DateTime.Now })
            .Where(x => x.UserId == userId && !x.IsRevoked)
            .ExecuteCommandAsync();
    }

    /// <summary>
    /// 批量加载多个用户的角色简要信息：传入空用户 Id 列表直接返回空字典；
    /// 先查 SysUserRole 关联，再一次性按角色 Id 加载 SysRole 构建映射，最后按用户分组、
    /// 去重并只输出存在角色记录（Id/Code/Name）的项；没有任何角色的用户不会出现在字典中，
    /// 调用方需按缺失回退空列表。不按角色删除状态过滤，关联指向的历史角色仍会返回。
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
    /// 加载单个用户的角色简要列表：复用批量加载方法，用户无角色时返回空列表而非 null，
    /// 供详情查询组装 UserDto.Roles/RoleIds 使用。
    /// </summary>
    private async Task<List<RoleSimpleDto>> LoadRolesOfUserAsync(long userId)
    {
        var map = await LoadUserRolesAsync([userId]);
        return map.TryGetValue(userId, out var roles) ? roles : [];
    }

    /// <summary>
    /// 批量加载多个用户的职位简要信息：传入空 Id 列表返回空字典；先查 SysUserPosition 关联，
    /// 再按职位 Id 一次加载 SysPosition 构建映射，按用户分组去重后输出存在的职位
    /// （Id/Code/Name）；无职位的用户不会出现在字典中。不按职位软删除状态过滤。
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
    /// 加载单个用户的职位简要列表：复用批量加载结果，无职位时返回空列表，
    /// 供详情查询填充 UserDto.Positions/PositionIds。
    /// </summary>
    private async Task<List<PositionSimpleDto>> LoadPositionsOfUserAsync(long userId)
    {
        var map = await LoadUserPositionsAsync([userId]);
        return map.TryGetValue(userId, out var positions) ? positions : [];
    }

    /// <summary>
    /// 批量解析机构 Id 到机构名称：空列表直接返回空字典；仅加载未软删除的机构并构建
    /// Id 到 Name 的映射，已删除或不存在的机构不会出现在结果中（调用方展示为空）。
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
    /// 将 SysUser 实体、机构名称、角色列表与职位列表组装为输出 DTO：复制账号、姓名、头像、
    /// 联系方式、性别、状态、机构、超管标记、备注、最后登录信息与创建时间等字段，
    /// 同时根据角色/职位列表派生 RoleIds 与 PositionIds；不包含密码哈希等敏感字段。
    /// 手机号与邮箱在此保持原值，是否脱敏由调用方根据安全配置决定。
    /// </summary>
    private static UserDto ToDto(
        SysUser user,
        string? orgName,
        List<RoleSimpleDto> roles,
        List<PositionSimpleDto> positions,
        string? tenantName = null) => new()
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
        TenantId = user.TenantId,
        TenantName = tenantName,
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
    /// 将可选文本去除首尾空白，空白内容统一归一为 null，避免用户邮箱/手机/备注等字段
    /// 写入空白字符串影响判空与唯一性展示。
    /// </summary>
    private static string? TrimToNull(string? value)
        => string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
