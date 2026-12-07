namespace Prt.App.Services;

/// <summary>单题批改结果。</summary>
internal sealed record QuizItemResult(QuizQuestion Question, int AnswerIndex, bool Correct)
{
    /// <summary>是否未作答（-1）。</summary>
    public bool Unanswered => AnswerIndex < 0;
}
