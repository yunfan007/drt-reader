namespace Prt.Core.Syntax;

/// <summary>语法树节点的基类，携带源位置（行号、列号，均从 1 起）。</summary>
public abstract class PrtNode
{
    /// <summary>节点起始行号（从 1 起）。</summary>
    public int Line { get; set; } = 1;

    /// <summary>节点起始列号（从 1 起）。</summary>
    public int Column { get; set; } = 1;

    /// <summary>
    /// 节点**结束行号**（从 1 起，含）；0 表示未知。
    /// <para>
    /// 由块级解析器在块解析完成时统一填充（解析器消费到哪一行，块的边界就在哪一行）。
    /// 就地编辑依赖它确定「本块自己的内容到哪里为止」——若改用「下一个块的行首」作上界，
    /// 当本块之后紧跟所在容器的结束围栏（如 `::: end note`）时，围栏会被一并替换掉。
    /// </para>
    /// </summary>
    public int EndLine { get; set; }

    /// <summary>节点在源文本中的原始文本（可选，用于降级与调试）。</summary>
    public string? RawText { get; set; }
}
