using System.Text;

namespace Prt.App.Services;

/// <summary>一次文本编辑：把 <see cref="Start"/>/<see cref="Length"/> 区间替换为 <see cref="Text"/>，并给出之后的选区。</summary>
/// <param name="Start">替换起点（原文索引）。</param>
/// <param name="Length">替换长度（原文）。</param>
/// <param name="Text">替换后的文本。</param>
/// <param name="SelectionStart">编辑后应建立的选区起点（新文本索引）。</param>
/// <param name="SelectionLength">编辑后应建立的选区长度。</param>
internal readonly record struct EditResult(int Start, int Length, string Text, int SelectionStart, int SelectionLength);
