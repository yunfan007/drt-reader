namespace Prt.Core.Editing;

/// <summary>
/// 原子令牌的种类。这些行内节点渲染后与源码形态差异大（或被降级呈现），
/// 无法从编辑面的可见文字反推出原始标记，因此按「整体单元」处理：
/// 编辑面里不可局部修改，但可整体删除或剪切，删除即等价于从源码中删去该标记。
/// </summary>
public enum EditTokenKind
{
    /// <summary>交叉引用 `[[ref:id|显示名]]`。</summary>
    Reference,

    /// <summary>术语链接 `{键|显示名}`。</summary>
    TermLink,

    /// <summary>脚注 `^[注文]`。</summary>
    Footnote,

    /// <summary>键盘按键 `[[kbd:键名]]`。</summary>
    Kbd,

    /// <summary>目录 `[[contents]]`。</summary>
    Contents,

    /// <summary>行内图片 `![替代文本](来源)`。</summary>
    Image,

    /// <summary>插值降级 `{{ 表达式 }}`（COMP 不支持，按标准第 13 章保留原文）。</summary>
    Interpolation,

    /// <summary>日期字面量 `@YYYY-MM-DD`（COMP 不支持，按字面保留）。</summary>
    DateLiteral,

    /// <summary>行内公式 `[[math:LaTeX]]`（标准 8.4）。</summary>
    Math,
}
