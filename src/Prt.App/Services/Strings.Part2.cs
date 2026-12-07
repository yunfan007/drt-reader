using System.Collections.Generic;

namespace Prt.App.Services;

/// <summary>
/// 界面词条表（中文 / English）。
/// <para>
/// 约定：键用「区域.名称」的点分小写形式；两套表的**键集合必须完全一致**——
/// 自检用例「界面词条中英一致」会逐键核对，缺条即失败。
/// 词条里的占位符用 <c>{0}</c> / <c>{1}</c>；排版用全角标点由中文表自行决定。
/// </para>
/// </summary>
internal static partial class Strings
{
    internal static readonly IReadOnlyDictionary<string, string> Zh = CreateZh();

    private static IReadOnlyDictionary<string, string> CreateZh()
    {
        var map = new Dictionary<string, string>(System.StringComparer.Ordinal);
        AddZhPart1(map);
        AddZhPart2(map);
        return map;
    }
}
