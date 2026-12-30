// ------------------------------------------------------------
// 文件说明：src/backend/LunarXanadu.Core/Common/DynamicApiAttributes.cs（核心领域模型、DTO、通用配置与抽象接口）
// 主要职责：本文件中的类型、方法、接口与数据模型用于实现对应模块的业务/接口/基础设施逻辑。
// ------------------------------------------------------------
using System;

namespace LunarXanadu.Core.Common;

/// <summary>
/// DynamicApiAttribute：类型定义（src/backend/LunarXanadu.Core/Common/DynamicApiAttributes.cs）
/// </summary>
[AttributeUsage(AttributeTargets.Class)]
public class DynamicApiAttribute : Attribute
{
    /// <summary>
    /// Name 属性：名称
    /// </summary>
    public string Name { get; }
    /// <summary>
    /// 构造函数：初始化 DynamicApiAttribute 实例及其依赖
    /// </summary>
    public DynamicApiAttribute(string name) => Name = name;
}

/// <summary>
/// DynamicApiMethodAttribute：类型定义（src/backend/LunarXanadu.Core/Common/DynamicApiAttributes.cs）
/// </summary>
[AttributeUsage(AttributeTargets.Method)]
public class DynamicApiMethodAttribute : Attribute
{
}
