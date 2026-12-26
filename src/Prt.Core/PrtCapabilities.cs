namespace Prt.Core;

/// <summary>
/// 本实现的符合性能力声明。
/// <para>
/// 判定基准是《DRT 标准》v6.2 第 21.3 节与附录 E（逐条对照表按这套编号编制）。等级按 21.3 的**递增**规则
/// 声明为 <b>CORE</b>：CORE 项全部在位；EXT 17 项功能也已落地（含 chart、行内公式 <c>[[math]]</c>、
/// 附件存储区 8.6 与 equation 的 LaTeX 排版），但尚未做全量 EXT 交叉核验，故仍保守不声明 EXT，
/// 也就不按等级声明 COMP。
/// </para>
/// <para>
/// COMP 章的**计算能力**已按条款逐项落地，这一点单独列明、不靠等级含混带过：运行块与自编写函数、
/// 输出指令与输出模型、附录 B 全部 57 个白名单函数、元信息读取 <c>LOADMETA</c>（8.1 / 14.9）、
/// 伪内存与指针与内存池（13.12）、自定义类与实例与方法调用（13.13）、交互组件与事件调用（15.8–15.10）。
/// 未实现的仍是 DSL 层（<c>lang="psl"</c>）、不安全块（<c>unsafe=true</c>）与 Win32 桥接层，
/// 以及标准未定义的附件 URL 自动解析——它们不在 COMP 的计算条款内，也不冒充已实现。
/// </para>
/// <para>
/// 语法识别层按《DRT 标准》v6.2（2026-10-20，同一文件编号 Dfrisc-GTS-26001）：首行声明
/// <c>&lt;DocType=DRT&gt;</c>（上一代 <c>&lt;DocType=PRT&gt;</c> 兼容接受并给提示）、
/// <c>lang="pja"</c> 与旧值 <c>lang="prt"</c>、DJA 的 <c>#</c> 行注释与 <c>&lt;-- … --&gt;</c> 块注释、
/// <c>::: class</c> 类块围栏。
/// </para>
/// </summary>
public static class PrtCapabilities
{
    /// <summary>本实现声明的符合等级（附录 E.1 的 CORE 项全在位；EXT 缺 4 项，见声明文本）。</summary>
    public const PrtConformanceLevel Level = PrtConformanceLevel.Core;

    /// <summary>
    /// 【硬性标注】本实现是否具备计算执行能力：真。运行块是否真的执行仍由
    /// <see cref="PrtOptions.EnableComputation"/> 决定（标准 12 章末：DJA 计算默认关闭），
    /// 阅读器在解析时显式打开。
    /// </summary>
    public const bool SupportsComputation = true;

    /// <summary>
    /// 声明所依据的规范版本：逐条对照表按 v6.2（2026-10-20，Dfrisc-GTS-26001）的条款编号编制，
    /// 仓库内正文是 <c>standard/DRT-标准.md</c> v6.2。
    /// <para>
    /// 逐项对照表见 <c>docs\标准对照表.md</c>；结论与缺项见 <c>docs\符合性声明.md</c> 第一节。
    /// 改这个常量前必须先改对照表——口径顺序是「先表、再代码、再声明」。
    /// </para>
    /// </summary>
    public const string SpecificationVersion = "6.2";

    /// <summary>符合性声明文本（标准 21.6 模板）。</summary>
    public static string ComplianceStatement =>
        "本渲染器声明 DRT v" + SpecificationVersion + " CORE 等级。\n" +
        "已实现：全部 CORE 项（附录 E.1）；" +
        "超出 CORE 已实现：章节编号与交叉引用、引用注册表、声明式表格（合并 / 表头分组 / 表尾 / 双向转换 / 单元格寻址）、" +
        "布局块、主题定制、术语链接、脚注、figure、任务清单、info / tip / result / task 语义块、" +
        "equation 的 LaTeX 子集排版（分式、根式、上下标、希腊字母、矩阵、cases、aligned；未识别命令按原文保留）、" +
        "chart（bar / line / pie）、行内公式 [[math]] 随文排版、附件存储区（8.6 的解析 / 原样保存 / 导出）。\n" +
        "计算能力（COMP 章条款）：`::: run` 与 `::: func` 的 DJA 解释执行、输出指令 `[[output:ID]]` 与输出模型、" +
        "附录 B 全部 57 个白名单函数（含日期时间与集合变换）、元信息读取 `LOADMETA`（8.1 / 14.9：`meta:键`、`page.title`、`page.date`、`env:名`、`f:名`）、伪内存与指针与内存池（13.12）、" +
        "自定义类与实例与方法调用（13.13）、交互组件 button / input / select / checkbox 与 click / change / submit 事件（15.8–15.10）、" +
        "资源上限与指令预算（18.1）。\n" +
        "未实现：附件在正文中的 URL 自动解析（图 `src` 仍按文件路径加载）、完整 LaTeX 命令集（仅最小子集）、" +
        "DSL 层（lang=\"psl\"）、不安全块（unsafe=true）、Win32 桥接层；按 21.3 的递增规则，不声明 EXT 等级，也不按等级声明 COMP。\n" +
        "已知限制：DJA 计算默认关闭（标准 12 章末），本阅读器在打开文档时显式启用；" +
        "`::: set` / `::: if` / `::: loop` 不是标准构造，解析时报 PRT0021；`{{ }}` 按字面文本输出（12 章首）；" +
        "输出目标只有 HTML / 纯文本 / Markdown，HTML 导出中的交互组件为静态控件（不响应点击）。\n" +
        "语法识别层已对齐 DRT v6.2：首行 `<DocType=DRT>`（旧 `<DocType=PRT>` 兼容接受并提示）、`lang=\"pja\"`（旧值 `prt` 等价）、" +
        "DJA 的 `#` 行注释与 `<-- … -->` 块注释、`::: class` 类块围栏；解析前按 5.1 做 NFC 规范化。" +
        "已知未对齐项为转译目标唯一性（20.0 / 20.13：本实现直接解释 DJA 指令流，不经转译目标）。\n" +
        "符合性测试套件：DRT-Reader 启动自检（--selftest，283 项；含附录 D.1 最小合规文档、白名单、伪内存、类与交互组件用例）。";
}
