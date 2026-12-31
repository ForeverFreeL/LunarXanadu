// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Application/Services/Framework/SystemManagement/NoticeBizObjectResolver.cs
// 主要职责：实现系统公告（notice）的业务对象解析器：已发布公告允许所有登录用户访问，
//           草稿/已关闭公告仅允许超级管理员或创建人本人访问；返回公告标题、发布状态与创建人快照摘要，
//           使公告能够通过 biz_type/biz_id 挂接附件、消息等关联数据。
// ------------------------------------------------------------
using SqlSugar;
using LunarXanadu.Core.Abstractions;
using LunarXanadu.Core.Common;
using LunarXanadu.Core.Dtos;
using LunarXanadu.Core.Entities;

namespace LunarXanadu.Application.Services.Framework.SystemManagement;

/// <summary>
/// 系统公告业务对象解析器：负责 notice 类型来源对象的加载与访问控制。
/// 公告继承 BusinessEntityBase，具有创建人用户与创建机构快照；
/// 访问规则为：超级管理员或创建人可访问任意状态公告，其他用户可访问已发布（Status=1）与已关闭（Status=2）公告，
/// 但不可访问草稿（Status=0），避免通过关联查询读取未公开内容。
/// </summary>
public class NoticeBizObjectResolver : IBizObjectResolver
{
    /// <summary>SqlSugar 数据库客户端：读取未删除的系统公告记录。</summary>
    private readonly ISqlSugarClient _db;
    /// <summary>当前登录用户上下文：判断超级管理员标记，用于放行任意状态公告。</summary>
    private readonly ICurrentUser _currentUser;

    /// <summary>
    /// 注入数据库客户端与当前登录用户上下文，用于加载公告并校验发布状态与创建人权限。
    /// </summary>
    public NoticeBizObjectResolver(ISqlSugarClient db, ICurrentUser currentUser)
    {
        _db = db;
        _currentUser = currentUser;
    }

    /// <summary>该解析器负责的业务对象类型标识：系统公告。</summary>
    public string BizType => BizAssociationService.NoticeBizType;

    /// <summary>
    /// 加载指定系统公告并校验当前用户访问权限：公告不存在或已删除返回 null；
    /// 非超级管理员、非创建人且公告未发布时抛出 403 业务异常；
    /// 通过后返回公告标题、发布状态文本与创建人快照摘要。
    /// </summary>
    /// <param name="bizId">公告主键。</param>
    /// <param name="userId">当前登录用户主键。</param>
    /// <returns>可访问时返回公告摘要，不存在时返回 null。</returns>
    public async Task<BizAssociationDto?> ResolveAccessibleAsync(long bizId, long userId)
    {
        var entity = await _db.Queryable<SysNotice>()
            .Where(x => x.Id == bizId && !x.IsDeleted)
            .FirstAsync();
        if (entity is null)
        {
            return null;
        }

        // 公告访问规则：已发布与已关闭公告对当前租户内所有登录用户可见（保留历史查阅与消息跳转）；
        // 草稿仅超级管理员或创建人可访问，避免通过关联接口读取未公开内容。
        var canAccess = entity.Status is 1 or 2 || _currentUser.IsSuperAdmin || entity.CreatorId == userId;
        if (!canAccess)
        {
            throw new BusinessException("无权访问该公告", 403);
        }

        return new BizAssociationDto
        {
            BizType = BizType,
            BizId = bizId,
            Title = entity.Title,
            Status = entity.Status,
            StatusText = NoticeStatusText(entity.Status),
            CreateBy = entity.CreateBy,
            CreatorId = entity.CreatorId,
            CreatorOrgId = entity.CreatorOrgId,
            CreateTime = entity.CreateTime
        };
    }

    /// <summary>公告状态码转换为中文状态文本：0 草稿、1 已发布、2 已关闭，其他值返回未知。</summary>
    private static string NoticeStatusText(int status) => status switch
    {
        0 => "草稿",
        1 => "已发布",
        2 => "已关闭",
        _ => "未知"
    };
}
