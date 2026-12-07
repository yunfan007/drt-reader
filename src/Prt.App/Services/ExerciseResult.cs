using System.Text.RegularExpressions;
using Prt.Core;
using Prt.Core.Diagnostics;

namespace Prt.App.Services;

/// <summary>一次练习判定的汇总。</summary>
internal sealed record ExerciseResult(IReadOnlyList<ExerciseCheckResult> Checks)
{
    /// <summary>通过条数。</summary>
    public int Passed => Checks.Count(c => c.Passed);

    /// <summary>总条数。</summary>
    public int Total => Checks.Count;

    /// <summary>是否全部通过（练习完成）。</summary>
    public bool AllPassed => Checks.Count > 0 && Checks.All(c => c.Passed);
}
