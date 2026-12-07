using Prt.Core.Syntax;

namespace Prt.Core.Rendering;

/// <summary>语义角色的命名与中文标签（用于 HTML 类名与降级前缀，标准 8.3 / 13）。</summary>
public static class SemanticNaming
{
    /// <summary>语义块的英文类名（用于 HTML/CSS 与主题变量名）。</summary>
    public static string CssName(SemanticKind kind) => kind switch
    {
        SemanticKind.Note => "note",
        SemanticKind.Warning => "warning",
        SemanticKind.Danger => "danger",
        SemanticKind.Attention => "attention",
        SemanticKind.Example => "example",
        SemanticKind.Definition => "definition",
        SemanticKind.Quote => "quote",
        SemanticKind.Comment => "comment",
        SemanticKind.Info => "info",
        SemanticKind.Tip => "tip",
        SemanticKind.Result => "result",
        SemanticKind.Task => "task",
        _ => "note",
    };

    /// <summary>降级输出使用的中文前缀标签（标准 13：如「[注意] …」）。</summary>
    public static string Label(SemanticKind kind) => kind switch
    {
        SemanticKind.Note => "备注",
        SemanticKind.Warning => "警告",
        SemanticKind.Danger => "危险",
        SemanticKind.Attention => "注意",
        SemanticKind.Example => "示例",
        SemanticKind.Definition => "定义",
        SemanticKind.Quote => "引用",
        SemanticKind.Comment => "批注",
        SemanticKind.Info => "信息",
        SemanticKind.Tip => "提示",
        SemanticKind.Result => "结果",
        SemanticKind.Task => "待办",
        _ => "提示",
    };

    /// <summary>全部语义块类型（用于主题变量枚举）。</summary>
    public static readonly SemanticKind[] All =
    {
        SemanticKind.Note, SemanticKind.Warning, SemanticKind.Danger, SemanticKind.Attention,
        SemanticKind.Example, SemanticKind.Definition, SemanticKind.Quote, SemanticKind.Comment,
        SemanticKind.Info, SemanticKind.Tip, SemanticKind.Result, SemanticKind.Task,
    };
}
