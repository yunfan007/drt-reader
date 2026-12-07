using Prt.Prta.Engine.Compiler;

namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 一个类实例（13.13）：按名寻址的字段 + 绑定到的类。
/// <para>
/// 实例按**引用**共享：<c>MOV</c>、放进列表、作为方法接收者传入的始终是同一个实例，
/// 这正是「把实例放入列表后经该列表取出的仍是同一实例」的落点。
/// </para>
/// </summary>
internal sealed class PrtaInstance
{
    public PrtaInstance(PrtaClass cls, int ownerDepth)
    {
        Class = cls;
        OwnerDepth = ownerDepth;
        foreach (var field in cls.Fields)
        {
            Values[field.Name] = field.ZeroOrInit();
        }
    }

    /// <summary>所属类。</summary>
    public PrtaClass Class { get; }

    /// <summary>建立该实例的帧深（跨帧持有实例是非法构造，16.6）。</summary>
    public int OwnerDepth { get; }

    /// <summary>字段名 → 值（按声明顺序插入，序列化时按此顺序）。</summary>
    public Dictionary<string, PrtaValue> Values { get; } = new(StringComparer.Ordinal);
}
