using System;
using Prt.App.Services;
using Prt.Core;
using Prt.Core.Export;
using Prt.Core.Syntax;

namespace Prt.App.Views;

// 方向 4（全量 AST 权威序列化）的接入层：结构化编辑只改 AST，再由 PrtSourceSerializer
// 整篇回落成源码，经「回读校验门」确认安全后整体替换文档文本——替代旧有的「源码区间补丁」。
public partial class DocumentView
{
    /// <summary>
    /// AST 权威编辑的入口：对当前文档 AST 执行 <paramref name="mutate"/>，再把整篇重生成源码。
    /// <para>
    /// 与直接改源码不同，这里以解析得到的 <see cref="Document"/>（语法树）为真源：改动落在 AST 上，
    /// 由 <see cref="PrtSourceSerializer.ToSource"/> 统一回落源码。真正的源文本仍由 <see cref="Tab"/> 承载，
    /// 只有重生成结果能「干净回读」才会被采纳，否则原文本原封不动（内存中的 AST 改动随即被下一轮解析覆盖）——
    /// 因此失败绝无可能损坏文档，只退回状态栏提示。
    /// </para>
    /// <para>
    /// 回读校验门：重生成的源码必须(a)无致命错误，且(b)再次序列化为同一文本（序列化是「不动点」，
    /// 采纳后不会逐轮改写出差异）。不满足即拒绝采纳。
    /// </para>
    /// </summary>
    private bool ApplyAstEdit(Action<PrtDocument> mutate, string okStatus)
    {
        if (Document is not { } document)
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.ast.notparsed"));
            return false;
        }

        try
        {
            mutate(document);
        }
        catch (Exception ex)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.ast.failed", ex.Message));
            return false;
        }

        string newSource;
        try
        {
            newSource = document.ToSource();
        }
        catch (Exception ex)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.ast.serialize", ex.Message));
            return false;
        }

        // 回读校验门：采纳前先确认重生成源码能干净回读、且序列化是「不动点」。
        PrtDocument reParsed;
        try
        {
            reParsed = PrtParser.Parse(newSource, _options.Clone());
        }
        catch (Exception ex)
        {
            StatusMessage?.Invoke(this, Localizer.T("status.ast.recheck", ex.Message));
            return false;
        }

        var round = reParsed.ToSource();
        if (reParsed.HasErrors || !string.Equals(round, newSource, StringComparison.Ordinal))
        {
            StatusMessage?.Invoke(this, Localizer.T("reason.ast.roundtrip"));
            return false;
        }

        // 采纳：整体替换编辑器文本；OnEditorTextChanged 会自动同步 Tab.Text 并打脏标记。
        Editor.Text = newSource;
        _debounce.Stop();
        Reparse();
        StatusMessage?.Invoke(this, okStatus);
        return true;
    }
}