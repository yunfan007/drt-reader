namespace Prt.Prta.Engine.Compiler;

/// <summary>
/// 一个类声明块在文档里的原始来源：块体全文与围栏所在行。
/// <para>
/// 名字在解析时按 15.13.3 的头行文法取出，供文档层把诊断落回正确的行号——
/// 名字只取一次，解析与诊断用的是同一个值，不会出现「诊断说找不到这个类」而类其实叫别的名字。
/// </para>
/// </summary>
/// <param name="Name">类名；头行不合法时为空串。</param>
/// <param name="Body">块体全文（含 <c>::: class</c> 与 <c>::: end class</c> 两行）。</param>
/// <param name="Line">围栏行在源文档中的行号（1 起）。</param>
public sealed record PrtaClassSource(string Name, string Body, int Line)
{
    /// <summary>从围栏块体建来源，名字按 15.13.3 的头行取出。</summary>
    public static PrtaClassSource FromBlock(string body, int line) => new(PrtaClassParser.ReadName(body), body ?? string.Empty, line);
}
