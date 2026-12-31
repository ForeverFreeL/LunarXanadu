// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Abstractions/BizObjectAbstractions.cs
// 主要职责：定义可扩展业务对象解析器接口，供各业务模块以插件化方式接入通用业务关联体系；
//           新增业务对象类型时只需在应用层实现该接口（类名以 Resolver 结尾即可被约定扫描自动注册），
//           无需修改通用关联服务的类型白名单或条件分支，实现业务模块之间的低耦合串联。
// ------------------------------------------------------------
using LunarXanadu.Core.Dtos;

namespace LunarXanadu.Core.Abstractions;

/// <summary>
/// 业务对象解析器接口：每种业务对象类型（如 form_data、pay_order、approval_instance、notice）
/// 实现一个解析器，负责按主键加载来源业务对象摘要、计算当前用户是否具有访问权限，
/// 并返回可供通用关联聚合接口展示的业务对象信息。
/// 实现类应放在 LunarXanadu.Application.Services 命名空间下并以 Resolver 结尾，以便被 Scrutor 自动注册。
/// </summary>
public interface IBizObjectResolver
{
    /// <summary>
    /// 该解析器负责的业务对象类型标识，必须为小写英文与下划线组合（如 form_data），
    /// 全局唯一并由 BizAssociationService 建立类型到解析器的映射。
    /// </summary>
    string BizType { get; }

    /// <summary>
    /// 按业务对象主键解析来源对象并执行当前用户访问控制：对象不存在或已软删除时返回 null
    /// （由通用关联服务统一转换为 404 业务异常）；对象存在但当前用户无权访问时抛出 403 业务异常；
    /// 校验通过后返回填充了标题、状态、创建人快照与时间等摘要字段的业务对象 DTO。
    /// </summary>
    /// <param name="bizId">业务对象主键，必须大于 0。</param>
    /// <param name="userId">当前登录用户主键，由通用关联服务从当前用户上下文传入。</param>
    /// <returns>有权访问时返回业务对象摘要，不存在时返回 null。</returns>
    Task<BizAssociationDto?> ResolveAccessibleAsync(long bizId, long userId);
}
