// 系统集成模块 - 企业通讯录接口（路由前缀 api/system/contacts）
// 对接钉钉与企业微信通讯录：查询渠道启用与凭据配置状态、按渠道实时拉取远端部门与用户、
// 将远端组织与用户增量同步到本地 SysOrg/SysUser，并返回同步统计结果；同步操作写入“企业通讯录”操作日志。
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using LunarXanadu.Api.Filters;
using LunarXanadu.Application.Services;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Api.Controllers;

/// <summary>
/// 企业通讯录集成控制器，挂载路由 api/system/contacts。
/// 负责钉钉和企业微信通讯录渠道的状态探测、远端通讯录拉取以及本地组织/用户同步：
/// 以渠道前缀（钉钉 dd_、企业微信 wc_）映射本地部门编码与用户账号，实现部门父子关系、用户基础资料和归属部门的增量维护。
/// </summary>
[ApiController]
[Route("api/system/contacts")]
[Authorize]
public class ContactsController : ControllerBase
{
    /// <summary>
    /// 企业通讯录应用服务，封装钉钉/企业微信 access_token 获取、部门与用户分页拉取，以及本地 SysOrg/SysUser 的增量同步逻辑。
    /// </summary>
    private readonly ContactsService _contactsService;

    /// <summary>
    /// 当前登录用户上下文，为通讯录同步创建或更新的本地组织、用户记录提供操作人账号（CreateBy/UpdateBy）。
    /// </summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 构造函数：注入企业通讯录应用服务与当前登录用户上下文，
    /// 前者负责与钉钉/企业微信通讯录接口交互并落库同步，后者在同步时提供操作人账号用于审计字段。
    /// </summary>
    public ContactsController(ContactsService contactsService, ICurrentUser currentUser)
    {
        _contactsService = contactsService;
        _currentUser = currentUser;
    }

    /// <summary>
    /// 查询企业通讯录渠道状态：返回钉钉与企业微信各自的启用开关（Enabled）以及必要凭据是否配置完整（Configured，
    /// 钉钉需 AppKey/AppSecret，企业微信需 CorpId/Secret），供前端判断哪些渠道可拉取或同步通讯录。
    /// 需要 system:integration:list 权限，不访问外部接口、不修改本地数据。
    /// </summary>
    [HttpGet("status")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public ApiResult<ContactsStatusDto> Status() => ApiResult<ContactsStatusDto>.Ok(_contactsService.GetStatus());

    /// <summary>
    /// 拉取指定渠道的远端通讯录：路径参数 provider 仅支持 dingtalk 或 wecom（大小写不敏感，其他值返回业务异常）；
    /// 实时调用外部通讯录接口获取部门和用户列表（含用户所属部门编号），仅返回数据、不写入本地数据库。
    /// 需要 system:integration:list 权限。
    /// </summary>
    [HttpGet("{provider}")]
    [Permission(PermissionCodes.Extension.IntegrationList)]
    public async Task<ApiResult<ExternalContactsDto>> GetContacts(string provider)
        => ApiResult<ExternalContactsDto>.Ok(await _contactsService.GetContactsAsync(provider));

    /// <summary>
    /// 将指定渠道通讯录同步到本地组织与用户：路径参数 provider 为 dingtalk 或 wecom，服务先拉取远端通讯录，
    /// 再以 dd_/wc_ 前缀匹配本地部门编码和用户账号，增量新建或更新部门名称与父子关系、用户姓名/邮箱/手机号/归属部门，
    /// 以当前登录账号作为操作人；返回渠道标识、部门数、用户数、新增/更新用户数及同步摘要消息。
    /// 需要 system:integration:manage 权限，写入“企业通讯录-同步通讯录”操作日志。
    /// </summary>
    [HttpPost("{provider}/sync")]
    [Permission(PermissionCodes.Extension.IntegrationManage)]
    [OperationLog("企业通讯录", "同步通讯录")]
    public async Task<ApiResult<ContactsSyncResultDto>> Sync(string provider)
        => ApiResult<ContactsSyncResultDto>.Ok(await _contactsService.SyncAsync(provider, _currentUser.Account), "同步成功");
}
