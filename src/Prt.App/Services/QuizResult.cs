namespace Prt.App.Services;

/// <summary>一次结业测试的成绩。</summary>
internal sealed record QuizResult(IReadOnlyList<QuizItemResult> Items)
{
    /// <summary>答对题数。</summary>
    public int Correct => Items.Count(i => i.Correct);

    /// <summary>题目总数。</summary>
    public int Total => Items.Count;

    /// <summary>得分（百分制，四舍五入）。</summary>
    public int Score => Total == 0 ? 0 : (int)Math.Round(Correct * 100d / Total, MidpointRounding.AwayFromZero);

    /// <summary>是否通过。</summary>
    public bool Passed => Correct >= TutorialQuiz.PassCount;
}
