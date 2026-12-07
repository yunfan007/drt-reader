using Prt.Core;
using Prt.Core.Export;

namespace Prt.App.Services;

/// <summary>自检用例组：全量 AST 权威序列化器（<see cref="PrtSourceSerializer"/>）的回路不变量。</summary>
internal static partial class SelfTest
{
    /// <summary>自检用例组：全量 AST 权威序列化器（<see cref="PrtSourceSerializer"/>）的回路不变量。</summary>
    private static void RunSerializationCases(CaseRunner runner)
    {
        // D-06/交互式自检：进入本用例组；被 --group 过滤时整组一行都不记。
        if (!runner.BeginGroup(GroupNames.Serialization))
        {
            return;
        }

        runner.Check("ToSource 回读为不动点（整篇重生成稳定）", () => SerializationCase1());
    }

    /// <summary>
    /// 用例 1：序列化器输出再次解析后再次序列化，结果必须与首次序列化完全一致（不动点）。
    /// <para>
    /// 这是 AST 权威采纳（<see cref="DocumentView.ApplyAstEdit"/>）回读校验门所依赖的核心不变量：
    /// 一旦序列化不稳定（逐轮改写出差异），权威路径就会取消采纳并退回源码栏，绝不损坏文档。
    /// 本用例以覆盖多类块的样例验证该不变量成立。
    /// </para>
    /// </summary>
    private static string SerializationCase1()
    {
        const string sample =
            "::: meta title: 序列化自检文档\nlang: zh-CN\n::: end meta\n\n" +
            "# 一级标题\n\n" +
            "普通段落含**加粗**、*斜体*与`行内代码`。\n\n" +
            "- 列表项一\n- [x] 已完成任务\n- 列表项二\n\n" +
            "> 引用块第一行\n> 引用块第二行\n\n" +
            "```cs\nint x = 1;\n```\n\n" +
            "| 列一 | 列二 |\n| :-- | :-- |\n| a | b |\n\n" +
            "---\n\n" +
            "::: section title = 章节甲\n章节正文。\n::: end section\n\n" +
            "::: note\n提示内容。\n::: end note\n\n" +
            "::: equation id = eq-1 caption = 示例公式\nE = mc^2\n::: end equation";

        var first = PrtParser.Parse(sample, new PrtOptions());
        if (first.HasErrors)
        {
            var detail = string.Join("; ", first.SortedDiagnostics);
            throw new InvalidOperationException("样例无法解析：" + detail);
        }

        var s1 = first.ToSource();
        if (string.IsNullOrEmpty(s1))
        {
            throw new InvalidOperationException("序列化结果为空");
        }

        var second = PrtParser.Parse(s1, new PrtOptions());
        var s2 = second.ToSource();

        if (!string.Equals(s1, s2, StringComparison.Ordinal))
        {
            throw new InvalidOperationException("整篇重生成结果回读后再序列化产生差异（非不动点）");
        }

        return $"样例经一次整篇重生成后回读稳定（{s1.Length} 字符）";
    }
}
