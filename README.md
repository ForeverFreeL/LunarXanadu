# LunarXanadu

一个自研、轻量、许可证可控的通用权限开发框架，功能规划对标 Admin.NET，采用分阶段迭代方式开发。

## 技术栈

- 后端：.NET 10 + ASP.NET Core + SqlSugar
- 数据库：默认 SQLite（零配置），架构支持切换 MySQL / PostgreSQL / SQL Server
- 前端：Vue 3 + Ant Design Vue + Vite + JavaScript
- 认证：JWT Access Token + Refresh Token
- 授权：RBAC（用户、角色、菜单、按钮权限）
- 明确不使用：Furion、SixLabors.ImageSharp 等存在额外授权注意事项的依赖

## 目录结构

```text
D:\LunarXanadu
├─ docs\                       全量对标文档与开发规范
├─ src\backend\                .NET 10 后端
│  ├─ LunarXanadu.Core\            实体、DTO、公共模型、抽象接口
│  ├─ LunarXanadu.Application\     业务服务
│  ├─ LunarXanadu.Infrastructure\  SqlSugar、JWT、密码哈希、种子数据
│  └─ LunarXanadu.Api\             Web API、控制器、过滤器、中间件
├─ src\LunarXanadu.Frontend\               Vue 3 管理端
└─ scripts\                    验证脚本
```

## 快速开始

### 1. 启动后端

```powershell
cd D:\LunarXanadu\src\backend\LunarXanadu.Api
dotnet run
```

- 默认监听：`http://localhost:5080`
- 首次启动会自动创建 SQLite 数据库并初始化种子数据
- 默认数据库文件：`src\backend\LunarXanadu.Api\Data\lunarxanadu.db`
- OpenAPI 文档：`http://localhost:5080/scalar/v1`
- 健康检查：`http://localhost:5080/health`

默认管理员：

```text
账号：admin
密码：Admin@123456
```

> 生产环境必须修改默认密码、JWT 密钥和 CORS 配置。

### 2. 启动前端

需要 Node.js（建议 22.12+ / 24 LTS）。

```powershell
cd D:\LunarXanadu\src\LunarXanadu.Frontend
npm install
npm run dev
```

- 默认地址：`http://localhost:5173`
- 开发代理：`/api` -> `http://localhost:5080`
- 构建验证：`npm run build`

## 第一版已实现功能

- 登录、刷新 Token、退出登录、个人资料
- JWT 认证 + 后端按钮权限校验
- 动态菜单路由
- 用户管理（分页、新增、编辑、删除、重置密码、分配角色、启停用）
- 角色管理（新增、编辑、删除、分配菜单权限）
- 菜单管理（目录、菜单、按钮三级类型，树形结构）
- 机构管理（树形结构）
- 字典管理（字典类型、字典数据）
- 系统配置
- 登录日志、操作日志
- 首页统计
- 统一响应、全局异常、参数校验、TraceId
- SQLite 自动建库建表和种子数据

## 文档

- [00-项目总览与范围](docs/00-项目总览与范围.md)
- [01-Admin.NET全量功能对标清单](docs/01-Admin.NET全量功能对标清单.md)
- [02-总体架构与技术选型](docs/02-总体架构与技术选型.md)
- [03-数据库设计](docs/03-数据库设计.md)
- [04-权限与多租户设计](docs/04-权限与多租户设计.md)
- [05-后端开发规范](docs/05-后端开发规范.md)
- [06-前端开发规范](docs/06-前端开发规范.md)
- [07-API与模块清单](docs/07-API与模块清单.md)
- [08-分阶段开发计划](docs/08-分阶段开发计划.md)
- [09-安全与许可证合规](docs/09-安全与许可证合规.md)
- [10-测试与验收清单](docs/10-测试与验收清单.md)

## 许可证

本项目自研代码采用 MIT License。第三方依赖均选择 MIT / Apache-2.0 / BSD / ISC 等宽松许可证，详见 `docs/09-安全与许可证合规.md`。

## 验证状态

- 后端 Debug/Release 构建：0 error，0 warning
- 后端 NuGet 漏洞检查：无已知漏洞
- 前端 `npm run build`：通过
- `scripts/smoke-test.ps1`：39 项接口冒烟测试全部通过
- 浏览器验证：登录、9 个页面、用户新增弹窗、角色分配菜单弹窗均正常

> 前端开发服务器首次启动会因 Ant Design Vue 表格的 ResizeObserver 产生一条无害日志，不影响功能；浏览器控制台无应用错误。
