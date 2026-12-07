using System.IO;
using System.Xml;
using ICSharpCode.AvalonEdit.Highlighting;
using ICSharpCode.AvalonEdit.Highlighting.Xshd;

namespace Prt.App.Theming;

/// <summary>
/// 源码栏的 DRT 语法高亮定义。
/// <para>
/// 说明符用 XSHD（AvalonEdit 原生格式）就地内嵌，不额外增加磁盘资源与 csproj 条目：
/// 这份定义只有几十行，放在代码里比放在需要打包、需要复制到输出目录的 .xshd 文件更不容易丢。
/// </para>
/// <para>
/// 配色取中等明度（蓝 / 紫 / 绿 / 琥珀 / 红），在浅色 #ffffff 与深色 #1b1b1b 两种编辑底色上
/// 都能保持可辨；不跟随主题切换是刻意的——语法色一旦随主题漂移，用户会对"哪种颜色代表什么"
/// 失去稳定预期。
/// </para>
/// </summary>
internal static class DrtSourceHighlighting
{
    private static readonly Lazy<IHighlightingDefinition> LazyDefinition = new(Load);

    /// <summary>共享的高亮定义（线程安全，加载一次）。</summary>
    internal static IHighlightingDefinition Definition => LazyDefinition.Value;

    private static IHighlightingDefinition Load()
    {
        const string xshd = """
            <SyntaxDefinition name="DRT" extensions=".prt;.drt"
                              xmlns="http://icsharpcode.net/sharpdevelop/syntaxdefinition/2008">
              <Color name="BlockHead" foreground="#8250DF" fontWeight="bold" />
              <Color name="Heading" foreground="#1F6FEB" fontWeight="bold" />
              <Color name="Marker" foreground="#6E7781" />
              <Color name="Code" foreground="#1A7F37" />
              <Color name="String" foreground="#0A7B83" />
              <Color name="Emphasis" foreground="#9A6700" />
              <Color name="Link" foreground="#0969DA" />
              <Color name="Math" foreground="#CF222E" />
              <Color name="Comment" foreground="#8B949E" fontStyle="italic" />
              <RuleSet>
                <Span color="Comment" begin="&lt;--" end="--&gt;" />
                <Rule color="Code">^```.*$</Rule>
                <Rule color="BlockHead">^:::[ \t].*$</Rule>
                <Rule color="BlockHead">^:::[ \t]*$</Rule>
                <Rule color="Heading">^\#{1,6}[ \t].*$</Rule>
                <Rule color="Marker">^[ \t]{0,8}([-+*]|\d{1,3}[.)])[ \t]</Rule>
                <Rule color="Marker">^[ \t]{0,8}>[ \t]</Rule>
                <Rule color="Marker">\|</Rule>
                <Rule color="Code">`[^`\r\n]+`</Rule>
                <Rule color="Emphasis">\*\*[^*\r\n]+\*\*</Rule>
                <Rule color="Emphasis">__[^_\r\n]+__</Rule>
                <Rule color="Emphasis">\*[^*\r\n]+\*</Rule>
                <Rule color="Emphasis">~~[^~\r\n]+~~</Rule>
                <Rule color="Link">!?\[[^\]\r\n]*\]\([^)\r\n]*\)</Rule>
                <Rule color="String">@[A-Za-z0-9_\-]+</Rule>
                <Rule color="Math">\$[^$\r\n]+\$</Rule>
              </RuleSet>
            </SyntaxDefinition>
            """;

        using var reader = XmlReader.Create(new StringReader(xshd));
        return HighlightingLoader.Load(reader, HighlightingManager.Instance);
    }
}
