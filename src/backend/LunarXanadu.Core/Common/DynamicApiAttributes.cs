using System;

namespace LunarXanadu.Core.Common;

[AttributeUsage(AttributeTargets.Class)]
public class DynamicApiAttribute : Attribute
{
    public string Name { get; }
    public DynamicApiAttribute(string name) => Name = name;
}

[AttributeUsage(AttributeTargets.Method)]
public class DynamicApiMethodAttribute : Attribute
{
}
