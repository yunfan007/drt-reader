using Prt.Prta.Engine.Runtime;

namespace Prt.Prta.Engine.Compiler;

/// <summary>一个字段声明：名字、类型名、可选初值（只能是立即数）。</summary>
internal sealed class PrtaField
{
    public PrtaField(string name, string type, PrtaValue? init)
    {
        Name = name;
        Type = type;
        Init = init;
    }

    /// <summary>字段名。</summary>
    public string Name { get; }

    /// <summary>字段类型名（13.1 的类型名之一，<c>Pointer</c> 除外）。</summary>
    public string Type { get; }

    /// <summary>初值；<c>null</c> 表示按类型的零值填充（13.13）。</summary>
    public PrtaValue? Init { get; }

    /// <summary>该字段在实例建立时应当取的值：有初值用初值，否则用类型零值。</summary>
    public PrtaValue ZeroOrInit() => Init ?? ZeroOf(Type);

    /// <summary>类型的零值（13.13 的规范性表）。</summary>
    public static PrtaValue ZeroOf(string type) => type switch
    {
        "Boolean" => PrtaValue.FromBoolean(false),
        "Integer" => PrtaValue.FromInteger(0),
        "Decimal" => PrtaValue.FromScaled(System.Numerics.BigInteger.Zero),
        "String" => PrtaValue.FromString(string.Empty),
        "List" => PrtaValue.NewList(),
        "Map" => PrtaValue.NewMap(),
        _ => PrtaValue.Null,
    };

    /// <summary>立即数初值的类型名与字段类型是否相容（<c>Null</c> 型字段只接受 <c>null</c>）。</summary>
    public static bool Accepts(string fieldType, PrtaValue value) => fieldType switch
    {
        "Null" => value.Kind == PrtaValueKind.Null,
        "Boolean" => value.Kind == PrtaValueKind.Boolean,
        "Integer" => value.Kind == PrtaValueKind.Integer,
        "Decimal" => value.Kind is PrtaValueKind.Decimal or PrtaValueKind.Integer,
        "String" => value.Kind == PrtaValueKind.String,
        "Date" => value.Kind == PrtaValueKind.Date,
        "List" => value.Kind == PrtaValueKind.List,
        "Map" => value.Kind == PrtaValueKind.Map,
        "Object" => value.Kind == PrtaValueKind.Object,
        _ => false,
    };
}
