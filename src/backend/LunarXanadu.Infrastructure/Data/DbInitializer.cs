// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Infrastructure/Data/DbInitializer.cs（基础设施：数据库、缓存、迁移、安全实现）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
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
/// DbInitializer：应用服务/处理器（src/backend/LunarXanadu.Infrastructure/Data/DbInitializer.cs）
/// </summary>
public static class DbInitializer
{
    /// <summary>
    /// DefaultAdminAccount 字段：Default 管理员账号
    /// </summary>
    public const string DefaultAdminAccount = "admin";
    /// <summary>
    /// DefaultAdminPassword 字段：Default 管理员密码
    /// </summary>
    public const string DefaultAdminPassword = "Admin@123456";

    /// <summary>
    /// 初始化（DbInitializer.InitializeAsync）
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
            db.CodeFirst.InitTables<SysUser>();
            db.CodeFirst.InitTables<SysRole>();
            db.CodeFirst.InitTables<SysMenu>();
            db.CodeFirst.InitTables<SysOrg>();
            db.CodeFirst.InitTables<SysPosition>();
            db.CodeFirst.InitTables<SysUserPosition>();
            db.CodeFirst.InitTables<SysUserRole>();
            db.CodeFirst.InitTables<SysRoleMenu>();
            db.CodeFirst.InitTables<SysRoleDataScopeOrg>();
            db.CodeFirst.InitTables<SysFile>();
            db.CodeFirst.InitTables<SysDictType>();
            db.CodeFirst.InitTables<SysDictData>();
            db.CodeFirst.InitTables<SysConfig>();
            db.CodeFirst.InitTables<SysRefreshToken>();
            db.CodeFirst.InitTables<SysLoginLog>();
            db.CodeFirst.InitTables<SysOperationLog>();
            db.CodeFirst.InitTables<SysCodegenHistory>();
            db.CodeFirst.InitTables<SysNotice>();
            db.CodeFirst.InitTables<SysMessage>();
            db.CodeFirst.InitTables<SysOnlineSession>();
            db.CodeFirst.InitTables<SysJob>();
            db.CodeFirst.InitTables<SysJobLog>();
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
            db.CodeFirst.InitTables<SysFormDef>();
            db.CodeFirst.InitTables<SysFormData>();
            db.CodeFirst.InitTables<SysPayOrder>();
            db.CodeFirst.InitTables<SysPrintTemplate>();
            db.CodeFirst.InitTables<SysApiKey>();
            db.CodeFirst.InitTables<SysPluginMarket>();
            db.CodeFirst.InitTables<SysPluginVersion>();
            db.CodeFirst.InitTables<SysDbView>();
        }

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
    }

    /// <summary>
    /// 确保 V14 种子（DbInitializer.EnsureV14SeedAsync）
    /// </summary>
    private static async Task EnsureV14SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
            var superRole = await db.Queryable<SysRole>().Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted).FirstAsync();
            var systemDir = await db.Queryable<SysMenu>().Where(x => x.ParentId == 0 && x.Name == "系统管理" && x.Type == 1 && !x.IsDeleted).FirstAsync();

            async Task BindAsync(long menuId)
            {
                if (superRole is null) return;
                if (await db.Queryable<SysRoleMenu>().AnyAsync(x => x.RoleId == superRole.Id && x.MenuId == menuId)) return;
                await db.Insertable(new SysRoleMenu { RoleId = superRole.Id, MenuId = menuId, CreateTime = now }).ExecuteCommandAsync();
            }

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

    /// <summary>初始化独立库租户的数据库：执行完整迁移、基础种子与各版本幂等菜单/权限种子。</summary>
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
        TenantContext.Set(tenantId);
        try
        {
            await DatabaseMigrationRunner.RunAsync(db, logger);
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
        }
        finally
        {
            db.Dispose();
            TenantContext.Set(previousTenant);
        }
    }

    /// <summary>
    /// 确保 V13 种子（DbInitializer.EnsureV13SeedAsync）
    /// </summary>
    private static async Task EnsureV13SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
            var superRole = await db.Queryable<SysRole>().Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted).FirstAsync();
            var systemDir = await db.Queryable<SysMenu>().Where(x => x.ParentId == 0 && x.Name == "系统管理" && x.Type == 1 && !x.IsDeleted).FirstAsync();

            async Task BindAsync(long menuId)
            {
                if (superRole is null) return;
                if (await db.Queryable<SysRoleMenu>().AnyAsync(x => x.RoleId == superRole.Id && x.MenuId == menuId)) return;
                await db.Insertable(new SysRoleMenu { RoleId = superRole.Id, MenuId = menuId, CreateTime = now }).ExecuteCommandAsync();
            }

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
    /// 确保 V12 种子（DbInitializer.EnsureV12SeedAsync）
    /// </summary>
    private static async Task EnsureV12SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
            var superRole = await db.Queryable<SysRole>().Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted).FirstAsync();
            var systemDir = await db.Queryable<SysMenu>().Where(x => x.ParentId == 0 && x.Name == "系统管理" && x.Type == 1 && !x.IsDeleted).FirstAsync();

            async Task BindMenuAsync(long menuId)
            {
                if (superRole is null) return;
                if (await db.Queryable<SysRoleMenu>().AnyAsync(x => x.RoleId == superRole.Id && x.MenuId == menuId)) return;
                await db.Insertable(new SysRoleMenu { RoleId = superRole.Id, MenuId = menuId, CreateTime = now }).ExecuteCommandAsync();
            }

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
    /// 确保 V11 种子（DbInitializer.EnsureV11SeedAsync）
    /// </summary>
    private static async Task EnsureV11SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
            var superRole = await db.Queryable<SysRole>().Where(x => x.Code == RoleCodes.SuperAdmin && !x.IsDeleted).FirstAsync();
            var systemDir = await db.Queryable<SysMenu>().Where(x => x.ParentId == 0 && x.Name == "系统管理" && x.Type == 1 && !x.IsDeleted).FirstAsync();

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
    /// 确保 V10 种子（DbInitializer.EnsureV10SeedAsync）
    /// </summary>
    private static async Task EnsureV10SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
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
    /// 确保 V9 种子（DbInitializer.EnsureV9SeedAsync）
    /// </summary>
    private static async Task EnsureV9SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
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
    /// 确保 V8 种子（DbInitializer.EnsureV8SeedAsync）
    /// </summary>
    private static async Task EnsureV8SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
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
    /// 确保 V7 种子（DbInitializer.EnsureV7SeedAsync）
    /// </summary>
    private static async Task EnsureV7SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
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
    /// 确保 V6 种子（DbInitializer.EnsureV6SeedAsync）
    /// </summary>
    private static async Task EnsureV6SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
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

            // 内置私有/回环 IP 段，便于本地联调
            if (!await db.Queryable<SysIpLocation>().AnyAsync(x => !x.IsDeleted))
            {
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
    /// 确保 V5 种子（DbInitializer.EnsureV5SeedAsync）
    /// </summary>
    private static async Task EnsureV5SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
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

            // 水印配置
            if (!await db.Queryable<SysConfig>().AnyAsync(x => x.ConfigKey == "system.watermark.enabled" && !x.IsDeleted))
            {
                await db.Insertable(new SysConfig
                {
                    Name = "页面水印开关",
                    ConfigKey = "system.watermark.enabled",
                    ConfigValue = "false",
                    GroupName = "system",
                    IsBuiltIn = true,
                    Remark = "true 开启页面水印，false 关闭",
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteCommandAsync();
            }

            if (!await db.Queryable<SysConfig>().AnyAsync(x => x.ConfigKey == "system.watermark.text" && !x.IsDeleted))
            {
                await db.Insertable(new SysConfig
                {
                    Name = "页面水印文本",
                    ConfigKey = "system.watermark.text",
                    ConfigValue = "LunarXanadu",
                    GroupName = "system",
                    IsBuiltIn = true,
                    Remark = "页面水印附加文本，实际文本会拼接当前用户姓名",
                    CreateBy = "system",
                    CreateTime = now
                }).ExecuteCommandAsync();
            }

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
    /// 确保 V4 种子（DbInitializer.EnsureV4SeedAsync）
    /// </summary>
    private static async Task EnsureV4SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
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
    /// 确保 V3 种子（DbInitializer.EnsureV3SeedAsync）
    /// </summary>
    private static async Task EnsureV3SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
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

            // V3：系统监控目录与在线用户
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
    /// 确保 V2 种子（DbInitializer.EnsureV2SeedAsync）
    /// </summary>
    private static async Task EnsureV2SeedAsync(ISqlSugarClient db)
    {
        var now = DateTime.Now;
        await db.Ado.BeginTranAsync();
        try
        {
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
    /// 种子（DbInitializer.SeedAsync）
    /// </summary>
    private static async Task SeedAsync(ISqlSugarClient db, IPasswordHasher passwordHasher)
    {
        var now = DateTime.Now;
        var allMenuIds = new List<long>();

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
            Sort = 1,
            Status = 1,
            DataScope = 1,
            Remark = "内置超级管理员角色，不可删除",
            CreateBy = "system",
            CreateTime = now
        }).ExecuteReturnBigIdentityAsync();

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

        var adminId = await db.Insertable(new SysUser
        {
            Account = DefaultAdminAccount,
            PasswordHash = passwordHasher.Hash(DefaultAdminPassword),
            PasswordChangedTime = now,
            Name = "超级管理员",
            Gender = 0,
            Status = 1,
            OrgId = rootOrgId,
            IsSuperAdmin = true,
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

        var roleMenus = allMenuIds.Select(menuId => new SysRoleMenu
        {
            RoleId = superRoleId,
            MenuId = menuId,
            CreateTime = now
        }).ToList();
        await db.Insertable(roleMenus).ExecuteCommandAsync();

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
            new() { Name = "系统名称", ConfigKey = "system.name", ConfigValue = "LunarXanadu", GroupName = "system", IsBuiltIn = true, Remark = "系统展示名称", CreateBy = "system", CreateTime = now },
            new() { Name = "系统版本", ConfigKey = "system.version", ConfigValue = "1.0.0", GroupName = "system", IsBuiltIn = true, Remark = "当前系统版本", CreateBy = "system", CreateTime = now },
            new() { Name = "登录验证码开关", ConfigKey = "system.login.captcha.enabled", ConfigValue = "false", GroupName = "security", IsBuiltIn = true, Remark = "V2 启用验证码后生效", CreateBy = "system", CreateTime = now }
        };
        await db.Insertable(configs).ExecuteCommandAsync();
    }
}
