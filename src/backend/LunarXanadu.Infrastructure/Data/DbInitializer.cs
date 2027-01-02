// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Data/DbInitializer.cs
// 主要职责：负责应用启动时的数据库初始化与数据补齐：按配置选择执行内嵌 SQL 迁移或开发用 CodeFirst 建表，
//           在空库时写入基础种子（默认管理员、超管角色、基础菜单、字典与系统配置），并依次执行 V2~V14 的幂等增量种子
//           以补齐各版本新增的菜单、按钮权限、系统配置和演示数据；同时支持为独立库租户初始化专属数据库。
// ------------------------------------------------------------
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Infrastructure.Data;

/// <summary>
/// 数据库初始化器：集中管理应用启动与租户独立库初始化所需的数据库结构与初始数据。
/// 默认使用 DatabaseMigrationRunner 执行版本化内嵌 SQL 迁移，可通过 Database:UseMigrations=false 回退到 SqlSugar CodeFirst 建表（仅建议开发环境使用）；
/// 首次建库时写入基础种子数据，之后每次启动执行 V2~V14 的幂等增量种子（菜单/按钮权限/系统配置/演示数据）。
/// </summary>
public static class DbInitializer
{
    /// <summary>
    /// 首次初始化时创建的内置超级管理员登录账号（admin），用于系统初次启动后的登录与初始化配置。
    /// </summary>
    public const string DefaultAdminAccount = "admin";
    /// <summary>
    /// 内置超级管理员的初始明文密码，仅在首次种子时经 IPasswordHasher 哈希后落库；
    /// 默认密码属于公开约定，部署后应立即修改（种子用户备注中也已提示）。
    /// </summary>
    public const string DefaultAdminPassword = "Admin@123456";

    /// <summary>
    /// 生成独立库租户初始化管理员的专属初始密码：采用“Admin@{租户Id}123456”规则，
    /// 保证同一账号 admin 在不同独立库租户之间密码组合唯一，满足不选租户登录时按账号+密码唯一解析租户的约束。
    /// 该密码仅在租户独立库初始化接口中返回一次，登录后应立即修改。
    /// </summary>
    /// <param name="tenantId">独立库租户主键编号。</param>
    /// <returns>该租户初始管理员明文密码。</returns>
    public static string BuildInitialTenantAdminPassword(long tenantId) => $"Admin@{tenantId}123456";

    /// <summary>
    /// 应用启动时的数据库初始化入口。创建独立 DI 作用域解析 ISqlSugarClient、IPasswordHasher、IConfiguration 与日志器：
    /// 1）根据 Database:UseMigrations（默认 true）选择执行全部未应用的内嵌 SQL 迁移，或回退为对全部实体表执行 CodeFirst 建表；
    /// 2）当 SysUser 表为空（首次初始化）时，在单个事务中调用 SeedAsync 写入基础种子，失败回滚并抛出异常；
    /// 3）依次执行 EnsureV2SeedAsync 至 EnsureV14SeedAsync 补齐各版本新增菜单、权限、配置与演示数据（每个方法内部各自使用事务并保证幂等）。
    /// 初始化异常会向上抛出，从而阻止应用以不完整的数据状态启动。
    /// </summary>
    public static async Task InitializeAsync(IServiceProvider serviceProvider)
    {
        using var scope = serviceProvider.CreateScope();
        var db = scope.ServiceProvider.GetRequiredService<ISqlSugarClient>();
        var passwordHasher = scope.ServiceProvider.GetRequiredService<IPasswordHasher>();
        var configuration = scope.ServiceProvider.GetRequiredService<IConfiguration>();
        var logger = scope.ServiceProvider.GetRequiredService<ILoggerFactory>().CreateLogger("DbInitializer");
        var useMigrations = configuration.GetValue("Database:UseMigrations", true);

        if (useMigrations)
        {
            await DatabaseMigrationRunner.RunAsync(db, logger);
        }
        else
        {
            logger.LogWarning("Database:UseMigrations=false，使用 CodeFirst 初始化数据库（仅建议开发环境使用）。");
            // CodeFirst 仅按实体特性建表/补列，不具备版本化脚本与校验和约束，生产环境应保持 UseMigrations=true。
            db.CodeFirst.InitTables<SysUser>();
            db.CodeFirst.InitTables<SysRole>();
            db.CodeFirst.InitTables<SysMenu>();
            db.CodeFirst.InitTables<SysMenuDataBinding>();
            db.CodeFirst.InitTables<SysOrg>();
            db.CodeFirst.InitTables<SysPosition>();
            db.CodeFirst.InitTables<SysUserPosition>();
            db.CodeFirst.InitTables<SysUserRole>();
            db.CodeFirst.InitTables<SysRoleMenu>();
            db.CodeFirst.InitTables<SysRoleDataScopeOrg>();
            db.CodeFirst.InitTables<SysRoleApiScope>();
            db.CodeFirst.InitTables<SysFile>();
            db.CodeFirst.InitTables<SysDictType>();
            db.CodeFirst.InitTables<SysDictData>();
            db.CodeFirst.InitTables<SysConfig>();
            db.CodeFirst.InitTables<SysTenantBrand>();
            db.CodeFirst.InitTables<SysRefreshToken>();
            db.CodeFirst.InitTables<SysLoginLog>();
            db.CodeFirst.InitTables<SysOperationLog>();
            db.CodeFirst.InitTables<SysCodegenHistory>();
            db.CodeFirst.InitTables<SysNotice>();
            db.CodeFirst.InitTables<SysMessage>();
            db.CodeFirst.InitTables<SysOnlineSession>();
            db.CodeFirst.InitTables<SysLoginIpBlacklist>();
            db.CodeFirst.InitTables<SysJob>();
            db.CodeFirst.InitTables<SysJobLog>();
            db.CodeFirst.InitTables<SysJobHandler>();
            db.CodeFirst.InitTables<SysBackgroundTask>();
            db.CodeFirst.InitTables<SysSensitiveWord>();
            db.CodeFirst.InitTables<SysDomainEvent>();
            db.CodeFirst.InitTables<SysEmailLog>();
            db.CodeFirst.InitTables<SysEmailTemplate>();
            db.CodeFirst.InitTables<SysIpLocation>();
            db.CodeFirst.InitTables<SysLogArchive>();
            db.CodeFirst.InitTables<SysDbBackup>();
            db.CodeFirst.InitTables<SysTenant>();
            db.CodeFirst.InitTables<SysTenantPackage>();
            db.CodeFirst.InitTables<SysPlugin>();
            db.CodeFirst.InitTables<SysIntegrationConfig>();
            db.CodeFirst.InitTables<SysSmsLog>();
            db.CodeFirst.InitTables<SysUserTotp>();
            db.CodeFirst.InitTables<SysOAuthUser>();
            db.CodeFirst.InitTables<SysApprovalFlow>();
            db.CodeFirst.InitTables<SysApprovalInstance>();
            db.CodeFirst.InitTables<SysApprovalTask>();
            db.CodeFirst.InitTables<SysApprovalRecord>();
            db.CodeFirst.InitTables<SysApprovalFlowVersion>();
            db.CodeFirst.InitTables<SysApprovalCategory>();
            db.CodeFirst.InitTables<SysApprovalComment>();
            db.CodeFirst.InitTables<SysApprovalCc>();
            db.CodeFirst.InitTables<SysApprovalDelegation>();
            db.CodeFirst.InitTables<SysDocCategory>();
            db.CodeFirst.InitTables<SysDocTag>();
            db.CodeFirst.InitTables<SysDocItem>();
            db.CodeFirst.InitTables<SysDocTagRel>();
            db.CodeFirst.InitTables<SysDocPermission>();
            db.CodeFirst.InitTables<SysDocShare>();
            db.CodeFirst.InitTables<SysDocVisitLog>();
            db.CodeFirst.InitTables<SysDocCategoryLog>();
            db.CodeFirst.InitTables<SysFormDef>();
            db.CodeFirst.InitTables<SysFormData>();
            db.CodeFirst.InitTables<SysPayOrder>();
            db.CodeFirst.InitTables<SysPrintTemplate>();
            db.CodeFirst.InitTables<SysApiKey>();
            db.CodeFirst.InitTables<SysPluginMarket>();
            db.CodeFirst.InitTables<SysPluginVersion>();
            db.CodeFirst.InitTables<SysDbView>();
            db.CodeFirst.InitTables<SysCodeSequence>();
        }

        // 仅在用户表为空（首次初始化）时写入基础种子，避免覆盖或重复创建已初始化过的数据。
        if (!await db.Queryable<SysUser>().AnyAsync())
        {
            await db.Ado.BeginTranAsync();
            try
            {
                await SeedAsync(db, passwordHasher);
                await db.Ado.CommitTranAsync();
            }
            catch
            {
                await db.Ado.RollbackTranAsync();
                throw;
            }
        }

        // 版本化增量种子均为幂等操作：每次启动都会执行，用于给已有数据库补齐新版本新增的菜单、权限与配置。
        await EnsureV2SeedAsync(db);
        await EnsureV3SeedAsync(db);
        await EnsureV4SeedAsync(db);
        await EnsureV5SeedAsync(db);
        await EnsureV6SeedAsync(db);
        await EnsureV7SeedAsync(db);
        await EnsureV8SeedAsync(db);
        await EnsureV9SeedAsync(db);
        await EnsureV10SeedAsync(db);
        await EnsureV11SeedAsync(db);
        await EnsureV12SeedAsync(db);
        await EnsureV13SeedAsync(db);
        await EnsureV14SeedAsync(db);
        await EnsureV15SeedAsync(db);
        await EnsureJobAdvancedSeedAsync(db);
        // 为在线用户菜单幂等补充 IP 黑名单管理权限按钮并绑定超级管理员角色。
        await EnsureOnlineBlacklistSeedAsync(db);
        await EnsureCommonDictSeedAsync(db);
    }

    /// <summary>
    /// 公共下拉字典增量种子（幂等）：每次启动检查公共枚举字典类型及字典项是否存在，缺失时补建，
    /// 已存在时保留管理员在字典管理页面修改过的标签、排序、状态与样式，不覆盖既有配置。
    /// 涵盖启停状态、用户状态/性别、菜单类型、数据范围、公告类型/状态、后台任务状态、审批状态、
    /// 定时任务状态、操作/日志结果、消息阅读状态、支付渠道/订单状态、集成分类、数据源类型与日志归档类型，
    /// 供前端公共下拉框通过字典接口统一加载；整体在事务中执行，失败回滚并抛出异常。
    /// </summary>
    private static async Task EnsureCommonDictSeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        // 每个字典类型包含编码、名称、说明与按顺序排列的字典项（标签、值、样式类名）
        var dictionaries = new (string Code, string Name, string Remark, (string Label, string Value, string CssClass)[] Items)[]
        {
            ("user_status", "用户状态", "用户启用与禁用状态公共字典",
                [("启用", "1", "success"), ("禁用", "0", "default")]),
            ("gender", "性别", "用户未知/男/女性别公共字典",
                [("未知", "0", "default"), ("男", "1", "blue"), ("女", "2", "pink")]),
            ("menu_type", "菜单类型", "目录/菜单/按钮菜单类型公共字典",
                [("目录", "1", "blue"), ("菜单", "2", "green"), ("按钮", "3", "orange")]),
            ("data_scope", "数据范围", "角色数据权限范围公共字典",
                [("全部数据", "1", "success"), ("本机构及下级", "2", "blue"), ("本机构", "3", "cyan"), ("仅本人", "4", "orange"), ("自定义", "5", "purple")]),
            ("enable_status", "启停状态", "各业务模块通用启用/禁用状态字典",
                [("启用", "1", "success"), ("禁用", "0", "default")]),
            ("notice_type", "公告消息类型", "公告与站内消息共用的通知/公告类型字典",
                [("通知", "1", "blue"), ("公告", "2", "orange")]),
            ("notice_status", "公告发布状态", "公告草稿/已发布/已关闭状态字典",
                [("草稿", "0", "default"), ("已发布", "1", "success"), ("已关闭", "2", "red")]),
            ("task_status", "后台任务状态", "后台任务排队/执行/成功/失败/已取消状态字典",
                [("排队中", "0", "blue"), ("执行中", "1", "orange"), ("成功", "2", "green"), ("失败", "3", "red"), ("已取消", "4", "default")]),
            ("approval_instance_status", "审批实例状态", "审批申请进行中/已通过/已驳回/已撤回状态字典",
                [("进行中", "0", "processing"), ("已通过", "1", "success"), ("已驳回", "2", "error"), ("已撤回", "3", "default")]),
            ("approval_flow_status", "审批流程状态", "审批流程启用/停用状态字典",
                [("启用", "1", "success"), ("停用", "0", "default")]),
            ("job_status", "定时任务状态", "定时任务启用/暂停状态字典",
                [("启用", "1", "success"), ("暂停", "0", "default")]),
            ("success_status", "操作结果", "事件与邮件等执行成功/失败结果字典",
                [("成功", "1", "success"), ("失败", "0", "error")]),
            ("log_success", "日志结果", "登录与操作日志成功/失败布尔结果字典",
                [("成功", "true", "success"), ("失败", "false", "error")]),
            ("message_read_status", "消息阅读状态", "站内消息未读/已读状态字典",
                [("未读", "false", "orange"), ("已读", "true", "success")]),
            ("pay_channel", "支付渠道", "支付订单支持的微信/支付宝渠道字典",
                [("微信支付", "wechat", "green"), ("支付宝", "alipay", "blue")]),
            ("pay_order_status", "支付订单状态", "支付订单待支付/已支付/已退款/已关闭状态字典",
                [("待支付", "0", "orange"), ("已支付", "1", "success"), ("已退款", "2", "blue"), ("已关闭", "3", "default")]),
            ("integration_category", "集成配置分类", "系统扩展集成配置对象存储/消息队列/日志分类字典",
                [("对象存储", "storage", "blue"), ("消息队列", "mq", "orange"), ("Elasticsearch 日志", "elasticsearch", "purple")]),
            ("data_source_type", "菜单数据源类型", "菜单数据绑定可选数据表/数据库视图类型字典",
                [("数据表", "table", "blue"), ("数据库视图", "view", "purple")]),
            ("log_type", "日志归档类型", "日志归档可选登录日志/操作日志类型字典",
                [("登录日志", "login", "blue"), ("操作日志", "operation", "orange")])
        };

        await db.Ado.BeginTranAsync();
        try
        {
            foreach (var dictionary in dictionaries)
            {
                // 字典类型按未删除编码判重：已存在时不修改名称等人工配置，仅补齐缺失的字典项
                if (!await db.Queryable<SysDictType>().AnyAsync(x => x.Code == dictionary.Code && !x.IsDeleted))
                {
                    await db.Insertable(new SysDictType
                    {
                        Code = dictionary.Code,
                        Name = dictionary.Name,
                        Status = 1,
                        Remark = dictionary.Remark,
                        CreateBy = "system",
                        CreateTime = now
                    }).ExecuteReturnBigIdentityAsync();
                }

                for (var i = 0; i < dictionary.Items.Length; i++)
                {
                    var item = dictionary.Items[i];
                    // 同一类型下按值判重，保留已有项（含已修改的标签和启停状态），避免重复写入冲突
                    if (await db.Queryable<SysDictData>().AnyAsync(x => x.TypeCode == dictionary.Code && x.Value == item.Value && !x.IsDeleted))
                    {
                        continue;
                    }

                    await db.Insertable(new SysDictData
                    {
                        TypeCode = dictionary.Code,
                        Label = item.Label,
                        Value = item.Value,
                        Sort = i + 1,
                        Status = 1,
                        IsDefault = i == 0,
                        CssClass = item.CssClass,
                        Remark = dictionary.Remark,
                        CreateBy = "system",
                        CreateTime = now
                    }).ExecuteCommandAsync();
                }
            }

            await db.Ado.CommitTranAsync();
        }
        catch
        {
            await db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>
    /// 在线用户 IP 黑名单管理权限增量种子（幂等）：在“在线用户”页面菜单下补充“IP黑名单”按钮
    /// （权限码 monitor:online:blacklist），并绑定超级管理员角色；已存在该权限码或角色关联时跳过，
    /// 整体在事务中执行，失败回滚并抛出异常。
    /// </summary>
    private static async Task EnsureOnlineBlacklistSeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
            var onlineMenu = await db.Queryable<SysMenu>()
                .Where(x => x.PermissionCode == PermissionCodes.Online.List && !x.IsDeleted)
                .FirstAsync();
            if (onlineMenu is not null
                && !await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Online.Blacklist && !x.IsDeleted))
            {
                var buttonId = await db.Insertable(new SysMenu
                {
                    ParentId = onlineMenu.Id,
                    Name = "IP黑名单",
                    Type = 3,
                    PermissionCode = PermissionCodes.Online.Blacklist,
                    Sort = 2,
                    Visible = false,
                    KeepAlive = false,
                    IsExternal = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();

                var superRole = await db.Queryable<SysRole>()
                    .Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted)
                    .FirstAsync();
                if (superRole is not null
                    && !await db.Queryable<SysRoleMenu>().AnyAsync(x => x.RoleId == superRole.Id && x.MenuId == buttonId))
                {
                    await db.Insertable(new SysRoleMenu
                    {
                        RoleId = superRole.Id,
                        MenuId = buttonId,
                        CreateTime = now
                    }).ExecuteCommandAsync();
                }
            }

            await db.Ado.CommitTranAsync();
        }
        catch
        {
            await db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>
    /// 配置化任务与高级任务权限增量种子（幂等）：为“定时任务”菜单补充 system:job:advanced 按钮权限并绑定超级管理员角色，
    /// 同时在系统配置中补齐 SQL 写操作、SQL DDL、内网 HTTP 访问三个默认开启的安全开关配置项；
    /// 已存在对应权限或配置时跳过，重复启动不会产生重复数据。整体在事务中执行，失败回滚并抛出异常。
    /// </summary>
    private static async Task EnsureJobAdvancedSeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
            // 为定时任务菜单补充高级任务权限按钮：高风险处理器（HTTP/SQL/workflow）依赖该权限校验。
            var jobMenu = await db.Queryable<SysMenu>()
                .Where(x => x.PermissionCode == PermissionCodes.Job.List && !x.IsDeleted)
                .FirstAsync();
            if (jobMenu is not null &&
                !await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Job.Advanced && !x.IsDeleted))
            {
                var buttonId = await db.Insertable(new SysMenu
                {
                    ParentId = jobMenu.Id,
                    Name = "高级任务",
                    Type = 3,
                    PermissionCode = PermissionCodes.Job.Advanced,
                    Sort = 5,
                    Visible = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();

                var superRole = await db.Queryable<SysRole>()
                    .Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted)
                    .FirstAsync();
                if (superRole is not null &&
                    !await db.Queryable<SysRoleMenu>().AnyAsync(x => x.RoleId == superRole.Id && x.MenuId == buttonId))
                {
                    await db.Insertable(new SysRoleMenu
                    {
                        RoleId = superRole.Id,
                        MenuId = buttonId,
                        CreateTime = now
                    }).ExecuteCommandAsync();
                }
            }

            // 补齐任务安全开关配置：默认 true 以符合“配置驱动、开箱即用”，管理员可在系统配置页面关闭以收紧权限。
            var configs = new (string Key, string Name, string Value, string Remark)[]
            {
                ("job.security.allow-sql-write", "允许 SQL 写操作", "true", "控制 sql 任务处理器是否允许 INSERT/UPDATE/DELETE/REPLACE/WITH 语句"),
                ("job.security.allow-sql-ddl", "允许 SQL DDL", "true", "控制 sql 任务处理器是否允许 CREATE/DROP/ALTER 语句"),
                ("job.security.allow-private-network", "允许访问内网地址", "true", "控制 http-request 任务是否允许访问回环与内网地址，关闭后仅允许公网地址"),
                ("job.security.allow-shell-command", "允许执行本地命令", "true", "控制 shell-command 任务处理器是否允许执行本机命令与脚本，关闭后所有 shell 任务失败")
            };
            foreach (var config in configs)
            {
                if (await db.Queryable<SysConfig>().AnyAsync(x => x.ConfigKey == config.Key && !x.IsDeleted))
                {
                    continue;
                }

                await db.Insertable(new SysConfig
                {
                    Name = config.Name,
                    ConfigKey = config.Key,
                    ConfigValue = config.Value,
                    GroupName = "job",
                    IsBuiltIn = true,
                    Remark = config.Remark,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteCommandAsync();
            }

            await db.Ado.CommitTranAsync();
        }
        catch
        {
            await db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>
    /// V14 幂等增量种子：在“系统管理”目录下补齐“数据库视图”菜单（含“管理视图”“预览视图”按钮）与“企业通讯录”菜单，
    /// 将其关联到超级管理员角色，并把 system.version 配置同步为 5.5.0。整体在事务中执行，失败回滚并抛出异常。
    /// </summary>
    private static async Task EnsureV14SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
            var superRole = await db.Queryable<SysRole>().Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted).FirstAsync();
            var systemDir = await db.Queryable<SysMenu>().Where(x => x.ParentId == 0 && x.Name == "系统管理" && x.Type == 1 && !x.IsDeleted).FirstAsync();

            // 将新建菜单/按钮绑定到超级管理员角色：先检查关联是否已存在，保证重复启动不会产生重复授权。
            async Task BindAsync(long menuId)
            {
                if (superRole is null) return;
                if (await db.Queryable<SysRoleMenu>().AnyAsync(x => x.RoleId == superRole.Id && x.MenuId == menuId)) return;
                await db.Insertable(new SysRoleMenu { RoleId = superRole.Id, MenuId = menuId, CreateTime = now }).ExecuteCommandAsync();
            }

            // 按权限码幂等创建隐藏按钮（Type=3）并授权给超级管理员；已存在同权限码未删除按钮时直接跳过。
            async Task AddButtonAsync(long parentId, string name, string permissionCode, int sort)
            {
                if (await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == permissionCode && !x.IsDeleted)) return;
                var id = await db.Insertable(new SysMenu
                {
                    ParentId = parentId, Name = name, Type = 3, PermissionCode = permissionCode, Sort = sort,
                    Visible = false, Status = 1, CreateBy = "system", CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                await BindAsync(id);
            }

            // 以菜单路由 path 作为存在性判断依据，避免重复启动时重复插入菜单。
            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.Path == "/system/db-view" && !x.IsDeleted))
            {
                var menuId = await db.Insertable(new SysMenu
                {
                    ParentId = systemDir?.Id ?? 0, Name = "数据库视图", Type = 2, Path = "/system/db-view", Component = "system/db-view/index",
                    PermissionCode = PermissionCodes.DbView.List, Icon = "TableOutlined", Sort = 26, Visible = true, KeepAlive = true,
                    IsExternal = false, Status = 1, CreateBy = "system", CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                await BindAsync(menuId);
                await AddButtonAsync(menuId, "管理视图", PermissionCodes.DbView.Manage, 1);
                await AddButtonAsync(menuId, "预览视图", PermissionCodes.DbView.Execute, 2);
            }

            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.Path == "/system/contacts" && !x.IsDeleted))
            {
                var contactsMenu = await db.Insertable(new SysMenu
                {
                    ParentId = systemDir?.Id ?? 0, Name = "企业通讯录", Type = 2, Path = "/system/contacts", Component = "system/contacts/index",
                    PermissionCode = PermissionCodes.Extension.IntegrationList, Icon = "TeamOutlined", Sort = 27, Visible = true, KeepAlive = true,
                    IsExternal = false, Status = 1, CreateBy = "system", CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                await BindAsync(contactsMenu);
            }

            // 版本配置仅在存在且值不同时更新，作为当前种子数据最后补齐到的版本标记。
            var versionConfig = await db.Queryable<SysConfig>().Where(x => x.ConfigKey == "system.version" && !x.IsDeleted).FirstAsync();
            if (versionConfig is not null && versionConfig.ConfigValue != "5.5.0")
            {
                versionConfig.ConfigValue = "5.5.0"; versionConfig.UpdateBy = "system"; versionConfig.UpdateTime = now;
                await db.Updateable(versionConfig).ExecuteCommandAsync();
            }

            await db.Ado.CommitTranAsync();
        }
        catch
        {
            await db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>
    /// V15 幂等增量种子：把“系统管理”下原本平铺的页面菜单按业务功能重新挂载到二级目录分组
    /// （权限与组织、系统设置、消息与通知、业务模块、开发与扩展），降低侧边栏单层菜单数量；
    /// 同时为已授权组内页面的角色补齐分组目录的 SysRoleMenu 关联、为包含组内页面的租户套餐补齐目录菜单 ID，
    /// 避免新增层级后普通角色或套餐租户的菜单树丢失父级目录；并补齐在线状态字典 online_status
    /// （1=当前在线、0=离线、-1=全部）供在线用户筛选下拉框关联；最后把 system.version 同步为 5.6.0。
    /// 整体事务执行，失败回滚并抛出异常，可重复启动幂等执行。
    /// </summary>
    private static async Task EnsureV15SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
            var superRole = await db.Queryable<SysRole>()
                .Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted)
                .FirstAsync();
            var systemDir = await db.Queryable<SysMenu>()
                .Where(x => x.ParentId == 0 && x.Type == 1 && !x.IsDeleted && (x.Path == "/system" || x.Name == "系统管理"))
                .FirstAsync();

            if (systemDir is not null)
            {
                // 角色-菜单关联幂等写入：已存在则跳过，防止重复启动产生重复授权记录
                async Task BindRoleAsync(long roleId, long menuId)
                {
                    if (await db.Queryable<SysRoleMenu>().AnyAsync(x => x.RoleId == roleId && x.MenuId == menuId)) return;
                    await db.Insertable(new SysRoleMenu { RoleId = roleId, MenuId = menuId, CreateTime = now }).ExecuteCommandAsync();
                }

                // 二级分组定义：每个分组包含唯一路由路径、图标、排序以及需要归属到该分组的页面菜单路径
                var groups = new (string Name, string Path, string Icon, int Sort, string[] ChildPaths)[]
                {
                    ("权限与组织", "/system/access", "SafetyOutlined", 1, new[]
                    {
                        "/system/user", "/system/role", "/system/menu", "/system/org", "/system/position"
                    }),
                    ("系统设置", "/system/settings", "ControlOutlined", 2, new[]
                    {
                        "/system/dict", "/system/config", "/system/file", "/system/ip-location", "/system/sensitive"
                    }),
                    ("消息与通知", "/system/notify", "MessageOutlined", 3, new[]
                    {
                        "/system/notice", "/system/email", "/system/email-template", "/system/sms", "/system/robot", "/system/contacts"
                    }),
                    ("业务模块", "/system/business", "AppstoreOutlined", 4, new[]
                    {
                        "/approval/flow", "/approval/instance", "/approval/doc-flow", "/approval/start", "/approval/mine",
                        "/approval/todo", "/approval/done", "/approval/cc", "/system/form", "/system/doc", "/system/pay", "/system/print"
                    }),
                    ("开发与扩展", "/system/develop", "CodeOutlined", 5, new[]
                    {
                        "/system/codegen", "/system/db-view", "/system/job", "/system/extension", "/system/api-key", "/system/plugin-market", "/system/ecosystem"
                    })
                };

                foreach (var group in groups)
                {
                    var groupDir = await db.Queryable<SysMenu>()
                        .Where(x => x.Path == group.Path && x.Type == 1 && !x.IsDeleted)
                        .FirstAsync();
                    long groupId;
                    if (groupDir is null)
                    {
                        // 新建分组目录：Type=1 目录不配置组件，仅用于承载下级页面菜单
                        groupId = await db.Insertable(new SysMenu
                        {
                            ParentId = systemDir.Id,
                            Name = group.Name,
                            Type = 1,
                            Path = group.Path,
                            Component = null,
                            PermissionCode = null,
                            Icon = group.Icon,
                            Sort = group.Sort,
                            Visible = true,
                            KeepAlive = false,
                            IsExternal = false,
                            Status = 1,
                            CreateBy = "system",
                            CreateTime = now
                        }).ExecuteReturnBigIdentityAsync();
                    }
                    else
                    {
                        groupId = groupDir.Id;
                        // 已有分组目录时校正父级、名称、图标、排序与显示状态，便于旧库升级后保持一致
                        if (groupDir.ParentId != systemDir.Id || groupDir.Name != group.Name || groupDir.Icon != group.Icon
                            || groupDir.Sort != group.Sort || groupDir.Status != 1 || !groupDir.Visible)
                        {
                            groupDir.ParentId = systemDir.Id;
                            groupDir.Name = group.Name;
                            groupDir.Icon = group.Icon;
                            groupDir.Sort = group.Sort;
                            groupDir.Visible = true;
                            groupDir.Status = 1;
                            groupDir.UpdateBy = "system";
                            groupDir.UpdateTime = now;
                            await db.Updateable(groupDir).ExecuteCommandAsync();
                        }
                    }

                    if (superRole is not null) await BindRoleAsync(superRole.Id, groupId);

                    // 将分组下的页面菜单迁移到该分组目录并按分组内顺序重排 Sort
                    var childMenuIds = new List<long>();
                    for (var i = 0; i < group.ChildPaths.Length; i++)
                    {
                        var childPath = group.ChildPaths[i];
                        var child = await db.Queryable<SysMenu>()
                            .Where(x => x.Path == childPath && x.Type == 2 && !x.IsDeleted)
                            .FirstAsync();
                        if (child is null) continue;
                        childMenuIds.Add(child.Id);
                        if (child.ParentId != groupId || child.Sort != i + 1)
                        {
                            child.ParentId = groupId;
                            child.Sort = i + 1;
                            child.UpdateBy = "system";
                            child.UpdateTime = now;
                            await db.Updateable(child).ExecuteCommandAsync();
                        }
                        if (superRole is not null) await BindRoleAsync(superRole.Id, child.Id);
                    }

                    if (childMenuIds.Count == 0) continue;

                    // 已授权组内页面的普通角色补齐新分组目录绑定，保证角色菜单树能通过父目录挂接页面
                    var roleIds = await db.Queryable<SysRoleMenu>()
                        .Where(x => childMenuIds.Contains(x.MenuId))
                        .Select(x => x.RoleId)
                        .Distinct()
                        .ToListAsync();
                    foreach (var roleId in roleIds)
                    {
                        await BindRoleAsync(roleId, groupId);
                    }

                    // 租户套餐使用逗号分隔的菜单 ID 字符串，包含组内页面时同步补齐分组目录 ID
                    var packages = await db.Queryable<SysTenantPackage>()
                        .Where(x => !x.IsDeleted)
                        .ToListAsync();
                    foreach (var package in packages)
                    {
                        var ids = (package.MenuIds ?? string.Empty)
                            .Split(',', StringSplitOptions.RemoveEmptyEntries)
                            .Select(x => long.TryParse(x, out var id) ? id : 0)
                            .Where(x => x > 0)
                            .ToList();
                        if (!ids.Any(childMenuIds.Contains) || ids.Contains(groupId)) continue;
                        ids.Add(groupId);
                        package.MenuIds = string.Join(',', ids.Distinct());
                        package.UpdateBy = "system";
                        package.UpdateTime = now;
                        await db.Updateable(package).ExecuteCommandAsync();
                    }
                }
            }

            // 在线状态字典：供在线用户页的“当前在线/离线/全部”筛选下拉框关联使用，值 1=当前在线、0=离线、-1=全部
            if (!await db.Queryable<SysDictType>().AnyAsync(x => x.Code == "online_status" && !x.IsDeleted))
            {
                await db.Insertable(new SysDictType
                {
                    Code = "online_status",
                    Name = "在线状态",
                    Status = 1,
                    Remark = "在线用户状态筛选与展示字典",
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
            }
            var onlineStatusItems = new (string Label, string Value, int Sort, bool IsDefault, string CssClass)[]
            {
                ("当前在线", "1", 1, true, "success"),
                ("离线", "0", 2, false, "default"),
                ("全部", "-1", 3, false, "processing")
            };
            foreach (var item in onlineStatusItems)
            {
                if (await db.Queryable<SysDictData>().AnyAsync(x => x.TypeCode == "online_status" && x.Value == item.Value && !x.IsDeleted))
                {
                    continue;
                }
                await db.Insertable(new SysDictData
                {
                    TypeCode = "online_status",
                    Label = item.Label,
                    Value = item.Value,
                    Sort = item.Sort,
                    Status = 1,
                    IsDefault = item.IsDefault,
                    CssClass = item.CssClass,
                    Remark = "在线用户状态字典项",
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteCommandAsync();
            }

            var versionConfig = await db.Queryable<SysConfig>()
                .Where(x => x.ConfigKey == "system.version" && !x.IsDeleted)
                .FirstAsync();
            if (versionConfig is not null && versionConfig.ConfigValue != "5.6.0")
            {
                versionConfig.ConfigValue = "5.6.0";
                versionConfig.UpdateBy = "system";
                versionConfig.UpdateTime = now;
                await db.Updateable(versionConfig).ExecuteCommandAsync();
            }

            await db.Ado.CommitTranAsync();
        }
        catch
        {
            await db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>
    /// 初始化独立库租户的专属数据库。根据传入的连接字符串与数据库类型创建独立 SqlSugar 客户端，
    /// 临时把 TenantContext 切换到目标 tenantId 后执行完整内嵌 SQL 迁移；若用户表为空则在事务中写入基础种子；
    /// 随后依次执行 EnsureV2~EnsureV15 幂等种子补齐菜单、权限与配置。
    /// 无论成功与否都会释放独立客户端并恢复调用前的租户上下文；迁移或种子失败时异常向上抛出（事务内已回滚）。
    /// </summary>
    public static async Task InitializeIndependentTenantDatabaseAsync(
        long tenantId,
        string connectionString,
        DbType dbType,
        IWebHostEnvironment environment,
        IPasswordHasher passwordHasher,
        ILogger logger)
    {
        var previousTenant = TenantContext.CurrentTenantId;
        var db = SqlSugarSetup.CreateClient(connectionString, dbType, environment.IsDevelopment(), logger);
        // 切换到目标租户上下文，使迁移/种子写入的数据 TenantId 以及查询过滤都归属该独立库租户。
        TenantContext.Set(tenantId);
        try
        {
            await DatabaseMigrationRunner.RunAsync(db, logger);
            // 仅空库执行基础种子，防止重复初始化覆盖租户已有用户数据。
            if (!await db.Queryable<SysUser>().AnyAsync())
            {
                await db.Ado.BeginTranAsync();
                try
                {
                    // 独立库租户管理员使用按租户编号派生的唯一初始密码，并只授予租户内超级管理员角色而非平台级超管标记，
                    // 避免与默认租户 admin 形成相同“账号+密码”组合，也避免普通租户管理员获得跨租户平台权限。
                    await SeedAsync(db, passwordHasher, BuildInitialTenantAdminPassword(tenantId), isSuperAdmin: false);
                    await db.Ado.CommitTranAsync();
                }
                catch
                {
                    await db.Ado.RollbackTranAsync();
                    throw;
                }
            }

            await EnsureV2SeedAsync(db);
            await EnsureV3SeedAsync(db);
            await EnsureV4SeedAsync(db);
            await EnsureV5SeedAsync(db);
            await EnsureV6SeedAsync(db);
            await EnsureV7SeedAsync(db);
            await EnsureV8SeedAsync(db);
            await EnsureV9SeedAsync(db);
            await EnsureV10SeedAsync(db);
            await EnsureV11SeedAsync(db);
            await EnsureV12SeedAsync(db);
            await EnsureV13SeedAsync(db);
            await EnsureV14SeedAsync(db);
            await EnsureV15SeedAsync(db);
            await EnsureJobAdvancedSeedAsync(db);
            // 独立库租户同样补齐在线用户 IP 黑名单管理权限按钮并绑定该库超级管理员角色。
            await EnsureOnlineBlacklistSeedAsync(db);
        }
        finally
        {
            // 独立客户端持有连接资源必须释放，同时恢复租户上下文，避免影响当前请求线程后续使用默认库。
            db.Dispose();
            TenantContext.Set(previousTenant);
        }
    }

    /// <summary>
    /// V13 幂等增量种子：在“系统管理”下新增“开放平台”菜单及其“管理 API Key”按钮、“插件市场”菜单，
    /// 并绑定到超级管理员角色，最后把 system.version 同步为 5.3.0。整体事务执行，失败回滚并抛出异常。
    /// </summary>
    private static async Task EnsureV13SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
            var superRole = await db.Queryable<SysRole>().Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted).FirstAsync();
            var systemDir = await db.Queryable<SysMenu>().Where(x => x.ParentId == 0 && x.Name == "系统管理" && x.Type == 1 && !x.IsDeleted).FirstAsync();

            // 幂等绑定超级管理员角色：已存在角色-菜单关联则跳过。
            async Task BindAsync(long menuId)
            {
                if (superRole is null) return;
                if (await db.Queryable<SysRoleMenu>().AnyAsync(x => x.RoleId == superRole.Id && x.MenuId == menuId)) return;
                await db.Insertable(new SysRoleMenu { RoleId = superRole.Id, MenuId = menuId, CreateTime = now }).ExecuteCommandAsync();
            }

            // 幂等创建系统管理下的页面菜单（Type=2）并绑定超管；若 path 已存在返回 0，供调用方决定是否继续补子按钮。
            async Task<long> AddMenuAsync(string name, string path, string component, string code, string icon, int sort)
            {
                if (await db.Queryable<SysMenu>().AnyAsync(x => x.Path == path && !x.IsDeleted)) return 0;
                var id = await db.Insertable(new SysMenu
                {
                    ParentId = systemDir?.Id ?? 0, Name = name, Type = 2, Path = path, Component = component,
                    PermissionCode = code, Icon = icon, Sort = sort, Visible = true, KeepAlive = true,
                    IsExternal = false, Status = 1, CreateBy = "system", CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                await BindAsync(id);
                return id;
            }

            var apiKeyMenu = await AddMenuAsync("开放平台", "/system/api-key", "system/api-key/index", PermissionCodes.ApiKey.List, "KeyOutlined", 24);
            // 仅当本次新建了“开放平台”菜单且管理权限按钮尚不存在时，才补充“管理 API Key”按钮。
            if (apiKeyMenu > 0 && !await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.ApiKey.Manage && !x.IsDeleted))
            {
                var btn = await db.Insertable(new SysMenu
                {
                    ParentId = apiKeyMenu, Name = "管理 API Key", Type = 3, PermissionCode = PermissionCodes.ApiKey.Manage,
                    Sort = 1, Visible = false, Status = 1, CreateBy = "system", CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                await BindAsync(btn);
            }

            await AddMenuAsync("插件市场", "/system/plugin-market", "system/plugin-market/index", PermissionCodes.Extension.PluginList, "AppstoreOutlined", 25);

            var versionConfig = await db.Queryable<SysConfig>().Where(x => x.ConfigKey == "system.version" && !x.IsDeleted).FirstAsync();
            if (versionConfig is not null && versionConfig.ConfigValue != "5.3.0")
            {
                versionConfig.ConfigValue = "5.3.0"; versionConfig.UpdateBy = "system"; versionConfig.UpdateTime = now;
                await db.Updateable(versionConfig).ExecuteCommandAsync();
            }

            await db.Ado.CommitTranAsync();
        }
        catch
        {
            await db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>
    /// V12 幂等增量种子：新增“支付管理”（含“支付操作”按钮）、“打印模板”（含新增/编辑/删除/渲染四个按钮）、
    /// “生态集成”三个系统管理子菜单，以及顶级“数据大屏”菜单，全部绑定超级管理员角色，并把 system.version 同步为 4.5.0。
    /// 每项菜单/按钮均按 path 或权限码判重；整体在事务中执行，失败回滚并抛出异常。
    /// </summary>
    private static async Task EnsureV12SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
            var superRole = await db.Queryable<SysRole>().Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted).FirstAsync();
            var systemDir = await db.Queryable<SysMenu>().Where(x => x.ParentId == 0 && x.Name == "系统管理" && x.Type == 1 && !x.IsDeleted).FirstAsync();

            // 幂等绑定超级管理员角色：已存在角色-菜单关联则跳过。
            async Task BindMenuAsync(long menuId)
            {
                if (superRole is null) return;
                if (await db.Queryable<SysRoleMenu>().AnyAsync(x => x.RoleId == superRole.Id && x.MenuId == menuId)) return;
                await db.Insertable(new SysRoleMenu { RoleId = superRole.Id, MenuId = menuId, CreateTime = now }).ExecuteCommandAsync();
            }

            // 按权限码幂等创建隐藏按钮（Type=3）并授权超管。
            async Task AddButtonAsync(long parentId, string name, string permissionCode, int sort)
            {
                if (await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == permissionCode && !x.IsDeleted)) return;
                var buttonId = await db.Insertable(new SysMenu
                {
                    ParentId = parentId, Name = name, Type = 3, PermissionCode = permissionCode, Sort = sort,
                    Visible = false, Status = 1, CreateBy = "system", CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                await BindMenuAsync(buttonId);
            }

            // 按 path 或权限码任一已存在即视为菜单已初始化，返回 0 供调用方跳过后续按钮创建。
            async Task<long> AddMenuAsync(long parentId, string name, string path, string component, string permissionCode, string icon, int sort)
            {
                if (await db.Queryable<SysMenu>().AnyAsync(x => (x.Path == path || x.PermissionCode == permissionCode) && !x.IsDeleted))
                    return 0;
                var menuId = await db.Insertable(new SysMenu
                {
                    ParentId = parentId, Name = name, Type = 2, Path = path, Component = component,
                    PermissionCode = permissionCode, Icon = icon, Sort = sort, Visible = true, KeepAlive = true,
                    IsExternal = false, Status = 1, CreateBy = "system", CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                await BindMenuAsync(menuId);
                return menuId;
            }

            var payMenu = await AddMenuAsync(systemDir?.Id ?? 0, "支付管理", "/system/pay", "system/pay/index", PermissionCodes.Payment.List, "WalletOutlined", 21);
            if (payMenu > 0) await AddButtonAsync(payMenu, "支付操作", PermissionCodes.Payment.Manage, 1);

            var printMenu = await AddMenuAsync(systemDir?.Id ?? 0, "打印模板", "/system/print", "system/print/index", PermissionCodes.PrintTemplate.List, "PrinterOutlined", 22);
            if (printMenu > 0)
            {
                await AddButtonAsync(printMenu, "新增模板", PermissionCodes.PrintTemplate.Create, 1);
                await AddButtonAsync(printMenu, "编辑模板", PermissionCodes.PrintTemplate.Update, 2);
                await AddButtonAsync(printMenu, "删除模板", PermissionCodes.PrintTemplate.Delete, 3);
                await AddButtonAsync(printMenu, "渲染打印", PermissionCodes.PrintTemplate.Render, 4);
            }

            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.Path == "/system/ecosystem" && !x.IsDeleted))
            {
                var ecoMenu = await db.Insertable(new SysMenu
                {
                    ParentId = systemDir?.Id ?? 0, Name = "生态集成", Type = 2, Path = "/system/ecosystem", Component = "system/ecosystem/index",
                    PermissionCode = PermissionCodes.Extension.IntegrationList, Icon = "ApiOutlined", Sort = 23, Visible = true, KeepAlive = true,
                    IsExternal = false, Status = 1, CreateBy = "system", CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                await BindMenuAsync(ecoMenu);
            }

            // 数据大屏是顶级菜单（ParentId=0），不放在“系统管理”目录下。
            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.Path == "/screen" && !x.IsDeleted))
            {
                var screenMenu = await db.Insertable(new SysMenu
                {
                    ParentId = 0, Name = "数据大屏", Type = 2, Path = "/screen", Component = "screen/index",
                    PermissionCode = PermissionCodes.Screen.View, Icon = "FundProjectionScreenOutlined", Sort = 3, Visible = true, KeepAlive = false,
                    IsExternal = false, Status = 1, CreateBy = "system", CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                await BindMenuAsync(screenMenu);
            }

            var versionConfig = await db.Queryable<SysConfig>().Where(x => x.ConfigKey == "system.version" && !x.IsDeleted).FirstAsync();
            if (versionConfig is not null && versionConfig.ConfigValue != "4.5.0")
            {
                versionConfig.ConfigValue = "4.5.0"; versionConfig.UpdateBy = "system"; versionConfig.UpdateTime = now;
                await db.Updateable(versionConfig).ExecuteCommandAsync();
            }

            await db.Ado.CommitTranAsync();
        }
        catch
        {
            await db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>
    /// V11 幂等增量种子：以“审批流程”“审批中心”“在线表单”的列表权限码判重，分别补齐三组菜单及其操作按钮
    /// （审批流程：新增/编辑/删除；审批中心：发起申请/审批处理；在线表单：新增/编辑/删除/提交/查看），
    /// 菜单与按钮均直接授权给超级管理员角色，并把 system.version 同步为 4.4.0。整体事务执行，失败回滚并抛出异常。
    /// </summary>
    private static async Task EnsureV11SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
            var superRole = await db.Queryable<SysRole>().Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted).FirstAsync();
            var systemDir = await db.Queryable<SysMenu>().Where(x => x.ParentId == 0 && x.Name == "系统管理" && x.Type == 1 && !x.IsDeleted).FirstAsync();

            // 创建按钮菜单（Type=3，隐藏）并在超管角色存在时立即授予该权限。
            async Task AddButtonAsync(long parentId, string name, string code, int sort)
            {
                var buttonId = await db.Insertable(new SysMenu
                {
                    ParentId = parentId, Name = name, Type = 3, PermissionCode = code, Sort = sort,
                    Visible = false, Status = 1, CreateBy = "system", CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                if (superRole is not null)
                {
                    await db.Insertable(new SysRoleMenu { RoleId = superRole.Id, MenuId = buttonId, CreateTime = now }).ExecuteCommandAsync();
                }
            }

            // 创建页面菜单（Type=2）并立即授权超管，返回新菜单 ID 供后续挂接按钮。
            async Task<long> AddMenuAsync(string name, string path, string component, string permissionCode, string icon, int sort)
            {
                var menuId = await db.Insertable(new SysMenu
                {
                    ParentId = systemDir?.Id ?? 0, Name = name, Type = 2, Path = path, Component = component,
                    PermissionCode = permissionCode, Icon = icon, Sort = sort, Visible = true, KeepAlive = true,
                    IsExternal = false, Status = 1, CreateBy = "system", CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                if (superRole is not null)
                {
                    await db.Insertable(new SysRoleMenu { RoleId = superRole.Id, MenuId = menuId, CreateTime = now }).ExecuteCommandAsync();
                }

                return menuId;
            }

            // 以各功能列表权限码作为整组菜单是否已初始化的判断依据。
            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Approval.FlowList && !x.IsDeleted))
            {
                var flowMenu = await AddMenuAsync("审批流程", "/approval/flow", "approval/flow/index", PermissionCodes.Approval.FlowList, "ApartmentOutlined", 18);
                await AddButtonAsync(flowMenu, "新增流程", PermissionCodes.Approval.FlowCreate, 1);
                await AddButtonAsync(flowMenu, "编辑流程", PermissionCodes.Approval.FlowUpdate, 2);
                await AddButtonAsync(flowMenu, "删除流程", PermissionCodes.Approval.FlowDelete, 3);
            }

            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Approval.InstanceList && !x.IsDeleted))
            {
                var instanceMenu = await AddMenuAsync("审批中心", "/approval/instance", "approval/instance/index", PermissionCodes.Approval.InstanceList, "AuditOutlined", 19);
                await AddButtonAsync(instanceMenu, "发起申请", PermissionCodes.Approval.InstanceCreate, 1);
                await AddButtonAsync(instanceMenu, "审批处理", PermissionCodes.Approval.Approve, 2);
            }

            // V051 审批独立入口菜单：发起流程中心、我发起的、待办任务、已办任务与抄送我的，按各自菜单权限码幂等补齐。
            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Approval.StartCenter && !x.IsDeleted))
            {
                await AddMenuAsync("发起流程", "/approval/start", "approval/start-center/index", PermissionCodes.Approval.StartCenter, "RocketOutlined", 22);
            }

            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Approval.MineList && !x.IsDeleted))
            {
                await AddMenuAsync("我发起的", "/approval/mine", "approval/task-center/index", PermissionCodes.Approval.MineList, "FileTextOutlined", 23);
            }

            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Approval.TodoList && !x.IsDeleted))
            {
                await AddMenuAsync("待办任务", "/approval/todo", "approval/task-center/index", PermissionCodes.Approval.TodoList, "ClockCircleOutlined", 24);
            }

            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Approval.DoneList && !x.IsDeleted))
            {
                await AddMenuAsync("已办任务", "/approval/done", "approval/task-center/index", PermissionCodes.Approval.DoneList, "CheckCircleOutlined", 25);
            }

            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Approval.CcList && !x.IsDeleted))
            {
                await AddMenuAsync("抄送我的", "/approval/cc", "approval/task-center/index", PermissionCodes.Approval.CcList, "MailOutlined", 26);
            }

            // 租户单据流程配置菜单：按当前租户配置“单据 → 审批流程”映射与发起条件，超管可为任意租户配置。
            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Approval.DocFlowList && !x.IsDeleted))
            {
                var docFlowMenu = await AddMenuAsync("单据流程", "/approval/doc-flow", "approval/doc-flow/index", PermissionCodes.Approval.DocFlowList, "LinkOutlined", 21);
                await AddButtonAsync(docFlowMenu, "新增配置", PermissionCodes.Approval.DocFlowCreate, 1);
                await AddButtonAsync(docFlowMenu, "编辑配置", PermissionCodes.Approval.DocFlowUpdate, 2);
                await AddButtonAsync(docFlowMenu, "删除配置", PermissionCodes.Approval.DocFlowDelete, 3);
            }

            // 文档中心菜单：分类树、标签、文档列表/卡片/回收站、权限与分享维护。
            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Document.List && !x.IsDeleted))
            {
                var docMenu = await AddMenuAsync("文档中心", "/system/doc", "system/doc/index", PermissionCodes.Document.List, "FolderOpenOutlined", 27);
                await AddButtonAsync(docMenu, "上传文档", PermissionCodes.Document.Create, 1);
                await AddButtonAsync(docMenu, "编辑文档", PermissionCodes.Document.Update, 2);
                await AddButtonAsync(docMenu, "删除文档", PermissionCodes.Document.Delete, 3);
                await AddButtonAsync(docMenu, "文档权限", PermissionCodes.Document.Permission, 4);
                await AddButtonAsync(docMenu, "文档分享", PermissionCodes.Document.Share, 5);
            }

            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Form.List && !x.IsDeleted))
            {
                var formMenu = await AddMenuAsync("在线表单", "/system/form", "system/form/index", PermissionCodes.Form.List, "FormOutlined", 20);
                await AddButtonAsync(formMenu, "新增表单", PermissionCodes.Form.Create, 1);
                await AddButtonAsync(formMenu, "编辑表单", PermissionCodes.Form.Update, 2);
                await AddButtonAsync(formMenu, "删除表单", PermissionCodes.Form.Delete, 3);
                await AddButtonAsync(formMenu, "提交数据", PermissionCodes.Form.Submit, 4);
                await AddButtonAsync(formMenu, "查看数据", PermissionCodes.Form.Data, 5);
            }

            var versionConfig = await db.Queryable<SysConfig>().Where(x => x.ConfigKey == "system.version" && !x.IsDeleted).FirstAsync();
            if (versionConfig is not null && versionConfig.ConfigValue != "4.4.0")
            {
                versionConfig.ConfigValue = "4.4.0"; versionConfig.UpdateBy = "system"; versionConfig.UpdateTime = now;
                await db.Updateable(versionConfig).ExecuteCommandAsync();
            }

            await db.Ado.CommitTranAsync();
        }
        catch
        {
            await db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>
    /// V10 幂等增量种子：当机器人通知列表权限码不存在时，在“系统管理”下新增“机器人通知”菜单及“发送测试”按钮，
    /// 并一次性授权给超级管理员角色；同时把 system.version 同步为 4.1.0。整体事务执行，失败回滚并抛出异常。
    /// </summary>
    private static async Task EnsureV10SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
            // 以列表权限码判断整组“菜单+按钮”是否已初始化。
            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Robot.List && !x.IsDeleted))
            {
                var systemDir = await db.Queryable<SysMenu>().Where(x => x.ParentId == 0 && x.Name == "系统管理" && x.Type == 1 && !x.IsDeleted).FirstAsync();
                var menuId = await db.Insertable(new SysMenu
                {
                    ParentId = systemDir?.Id ?? 0, Name = "机器人通知", Type = 2, Path = "/system/robot", Component = "system/robot/index",
                    PermissionCode = PermissionCodes.Robot.List, Icon = "NotificationOutlined", Sort = 17, Visible = true, KeepAlive = true,
                    IsExternal = false, Status = 1, CreateBy = "system", CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                var btnId = await db.Insertable(new SysMenu
                {
                    ParentId = menuId, Name = "发送测试", Type = 3, PermissionCode = PermissionCodes.Robot.Send, Sort = 1,
                    Visible = false, Status = 1, CreateBy = "system", CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                var superRole = await db.Queryable<SysRole>().Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted).FirstAsync();
                if (superRole is not null)
                {
                    await db.Insertable(new[] { menuId, btnId }.Select(id => new SysRoleMenu { RoleId = superRole.Id, MenuId = id, CreateTime = now }).ToList()).ExecuteCommandAsync();
                }
            }
            var versionConfig = await db.Queryable<SysConfig>().Where(x => x.ConfigKey == "system.version" && !x.IsDeleted).FirstAsync();
            if (versionConfig is not null && versionConfig.ConfigValue != "4.1.0")
            {
                versionConfig.ConfigValue = "4.1.0"; versionConfig.UpdateBy = "system"; versionConfig.UpdateTime = now;
                await db.Updateable(versionConfig).ExecuteCommandAsync();
            }
            await db.Ado.CommitTranAsync();
        }
        catch
        {
            await db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>
    /// V9 幂等增量种子：当短信列表权限码不存在时，在“系统管理”下新增“短信发送”菜单及“发送短信”按钮，
    /// 并一次性授权给超级管理员角色；同时把 system.version 同步为 4.0.0。整体事务执行，失败回滚并抛出异常。
    /// </summary>
    private static async Task EnsureV9SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
            // 以列表权限码判断整组“菜单+按钮”是否已初始化。
            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Sms.List && !x.IsDeleted))
            {
                var systemDir = await db.Queryable<SysMenu>().Where(x => x.ParentId == 0 && x.Name == "系统管理" && x.Type == 1 && !x.IsDeleted).FirstAsync();
                var menuId = await db.Insertable(new SysMenu
                {
                    ParentId = systemDir?.Id ?? 0, Name = "短信发送", Type = 2, Path = "/system/sms", Component = "system/sms/index",
                    PermissionCode = PermissionCodes.Sms.List, Icon = "MessageOutlined", Sort = 16, Visible = true, KeepAlive = true,
                    IsExternal = false, Status = 1, CreateBy = "system", CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                var btnId = await db.Insertable(new SysMenu
                {
                    ParentId = menuId, Name = "发送短信", Type = 3, PermissionCode = PermissionCodes.Sms.Send, Sort = 1,
                    Visible = false, Status = 1, CreateBy = "system", CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                var superRole = await db.Queryable<SysRole>().Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted).FirstAsync();
                if (superRole is not null)
                {
                    await db.Insertable(new[] { menuId, btnId }.Select(id => new SysRoleMenu { RoleId = superRole.Id, MenuId = id, CreateTime = now }).ToList()).ExecuteCommandAsync();
                }
            }

            var versionConfig = await db.Queryable<SysConfig>().Where(x => x.ConfigKey == "system.version" && !x.IsDeleted).FirstAsync();
            if (versionConfig is not null && versionConfig.ConfigValue != "4.0.0")
            {
                versionConfig.ConfigValue = "4.0.0"; versionConfig.UpdateBy = "system"; versionConfig.UpdateTime = now;
                await db.Updateable(versionConfig).ExecuteCommandAsync();
            }

            await db.Ado.CommitTranAsync();
        }
        catch
        {
            await db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>
    /// V8 幂等增量种子：当平台扩展列表权限码不存在时，在“系统管理”下新增“平台扩展”菜单，
    /// 并创建租户管理、插件列表、插件更新、集成列表、集成管理五个隐藏按钮权限，统一授权给超级管理员角色；
    /// 同时把 system.version 同步为 3.5.0。整体事务执行，失败回滚并抛出异常。
    /// </summary>
    private static async Task EnsureV8SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
            // 以租户列表权限码判断“平台扩展”整组菜单与按钮是否已初始化。
            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Extension.TenantList && !x.IsDeleted))
            {
                var systemDir = await db.Queryable<SysMenu>()
                    .Where(x => x.ParentId == 0 && x.Name == "系统管理" && x.Type == 1 && !x.IsDeleted).FirstAsync();
                var menuId = await db.Insertable(new SysMenu
                {
                    ParentId = systemDir?.Id ?? 0,
                    Name = "平台扩展",
                    Type = 2,
                    Path = "/system/extension",
                    Component = "system/extension/index",
                    PermissionCode = PermissionCodes.Extension.TenantList,
                    Icon = "AppstoreOutlined",
                    Sort = 15,
                    Visible = true,
                    KeepAlive = true,
                    IsExternal = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                var ids = new List<long> { menuId };
                var perms = new[]
                {
                    PermissionCodes.Extension.TenantManage,
                    PermissionCodes.Extension.PluginList,
                    PermissionCodes.Extension.PluginUpdate,
                    PermissionCodes.Extension.IntegrationList,
                    PermissionCodes.Extension.IntegrationManage
                };
                var sort = 1;
                foreach (var perm in perms)
                {
                    var btnId = await db.Insertable(new SysMenu
                    {
                        ParentId = menuId, Name = perm, Type = 3, PermissionCode = perm, Sort = sort++,
                        Visible = false, Status = 1, CreateBy = "system", CreateTime = now
                    }).ExecuteReturnBigIdentityAsync();
                    ids.Add(btnId);
                }

                var superRole = await db.Queryable<SysRole>().Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted).FirstAsync();
                if (superRole is not null)
                {
                    await db.Insertable(ids.Select(id => new SysRoleMenu { RoleId = superRole.Id, MenuId = id, CreateTime = now }).ToList()).ExecuteCommandAsync();
                }
            }

            var versionConfig = await db.Queryable<SysConfig>().Where(x => x.ConfigKey == "system.version" && !x.IsDeleted).FirstAsync();
            if (versionConfig is not null && versionConfig.ConfigValue != "3.5.0")
            {
                versionConfig.ConfigValue = "3.5.0";
                versionConfig.UpdateBy = "system";
                versionConfig.UpdateTime = now;
                await db.Updateable(versionConfig).ExecuteCommandAsync();
            }

            await db.Ado.CommitTranAsync();
        }
        catch
        {
            await db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>
    /// V7 幂等增量种子：当数据备份列表权限码不存在时，在顶级“系统监控”（/monitor）目录下新增“数据备份”菜单，
    /// 并创建“创建备份”“恢复备份”“删除备份”三个隐藏按钮权限，统一授权给超级管理员角色；
    /// 同时把 system.version 同步为 3.4.0。整体事务执行，失败回滚并抛出异常。
    /// </summary>
    private static async Task EnsureV7SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
            // 以数据备份列表权限码判断整组“菜单+按钮”是否已初始化。
            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Backup.List && !x.IsDeleted))
            {
                var monitorDir = await db.Queryable<SysMenu>()
                    .Where(x => x.ParentId == 0 && x.Type == 1 && x.Path == "/monitor" && !x.IsDeleted)
                    .FirstAsync();
                var monitorDirId = monitorDir?.Id ?? 0;
                var menuId = await db.Insertable(new SysMenu
                {
                    ParentId = monitorDirId,
                    Name = "数据备份",
                    Type = 2,
                    Path = "/monitor/backup",
                    Component = "monitor/backup/index",
                    PermissionCode = PermissionCodes.Backup.List,
                    Icon = "DatabaseOutlined",
                    Sort = 5,
                    Visible = true,
                    KeepAlive = true,
                    IsExternal = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                var ids = new List<long> { menuId };
                async Task AddButton(string name, string code, int sort)
                {
                    var id = await db.Insertable(new SysMenu
                    {
                        ParentId = menuId,
                        Name = name,
                        Type = 3,
                        PermissionCode = code,
                        Sort = sort,
                        Visible = false,
                        Status = 1,
                        CreateBy = "system",
                        CreateTime = now
                    }).ExecuteReturnBigIdentityAsync();
                    ids.Add(id);
                }

                await AddButton("创建备份", PermissionCodes.Backup.Create, 1);
                await AddButton("恢复备份", PermissionCodes.Backup.Restore, 2);
                await AddButton("删除备份", PermissionCodes.Backup.Delete, 3);

                var superRole = await db.Queryable<SysRole>()
                    .Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted)
                    .FirstAsync();
                if (superRole is not null)
                {
                    var links = ids.Select(id => new SysRoleMenu
                    {
                        RoleId = superRole.Id,
                        MenuId = id,
                        CreateTime = now
                    }).ToList();
                    await db.Insertable(links).ExecuteCommandAsync();
                }
            }

            var versionConfig = await db.Queryable<SysConfig>()
                .Where(x => x.ConfigKey == "system.version" && !x.IsDeleted)
                .FirstAsync();
            if (versionConfig is not null && versionConfig.ConfigValue != "3.4.0")
            {
                versionConfig.ConfigValue = "3.4.0";
                versionConfig.UpdateBy = "system";
                versionConfig.UpdateTime = now;
                await db.Updateable(versionConfig).ExecuteCommandAsync();
            }

            await db.Ado.CommitTranAsync();
        }
        catch
        {
            await db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>
    /// V6 幂等增量种子：按列表权限码判重，分别补齐“邮件模板”（新增/编辑/删除按钮）与“IP归属地”（新增/编辑/删除按钮）
    /// 两组系统管理菜单并授权超管；当 IP 归属地表为空时写入回环与私有网段的默认演示数据，便于本地联调；
    /// 最后把 system.version 同步为 3.3.0。整体事务执行，失败回滚并抛出异常。
    /// </summary>
    private static async Task EnsureV6SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
            // 逐条检查超级管理员角色与菜单的关联，避免重复授权。
            async Task BindSuperRoleAsync(IEnumerable<long> menuIds)
            {
                var superRole = await db.Queryable<SysRole>()
                    .Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted)
                    .FirstAsync();
                if (superRole is null)
                {
                    return;
                }

                foreach (var menuId in menuIds)
                {
                    var linked = await db.Queryable<SysRoleMenu>()
                        .AnyAsync(x => x.RoleId == superRole.Id && x.MenuId == menuId);
                    if (!linked)
                    {
                        await db.Insertable(new SysRoleMenu
                        {
                            RoleId = superRole.Id,
                            MenuId = menuId,
                            CreateTime = now
                        }).ExecuteCommandAsync();
                    }
                }
            }

            async Task<long> AddMenuAsync(
                long parentId,
                string name,
                string path,
                string component,
                string permissionCode,
                string icon,
                int sort)
            {
                return await db.Insertable(new SysMenu
                {
                    ParentId = parentId,
                    Name = name,
                    Type = 2,
                    Path = path,
                    Component = component,
                    PermissionCode = permissionCode,
                    Icon = icon,
                    Sort = sort,
                    Visible = true,
                    KeepAlive = true,
                    IsExternal = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
            }

            async Task<long> AddButtonAsync(long parentId, string name, string permissionCode, int sort)
            {
                return await db.Insertable(new SysMenu
                {
                    ParentId = parentId,
                    Name = name,
                    Type = 3,
                    PermissionCode = permissionCode,
                    Sort = sort,
                    Visible = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
            }

            var systemDir = await db.Queryable<SysMenu>()
                .Where(x => x.ParentId == 0 && x.Name == "系统管理" && x.Type == 1 && !x.IsDeleted)
                .FirstAsync();
            var systemDirId = systemDir?.Id ?? 0;

            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.EmailTemplate.List && !x.IsDeleted))
            {
                var menuId = await AddMenuAsync(
                    systemDirId, "邮件模板", "/system/email-template", "system/email-template/index",
                    PermissionCodes.EmailTemplate.List, "FileTextOutlined", 13);
                var ids = new List<long> { menuId };
                ids.Add(await AddButtonAsync(menuId, "新增模板", PermissionCodes.EmailTemplate.Create, 1));
                ids.Add(await AddButtonAsync(menuId, "编辑模板", PermissionCodes.EmailTemplate.Update, 2));
                ids.Add(await AddButtonAsync(menuId, "删除模板", PermissionCodes.EmailTemplate.Delete, 3));
                await BindSuperRoleAsync(ids);
            }

            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.IpLocation.List && !x.IsDeleted))
            {
                var menuId = await AddMenuAsync(
                    systemDirId, "IP归属地", "/system/ip-location", "system/ip-location/index",
                    PermissionCodes.IpLocation.List, "GlobalOutlined", 14);
                var ids = new List<long> { menuId };
                ids.Add(await AddButtonAsync(menuId, "新增 IP 段", PermissionCodes.IpLocation.Create, 1));
                ids.Add(await AddButtonAsync(menuId, "编辑 IP 段", PermissionCodes.IpLocation.Update, 2));
                ids.Add(await AddButtonAsync(menuId, "删除 IP 段", PermissionCodes.IpLocation.Delete, 3));
                await BindSuperRoleAsync(ids);
            }

            // 内置私有/回环 IP 段，便于本地联调：仅在表内无任何未删除记录时写入，避免覆盖用户维护的 IP 库。
            if (!await db.Queryable<SysIpLocation>().AnyAsync(x => !x.IsDeleted))
            {
                // Start/End 为 CIDR 网段对应的 IPv4 无符号整数区间，用于后续按 IP 数值范围查询归属地。
                var defaults = new (string Cidr, uint Start, uint End, string Location, string Isp)[]
                {
                    ("127.0.0.0/8", 0x7F000000, 0x7FFFFFFF, "本机回环", "Local"),
                    ("10.0.0.0/8", 0x0A000000, 0x0AFFFFFF, "内网地址", "Private"),
                    ("172.16.0.0/12", 0xAC100000, 0xAC1FFFFF, "内网地址", "Private"),
                    ("192.168.0.0/16", 0xC0A80000, 0xC0A8FFFF, "内网地址", "Private")
                };
                var rows = defaults.Select(x => new SysIpLocation
                {
                    Cidr = x.Cidr,
                    StartIp = x.Start,
                    EndIp = x.End,
                    Location = x.Location,
                    Isp = x.Isp,
                    Status = 1,
                    Remark = "系统初始化 IP 段",
                    CreateBy = "system",
                    CreateTime = now
                }).ToList();
                await db.Insertable(rows).ExecuteCommandAsync();
            }

            var versionConfig = await db.Queryable<SysConfig>()
                .Where(x => x.ConfigKey == "system.version" && !x.IsDeleted)
                .FirstAsync();
            if (versionConfig is not null && versionConfig.ConfigValue != "3.3.0")
            {
                versionConfig.ConfigValue = "3.3.0";
                versionConfig.UpdateBy = "system";
                versionConfig.UpdateTime = now;
                await db.Updateable(versionConfig).ExecuteCommandAsync();
            }

            await db.Ado.CommitTranAsync();
        }
        catch
            {
                await db.Ado.RollbackTranAsync();
                throw;
            }
    }

    /// <summary>
    /// V5 幂等增量种子：按权限码判重补齐“邮件发送”（含发送按钮）、“日志归档”、“事件日志”三个菜单并授权超管；
    /// 补齐页面水印开关（system.watermark.enabled）与水印文本（system.watermark.text）两项内置系统配置；
    /// 最后把 system.version 同步为 3.2.0。整体事务执行，失败回滚并抛出异常。
    /// </summary>
    private static async Task EnsureV5SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
            // 逐条检查超级管理员角色与菜单的关联，避免重复授权。
            async Task BindSuperRoleAsync(IEnumerable<long> menuIds)
            {
                var superRole = await db.Queryable<SysRole>()
                    .Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted)
                    .FirstAsync();
                if (superRole is null)
                {
                    return;
                }

                foreach (var menuId in menuIds)
                {
                    var linked = await db.Queryable<SysRoleMenu>()
                        .AnyAsync(x => x.RoleId == superRole.Id && x.MenuId == menuId);
                    if (!linked)
                    {
                        await db.Insertable(new SysRoleMenu
                        {
                            RoleId = superRole.Id,
                            MenuId = menuId,
                            CreateTime = now
                        }).ExecuteCommandAsync();
                    }
                }
            }

            async Task<long> AddButtonAsync(long parentId, string name, string permissionCode, int sort)
            {
                return await db.Insertable(new SysMenu
                {
                    ParentId = parentId,
                    Name = name,
                    Type = 3,
                    PermissionCode = permissionCode,
                    Sort = sort,
                    Visible = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
            }

            async Task<long> AddMenuAsync(
                long parentId,
                string name,
                string path,
                string component,
                string permissionCode,
                string icon,
                int sort)
            {
                return await db.Insertable(new SysMenu
                {
                    ParentId = parentId,
                    Name = name,
                    Type = 2,
                    Path = path,
                    Component = component,
                    PermissionCode = permissionCode,
                    Icon = icon,
                    Sort = sort,
                    Visible = true,
                    KeepAlive = true,
                    IsExternal = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
            }

            var systemDir = await db.Queryable<SysMenu>()
                .Where(x => x.ParentId == 0 && x.Name == "系统管理" && x.Type == 1 && !x.IsDeleted)
                .FirstAsync();
            var systemDirId = systemDir?.Id ?? 0;

            // V5：邮件发送
            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Email.List && !x.IsDeleted))
            {
                var emailMenuId = await AddMenuAsync(
                    systemDirId, "邮件发送", "/system/email", "system/email/index",
                    PermissionCodes.Email.List, "MailOutlined", 12);
                var ids = new List<long> { emailMenuId };
                ids.Add(await AddButtonAsync(emailMenuId, "发送邮件", PermissionCodes.Email.Send, 1));
                await BindSuperRoleAsync(ids);
            }

            // V5：日志归档
            var logDir = await db.Queryable<SysMenu>()
                .Where(x => x.ParentId == 0 && x.Type == 1 && x.Path == "/log" && !x.IsDeleted)
                .FirstAsync();
            var logDirId = logDir?.Id ?? 0;
            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Log.Archive && !x.IsDeleted))
            {
                var archiveMenuId = await AddMenuAsync(
                    logDirId, "日志归档", "/log/archive", "system/log/archive",
                    PermissionCodes.Log.Archive, "InboxOutlined", 3);
                await BindSuperRoleAsync([archiveMenuId]);
            }

            // V5：事件日志
            var monitorDir = await db.Queryable<SysMenu>()
                .Where(x => x.ParentId == 0 && x.Type == 1 && x.Path == "/monitor" && !x.IsDeleted)
                .FirstAsync();
            var monitorDirId = monitorDir?.Id ?? 0;
            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.DomainEvent.List && !x.IsDeleted))
            {
                var eventMenuId = await AddMenuAsync(
                    monitorDirId, "事件日志", "/monitor/event", "monitor/event/index",
                    PermissionCodes.DomainEvent.List, "ThunderboltOutlined", 4);
                await BindSuperRoleAsync([eventMenuId]);
            }

            // 页面水印开关/文本与系统名称已合并为租户品牌配置（sys_tenant_brand，由 V035 迁移与 BrandingService 维护），
            // 此处不再向系统配置表写入分散的 system.watermark.* / system.name 记录。

            var versionConfig = await db.Queryable<SysConfig>()
                .Where(x => x.ConfigKey == "system.version" && !x.IsDeleted)
                .FirstAsync();
            if (versionConfig is not null && versionConfig.ConfigValue != "3.2.0")
            {
                versionConfig.ConfigValue = "3.2.0";
                versionConfig.UpdateBy = "system";
                versionConfig.UpdateTime = now;
                await db.Updateable(versionConfig).ExecuteCommandAsync();
            }

            await db.Ado.CommitTranAsync();
        }
        catch
        {
            await db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>
    /// V4 幂等增量种子：按权限码判重补齐“定时任务”（新增/编辑/删除/立即执行按钮）、“敏感词管理”（新增/编辑/删除/检测按钮）
    /// 两个系统管理菜单及顶级“小工具”菜单；如顶级“系统监控”目录不存在则先创建，再补齐“服务监控”和
    /// “后台任务”（创建/取消/重试按钮）菜单，全部授权超管；最后把 system.version 同步为 3.1.0。
    /// 整体事务执行，失败回滚并抛出异常。
    /// </summary>
    private static async Task EnsureV4SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
            // 逐条检查超级管理员角色与菜单的关联，避免重复授权。
            async Task BindSuperRoleAsync(IEnumerable<long> menuIds)
            {
                var superRole = await db.Queryable<SysRole>()
                    .Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted)
                    .FirstAsync();
                if (superRole is null)
                {
                    return;
                }

                foreach (var menuId in menuIds)
                {
                    var linked = await db.Queryable<SysRoleMenu>()
                        .AnyAsync(x => x.RoleId == superRole.Id && x.MenuId == menuId);
                    if (!linked)
                    {
                        await db.Insertable(new SysRoleMenu
                        {
                            RoleId = superRole.Id,
                            MenuId = menuId,
                            CreateTime = now
                        }).ExecuteCommandAsync();
                    }
                }
            }

            // 创建隐藏按钮菜单（Type=3），调用方负责在外层按权限码判重。
            async Task<long> AddButtonAsync(long parentId, string name, string permissionCode, int sort)
            {
                return await db.Insertable(new SysMenu
                {
                    ParentId = parentId,
                    Name = name,
                    Type = 3,
                    PermissionCode = permissionCode,
                    Sort = sort,
                    Visible = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
            }

            // 创建可见页面菜单（Type=2，启用 KeepAlive），调用方负责在外层按权限码判重。
            async Task<long> AddMenuAsync(
                long parentId,
                string name,
                string path,
                string component,
                string permissionCode,
                string icon,
                int sort)
            {
                return await db.Insertable(new SysMenu
                {
                    ParentId = parentId,
                    Name = name,
                    Type = 2,
                    Path = path,
                    Component = component,
                    PermissionCode = permissionCode,
                    Icon = icon,
                    Sort = sort,
                    Visible = true,
                    KeepAlive = true,
                    IsExternal = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
            }

            var systemDir = await db.Queryable<SysMenu>()
                .Where(x => x.ParentId == 0 && x.Name == "系统管理" && x.Type == 1 && !x.IsDeleted)
                .FirstAsync();
            var systemDirId = systemDir?.Id ?? 0;

            // V4：定时任务
            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Job.List && !x.IsDeleted))
            {
                var jobMenuId = await AddMenuAsync(
                    systemDirId, "定时任务", "/system/job", "system/job/index",
                    PermissionCodes.Job.List, "ClockCircleOutlined", 10);
                var ids = new List<long> { jobMenuId };
                ids.Add(await AddButtonAsync(jobMenuId, "新增任务", PermissionCodes.Job.Create, 1));
                ids.Add(await AddButtonAsync(jobMenuId, "编辑任务", PermissionCodes.Job.Update, 2));
                ids.Add(await AddButtonAsync(jobMenuId, "删除任务", PermissionCodes.Job.Delete, 3));
                ids.Add(await AddButtonAsync(jobMenuId, "立即执行", PermissionCodes.Job.Run, 4));
                await BindSuperRoleAsync(ids);
            }

            // V4：敏感词管理
            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Sensitive.List && !x.IsDeleted))
            {
                var sensitiveMenuId = await AddMenuAsync(
                    systemDirId, "敏感词管理", "/system/sensitive", "system/sensitive/index",
                    PermissionCodes.Sensitive.List, "FilterOutlined", 11);
                var ids = new List<long> { sensitiveMenuId };
                ids.Add(await AddButtonAsync(sensitiveMenuId, "新增敏感词", PermissionCodes.Sensitive.Create, 1));
                ids.Add(await AddButtonAsync(sensitiveMenuId, "编辑敏感词", PermissionCodes.Sensitive.Update, 2));
                ids.Add(await AddButtonAsync(sensitiveMenuId, "删除敏感词", PermissionCodes.Sensitive.Delete, 3));
                ids.Add(await AddButtonAsync(sensitiveMenuId, "检测敏感词", PermissionCodes.Sensitive.Check, 4));
                await BindSuperRoleAsync(ids);
            }

            // V4：小工具
            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Tools.Use && !x.IsDeleted))
            {
                var toolsMenuId = await AddMenuAsync(
                    0, "小工具", "/tools", "tools/index",
                    PermissionCodes.Tools.Use, "ToolOutlined", 6);
                await BindSuperRoleAsync([toolsMenuId]);
            }

            // V4：系统监控 - 服务监控、后台任务
            var monitorDir = await db.Queryable<SysMenu>()
                .Where(x => x.ParentId == 0 && x.Type == 1 && x.Path == "/monitor" && !x.IsDeleted)
                .FirstAsync();
            var monitorDirId = monitorDir?.Id ?? 0;
            // 老库可能尚无顶级“系统监控”目录，按需创建并授权超管，保证下面的子菜单有合法父级。
            if (monitorDir is null)
            {
                monitorDirId = await db.Insertable(new SysMenu
                {
                    ParentId = 0,
                    Name = "系统监控",
                    Type = 1,
                    Path = "/monitor",
                    Component = null,
                    PermissionCode = null,
                    Icon = "MonitorOutlined",
                    Sort = 4,
                    Visible = true,
                    KeepAlive = false,
                    IsExternal = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                await BindSuperRoleAsync([monitorDirId]);
            }

            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Server.View && !x.IsDeleted))
            {
                var serverMenuId = await AddMenuAsync(
                    monitorDirId, "服务监控", "/monitor/server", "monitor/server/index",
                    PermissionCodes.Server.View, "DesktopOutlined", 2);
                await BindSuperRoleAsync([serverMenuId]);
            }

            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.TaskQueue.List && !x.IsDeleted))
            {
                var taskMenuId = await AddMenuAsync(
                    monitorDirId, "后台任务", "/monitor/task", "monitor/task/index",
                    PermissionCodes.TaskQueue.List, "ScheduleOutlined", 3);
                var ids = new List<long> { taskMenuId };
                ids.Add(await AddButtonAsync(taskMenuId, "创建任务", PermissionCodes.TaskQueue.Create, 1));
                ids.Add(await AddButtonAsync(taskMenuId, "取消任务", PermissionCodes.TaskQueue.Cancel, 2));
                ids.Add(await AddButtonAsync(taskMenuId, "重试任务", PermissionCodes.TaskQueue.Retry, 3));
                await BindSuperRoleAsync(ids);
            }

            var versionConfig = await db.Queryable<SysConfig>()
                .Where(x => x.ConfigKey == "system.version" && !x.IsDeleted)
                .FirstAsync();
            if (versionConfig is not null && versionConfig.ConfigValue != "3.1.0")
            {
                versionConfig.ConfigValue = "3.1.0";
                versionConfig.UpdateBy = "system";
                versionConfig.UpdateTime = now;
                await db.Updateable(versionConfig).ExecuteCommandAsync();
            }

            await db.Ado.CommitTranAsync();
        }
        catch
        {
            await db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>
    /// V3 幂等增量种子：分别以公告、消息、在线用户列表权限码判重，补齐“公告管理”（新增/编辑/删除/发布按钮）、
    /// “消息中心”（发送消息按钮）与“系统监控”目录下的“在线用户”（强制下线按钮）菜单组；如“系统监控”目录不存在会先创建，
    /// 所有新增菜单/按钮授权超管；最后把 system.version 同步为 3.0.0。整体事务执行，失败回滚并抛出异常。
    /// </summary>
    private static async Task EnsureV3SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
            // 逐条检查超级管理员角色与菜单的关联，避免重复授权。
            async Task BindSuperRoleAsync(IEnumerable<long> menuIds)
            {
                var superRole = await db.Queryable<SysRole>()
                    .Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted)
                    .FirstAsync();
                if (superRole is null)
                {
                    return;
                }

                foreach (var menuId in menuIds)
                {
                    var linked = await db.Queryable<SysRoleMenu>()
                        .AnyAsync(x => x.RoleId == superRole.Id && x.MenuId == menuId);
                    if (!linked)
                    {
                        await db.Insertable(new SysRoleMenu
                        {
                            RoleId = superRole.Id,
                            MenuId = menuId,
                            CreateTime = now
                        }).ExecuteCommandAsync();
                    }
                }
            }

            // 创建隐藏按钮菜单（Type=3），调用方负责在外层按权限码判重。
            async Task<long> AddButtonAsync(long parentId, string name, string permissionCode, int sort)
            {
                return await db.Insertable(new SysMenu
                {
                    ParentId = parentId,
                    Name = name,
                    Type = 3,
                    PermissionCode = permissionCode,
                    Sort = sort,
                    Visible = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
            }

            // V3：公告管理菜单与按钮
            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Notice.List && !x.IsDeleted))
            {
                var systemDir = await db.Queryable<SysMenu>()
                    .Where(x => x.ParentId == 0 && x.Name == "系统管理" && x.Type == 1 && !x.IsDeleted)
                    .FirstAsync();
                var noticeMenuId = await db.Insertable(new SysMenu
                {
                    ParentId = systemDir?.Id ?? 0,
                    Name = "公告管理",
                    Type = 2,
                    Path = "/system/notice",
                    Component = "system/notice/index",
                    PermissionCode = PermissionCodes.Notice.List,
                    Icon = "SoundOutlined",
                    Sort = 9,
                    Visible = true,
                    KeepAlive = true,
                    IsExternal = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                var noticeMenuIds = new List<long> { noticeMenuId };
                noticeMenuIds.Add(await AddButtonAsync(noticeMenuId, "新增公告", PermissionCodes.Notice.Create, 1));
                noticeMenuIds.Add(await AddButtonAsync(noticeMenuId, "编辑公告", PermissionCodes.Notice.Update, 2));
                noticeMenuIds.Add(await AddButtonAsync(noticeMenuId, "删除公告", PermissionCodes.Notice.Delete, 3));
                noticeMenuIds.Add(await AddButtonAsync(noticeMenuId, "发布公告", PermissionCodes.Notice.Publish, 4));
                await BindSuperRoleAsync(noticeMenuIds);
            }

            // V3：消息中心菜单与发送按钮
            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Message.List && !x.IsDeleted))
            {
                var messageMenuId = await db.Insertable(new SysMenu
                {
                    ParentId = 0,
                    Name = "消息中心",
                    Type = 2,
                    Path = "/message",
                    Component = "message/index",
                    PermissionCode = PermissionCodes.Message.List,
                    Icon = "BellOutlined",
                    Sort = 5,
                    Visible = true,
                    KeepAlive = true,
                    IsExternal = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                var sendButtonId = await AddButtonAsync(messageMenuId, "发送消息", PermissionCodes.Message.Send, 1);
                await BindSuperRoleAsync([messageMenuId, sendButtonId]);
            }

            // V3：系统监控目录与在线用户（目录不存在时一并创建，保证在线用户菜单挂载位置正确）
            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Online.List && !x.IsDeleted))
            {
                var monitorDir = await db.Queryable<SysMenu>()
                    .Where(x => x.ParentId == 0 && x.Type == 1 && x.Path == "/monitor" && !x.IsDeleted)
                    .FirstAsync();
                var monitorMenuIds = new List<long>();
                long monitorDirId;
                if (monitorDir is null)
                {
                    monitorDirId = await db.Insertable(new SysMenu
                    {
                        ParentId = 0,
                        Name = "系统监控",
                        Type = 1,
                        Path = "/monitor",
                        Component = null,
                        PermissionCode = null,
                        Icon = "MonitorOutlined",
                        Sort = 4,
                        Visible = true,
                        KeepAlive = false,
                        IsExternal = false,
                        Status = 1,
                        CreateBy = "system",
                        CreateTime = now
                    }).ExecuteReturnBigIdentityAsync();
                    monitorMenuIds.Add(monitorDirId);
                }
                else
                {
                    monitorDirId = monitorDir.Id;
                }

                var onlineMenuId = await db.Insertable(new SysMenu
                {
                    ParentId = monitorDirId,
                    Name = "在线用户",
                    Type = 2,
                    Path = "/monitor/online",
                    Component = "monitor/online/index",
                    PermissionCode = PermissionCodes.Online.List,
                    Icon = "WifiOutlined",
                    Sort = 1,
                    Visible = true,
                    KeepAlive = true,
                    IsExternal = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                monitorMenuIds.Add(onlineMenuId);
                monitorMenuIds.Add(await AddButtonAsync(onlineMenuId, "强制下线", PermissionCodes.Online.ForceLogout, 1));
                await BindSuperRoleAsync(monitorMenuIds);
            }

            // V3：同步内置版本配置
            var versionConfig = await db.Queryable<SysConfig>()
                .Where(x => x.ConfigKey == "system.version" && !x.IsDeleted)
                .FirstAsync();
            if (versionConfig is not null && versionConfig.ConfigValue != "3.0.0")
            {
                versionConfig.ConfigValue = "3.0.0";
                versionConfig.UpdateBy = "system";
                versionConfig.UpdateTime = now;
                await db.Updateable(versionConfig).ExecuteCommandAsync();
            }

            await db.Ado.CommitTranAsync();
        }
        catch
        {
            await db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>
    /// V2 幂等增量种子：补齐内置职位（admin 系统管理员、staff 普通员工）并把默认管理员关联到系统管理员职位；
    /// 按列表权限码判重新增“职位管理”“文件管理”“代码生成”菜单及其按钮，为“用户管理”补充导出/导入按钮，
    /// 为“系统配置”补充分布式 ID 生成与远程请求测试按钮，新增菜单/按钮均授权超管；本版本不更新 system.version。
    /// 整体事务执行，失败回滚并抛出异常。
    /// </summary>
    private static async Task EnsureV2SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
            // 逐条检查超级管理员角色与菜单的关联，避免重复授权。
            async Task BindSuperRoleAsync(IEnumerable<long> menuIds)
            {
                var superRole = await db.Queryable<SysRole>()
                    .Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted)
                    .FirstAsync();
                if (superRole is null)
                {
                    return;
                }

                foreach (var menuId in menuIds)
                {
                    var linked = await db.Queryable<SysRoleMenu>()
                        .AnyAsync(x => x.RoleId == superRole.Id && x.MenuId == menuId);
                    if (!linked)
                    {
                        await db.Insertable(new SysRoleMenu
                        {
                            RoleId = superRole.Id,
                            MenuId = menuId,
                            CreateTime = now
                        }).ExecuteCommandAsync();
                    }
                }
            }

            // 创建隐藏按钮菜单（Type=3），调用方负责在外层按权限码判重。
            async Task<long> AddButtonAsync(long parentId, string name, string permissionCode, int sort)
            {
                return await db.Insertable(new SysMenu
                {
                    ParentId = parentId,
                    Name = name,
                    Type = 3,
                    PermissionCode = permissionCode,
                    Sort = sort,
                    Visible = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
            }

            // 确保内置职位存在：优先复用已有 admin 职位，不存在（FirstAsync 返回默认 0）时再创建。
            var adminPositionId = await db.Queryable<SysPosition>()
                .Where(x => x.Code == "admin")
                .Select(x => x.Id)
                .FirstAsync();

            if (adminPositionId == 0)
            {
                adminPositionId = await db.Insertable(new SysPosition
                {
                    Name = "系统管理员",
                    Code = "admin",
                    Sort = 1,
                    Status = 1,
                    Remark = "系统初始化职位",
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
            }

            if (!await db.Queryable<SysPosition>().AnyAsync(x => x.Code == "staff"))
            {
                await db.Insertable(new SysPosition
                {
                    Name = "普通员工",
                    Code = "staff",
                    Sort = 2,
                    Status = 1,
                    Remark = "系统初始化职位",
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteCommandAsync();
            }

            var adminUser = await db.Queryable<SysUser>()
                .Where(x => x.Account == DefaultAdminAccount && !x.IsDeleted)
                .FirstAsync();

            // 将默认管理员关联到“系统管理员”职位，已存在关联则跳过，避免重复插入用户职位关系。
            if (adminUser is not null && !await db.Queryable<SysUserPosition>()
                    .AnyAsync(x => x.UserId == adminUser.Id && x.PositionId == adminPositionId))
            {
                await db.Insertable(new SysUserPosition
                {
                    UserId = adminUser.Id,
                    PositionId = adminPositionId,
                    CreateTime = now
                }).ExecuteCommandAsync();
            }

            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Position.List && !x.IsDeleted))
            {
                var systemDir = await db.Queryable<SysMenu>()
                    .Where(x => x.ParentId == 0 && x.Name == "系统管理" && x.Type == 1 && !x.IsDeleted)
                    .FirstAsync();
                var parentId = systemDir?.Id ?? 0;
                var newMenuIds = new List<long>();

                var positionMenuId = await db.Insertable(new SysMenu
                {
                    ParentId = parentId,
                    Name = "职位管理",
                    Type = 2,
                    Path = "/system/position",
                    Component = "system/position/index",
                    PermissionCode = PermissionCodes.Position.List,
                    Icon = "IdcardOutlined",
                    Sort = 5,
                    Visible = true,
                    KeepAlive = true,
                    IsExternal = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                newMenuIds.Add(positionMenuId);

                async Task AddButton(string name, string permissionCode, int sort)
                {
                    var id = await db.Insertable(new SysMenu
                    {
                        ParentId = positionMenuId,
                        Name = name,
                        Type = 3,
                        PermissionCode = permissionCode,
                        Sort = sort,
                        Visible = false,
                        Status = 1,
                        CreateBy = "system",
                        CreateTime = now
                    }).ExecuteReturnBigIdentityAsync();
                    newMenuIds.Add(id);
                }

                await AddButton("新增职位", PermissionCodes.Position.Create, 1);
                await AddButton("编辑职位", PermissionCodes.Position.Update, 2);
                await AddButton("删除职位", PermissionCodes.Position.Delete, 3);

                var superRole = await db.Queryable<SysRole>()
                    .Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted)
                    .FirstAsync();
                if (superRole is not null)
                {
                    var links = newMenuIds.Select(menuId => new SysRoleMenu
                    {
                        RoleId = superRole.Id,
                        MenuId = menuId,
                        CreateTime = now
                    }).ToList();
                    await db.Insertable(links).ExecuteCommandAsync();
                }
            }

            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.File.List && !x.IsDeleted))
            {
                var systemDir = await db.Queryable<SysMenu>()
                    .Where(x => x.ParentId == 0 && x.Name == "系统管理" && x.Type == 1 && !x.IsDeleted)
                    .FirstAsync();
                var parentId = systemDir?.Id ?? 0;
                var newMenuIds = new List<long>();

                var fileMenuId = await db.Insertable(new SysMenu
                {
                    ParentId = parentId,
                    Name = "文件管理",
                    Type = 2,
                    Path = "/system/file",
                    Component = "system/file/index",
                    PermissionCode = PermissionCodes.File.List,
                    Icon = "FolderOutlined",
                    Sort = 7,
                    Visible = true,
                    KeepAlive = true,
                    IsExternal = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                newMenuIds.Add(fileMenuId);

                var uploadButtonId = await db.Insertable(new SysMenu
                {
                    ParentId = fileMenuId,
                    Name = "上传文件",
                    Type = 3,
                    PermissionCode = PermissionCodes.File.Upload,
                    Sort = 1,
                    Visible = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                newMenuIds.Add(uploadButtonId);

                var deleteButtonId = await db.Insertable(new SysMenu
                {
                    ParentId = fileMenuId,
                    Name = "删除文件",
                    Type = 3,
                    PermissionCode = PermissionCodes.File.Delete,
                    Sort = 2,
                    Visible = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                newMenuIds.Add(deleteButtonId);

                var superRole = await db.Queryable<SysRole>()
                    .Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted)
                    .FirstAsync();
                if (superRole is not null)
                {
                    var links = newMenuIds.Select(menuId => new SysRoleMenu
                    {
                        RoleId = superRole.Id,
                        MenuId = menuId,
                        CreateTime = now
                    }).ToList();
                    await db.Insertable(links).ExecuteCommandAsync();
                }
            }

            // V2：用户导入导出按钮
            var userMenu = await db.Queryable<SysMenu>()
                .Where(x => x.PermissionCode == PermissionCodes.User.List && !x.IsDeleted)
                .FirstAsync();
            if (userMenu is not null)
            {
                var newButtonIds = new List<long>();
                if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.User.Export && !x.IsDeleted))
                {
                    newButtonIds.Add(await AddButtonAsync(userMenu.Id, "导出用户", PermissionCodes.User.Export, 6));
                }

                if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.User.Import && !x.IsDeleted))
                {
                    newButtonIds.Add(await AddButtonAsync(userMenu.Id, "导入用户", PermissionCodes.User.Import, 7));
                }

                if (newButtonIds.Count > 0)
                {
                    await BindSuperRoleAsync(newButtonIds);
                }
            }

            // V2：代码生成器菜单与按钮
            if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.CodeGen.List && !x.IsDeleted))
            {
                var systemDir = await db.Queryable<SysMenu>()
                    .Where(x => x.ParentId == 0 && x.Name == "系统管理" && x.Type == 1 && !x.IsDeleted)
                    .FirstAsync();
                var codegenMenuId = await db.Insertable(new SysMenu
                {
                    ParentId = systemDir?.Id ?? 0,
                    Name = "代码生成",
                    Type = 2,
                    Path = "/system/codegen",
                    Component = "system/codegen/index",
                    PermissionCode = PermissionCodes.CodeGen.List,
                    Icon = "CodeOutlined",
                    Sort = 8,
                    Visible = true,
                    KeepAlive = true,
                    IsExternal = false,
                    Status = 1,
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteReturnBigIdentityAsync();
                var newMenuIds = new List<long> { codegenMenuId };
                newMenuIds.Add(await AddButtonAsync(codegenMenuId, "生成代码", PermissionCodes.CodeGen.Generate, 1));
                await BindSuperRoleAsync(newMenuIds);
            }

            // V2：平台工具按钮（雪花 ID、HttpClient 远程请求）
            var configMenu = await db.Queryable<SysMenu>()
                .Where(x => x.PermissionCode == PermissionCodes.Config.List && !x.IsDeleted)
                .FirstAsync();
            if (configMenu is not null)
            {
                var newButtonIds = new List<long>();
                if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Platform.Id && !x.IsDeleted))
                {
                    newButtonIds.Add(await AddButtonAsync(configMenu.Id, "生成分布式ID", PermissionCodes.Platform.Id, 4));
                }

                if (!await db.Queryable<SysMenu>().AnyAsync(x => x.PermissionCode == PermissionCodes.Platform.RemoteHttp && !x.IsDeleted))
                {
                    newButtonIds.Add(await AddButtonAsync(configMenu.Id, "远程请求测试", PermissionCodes.Platform.RemoteHttp, 5));
                }

                if (newButtonIds.Count > 0)
                {
                    await BindSuperRoleAsync(newButtonIds);
                }
            }

            await db.Ado.CommitTranAsync();
        }
        catch
        {
            await db.Ado.RollbackTranAsync();
            throw;
        }
    }

    /// <summary>
    /// 首次建库时写入的基础种子数据：创建根机构“总公司”与内置超级管理员角色（RoleCodes.SuperAdmin）；
    /// 构建基础菜单树（首页、系统管理及其用户/角色/菜单/机构/字典/配置子菜单与按钮、日志管理及其登录/操作日志子菜单、
    /// 关于项目）并记录所有菜单 ID 一次性授权给超管角色；创建默认管理员账号（密码经 IPasswordHasher 哈希保存）、
    /// 关联超管角色；写入用户状态/性别/菜单类型/数据范围四类字典及系统名称、系统版本 1.0.0、登录验证码开关三项系统配置。
    /// 仅在空库初始化时由调用方包裹在事务中执行；passwordHasher 为 null 或写库失败时异常向上抛出并由外层回滚。
    /// </summary>
    private static async Task SeedAsync(ISqlSugarClient db, IPasswordHasher passwordHasher, string? adminPassword = null, bool isSuperAdmin = true)
    {
        var now = DateTime.Now;
        var allMenuIds = new List<long>();
        // 默认租户沿用公开约定初始密码与平台超级管理员标记；独立库租户传入专属初始密码且不标记平台超管。
        var seedAdminPassword = string.IsNullOrWhiteSpace(adminPassword) ? DefaultAdminPassword : adminPassword;

        // 根机构作为普通管理员与后续业务数据的默认组织归属；平台超级管理员不绑定具体机构。
        var rootOrgId = await db.Insertable(new SysOrg
        {
            ParentId = 0,
            Name = "总公司",
            Code = "HQ",
            Sort = 1,
            Leader = "管理员",
            Status = 1,
            Remark = "系统初始化机构",
            CreateBy = "system",
            CreateTime = now
        }).ExecuteReturnBigIdentityAsync();

        var superRoleId = await db.Insertable(new SysRole
        {
            Code = RoleCodes.SuperAdmin,
            Name = "超级管理员",
            OrgId = rootOrgId,
            Sort = 1,
            Status = 1,
            DataScope = 1,
            Remark = "内置超级管理员角色，不可删除",
            CreateBy = "system",
            CreateTime = now
        }).ExecuteReturnBigIdentityAsync();

        // 统一创建基础菜单/按钮并收集 ID，便于最后一次性生成超管角色的菜单授权关系。
        async Task<long> AddMenu(
            string name,
            long parentId,
            int type,
            string? path,
            string? component,
            string? permissionCode,
            string? icon,
            int sort,
            bool visible = true,
            bool keepAlive = false,
            bool isExternal = false,
            string? remark = null)
        {
            var id = await db.Insertable(new SysMenu
            {
                ParentId = parentId,
                Name = name,
                Type = type,
                Path = path,
                Component = component,
                PermissionCode = permissionCode,
                Icon = icon,
                Sort = sort,
                Visible = visible,
                KeepAlive = keepAlive,
                IsExternal = isExternal,
                Status = 1,
                Remark = remark,
                CreateBy = "system",
                CreateTime = now
            }).ExecuteReturnBigIdentityAsync();

            allMenuIds.Add(id);
            return id;
        }

        await AddMenu("首页", 0, 2, "/dashboard", "dashboard/index", PermissionCodes.DashboardView, "DashboardOutlined", 1, keepAlive: true);

        var systemId = await AddMenu("系统管理", 0, 1, "/system", null, null, "SettingOutlined", 2);

        var userMenuId = await AddMenu("用户管理", systemId, 2, "/system/user", "system/user/index", PermissionCodes.User.List, "UserOutlined", 1, keepAlive: true);
        await AddMenu("新增用户", userMenuId, 3, null, null, PermissionCodes.User.Create, null, 1, visible: false);
        await AddMenu("编辑用户", userMenuId, 3, null, null, PermissionCodes.User.Update, null, 2, visible: false);
        await AddMenu("删除用户", userMenuId, 3, null, null, PermissionCodes.User.Delete, null, 3, visible: false);
        await AddMenu("重置密码", userMenuId, 3, null, null, PermissionCodes.User.ResetPassword, null, 4, visible: false);
        await AddMenu("分配角色", userMenuId, 3, null, null, PermissionCodes.User.AssignRole, null, 5, visible: false);

        var roleMenuId = await AddMenu("角色管理", systemId, 2, "/system/role", "system/role/index", PermissionCodes.Role.List, "TeamOutlined", 2, keepAlive: true);
        await AddMenu("新增角色", roleMenuId, 3, null, null, PermissionCodes.Role.Create, null, 1, visible: false);
        await AddMenu("编辑角色", roleMenuId, 3, null, null, PermissionCodes.Role.Update, null, 2, visible: false);
        await AddMenu("删除角色", roleMenuId, 3, null, null, PermissionCodes.Role.Delete, null, 3, visible: false);
        await AddMenu("分配菜单", roleMenuId, 3, null, null, PermissionCodes.Role.AssignMenu, null, 4, visible: false);

        var menuMenuId = await AddMenu("菜单管理", systemId, 2, "/system/menu", "system/menu/index", PermissionCodes.Menu.List, "MenuOutlined", 3, keepAlive: true);
        await AddMenu("新增菜单", menuMenuId, 3, null, null, PermissionCodes.Menu.Create, null, 1, visible: false);
        await AddMenu("编辑菜单", menuMenuId, 3, null, null, PermissionCodes.Menu.Update, null, 2, visible: false);
        await AddMenu("删除菜单", menuMenuId, 3, null, null, PermissionCodes.Menu.Delete, null, 3, visible: false);

        var orgMenuId = await AddMenu("机构管理", systemId, 2, "/system/org", "system/org/index", PermissionCodes.Org.List, "ApartmentOutlined", 4, keepAlive: true);
        await AddMenu("新增机构", orgMenuId, 3, null, null, PermissionCodes.Org.Create, null, 1, visible: false);
        await AddMenu("编辑机构", orgMenuId, 3, null, null, PermissionCodes.Org.Update, null, 2, visible: false);
        await AddMenu("删除机构", orgMenuId, 3, null, null, PermissionCodes.Org.Delete, null, 3, visible: false);

        var dictMenuId = await AddMenu("字典管理", systemId, 2, "/system/dict", "system/dict/index", PermissionCodes.Dict.List, "BookOutlined", 5, keepAlive: true);
        await AddMenu("新增字典", dictMenuId, 3, null, null, PermissionCodes.Dict.Create, null, 1, visible: false);
        await AddMenu("编辑字典", dictMenuId, 3, null, null, PermissionCodes.Dict.Update, null, 2, visible: false);
        await AddMenu("删除字典", dictMenuId, 3, null, null, PermissionCodes.Dict.Delete, null, 3, visible: false);

        var configMenuId = await AddMenu("系统配置", systemId, 2, "/system/config", "system/config/index", PermissionCodes.Config.List, "ToolOutlined", 6, keepAlive: true);
        await AddMenu("新增配置", configMenuId, 3, null, null, PermissionCodes.Config.Create, null, 1, visible: false);
        await AddMenu("编辑配置", configMenuId, 3, null, null, PermissionCodes.Config.Update, null, 2, visible: false);
        await AddMenu("删除配置", configMenuId, 3, null, null, PermissionCodes.Config.Delete, null, 3, visible: false);

        var logDirectoryId = await AddMenu("日志管理", 0, 1, "/log", null, null, "FileTextOutlined", 3);
        var loginLogMenuId = await AddMenu("登录日志", logDirectoryId, 2, "/log/login", "system/log/login", PermissionCodes.Log.Login, "LoginOutlined", 1, keepAlive: true);
        await AddMenu("清空登录日志", loginLogMenuId, 3, null, null, PermissionCodes.Log.Clear, null, 1, visible: false);
        var operationLogMenuId = await AddMenu("操作日志", logDirectoryId, 2, "/log/operation", "system/log/operation", PermissionCodes.Log.Operation, "AuditOutlined", 2, keepAlive: true);
        await AddMenu("清空操作日志", operationLogMenuId, 3, null, null, PermissionCodes.Log.Clear, null, 1, visible: false);

        await AddMenu("关于项目", 0, 2, "/about", "about/index", null, "InfoCircleOutlined", 4, keepAlive: true);

        // 默认密码只保存 PBKDF2 哈希，不写入明文；种子用户备注提示部署后尽快修改初始密码。
        var adminId = await db.Insertable(new SysUser
        {
            Account = DefaultAdminAccount,
            PasswordHash = passwordHasher.Hash(seedAdminPassword),
            PasswordChangedTime = now,
            Name = "超级管理员",
            Gender = 0,
            Status = 1,
            OrgId = isSuperAdmin ? null : rootOrgId,
            IsSuperAdmin = isSuperAdmin,
            Remark = "系统初始化管理员，请尽快修改默认密码",
            CreateBy = "system",
            CreateTime = now
        }).ExecuteReturnBigIdentityAsync();

        await db.Insertable(new SysUserRole
        {
            UserId = adminId,
            RoleId = superRoleId,
            CreateTime = now
        }).ExecuteCommandAsync();

        // 将基础种子阶段创建的全部菜单/按钮一次性授权给超级管理员角色，确保初始管理员拥有完整菜单权限。
        var roleMenus = allMenuIds.Select(menuId => new SysRoleMenu
        {
            RoleId = superRoleId,
            MenuId = menuId,
            CreateTime = now
        }).ToList();
        await db.Insertable(roleMenus).ExecuteCommandAsync();

        // 创建字典类型及其明细项：Sort 按传入顺序递增，首项设为默认值（IsDefault）。
        async Task AddDictAsync(string code, string name, (string Label, string Value)[] items)
        {
            await db.Insertable(new SysDictType
            {
                Name = name,
                Code = code,
                Status = 1,
                Remark = "系统初始化字典",
                CreateBy = "system",
                CreateTime = now
            }).ExecuteReturnBigIdentityAsync();

            var dataList = items.Select((item, index) => new SysDictData
            {
                TypeCode = code,
                Label = item.Label,
                Value = item.Value,
                Sort = index + 1,
                Status = 1,
                IsDefault = index == 0,
                CreateBy = "system",
                CreateTime = now
            }).ToList();

            await db.Insertable(dataList).ExecuteCommandAsync();
        }

        await AddDictAsync("user_status", "用户状态", [("启用", "1"), ("禁用", "0")]);
        await AddDictAsync("gender", "性别", [("未知", "0"), ("男", "1"), ("女", "2")]);
        await AddDictAsync("menu_type", "菜单类型", [("目录", "1"), ("菜单", "2"), ("按钮", "3")]);
        await AddDictAsync("data_scope", "数据范围", [("全部数据", "1"), ("本机构及下级", "2"), ("本机构", "3"), ("仅本人", "4"), ("自定义", "5")]);

        var configs = new List<SysConfig>
        {
            // 系统名称、页面水印开关与水印文本已合并至每租户唯一的品牌配置表 sys_tenant_brand（V035）。
            new() { Name = "系统版本", ConfigKey = "system.version", ConfigValue = "1.0.0", GroupName = "system", IsBuiltIn = true, Remark = "当前系统版本", CreateBy = "system", CreateTime = now },
            new() { Name = "登录验证码开关", ConfigKey = "system.login.captcha.enabled", ConfigValue = "false", GroupName = "security", IsBuiltIn = true, Remark = "V2 启用验证码后生效", CreateBy = "system", CreateTime = now }
        };
        await db.Insertable(configs).ExecuteCommandAsync();
    }
}
