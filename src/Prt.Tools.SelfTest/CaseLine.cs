namespace Prt.Tools.SelfTest;

/// <summary>报告里的一条用例（通过 / 失败 + 用例名 + 实测说明）。</summary>
internal readonly record struct CaseLine(bool Passed, string Name, string Detail)
{
    /// <summary>报告里的原始行（与 Prt.App 写出的格式逐字一致）。</summary>
    public string Raw => (Passed ? "[通过] " : "[失败] ") + Name + (Detail.Length > 0 ? " —— " + Detail : string.Empty);

    /// <summary>显示用的一行：过长时收敛，免得把终端刷爆。</summary>
    public string Short(int width = 110)
    {
        var mark = Passed ? "通过" : "失败";
        var text = $"[{mark}] {Name}";
        if (Detail.Length > 0 && !Passed)
        {
            text += " —— " + Detail;
        }

        return text.Length <= width ? text : text[..width] + "…";
    }
}
