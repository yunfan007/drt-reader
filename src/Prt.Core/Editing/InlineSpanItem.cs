using Prt.Core.Syntax;

namespace Prt.Core.Editing;

/// <summary>一个行内节点及其源码区间（§5.1 映射层第 8 条）。</summary>
public sealed record InlineSpanItem(string Kind, InlineSpan Span, int Line, int Column);
