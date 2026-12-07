namespace Prt.App.Services;

/// <summary>
/// 一课教程。正文用极短的条目式说明；<see cref="Snippet"/> 是可直接插入编辑器的示例，
/// 同时也是该课「效果预览」的渲染来源。
/// </summary>
/// <param name="TitleZh">中文标题。</param>
/// <param name="TitleEn">英文标题。</param>
/// <param name="BodyZh">中文正文（多行文本，逐行渲染）。</param>
/// <param name="BodyEn">英文正文。</param>
/// <param name="Snippet">本课示例（PRT 写法；同时用于预览演示）。</param>
/// <param name="IntentionalDiagnostic">
/// 本课示例**故意**含错误（用来教怎么看诊断）。自检对这类课程反过来要求「必须产生诊断」，
/// 其余课程则要求「零错误」。
/// </param>
internal sealed record TutorialLesson(
    string TitleZh,
    string TitleEn,
    string BodyZh,
    string BodyEn,
    string Snippet,
    bool IntentionalDiagnostic = false)
{
    /// <summary>按当前语言取标题。</summary>
    public string Title => Localizer.IsChinese ? TitleZh : TitleEn;

    /// <summary>按当前语言取正文。</summary>
    public string Body => Localizer.IsChinese ? BodyZh : BodyEn;
}
