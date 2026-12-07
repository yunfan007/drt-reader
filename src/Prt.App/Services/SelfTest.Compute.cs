using System.Windows.Documents;
using Prt.App.Rendering;
using Prt.Core;
using Prt.Core.Diagnostics;
using Prt.Core.Export;
using Prt.Core.Rendering;
using Prt.Core.Computation;
using Prt.Core.Syntax;
using Prt.Prta.Engine.Compiler;
using Prt.Prta.Engine.Runtime;

namespace Prt.App.Services;

/// <summary>
/// 自检用例组：PRTA 计算的**真实执行链路**（12 章 / 14–15 章）。
/// <para>
/// 这一组盯的是「文档说得出、运行时做得到」：定点数语义、端口显示五种形态、
/// 失败只污染失败块的端口、非标准计算构造要报错、HTML 导出也要就地显示。
/// 每条断言都取一个能在标准里指出出处的事实，而不是「跑通就算过」。
/// </para>
/// </summary>
internal static partial class SelfTest
{
    /// <summary>自检用例组：计算（PRTA）。</summary>
    private static void RunComputeCases(CaseRunner runner)
    {
        if (!runner.BeginGroup(GroupNames.Compute))
        {
            return;
        }

        RunComputeNumberCases(runner);
        RunComputeFlowCases(runner);
        RunComputeRenderCases(runner);
        RunComputeLanguageCases(runner);
        RunComputeBuiltinCases(runner);
        RunComputeMemoryCases(runner);
        RunComputeClassCases(runner);
        RunComputeComponentCases(runner);
    }

    private const string ComponentDocument = "当前计数：[[output:$计数]] 输入：[[output:输入]]\n\n"
                            + "::: run id=\"init\"\nLOAD r0, 0\nEMIT $计数, r0\n::: end run\n\n"
                            + "::: run id=\"btn_add\" type=\"prtui\" ui=\"button\" label=\"加一\" bind=\"$计数\" on=\"click:on_add\"\n::: end run\n\n"
                            + "::: run id=\"txt\" type=\"prtui\" ui=\"input\" label=\"数量\" bind=\"$计数\" on=\"change:on_echo,submit:on_echo\"\n::: end run\n\n"
                            + "::: run id=\"on_add\" sig=\"on_add(evt:Map)->Null\"\n"
                            + "LOADVAR r0, $计数\nLOAD r1, 1\nADD r2, r0, r1\nEMIT $计数, r2\nRETURN null\n::: end run\n\n"
                            + "::: run id=\"on_echo\" sig=\"on_echo(evt:Map)->Null\"\n"
                            + "MAP_GET r0, evt, \"value\"\nEMIT @输入, r0\nRETURN null\n::: end run\n";

    /// <summary>
    /// 交互组件与事件（15.8–15.10）：载荷键集、独立调用、失败不污染状态、未绑定事件。
    /// </summary>
    private static void RunComputeComponentCases(CaseRunner runner)
    {

        runner.Check("事件调用：载荷驱动处理器、状态跨调用累积、回显读绑定目标（15.9）", () =>
        {
            var doc = PrtParser.Parse(ComponentDocument, new PrtOptions { EnableComputation = true });
            var session = doc.Session ?? throw new InvalidOperationException(
                "没有建立计算会话：" + string.Join(" / ", doc.SortedDiagnostics.Select(d => d.Format())));
            AssertEqual("2", session.Components.Count.ToString(System.Globalization.CultureInfo.InvariantCulture), "组件数");
            AssertEqual("0", PortOf(doc, "计数"), "加载期只跑 init，处理器不参与加载执行");
            AssertEqual("0", session.Variables["计数"].ToDisplayText(), "计算变量初值");

            for (var i = 0; i < 2; i++)
            {
                if (!PrtComputation.TryRaise(doc, "click", "btn_add", PrtaValue.Null, out var raised) || !raised.Ok)
                {
                    throw new InvalidOperationException("点击调用失败：" + raised.DisplayText);
                }
            }

            AssertEqual("2", PortOf(doc, "计数"), "两次点击后端口");
            AssertEqual("2", session.Variables["计数"].ToDisplayText(), "两次点击后变量");
            return "组件 2 个 / 点击 2 次 → 2";
        });

        runner.Check("事件载荷：change 的 value 随交互送入处理器（15.9 第 1 条）", () =>
        {
            var doc = PrtParser.Parse(ComponentDocument, new PrtOptions { EnableComputation = true });
            if (!PrtComputation.TryRaise(doc, "change", "txt", PrtaValue.FromString("5"), out var raised) || !raised.Ok)
            {
                throw new InvalidOperationException("change 调用失败：" + raised.DisplayText);
            }

            AssertEqual("5", PortOf(doc, "输入"), "载荷 value 传到处理器");
            return "输入=5";
        });

        runner.Check("失败的事件调用不污染状态、未绑定事件报 E_UI（15.9 第 3 条、21.4.2）", () =>
        {
            const string failing = "值：[[output:值]]\n\n"
                                   + "::: run id=\"init\"\nLOAD r0, 7\nEMIT $计数, r0\nEMIT @值, r0\n::: end run\n\n"
                                   + "::: run id=\"b\" type=\"prtui\" ui=\"button\" label=\"坏\" bind=\"$计数\" on=\"click:on_bad\"\n::: end run\n\n"
                                   + "::: run id=\"on_bad\" sig=\"on_bad(evt:Map)->Null\"\nDIV r0, 1, 0\nEMIT $计数, r0\nRETURN null\n::: end run\n";
            var doc = PrtParser.Parse(failing, new PrtOptions { EnableComputation = true });
            var session = doc.Session ?? throw new InvalidOperationException("没有建立计算会话");
            if (PrtComputation.TryRaise(doc, "click", "b", PrtaValue.Null, out var raised) || raised.Ok)
            {
                throw new InvalidOperationException("除以零的处理器没有失败");
            }

            if (!raised.DisplayText.Contains("E_NUM", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("失败码不是 E_NUM：" + raised.DisplayText);
            }

            AssertEqual("7", PortOf(doc, "值"), "失败调用不改端口");
            AssertEqual("7", session.Variables["计数"].ToDisplayText(), "失败调用不改变量");

            if (PrtComputation.TryRaise(doc, "submit", "b", PrtaValue.Null, out var unbound) || !unbound.DisplayText.Contains("E_UI", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("未绑定事件未报 E_UI：" + unbound.DisplayText);
            }

            return "E_NUM 且状态不变；未绑定 → E_UI";
        });
        runner.Check("预览接线：组件块渲染为真实控件，点击控件即走一次事件调用（15.8 / 15.9）", () =>
        {
            var doc = PrtParser.Parse(ComponentDocument, new PrtOptions { EnableComputation = true });
            var style = new PreviewStyle(PrtTheme.BuiltIn("default", out _));
            var raised = 0;
            var builder = new VirtualPreviewBuilder(style)
            {
                ComponentLookup = block => PrtComputation.ComponentFor(doc, block),
                ComponentValue = component => PrtComputation.TryReadBinding(doc, component, out var value) ? value : null,
                RaiseEvent = (componentId, eventName, value) =>
                {
                    if (!PrtComputation.TryRaise(doc, eventName, componentId, value, out var result) || !result.Ok)
                    {
                        throw new InvalidOperationException("控件触发的事件调用失败：" + result.DisplayText);
                    }

                    raised++;
                },
            };

            var componentBlock = doc.Root.Children.OfType<ComputationBlock>()
                .FirstOrDefault(block => block.Header.Contains("btn_add", StringComparison.Ordinal));
            if (componentBlock is null)
            {
                throw new InvalidOperationException("文档里找不到组件块");
            }

            var element = builder.RenderBlock(componentBlock);
            var button = FindDescendant<System.Windows.Controls.Button>(element);
            if (button is null)
            {
                throw new InvalidOperationException("组件块没有渲染出按钮控件");
            }

            button.RaiseEvent(new System.Windows.RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
            AssertEqual("1", raised.ToString(System.Globalization.CultureInfo.InvariantCulture), "点击回调次数");
            AssertEqual("1", PortOf(doc, "计数"), "点击后变量呈现");
            return "按钮点击 → 计数器 1";
        });
    }

    /// <summary>在可视化树里找第一个指定类型的元素（控件断言用）。</summary>
    private static T? FindDescendant<T>(System.Windows.DependencyObject root) where T : System.Windows.DependencyObject
    {
        if (root is T match)
        {
            return match;
        }

        var count = System.Windows.Media.VisualTreeHelper.GetChildrenCount(root);
        for (var i = 0; i < count; i++)
        {
            if (FindDescendant<T>(System.Windows.Media.VisualTreeHelper.GetChild(root, i)) is { } found)
            {
                return found;
            }
        }

        // 尚未进入可视化树（未 measure）时，容器子元素还在逻辑树里，补一次。
        if (root is System.Windows.Controls.Panel panel)
        {
            foreach (System.Windows.UIElement child in panel.Children)
            {
                if (child is T typed)
                {
                    return typed;
                }
            }
        }

        return null;
    }

    /// <summary>读文档里某个端口（或 <c>[[output:$变量]]</c>）当前显示的文本。</summary>
    private static string PortOf(PrtDocument document, string portId)
    {
        var port = document.Root.Children.OfType<ParagraphBlock>()
            .SelectMany(p => p.Inlines)
            .OfType<OutputPortInline>()
            .FirstOrDefault(p => p.PortId == portId || p.IsVariable && p.VariableName == portId);
        return port?.Value ?? string.Empty;
    }

    /// <summary>
    /// 自定义类（13.13、15.13.3、20.7.3）：取标准正文的例子作断言，失败语义按 20.7.3 的清单逐条验。
    /// </summary>
    private static void RunComputeClassCases(CaseRunner runner)
    {
        runner.Check("类：NEW / SET / GET / CALL @类.方法（标准 13.13 的金额例）", () =>
        {
            const string text = "结果：[[output:结果]] 单位：[[output:单位]] 字段：[[output:字段]]\n\n"
                                + "::: class 金额(数值: Decimal, 单位: String)\n"
                                + ":: 规范()\nRETURN 单位\n:: end method\n"
                                + ":: 加倍(倍数: Decimal)\nMUL 数值, 数值, 倍数\nRETURN 数值\n:: end method\n"
                                + "::: end class\n\n"
                                + "::: run\nNEW r0, \"金额\"\nLOAD r9, 10\nSET r0, \"数值\", r9\nSET r0, \"单位\", \"元\"\n"
                                + "CALL @金额.规范, r1, r0\nLOAD r2, 2\nCALL @金额.加倍, r3, r0, r2\n"
                                + "EMIT @结果, r3\nEMIT @单位, r1\nGET r4, r0, \"数值\"\nEMIT @字段, r4\n::: end run\n";
            AssertEqual("20", PortText(text, "结果"), "加倍(2) 的返回值");
            AssertEqual("元", PortText(text, "单位"), "规范() 读字段后返回值");
            AssertEqual("20", PortText(text, "字段"), "方法体内 MUL 数值 写回的是同一个实例的字段");
            return "结果=20 / 单位=元 / 字段=20";
        });

        runner.Check("实例按引用共享、无 RETURN 时 rdst 保持原值、字段零值（13.13）", () =>
        {
            const string text = "零值：[[output:零值]] 引用：[[output:引用]] 保持：[[output:保持]]\n\n"
                                + "::: class 盒(内容: String)\n"
                                + ":: 装(值: String)\nSET this, \"内容\", 值\nRETURN 内容\n:: end method\n"
                                + ":: 无返回()\nNOP\n:: end method\n"
                                + "::: end class\n\n"
                                + "::: run\nNEW r0, \"盒\"\nGET r1, r0, \"内容\"\nEMIT @零值, r1\n"
                                + "LIST_NEW r2\nLIST_PUSH r2, r0\nLIST_GET r3, r2, 0\n"
                                + "CALL @盒.装, r4, r3, \"甲\"\nGET r5, r0, \"内容\"\nEMIT @引用, r5\n"
                                + "LOAD r6, 77\nCALL @盒.无返回, r6, r0\nEMIT @保持, r6\n::: end run\n";
            AssertEqual(string.Empty, PortText(text, "零值"), "String 字段零值为空串");
            AssertEqual("甲", PortText(text, "引用"), "经列表取回的是同一实例（写入可见）");
            AssertEqual("77", PortText(text, "保持"), "方法无 RETURN 时 rdst 不写 null");
            return "零值=（空） / 引用=甲 / 保持=77";
        });

        runner.Check("实例失败语义：接收者、字段、类型、类名（20.7.3）", () =>
        {
            const string receiver = "值：[[output:值]]\n\n"
                                    + "::: class 甲(x: Integer)\n:: 试()\nRETURN x\n:: end method\n::: end class\n"
                                    + "::: class 乙(y: Integer)\n::: end class\n\n"
                                    + "::: run\nNEW r0, \"乙\"\nCALL @甲.试, r1, r0\nEMIT @值, r1\n::: end run\n";
            RequireError(receiver, "E_CLASS", "接收者不是该类的实例");

            const string field = "值：[[output:值]]\n\n::: class 甲(x: Integer)\n::: end class\n\n"
                                 + "::: run\nNEW r0, \"甲\"\nGET r1, r0, \"y\"\nEMIT @值, r1\n::: end run\n";
            RequireError(field, "E_CLASS", "未知字段");

            const string type = "值：[[output:值]]\n\n::: class 甲(x: Integer)\n::: end class\n\n"
                                + "::: run\nNEW r0, \"甲\"\nLOAD r9, \"字\"\nSET r0, \"x\", r9\nEMIT @值, r9\n::: end run\n";
            RequireError(type, "E_TYPE", "字段类型不符");

            const string missing = "值：[[output:值]]\n\n"
                                   + "::: run\nNEW r0, \"不存在\"\nEMIT @值, r0\n::: end run\n";
            RequireStaticError(missing, "E_SIGNATURE", "NEW 的类名未声明");

            const string thisDest = "值：[[output:值]]\n\n::: class 甲(x: Integer)\n"
                                    + ":: 试()\nLOAD this, 1\n:: end method\n::: end class\n\n"
                                    + "::: run\nEMIT @值, 1\n::: end run\n";
            RequireStaticError(thisDest, "E_LEX", "this 作目的操作数");
            return "E_CLASS / E_CLASS / E_TYPE / E_SIGNATURE / E_LEX";
        });
    }

    /// <summary>
    /// 伪内存与指针（13.12、20.7.1、20.7.2）：地址基准取标准 13.12.2 的参考表，
    /// 其余断言取 13.12.3 的编码与 20.7.1 的失败清单。
    /// </summary>
    private static void RunComputeMemoryCases(CaseRunner runner)
    {
        runner.Check("地址由 (帧深, 分配序号, 对齐) 确定性生成（13.12.2 参考表）", () =>
        {
            const string text = "甲：[[output:甲]] 乙：[[output:乙]] 丙：[[output:丙]] 丁：[[output:丁]]\n\n"
                                + "::: run\nLOAD r0, 8\n"
                                + "MEM_ALLOC r1, r0, 1024\nMEM_ALLOC r2, r0, 1024\n"
                                + "MEM_ALLOC r3, r0, 1024\nMEM_ALLOC r4, r0, 1024\n"
                                + "EMIT @甲, r1\nEMIT @乙, r2\nEMIT @丙, r3\nEMIT @丁, r4\n::: end run\n";
            AssertEqual("3793792000", PortText(text, "甲"), "d=0,n=0,al=1024 应为 0xE220AC00");
            AssertEqual("2433363968", PortText(text, "乙"), "d=0,n=1,al=1024 应为 0x910A3000");
            AssertEqual("2539141120", PortText(text, "丙"), "d=0,n=2,al=1024 应为 0x97583800");
            AssertEqual("487266304", PortText(text, "丁"), "d=0,n=3,al=1024 应为 0x1D0B1800");
            return "0xE220AC00 / 0x910A3000 / 0x97583800 / 0x1D0B1800";
        });

        runner.Check("类型化往返：整数、字符串、日期、定点、布尔（13.12.3 编码）", () =>
        {
            const string text = "整：[[output:整]] 串：[[output:串]] 日：[[output:日]] 定：[[output:定]] 布：[[output:布]]\n\n"
                                + "::: run\nLOAD r0, 48\nMEM_ALLOC r1, r0\nLOAD r2, 1000\nMEM_STORE r1, 0, r2\n"
                                + "LOAD r2, \"甲乙\"\nMEM_STORE r1, 9, r2\n"
                                + "LOAD r2, @2026-09-13\nMEM_STORE r1, 24, r2\n"
                                + "LOAD r2, 0.50\nMEM_STORE r1, 33, r2\n"
                                + "LOAD r2, true\nMEM_STORE r1, 42, r2\n"
                                + "MEM_LOAD r3, r1, 0\nEMIT @整, r3\nMEM_LOAD r4, r1, 9\nEMIT @串, r4\n"
                                + "MEM_LOAD r5, r1, PTSIZE_DATE * 3\nEMIT @日, r5\nMEM_LOAD r6, r1, 33\nEMIT @定, r6\n"
                                + "MEM_LOAD r7, r1, 42\nEMIT @布, r7\n::: end run\n";
            AssertEqual("1000", PortText(text, "整"), "Integer 往返");
            AssertEqual("甲乙", PortText(text, "串"), "String 往返（标记 + 2 字节长度 + UTF-8）");
            AssertEqual("2026-09-13", PortText(text, "日"), "Date 往返");
            AssertEqual("0.50", PortText(text, "定"), "Decimal 往返（值 × 100 的整数域）");
            AssertEqual("true", PortText(text, "布"), "Boolean 往返");
            return "1000 / 甲乙 / 2026-09-13 / 0.50 / true";
        });

        runner.Check("失败语义：空指针、越界、重复释放、未写入处（13.12.4、13.12.5）", () =>
        {
            const string nullDeref = "值：[[output:值]]\n\n::: run\nVAR q: Null\nMEM_LOAD_B r0, q, 0\nEMIT @值, r0\n::: end run\n";
            RequireError(nullDeref, "E_MEM", "空指针解引用");

            const string outOfRange = "值：[[output:值]]\n\n::: run\nLOAD r0, 3\nMEM_ALLOC r1, r0\nMEM_LOAD_B r2, r1, 9\nEMIT @值, r2\n::: end run\n";
            RequireError(outOfRange, "E_MEM", "偏移越出块边界");

            const string doubleFree = "值：[[output:值]]\n\n::: run\nLOAD r0, 3\nMEM_ALLOC r1, r0\nMEM_FREE r1\nMEM_FREE r1\nEMIT @值, r1\n::: end run\n";
            RequireError(doubleFree, "E_MEM", "重复释放");

            const string unwritten = "值：[[output:值]]\n\n::: run\nLOAD r0, 8\nMEM_ALLOC r1, r0\nMEM_LOAD r2, r1, 0\nEMIT @值, r2\n::: end run\n";
            RequireError(unwritten, "E_MEM", "未写入处（标记 00）的类型化读取");

            return "四种非法访问都收敛为 E_MEM";
        });

        runner.Check("内存池：区块可复用，池地址与帧地址不得跨用（13.12.6、20.7.2）", () =>
        {
            const string text = "甲：[[output:甲]] 乙：[[output:乙]] 丙：[[output:丙]]\n\n"
                                + "::: run\nLOAD r0, 256\nPOOL_NEW r1, r0\nLOAD r2, 64\n"
                                + "POOL_ALLOC r3, r1, r2\nPOOL_ALLOC r4, r1, r2\n"
                                + "POOL_FREE r1, r3\nPOOL_ALLOC r5, r1, r2\n"
                                + "EMIT @甲, r3\nEMIT @乙, r4\nEMIT @丙, r5\n::: end run\n";
            AssertEqual("0", PortText(text, "甲"), "池内第一个区块");
            AssertEqual("64", PortText(text, "乙"), "池内第二个区块");
            AssertEqual("0", PortText(text, "丙"), "归还后再分配应取回刚归还的地址（LIFO）");

            const string crossUse = "值：[[output:值]]\n\n::: run\nLOAD r0, 256\nPOOL_NEW r1, r0\nLOAD r2, 64\n"
                                    + "POOL_ALLOC r3, r1, r2\nMEM_FREE r3\nEMIT @值, r3\n::: end run\n";
            RequireError(crossUse, "E_TYPE", "池地址交给 MEM_FREE");

            return "0 / 64 / 0；跨用报 E_TYPE";
        });

        runner.Check("布局常量按数值内联（13.12.3.1）", () =>
        {
            const string text = "甲：[[output:甲]] 乙：[[output:乙]] 丙：[[output:丙]] 丁：[[output:丁]]\n\n"
                                + "::: run\nEMIT @甲, PTSIZE_DATE\nEMIT @乙, PTSIZE_STRHEAD\n"
                                + "EMIT @丙, PTAG_OBJECT\nEMIT @丁, PTR_MAX\n::: end run\n";
            AssertEqual("8", PortText(text, "甲"), "PTSIZE_DATE");
            AssertEqual("3", PortText(text, "乙"), "PTSIZE_STRHEAD");
            AssertEqual("9", PortText(text, "丙"), "PTAG_OBJECT");
            AssertEqual("4294967295", PortText(text, "丁"), "PTR_MAX");
            return "8 / 3 / 9 / 4294967295";
        });
    }

    /// <summary>断言一份夹具运行失败且错误码为 <paramref name="code"/>。</summary>
    private static void RequireError(string text, string code, string what)
    {
        var shown = PortText(text, "值");
        if (!shown.Contains(code, StringComparison.Ordinal))
        {
            throw new InvalidOperationException(what + " 未报 " + code + "：" + shown);
        }
    }

    /// <summary>断言一份夹具在**静态校验**阶段就报出 <paramref name="code"/>（运行期错误不走这条）。</summary>
    private static void RequireStaticError(string text, string code, string what)
    {
        var document = PrtParser.Parse(text, new PrtOptions { EnableComputation = true });
        var found = document.SortedDiagnostics.FirstOrDefault(d => d.Code == code);
        if (found is null)
        {
            throw new InvalidOperationException(
                what + " 未报 " + code + "：" + string.Join(" / ", document.SortedDiagnostics.Select(d => d.Format())));
        }
    }

    /// <summary>
    /// 白名单函数（附录 B）：断言一律取标准正文里给过的例子，避免「实现自己当裁判」。
    /// </summary>
    private static void RunComputeBuiltinCases(CaseRunner runner)
    {
        runner.Check("format / str 的确定性模板与定点文本（附录 B B.2、B.4）", () =>
        {
            const string text = "甲：[[output:甲]] 乙：[[output:乙]] 丙：[[output:丙]]\n\n"
                                + "::: run\nLOAD r0, 1234567.891\nLOAD r1, \"%,.2f\"\nFORMAT r2, r0, r1\nEMIT @甲, r2\n"
                                + "LOAD r3, 0.30\nSTR r4, r3\nEMIT @乙, r4\n"
                                + "LOAD r5, \"%d\"\nFORMAT r6, r3, r5\nEMIT @丙, r6\n::: end run\n";
            AssertEqual("1,234,567.89", PortText(text, "甲"), "format(1234567.891,\"%,.2f\")");
            AssertEqual("0.30", PortText(text, "乙"), "str(0.30)");
            AssertEqual("0", PortText(text, "丙"), "format(0.30,\"%d\")");
            return "千分组 / 定点两位 / %d 取整";
        });

        runner.Check("日期运算按月尾收尾（附录 B B.5）", () =>
        {
            const string text = "甲：[[output:甲]] 乙：[[output:乙]] 丙：[[output:丙]]\n\n"
                                + "::: run\nDATE r0, \"2026-01-31\"\nLOAD r1, 1\nLOAD r2, \"month\"\n"
                                + "DATEADD r3, r0, r1, r2\nEMIT @甲, r3\n"
                                + "LOAD r4, 2024\nDATEISLEAP r5, r4\nEMIT @乙, r5\n"
                                + "LOAD r6, \"weekday\"\nDATEPART r7, r0, r6\nEMIT @丙, r7\n::: end run\n";
            AssertEqual("2026-02-28", PortText(text, "甲"), "2026-01-31 + 1 month");
            AssertEqual("true", PortText(text, "乙"), "dateIsLeap(2024)");
            AssertEqual("6", PortText(text, "丙"), "2026-01-31 是周六");
            return "月尾 / 闰年 / weekday";
        });

        runner.Check("集合变换：sort 稳定、filter 按表达式字符串筛选（附录 B B.3）", () =>
        {
            const string text = "甲：[[output:甲]] 乙：[[output:乙]]\n\n"
                                + "::: run\nLIST_NEW r0\nLOAD r1, 3\nLIST_PUSH r0, r1\n"
                                + "LOAD r1, 1\nLIST_PUSH r0, r1\nLOAD r1, 2\nLIST_PUSH r0, r1\n"
                                + "LOAD r2, \"desc\"\nSORT r3, r0, null, r2\nEMIT @甲, r3\n"
                                + "LOAD r4, \"x > 1\"\nFILTER r5, r0, r4\nEMIT @乙, r5\n::: end run\n";
            AssertEqual("3\n2\n1", PortText(text, "甲"), "sort desc");
            AssertEqual("3\n2", PortText(text, "乙"), "filter x > 1");
            return "sort desc + filter";
        });

        runner.Check("白名单不可扩展：宿主能力函数一律不认（17.4）", () =>
        {
            var options = new PrtOptions { EnableComputation = true };
            var host = PrtParser.Parse("值：[[output:值]]\n\n::: run\nCLOCKNOW r0\nEMIT @值, r0\n::: end run\n", options);
            if (!host.SortedDiagnostics.Any(d => d.Code == "E_LEX" && d.Severity == DiagnosticSeverity.Error))
            {
                throw new InvalidOperationException("CLOCKNOW 应被当作未知操作码拒绝："
                                                    + string.Join(" / ", host.SortedDiagnostics.Select(d => d.Format())));
            }

            var featured = PrtParser.Parse("值：[[output:值]]\n\n::: run\nLOAD r0, \"ab\"\nUPPER r1, r0\nEMIT @值, r1\n::: end run\n", options);
            if (featured.Diagnostics.HasErrors)
            {
                throw new InvalidOperationException("附录 B 函数被拒："
                                                    + string.Join(" / ", featured.SortedDiagnostics.Select(d => d.Format())));
            }

            return "CLOCKNOW 报 E_LEX，UPPER 正常";        });
    }

    /// <summary>
    /// 语言标识与词法（5.7 / 6.0 / 12.1 / 15.13.3）：DRT 版的写法能不能真的跑起来。
    /// </summary>
    private static void RunComputeLanguageCases(CaseRunner runner)
    {
        runner.Check("三种注释形态：`;`、`#`、`<-- -->`（含跨行与行内）都不进指令流（5.7）", () =>
        {
            const string text = "和：[[output:和]] 串：[[output:串]]\n\n"
                                + "::: run\n; 分号行注释\nLOAD r0, 3\n# 井号行注释\nLOAD r1, 4\n"
                                + "<-- 跨行块注释\n   第二行仍在注释内 -->\nADD r0, r0, r1 <-- 行内块注释 -->\nEMIT @和, r0\n::: end run\n\n"
                                + "::: run\nLOAD r2, \"a#b\"\nEMIT @串, r2\n::: end run\n";
            var sum = PortText(text, "和");
            var literal = PortText(text, "串");
            AssertEqual("7", sum, "三种注释并存时求和");
            AssertEqual("a#b", literal, "字符串内的井号被误当成注释");
            return $"和={sum}，串={literal}";
        });

        runner.Check("块注释未闭合报 E_LEX（5.7），不得静默吞掉余下源文本", () =>
        {
            const string text = "值：[[output:值]]\n\n::: run\nLOAD r0, 1\n<-- 没有闭合\nEMIT @值, r0\n::: end run\n";
            var document = PrtParser.Parse(text, new PrtOptions { EnableComputation = true });
            if (!document.SortedDiagnostics.Any(d => d.Code == "E_LEX" && d.Message.Contains("块注释未闭合", StringComparison.Ordinal)))
            {
                throw new InvalidOperationException("未闭合块注释未报 E_LEX：" + string.Join(" / ", document.SortedDiagnostics.Select(d => d.Format())));
            }

            return document.SortedDiagnostics.First(d => d.Code == "E_LEX").Format();
        });

        runner.Check("`lang=\"pja\"` 与旧值 `lang=\"prt\"` 等价执行；`lang=\"psl\"` 按 11 章降级不报错（6.0 / 21.8）", () =>
        {
            var pja = PortText("值：[[output:值]]\n\n::: run lang=\"pja\"\nLOAD r0, 5\nEMIT @值, r0\n::: end run\n", "值");
            var legacy = PortText("值：[[output:值]]\n\n::: run lang=\"prt\"\nLOAD r0, 5\nEMIT @值, r0\n::: end run\n", "值");
            AssertEqual("5", pja, "lang=pja");
            AssertEqual("5", legacy, "旧值 lang=prt");

            const string pslText = "值：[[output:值]]\n\n::: run lang=\"psl\"\nStruct S { a: Integer }\n::: end run\n";
            var pslDoc = PrtParser.Parse(pslText, new PrtOptions { EnableComputation = true });
            if (pslDoc.SortedDiagnostics.Any(d => d.Severity == DiagnosticSeverity.Error))
            {
                throw new InvalidOperationException("未实现的后端不该报致命错误：" + string.Join(" / ", pslDoc.SortedDiagnostics.Select(d => d.Format())));
            }

            return $"pja={pja} / prt={legacy} / psl 零错误";
        });

        runner.Check("`::: class` 类块被识别并按源码呈现，不报未知块类型（15.13.3）", () =>
        {
            const string text = "前言。\n\n::: class 计数器(起始: Integer)\n:: 加一(步长: Integer)\nLOAD r0, 1\n:: end method\n::: end class\n\n结语。\n";
            var document = PrtParser.Parse(text, new PrtOptions());
            if (document.SortedDiagnostics.Any(d => d.Code == PrtDiagnosticCodes.UnknownBlockType))
            {
                throw new InvalidOperationException("类块被当成未知块类型：" + string.Join(" / ", document.SortedDiagnostics.Select(d => d.Format())));
            }

            if (document.Diagnostics.HasErrors)
            {
                throw new InvalidOperationException("类块产生错误级诊断：" + string.Join(" / ", document.SortedDiagnostics.Select(d => d.Format())));
            }

            var html = HtmlRenderer.Render(document);
            if (!html.Contains("::: class", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("类块源码未落到导出结果里");
            }

            return "零错误，类体按源码输出";
        });
    }

    /// <summary>定点数与修约（12.2.1）：数值语义的口径全在这两条上。</summary>
    private static void RunComputeNumberCases(CaseRunner runner)
    {
        runner.Check("定点数：0.1 + 0.2 = 0.30，3.14 × 2 = 6.28（12.2.1）", () =>
        {
            const string text = "和：[[output:和]]\n\n::: run\nLOAD r0, 0.1\nLOAD r1, 0.2\nADD r2, r0, r1\nEMIT @和, r2\n::: end run\n";
            var port = PortText(text, "和");
            AssertEqual("0.30", port, "0.1 + 0.2");

            const string text2 = "积：[[output:积]]\n\n::: run\nLOAD r0, 3.14\nLOAD r1, 2\nMUL r2, r0, r1\nEMIT @积, r2\n::: end run\n";
            var product = PortText(text2, "积");
            AssertEqual("6.28", product, "3.14 × 2");
            return $"{port} / {product}";
        });

        runner.Check("字形修约：2.675 → 2.68、2.665 → 2.66（就近取偶）", () =>
        {
            const string text = "甲：[[output:甲]] 乙：[[output:乙]]\n\n"
                                + "::: run\nLOAD r0, 2.675\nEMIT @甲, r0\nLOAD r1, 2.665\nEMIT @乙, r1\n::: end run\n";
            var up = PortText(text, "甲");
            var down = PortText(text, "乙");
            AssertEqual("2.68", up, "2.675 修约");
            AssertEqual("2.66", down, "2.665 修约");
            return $"{up} / {down}";
        });
    }

    /// <summary>失败语义、端口序列与 14 章控制流 / 函数。</summary>
    private static void RunComputeFlowCases(CaseRunner runner)
    {
        runner.Check("致命错误时本次运行不产生任何输出（21.4.2 原子性），失败端口显示错误（15.11.3）", () =>
        {
            const string text = "好：[[output:好]] 错：[[output:错]] 空：[[output:空]]\n\n"
                                + "::: run\nLOAD r0, 7\nEMIT @好, r0\n::: end run\n\n"
                                + "::: run\nDIV r0, 7, 0\nEMIT @错, r0\n::: end run\n";
            var good = PortText(text, "好");
            var bad = PortText(text, "错");
            var empty = PortText(text, "空");

            // 21.4.2：错误发生在 ⑥ 之前，本次运行的所有输出（含此前成功块）一并丢弃。
            AssertEqual(string.Empty, good, "此前的成功块（原子性要求一并丢弃）");
            if (!bad.Contains("E_NUM", StringComparison.Ordinal) || !bad.StartsWith("[错误]", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("失败端口未按 15.11.3 显示错误：" + bad);
            }

            AssertEqual(string.Empty, empty, "未写端口（15.5：0 项为空列表）");
            return $"好=（已丢弃），错={bad}，空=（空白）";
        });

        runner.Check("多值每值一行、映射键按码点升序（15.11.2）", () =>
        {
            const string text = "多：[[output:多]]\n\n映：[[output:映]]\n\n"
                                + "::: run\nLOAD r0, 1\nEMIT @多, r0\nLOAD r1, 2\nEMIT @多, r1\n"
                                + "VAR m: Map\nMAP_NEW m\nMAP_SET m, \"名称\", \"乙\"\nMAP_SET m, \"价格\", 100\nEMIT @映, m\n::: end run\n";
            var many = PortText(text, "多");
            AssertEqual("1\n2", many, "多值端口");

            var map = PortText(text, "映");
            var expected = "价格: 100\n名称: 乙";
            AssertEqual(expected, map, "映射显示");
            return many.Replace("\n", "⏎", StringComparison.Ordinal) + " / " + map.Replace("\n", "⏎", StringComparison.Ordinal);
        });

        runner.Check("控制流：WHILE 累加、IF 分支、BREAK 跳出（14.5）", () =>
        {
            const string text = "和：[[output:和]] 断：[[output:断]]\n\n"
                                + "::: run\nVAR i: Integer = 0\nVAR s: Integer = 0\n"
                                + "WHILE i, <, 10\nADD s, s, i\nADD i, i, 1\nENDWHILE\nEMIT @和, s\n"
                                + "VAR k: Integer = 0\nWHILE k, <, 100\nADD k, k, 1\nIF k, ==, 3\nBREAK\nENDIF\nENDWHILE\nEMIT @断, k\n::: end run\n";
            var sum = PortText(text, "和");
            var broken = PortText(text, "断");
            AssertEqual("45", sum, "0+1+…+9");
            AssertEqual("3", broken, "BREAK 在 k=3 跳出");
            return $"和={sum}，断={broken}";
        });

        runner.Check("函数：`::: func` + CALL/RETURN 取回返回值（14.6）", () =>
        {
            const string text = "值：[[output:值]]\n\n::: run\nCALL @三倍, r0, 7\nEMIT @值, r0\n::: end run\n\n"
                                + "::: func 三倍(x)\nMUL r0, x, 3\nRETURN r0\n::: end func\n";
            var value = PortText(text, "值");
            AssertEqual("21", value, "三倍(7)");
            return value;
        });
    }

    /// <summary>解析期判定、资源限额，以及四个渲染面上的就地显示。</summary>
    private static void RunComputeRenderCases(CaseRunner runner)
    {
        runner.Check("`::: set` 报 PRT0021（12 章「唯一计算原则」）", () =>
        {
            var document = PrtParser.Parse("::: set 分数 = 85\n\n正文。\n", new PrtOptions { EnableComputation = true });
            var codes = string.Join(",", document.SortedDiagnostics.Select(d => d.Code));
            if (!document.SortedDiagnostics.Any(d => d.Code == PrtDiagnosticCodes.ComputationSyntax
                                                     && d.Severity == DiagnosticSeverity.Error))
            {
                throw new InvalidOperationException("`::: set` 未报 PRT0021：" + codes);
            }

            return "PRT0021 已报";
        });

        runner.Check("端口重复声明报 PRT0020（15.2 文档作用域唯一）", () =>
        {
            var document = PrtParser.Parse("一：[[output:甲]]\n\n二：[[output:甲]]\n\n::: run\nLOAD r0, 1\nEMIT @甲, r0\n::: end run\n",
                new PrtOptions { EnableComputation = true });
            if (!document.SortedDiagnostics.Any(d => d.Code == PrtDiagnosticCodes.ComputationPort))
            {
                throw new InvalidOperationException("重复声明未报 PRT0020："
                                                    + string.Join(",", document.SortedDiagnostics.Select(d => d.Code)));
            }

            return "PRT0020 已报";
        });

        runner.Check("预算耗尽报 E_RESOURCE 并显示在端口上（18.1）", () =>
        {
            const string text = "值：[[output:值]]\n\n::: run\nVAR i: Integer = 0\n"
                                + "WHILE i, <, 100000000\nADD i, i, 1\nENDWHILE\nEMIT @值, i\n::: end run\n";
            var document = PrtParser.Parse(text, new PrtOptions { EnableComputation = true });
            var port = document.Root.Children.OfType<ParagraphBlock>()
                .SelectMany(p => p.Inlines)
                .OfType<OutputPortInline>()
                .FirstOrDefault();
            if (port is null || port.Value is null || !port.Value.Contains("E_RESOURCE", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("超预算未收敛成 E_RESOURCE 显示：" + (port?.Value ?? "（无端口）"));
            }

            return port.Value;
        });

        runner.Check("屏上预览（WPF FlowDocument）就地显示结果（15.11）", () =>
        {
            const string text = "合计：[[output:合计]]\n\n::: run\nLOAD r0, 0.1\nLOAD r1, 0.2\nADD r2, r0, r1\nEMIT @合计, r2\n::: end run\n";
            var document = PrtParser.Parse(text, new PrtOptions { EnableComputation = true });
            var preview = new PreviewBuilder(new PreviewStyle(PrtTheme.BuiltIn("default", out _))).Build(document);
            var shown = new TextRange(preview.Document.ContentStart, preview.Document.ContentEnd).Text;
            if (!shown.Contains("0.30", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("屏上预览未显示计算结果：" + shown.Trim());
            }

            if (shown.Contains("output:合计", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("屏上预览仍在显示端口原文：" + shown.Trim());
            }

            return "预览文本＝「" + shown.Trim().Replace("\r\n", " ", StringComparison.Ordinal) + "」";
        });

        runner.Check("HTML 导出就地显示结果（15.11）；关掉计算则退回 `output:ID`（11.2）", () =>
        {
            const string text = "合计：[[output:合计]]\n\n::: run\nLOAD r0, 0.1\nLOAD r1, 0.2\nADD r2, r0, r1\nEMIT @合计, r2\n::: end run\n";
            var on = PrtParser.Parse(text, new PrtOptions { EnableComputation = true });
            var html = HtmlRenderer.Render(on);
            if (!html.Contains("prt-output", StringComparison.Ordinal) || !html.Contains("0.30", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("HTML 未就地显示结果");
            }

            var off = PrtParser.Parse(text, new PrtOptions());
            var plain = PlainTextRenderer.Render(off);
            if (!plain.Contains("output:合计", StringComparison.Ordinal))
            {
                throw new InvalidOperationException("关闭计算后未按 11.2 降级：" + plain.Trim());
            }

            return $"打开：就地 0.30（HTML {html.Length} 字符）；关闭：{plain.Trim()}";
        });
    }

    /// <summary>
    /// 按端口 id 取就地显示的文本（走真实解析 + 计算阶段，不绕近路）。
    /// 运行失败本身会带一条 PRT0022 —— 那正是要断言的现象，所以只把**其它**错误当夹具问题。
    /// </summary>
    private static string PortText(string text, string portId)
    {
        var document = PrtParser.Parse(text, new PrtOptions { EnableComputation = true });
        var unexpected = document.SortedDiagnostics.FirstOrDefault(d => d.Severity == DiagnosticSeverity.Error
                                                                      && d.Code != PrtDiagnosticCodes.ComputationFailed);
        if (unexpected is not null)
        {
            throw new InvalidOperationException("夹具本身解析失败：" + unexpected.Format());
        }

        var port = document.Root.Children.OfType<ParagraphBlock>()
            .SelectMany(p => p.Inlines)
            .OfType<OutputPortInline>()
            .FirstOrDefault(p => p.PortId == portId || p.IsVariable && p.VariableName == portId);
        if (port is null)
        {
            throw new InvalidOperationException("文档里找不到端口「" + portId + "」");
        }

        return port.Value ?? string.Empty;
    }
}
