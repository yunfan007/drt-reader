namespace Prt.Prta.Engine.Compiler;

/// <summary>一个待编译的 PRTA 运行块（对应 <c>::: run lang="prt" ...</c> 围栏）。</summary>
/// <param name="Id">块的 <c>id=</c> 属性，文档作用域内唯一。</param>
/// <param name="Sig">原始签名文本；<c>null</c> 表示 <c>sig</c> 属性整体省略（＝无形参、返回未定）。</param>
/// <param name="BlockType">块类型：<c>null</c>（普通可执行块）、<c>"prtopt"</c>（输出端口块）或 <c>"prtui"</c>（交互组件块）。</param>
/// <param name="Attributes">其余属性（ui / label / bind / on / options 等）。</param>
/// <param name="DocumentIndex">块在文档中的声明序号（0 起），用于跨块写入顺序校验。</param>
/// <param name="Body">块体指令文本（围栏行之间的原始文本）。</param>
public sealed record PrtaBlock(
    string Id,
    string? Sig,
    string? BlockType,
    IReadOnlyDictionary<string, string> Attributes,
    int DocumentIndex,
    string Body);
