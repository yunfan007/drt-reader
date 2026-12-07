namespace Prt.Core;

/// <summary>
/// 解析与渲染选项。
/// </summary>
public sealed class PrtOptions
{
    /// <summary>
    /// 错误处理模式（标准 14.4）。默认为严格模式：语法错误、未知块类型、非法颜色、
    /// 未闭合围栏、引用不存在目标等均为致命错误。
    /// </summary>
    public bool Strict { get; set; } = true;

    /// <summary>
    /// 渲染器配置层面的模式显式覆盖（标准 14.4：`meta` 的 `strict` 键与渲染器配置同时存在时，
    /// 以渲染器配置为准）。为 null 时表示未显式配置，改用 `meta.strict`，再退化为 <see cref="Strict"/>。
    /// </summary>
    public bool? StrictOverride { get; set; }

    /// <summary>
    /// 计算开关（标准 12 章：PRTA 计算默认关闭；未启用时按第 11 章降级）。
    /// <para>
    /// 启用后：<c>::: run lang="prt"</c> 块由内置 PRTA 解释器真的执行，
    /// <c>[[output:ID]]</c> 在**所在位置**就地显示端口输出（15.11.1）。
    /// 关闭后：运行块保留源码不执行，<c>[[output:ID]]</c> 降级为 <c>output:ID</c> 原文。
    /// </para>
    /// <para>
    /// 默认 <c>false</c> 是照规范取值；阅读器在自己的渲染配置里显式打开（见
    /// <c>DocumentView.Render</c>），因此「默认关闭」这一条对**库**成立，对**产品**是显式启用。
    /// </para>
    /// </summary>
    public bool EnableComputation { get; set; }

    /// <summary>
    /// 是否要求首行文档声明 `<DocType=DRT>`（标准 5.2）。
    /// <para>
    /// 默认 <c>false</c>：库层解析内存字符串时（编辑器里正在输入的新文档、自检夹具、片段）
    /// 不该因为"还没写首行"就报致命错误。**文件级入口**（打开 .prt、命令行执行、导入校验）
    /// 一律置 <c>true</c>——标准对"整份文件缺失该行"的要求正是 <c>E_DOCHEAD</c>。
    /// </para>
    /// </summary>
    public bool RequireDocumentHeader { get; set; }

    /// <summary>围栏最大嵌套深度，用于抵御恶意深嵌套导致拒绝服务（标准 16.2）。</summary>
    public int MaxFenceDepth { get; set; } = 64;

    /// <summary>表格最大列数，防止超宽表导致资源失控。</summary>
    public int MaxTableColumns { get; set; } = 128;

    /// <summary>宽松模式下的告警是否记录（严格模式恒记录）。</summary>
    public bool RecordWarnings { get; set; } = true;

    /// <summary>是否启用中文文本格式检查（中英文间空格、中英文标点混用等）。
    /// 默认关闭，仅在开启后才会在诊断面板中展示中文格式问题。</summary>
    public bool EnableChineseFormatCheck { get; set; }

    /// <summary>是否自动纠正可自动纠错的中文格式问题（在写回源码时应用）。
    /// 默认关闭：仅在诊断面板提示，不改动源码。</summary>
    public bool AutoCorrectChineseFormat { get; set; }

    /// <summary>渲染目标（影响导出与降级路径，标准第 13 章）。</summary>
    public PrtRenderTarget Target { get; set; } = PrtRenderTarget.Html;

    /// <summary>复制一份选项，供解析内部按有效严格模式派生使用。</summary>
    public PrtOptions Clone() => new()
    {
        Strict = Strict,
        StrictOverride = StrictOverride,
        EnableComputation = EnableComputation,
        RequireDocumentHeader = RequireDocumentHeader,
        MaxFenceDepth = MaxFenceDepth,
        MaxTableColumns = MaxTableColumns,
        RecordWarnings = RecordWarnings,
        EnableChineseFormatCheck = EnableChineseFormatCheck,
        AutoCorrectChineseFormat = AutoCorrectChineseFormat,
        Target = Target,
    };
}


