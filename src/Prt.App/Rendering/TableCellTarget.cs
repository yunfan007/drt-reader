using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using Prt.Core.Syntax;
using WpfTextAlignment = System.Windows.TextAlignment;

namespace Prt.App.Rendering;

/// <summary>
/// 表格单元格的编辑目标：定位到「哪一个表格块的第几行第几列」。
/// <para>
/// 块的标记只回答「这是哪个块」，单元格编辑还需要回答「是块里的哪一个单元格」，
/// 因此单元格元素另挂本类型；块级查询（点击定位、联动高亮）会跳过它继续向上找块标记。
/// </para>
/// </summary>
/// <param name="TableBlock">所属表格块。</param>
/// <param name="RowIndex">在「表头 + 表体 + 表尾」展平后的行序号。</param>
/// <param name="CellIndex">该行内的列序号。</param>
internal sealed record TableCellTarget(PrtBlock TableBlock, int RowIndex, int CellIndex);
