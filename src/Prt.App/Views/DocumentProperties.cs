using System.Windows;
using System.Windows.Controls;

namespace Prt.App.Views;

/// <summary>文档属性（`::: meta`）的编辑值；空串表示"删掉这一项"。</summary>
/// <param name="Title">标题。</param>
/// <param name="Subtitle">副标题。</param>
/// <param name="Authors">作者（多人，界面里按逗号分隔）。</param>
/// <param name="Date">日期（YYYY-MM-DD）。</param>
/// <param name="Language">语言标签（如 zh-CN）。</param>
/// <param name="Theme">主题名。</param>
/// <param name="StrictText">严格模式：<c>true</c> / <c>false</c> / 空＝未声明。</param>
internal sealed record DocumentProperties(
    string Title,
    string Subtitle,
    string Authors,
    string Date,
    string Language,
    string Theme,
    string StrictText);
