using System.Text.RegularExpressions;
using Prt.Core;
using Prt.Core.Diagnostics;

namespace Prt.App.Services;

/// <summary>
/// 一课配套的练习：给一段**待补全**的片段，学习者改好后点「校验我的写法」，
/// 由 <see cref="Requirements"/> 逐条判定（全部为纯函数，可被自检直接验证）。
/// </summary>
internal sealed record TutorialExercise(
    string PromptZh,
    string PromptEn,
    string StartSnippet,
    string AnswerSnippet,
    string NoteZh,
    string NoteEn,
    IReadOnlyList<ExerciseRequirement> Requirements)
{
    /// <summary>按当前语言取题目要求。</summary>
    public string Prompt => Localizer.IsChinese ? PromptZh : PromptEn;

    /// <summary>按当前语言取答案解析。</summary>
    public string Note => Localizer.IsChinese ? NoteZh : NoteEn;

    /// <summary>判定一份文本。</summary>
    public ExerciseResult Evaluate(string text)
        => new(Requirements.Select(r => new ExerciseCheckResult(r.Description, Safe(r.Test, text))).ToList());

    private static bool Safe(Func<string, bool> test, string text)
    {
        try
        {
            return test(text);
        }
        catch
        {
            return false;
        }
    }
}
