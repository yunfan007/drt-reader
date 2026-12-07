namespace Prt.App.Services;

/// <summary>结业测试的一道题（单选）。选项用语言中立的短串，题目与解析分中英两套。</summary>
/// <param name="PromptZh">中文题干。</param>
/// <param name="PromptEn">英文题干。</param>
/// <param name="Options">选项（顺序即界面顺序）。</param>
/// <param name="CorrectIndex">正确选项下标。</param>
/// <param name="WhyZh">中文解析。</param>
/// <param name="WhyEn">英文解析。</param>
internal sealed record QuizQuestion(
    string PromptZh,
    string PromptEn,
    IReadOnlyList<string> Options,
    int CorrectIndex,
    string WhyZh,
    string WhyEn)
{
    /// <summary>按当前语言取题干。</summary>
    public string Prompt => Localizer.IsChinese ? PromptZh : PromptEn;

    /// <summary>按当前语言取解析。</summary>
    public string Why => Localizer.IsChinese ? WhyZh : WhyEn;
}
