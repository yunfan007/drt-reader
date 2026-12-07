using System.Windows;
using System.Windows.Controls;
using Prt.App.Rendering;
using Prt.App.Services;
using Prt.Core.Editing;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// 块属性面板的宿主（需求 D-6；DocumentView 的 partial）。
//
// 面板是浮在预览区右上角的卡片，字段随块类型而变，由预览右键菜单的「块属性…」调起。
// 它与「就地编辑」分成两个入口是刻意的：就地编辑面一旦失焦即提交，
// 若把面板嵌进编辑态，点面板会先把文字提交掉再开面板，两者互相干扰。
//
// 写回只做一件事：**重写该块的首行（块头行）**，块体一字不动。
// 改写规则全部落在 Prt.Core 的 BlockHeaderWriter 里（含回读自检），
// 这样「改一处属性动了整行 / 把参数写到自由文本之后导致不生效」这类问题可以在纯逻辑层被挡住。
public partial class DocumentView : UserControl
{
    /// <summary>当前显示着的属性面板（同一时刻最多一个）。</summary>
    private BlockPropertyPanel? _propertyPanel;

    /// <summary>当前是否显示着属性面板（自检用）。</summary>
    internal bool IsPropertyPanelOpen => _propertyPanel is not null;

    /// <summary>当前属性面板顶部的降级说明（自检用；没有面板时为 null）。</summary>
    internal string? PropertyPanelNoteForTest => _propertyPanelNote;

    /// <summary>当前面板的降级说明文本（构造面板时记下）。</summary>
    private string? _propertyPanelNote;

    /// <summary>
    /// 打开该块的属性面板。块头上没有可编辑属性时（段落、管道表等）给出提示并返回 false。
    /// </summary>
    internal bool ShowBlockProperties(PrtBlock block)
    {
        ArgumentNullException.ThrowIfNull(block);

        var style = _previewStyle;
        if (style is null || block.Line <= 0)
        {
            return false;
        }

        var (lineStart, lineLength) = GetLineSpan(Editor.Text, block.Line);
        if (lineStart < 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.block.nosourceline"));
            return false;
        }

        var line = Editor.Text.Substring(lineStart, lineLength);
        var hasFreeText = false;
        var hasTitleParameter = false;

        // 「块头有哪些参数、有没有自由文本」优先由解析器产出的区间元数据回答（P0.1），
        // 元数据缺失时该方法内部回退到现场扫描——两条路的结果一致。
        if (BlockHeaderWriter.TryInspect(block, line, out hasFreeText, out var parameterNames))
        {
            foreach (var name in parameterNames)
            {
                if (string.Equals(name, "title", StringComparison.OrdinalIgnoreCase))
                {
                    hasTitleParameter = true;
                    break;
                }
            }
        }

        var fields = BlockPropertyCatalog.Describe(block, hasTitleParameter, hasFreeText, line);
        if (fields.Count == 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.block.noheaderfields"));
            return false;
        }

        CloseBlockProperties();

        var note = DegradationNoteFor(block);
        var panel = new BlockPropertyPanel(
            block,
            fields,
            style,
            (updates, freeText) => ApplyBlockProperties(block, updates, freeText),
            CloseBlockProperties,
            note);

        PreviewHost.Children.Add(panel);
        _propertyPanel = panel;
        _propertyPanelNote = note;
        StatusMessage?.Invoke(this, Localizer.T("status.blockpanel.opened"));
        return true;
    }

    /// <summary>
    /// 面板顶部的降级说明（§4.6 公式、§4.7 计算块）：这两类按标准第 13 章**降级呈现**、
    /// 不承诺求值——把这件事写在面板上，用户才不会以为"改了参数就会算出来"。
    /// </summary>
    private static string? DegradationNoteFor(PrtBlock block) => block switch
    {
        EquationBlock => Localizer.T("note.blockpanel.equation"),
        ComputationBlock => Localizer.T("note.blockpanel.compute"),
        _ => null,
    };

    /// <summary>关闭属性面板（源码不动）。</summary>
    internal void CloseBlockProperties()
    {
        if (_propertyPanel is null)
        {
            return;
        }

        PreviewHost.Children.Remove(_propertyPanel);
        _propertyPanel = null;
        _propertyPanelNote = null;
    }

    /// <summary>自检用：直接应用一组块头改写（等价于在面板里改完点「应用」）。</summary>
    internal bool ApplyBlockPropertiesForTest(PrtBlock block, IReadOnlyList<HeaderUpdate> updates, string? freeText = null)
        => ApplyBlockProperties(block, updates, freeText);

    /// <summary>
    /// 把属性面板的意图写回**块头行**（块体不动），随后立即重新解析渲染。
    /// <para>
    /// 参数与自由文本分两步改写：先写参数（自由文本优先于 `title=` 参数，
    /// 新增参数会被插到自由文本之前），再改自由文本——第二次改写内部会重新扫描，
    /// 因此不受第一次改动造成的偏移影响。
    /// </para>
    /// </summary>
    private bool ApplyBlockProperties(PrtBlock block, IReadOnlyList<HeaderUpdate> updates, string? freeText)
    {
        if (updates.Count == 0 && freeText is null)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.blockpanel.unchanged"));
            return false;
        }

        var (lineStart, lineLength) = GetLineSpan(Editor.Text, Math.Max(1, block.Line));
        if (lineStart < 0)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.nowrite", Localizer.T("reason.block.nosourceline")));
            return false;
        }

        var original = Editor.Text.Substring(lineStart, lineLength);

        if (!BlockHeaderWriter.TryApply(original, updates, out var updated, out var reason))
        {
            StatusMessage?.Invoke(this, Localizer.T("status.nowrite", reason));
            return false;
        }

        if (freeText is not null)
        {
            // 计算块的首行参数是**任意表达式**（`分数 = 85` / `条件`），按"整段替换类型名之后的内容"写回；
            // 其余块仍走"替换尾部自由文本"这条既有路径。
            var replaced = block is ComputationBlock
                ? BlockHeaderWriter.TryReplaceHeaderBody(updated, freeText, out updated, out reason)
                : BlockHeaderWriter.TryReplaceFreeText(updated, freeText, out updated, out reason);

            if (!replaced)
            {
                StatusMessage?.Invoke(this, Localizer.T("status.nowrite", reason));
                return false;
            }
        }

        if (string.Equals(updated, original, StringComparison.Ordinal))
        {
            StatusMessage?.Invoke(this, Localizer.T("status.blockpanel.unchanged"));
            return false;
        }

        CloseBlockProperties();

        Editor.Select(lineStart, lineLength);
        Editor.SelectedText = updated;   // 选区替换：保留撤销栈

        _debounce.Stop();
        Reparse();
        StatusMessage?.Invoke(this, Localizer.T("status.blockpanel.written"));
        return true;
    }
}
