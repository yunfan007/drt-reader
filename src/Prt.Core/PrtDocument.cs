using Prt.Core.Diagnostics;
using Prt.Core.Structure;
using Prt.Core.Syntax;
using Prt.Core.Text;
using Prt.Prta.Engine.Runtime;

namespace Prt.Core;

/// <summary>
/// 一份已解析的 PRT 文档：语法树 + 元数据 + 引用注册表 + 结构解析结果 + 诊断集合。
/// 这是 Core 对外的唯一数据载体，UI 层与导出器均基于它工作。
/// </summary>
public sealed class PrtDocument
{
    internal PrtDocument(
        SourceText source,
        DocumentBlock root,
        PrtMetadata metadata,
        ReferenceRegistry references,
        DocumentStructure structure,
        DiagnosticBag diagnostics,
        PrtOptions options,
        LinePrefixTable? prefixes = null)
    {
        Source = source;
        Root = root;
        Metadata = metadata;
        References = references;
        Structure = structure;
        Diagnostics = diagnostics;
        Options = options;
        Prefixes = prefixes ?? new LinePrefixTable();
    }

    /// <summary>规范化后的源文本（行尾统一为 LF）。</summary>
    public SourceText Source { get; }

    /// <summary>
    /// 逐行容器前缀表（映射层 P0.2）：写入侧把跨行内容逐行补回容器前缀时问它，
    /// 而不是从"块自身的列号"反推。
    /// </summary>
    public LinePrefixTable Prefixes { get; }

    /// <summary>语法树根节点。</summary>
    public DocumentBlock Root { get; }

    /// <summary>文档元数据（`::: meta`）。</summary>
    public PrtMetadata Metadata { get; }

    /// <summary>引用注册表（标准 9.4）。</summary>
    public ReferenceRegistry References { get; }

    /// <summary>结构解析结果（目录、脚注）。</summary>
    public DocumentStructure Structure { get; }

    /// <summary>解析与结构解析阶段产生的全部诊断。</summary>
    public DiagnosticBag Diagnostics { get; }

    /// <summary>本次解析使用的有效选项（含最终生效的严格模式）。</summary>
    public PrtOptions Options { get; }

    /// <summary>是否存在致命错误（严格模式命中任一「应」级错误时）。</summary>
    public bool HasErrors => Diagnostics.HasErrors;

    /// <summary>
    /// 是否存在「未被支持」的计算结构：计算未启用时的计算块（已按第 11 章降级）。
    /// 启用计算后本值为 <c>false</c>——此时计算有结果，不再属于「不支持」。
    /// </summary>
    public bool HasUnsupportedComputation { get; internal set; }

    /// <summary>
    /// 本次解析的计算结果（标准 4.5 的阶段 ⑤⑥）：端口序列、计算变量与运行失败。
    /// 计算未启用或文档没有运行块时为 <c>null</c>。
    /// </summary>
    public PrtaRunResult? Computation { get; internal set; }

    /// <summary>
    /// 本次解析的计算会话（15.9）：端口与计算变量的**当前**状态留在会话里，交互组件的事件调用在它上面继续跑。
    /// <para>
    /// 会话只在启用计算且文档含计算结构时存在；<see cref="Computation"/> 是初始运行的一次性快照，
    /// 事件调用之后的当前状态要读会话（端口节点的值也已由会话写回）。
    /// </para>
    /// </summary>
    public PrtaSession? Session { get; internal set; }

    /// <summary>按标准 14.4 排序去重后的诊断列表。</summary>
    public IReadOnlyList<Diagnostic> SortedDiagnostics => Diagnostics.SortedAndDeduplicated();

    private IReadOnlyList<ThemeBlock>? _themeBlocks;

    /// <summary>
    /// 文档内声明过的全部 `::: theme` 块（按文档物理顺序）。
    /// 查看器据此叠加自定义主题（标准 12.2）：<c>PrtTheme.Resolve(名, doc.ThemeBlocks, out _)</c>。
    /// </summary>
    public IReadOnlyList<ThemeBlock> ThemeBlocks
    {
        get
        {
            if (_themeBlocks is null)
            {
                var list = new List<ThemeBlock>();
                foreach (var block in PrtTree.WalkBlocks(Root))
                {
                    if (block is ThemeBlock theme)
                    {
                        list.Add(theme);
                    }
                }
                _themeBlocks = list;
            }
            return _themeBlocks;
        }
    }
}
