using System.Text.RegularExpressions;
using Prt.Core;
using Prt.Core.Diagnostics;

namespace Prt.App.Services;

/// <summary>单条判定的结果（供界面逐条打勾）。</summary>
internal sealed record ExerciseCheckResult(string Description, bool Passed);
