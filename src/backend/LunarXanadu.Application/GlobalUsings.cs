// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/GlobalUsings.cs
// 主要职责：为 Application 层各业务模块统一引入拆分后的 Services 子命名空间，
//           使服务之间的相互调用无需在每个文件重复编写大量 using 指令。
// ------------------------------------------------------------

global using LunarXanadu.Application.Services.Framework.Auth;
global using LunarXanadu.Application.Services.Framework.Common;
global using LunarXanadu.Application.Services.Framework.Dashboard;
global using LunarXanadu.Application.Services.Framework.Identity;
global using LunarXanadu.Application.Services.Framework.Monitor;
global using LunarXanadu.Application.Services.Framework.Security;
global using LunarXanadu.Application.Services.Framework.Support;
global using LunarXanadu.Application.Services.Framework.SystemManagement;
global using LunarXanadu.Application.Services.Modules.Integration;
global using LunarXanadu.Application.Services.Modules.Payment;
global using LunarXanadu.Application.Services.Modules.Platform;
global using LunarXanadu.Application.Services.Modules.Plugin;
global using LunarXanadu.Application.Services.Modules.Print;
global using LunarXanadu.Application.Services.Modules.Tools;
global using LunarXanadu.Application.Services.Modules.Workflow;
