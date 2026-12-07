using System.Text.RegularExpressions;
using Prt.Core;
using Prt.Core.Diagnostics;

namespace Prt.App.Services;

/// <summary>练习的一条判定要求：描述 + 对「学习者写的文本」的可执行检查。</summary>
/// <param name="DescriptionZh">中文描述。</param>
/// <param name="DescriptionEn">英文描述。</param>
/// <param name="Test">检查函数；输入为学习者当前编辑器里的全文。</param>
internal sealed record ExerciseRequirement(
    string DescriptionZh,
    string DescriptionEn,
    Func<string, bool> Test)
{
    /// <summary>按当前语言取描述。</summary>
    public string Description => Localizer.IsChinese ? DescriptionZh : DescriptionEn;
}
