using Prt.Prta.Engine.Runtime;

namespace Prt.Prta.Engine.Compiler;

/// <summary>
/// 一个自定义类声明（13.13、15.13.3）：类名、字段表与方法表。
/// <para>
/// 类**只含声明**：解析期不执行任何指令，实例只由运行时的 <c>NEW</c> 建立（4.6.1）。
/// 方法体在这里只是一串待分析的源码行，分析结果由 <see cref="Methods"/> 里的
/// <see cref="PrtaMethod.Analysis"/> 承载。
/// </para>
/// </summary>
internal sealed class PrtaClass
{
    public PrtaClass(string name)
    {
        Name = name;
    }

    /// <summary>类名（文档作用域内唯一）。</summary>
    public string Name { get; }

    /// <summary>字段声明（按书写顺序，1–16 个）。</summary>
    public List<PrtaField> Fields { get; } = [];

    /// <summary>方法声明（按书写顺序，0–16 个）。</summary>
    public List<PrtaMethod> Methods { get; } = [];

    /// <summary>按名查方法；未声明返回 <c>null</c>。</summary>
    public PrtaMethod? FindMethod(string name) =>
        Methods.FirstOrDefault(m => string.Equals(m.Name, name, StringComparison.Ordinal));

    /// <summary>按名查字段；未声明返回 <c>null</c>。</summary>
    public PrtaField? FindField(string name) =>
        Fields.FirstOrDefault(f => string.Equals(f.Name, name, StringComparison.Ordinal));
}
