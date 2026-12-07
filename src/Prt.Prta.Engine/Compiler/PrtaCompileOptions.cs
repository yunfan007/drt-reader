namespace Prt.Prta.Engine.Compiler;

/// <summary>编译选项。</summary>
public sealed class PrtaCompileOptions
{
    /// <summary>入口块 id（<c>env.entry</c> 指向的块）；缺省取文档中第一个非组件块。</summary>
    public string? EntryBlockId { get; init; }

    /// <summary>
    /// 白名单函数名集合（小写原名）。同时用于两件事：识别「函数名大写即操作码」的指令形式，
    /// 以及静态校验函数是否在白名单内（非 null 时启用校验）。
    /// <c>null</c> 表示采用 <see cref="PrtaParser.DefaultWhitelist"/> 作识别清单、不做 E_WHITELIST 校验。
    /// </summary>
    public IReadOnlySet<string>? Whitelist { get; init; }

    /// <summary>是否执行有限的静态类型检查（仅在双侧类型均可静态判定时进行，第 11.4 节）。</summary>
    public bool StaticTypeChecks { get; init; } = true;

    /// <summary>
    /// 是否校验端口存在性与跨块写入顺序（<c>EMIT @port</c> / <c>LOADPORT</c>）。
    /// 编译完整文档时应保持 <c>true</c>；编辑单个块（无文档上下文）时置 <c>false</c>，
    /// 允许 <c>EMIT @结果</c> 这类指向外部端口的写法通过静态检查。
    /// </summary>
    public bool ValidatePorts { get; set; } = true;
}
