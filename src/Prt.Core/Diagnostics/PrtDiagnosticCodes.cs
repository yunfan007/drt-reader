namespace Prt.Core.Diagnostics;

/// <summary>本实现使用的诊断代码常量。</summary>
public static class PrtDiagnosticCodes
{
    public const string UnclosedFence = "PRT0001";
    /// <summary>文档类型声明缺失或拼写不符（5.2）。</summary>
    public const string DocumentHeader = "E_DOCHEAD";

    public const string UnknownBlockType = "PRT0002";
    public const string UnknownParameter = "PRT0003";
    public const string InvalidColor = "PRT0004";
    public const string UnregisteredReference = "PRT0005";
    public const string TableMergeViolation = "PRT0006";

    /// <summary>词法 / 块体文法错误（标准 21.4.1 的 E_LEX）。</summary>
    public const string Lex = "E_LEX";
    public const string DuplicateAlias = "PRT0007";
    public const string MissingReferenceId = "PRT0008";
    public const string ComputationNotSupported = "PRT0009";
    public const string InvalidMetaEntry = "PRT0010";
    public const string FenceTypeMismatch = "PRT0011";
    public const string NestingViolation = "PRT0012";
    public const string InvalidEnumeration = "PRT0013";
    public const string TableStructure = "PRT0014";

    /// <summary>声明式表格的结构错误（9.2.4：格数不符、跨列越界、序号缺号等，严格模式下整表为错误）。</summary>
    public const string TableDeclared = "E_TABLE";

    /// <summary>声明式表格在宽松模式下的降级警告（9.2.4）。</summary>
    public const string TableDeclaredWarning = "W_TABLE";

    /// <summary>声明式表格的单元格取值与列类型不符（9.2.6）。</summary>
    public const string TableType = "E_TYPE";
    public const string UnknownDirective = "PRT0015";
    public const string Degradation = "PRT0016";
    public const string DuplicateId = "PRT0017";
    public const string InvalidAttribute = "PRT0018";
    public const string ChineseFormatError = "PRT0019";

    /// <summary>输出端口声明非法（15.2：ID 形态、重复声明）。</summary>
    public const string ComputationPort = "PRT0020";

    /// <summary>非 PRTA 的计算结构（12 章「唯一计算原则」：`::: set` / `::: if` / `::: loop` / `{{ }}`）。</summary>
    public const string ComputationSyntax = "PRT0021";

    /// <summary>运行块执行失败（15.11.3：显示为 `[错误] E_XXX: …`）。</summary>
    public const string ComputationFailed = "PRT0022";

    /// <summary>首行是上一代文档声明 `<DocType=PRT>`（兼容接受，仅提示升级写法）。</summary>
    public const string LegacyDocumentHeader = "PRT0023";
}


