using Prt.Prta.Engine.Runtime;

namespace Prt.Prta.Engine.Compiler;

/// <summary>
/// 自定义类声明的解析（13.13、15.13.3）：头行 → 类名 + 字段表，两字符围栏 → 方法表。
/// <para>
/// 这里只做**声明**的解析与形态校验：类名、字段名、方法名、类型名、初值形态、个数上限。
/// 方法体是不是合法指令流由 <see cref="PrtaAnalyzer"/> 在分析阶段判定（方法体与运行块同构）。
/// </para>
/// </summary>
internal static class PrtaClassParser
{
    /// <summary>字段类型允许的取值（13.13：13.1 的类型名，<c>Pointer</c> 除外）。</summary>
    public static readonly string[] FieldTypes =
    {
        "Null", "Boolean", "Integer", "Decimal", "String", "Date", "List", "Map", "Object",
    };

    private const int MaxFields = 16;
    private const int MaxMethods = 16;
    private const int MaxParams = 8;

    /// <summary>取类名：头行 <c>::: class 名称(…)</c> 中 <c>()</c> 之前的部分。</summary>
    public static string ReadName(string body)
    {
        var header = HeaderOf(body);
        var open = header.IndexOf('(', StringComparison.Ordinal);
        var name = open < 0 ? header : header[..open];
        return name.Trim();
    }

    /// <summary>解析一个类声明块；头行无法识别时返回 <c>null</c>（诊断已记录）。</summary>
    /// <param name="source">块体与行号。</param>
    /// <param name="takenNames">文档作用域内已占用的名字（块 id、函数名、白名单操作码、已声明的类名）。</param>
    /// <param name="functions">白名单函数映射（方法体解析用）。</param>
    /// <param name="diagnostics">诊断袋。</param>
    public static PrtaClass? Parse(
        PrtaClassSource source,
        IReadOnlySet<string> takenNames,
        IReadOnlyDictionary<string, string> functions,
        List<PrtaDiagnostic> diagnostics)
    {
        var lines = source.Body.Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n').Split('\n');
        var header = HeaderOf(source.Body);
        var open = header.IndexOf('(', StringComparison.Ordinal);
        var close = header.LastIndexOf(')');
        var name = ReadName(source.Body);

        if (name.Length == 0 || open < 0 || close < open || !PrtaParser.IsIdentifier(name))
        {
            diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", name, 1,
                "类声明头行必须是 `::: class 名称(字段: 类型, …)`：" + lines[0].Trim()));
            return null;
        }

        if (takenNames.Contains(name))
        {
            diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", name, 1,
                "类名与文档中已有的块 id、函数名、白名单函数名或类名重复：" + name));
        }

        var cls = new PrtaClass(name);
        ParseFields(cls, header[(open + 1)..close], diagnostics);
        ParseMethods(cls, lines, diagnostics);
        return cls;
    }

    private static string HeaderOf(string body)
    {
        var text = (body ?? string.Empty).Replace("\r\n", "\n", StringComparison.Ordinal).Replace('\r', '\n');
        var first = text.Split('\n')[0].Trim();
        return first.TrimStart(':').Trim() is { } stripped && stripped.StartsWith("class", StringComparison.Ordinal)
            ? stripped[5..].Trim()
            : string.Empty;
    }

    /// <summary>字段表：`名: 类型 [= 立即数]`，逗号分隔。</summary>
    private static void ParseFields(
        PrtaClass cls,
        string fieldText,
        List<PrtaDiagnostic> diagnostics)
    {
        var declarations = SplitTopLevel(fieldText);
        if (declarations.Count == 0)
        {
            diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", cls.Name, 1, "类至少需要一个字段（13.13）：" + cls.Name));
            return;
        }

        if (declarations.Count > MaxFields)
        {
            diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", cls.Name, 1,
                "字段数 " + declarations.Count.ToString(System.Globalization.CultureInfo.InvariantCulture)
                + " 超过上限 16（18.1）：" + cls.Name));
        }

        foreach (var declaration in declarations)
        {
            var equals = declaration.IndexOf('=', StringComparison.Ordinal);
            var head = equals < 0 ? declaration : declaration[..equals];
            var initText = equals < 0 ? null : declaration[(equals + 1)..].Trim();
            var colon = head.IndexOf(':', StringComparison.Ordinal);
            if (colon < 0)
            {
                diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", cls.Name, 1, "字段声明缺少类型：" + declaration));
                continue;
            }

            var fieldName = head[..colon].Trim();
            var typeName = head[(colon + 1)..].Trim();
            if (!PrtaParser.IsIdentifier(fieldName))
            {
                diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", cls.Name, 1, "字段名不是合法标识符：" + fieldName));
                continue;
            }

            if (cls.FindField(fieldName) is not null)
            {
                diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", cls.Name, 1, "字段名在类内重复：" + fieldName));
                continue;
            }

            if (string.Equals(fieldName, cls.Name, StringComparison.Ordinal)
                || string.Equals(fieldName, "this", StringComparison.Ordinal)
                || PrtaLayout.TryResolve(fieldName, out _))
            {
                diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", cls.Name, 1,
                    "字段名不得与类名、this、布局常量或文档内其它名字重复：" + fieldName));
                continue;
            }

            if (!FieldTypes.Contains(typeName, StringComparer.Ordinal))
            {
                diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", cls.Name, 1,
                    "字段类型必须是 13.1 的类型名之一（Pointer 与其它类不得作字段类型）：" + typeName));
                continue;
            }

            var init = ParseFieldInit(initText, typeName, cls.Name, fieldName, diagnostics);
            cls.Fields.Add(new PrtaField(fieldName, typeName, init));
        }
    }

    /// <summary>字段初值：只能是立即数，且与字段类型相容（15.13.3）。</summary>
    private static PrtaValue? ParseFieldInit(
        string? initText,
        string typeName,
        string className,
        string fieldName,
        List<PrtaDiagnostic> diagnostics)
    {
        if (initText is null)
        {
            return null;
        }

        var operand = PrtaParser.ClassifyOperand(initText);
        if (operand is not { Kind: OperandKind.Immediate })
        {
            diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", className, 1,
                "字段初值只能是立即数（15.13.3）：" + fieldName + " = " + initText));
            return null;
        }

        PrtaValue value;
        try
        {
            value = PrtaLiterals.Decode(operand.Value);
        }
        catch (PrtaRuntimeException)
        {
            diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", className, 1,
                "字段初值不是合法立即数：" + fieldName + " = " + initText));
            return null;
        }

        if (!PrtaField.Accepts(typeName, value))
        {
            diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", className, 1,
                "字段初值类型与声明类型不符：" + fieldName + ": " + typeName + " = " + initText));
            return null;
        }

        return value;
    }

    /// <summary>方法表：`:: 方法名(形参…)` … `:: end method`，方法体按源码行保留。</summary>
    private static void ParseMethods(
        PrtaClass cls,
        IReadOnlyList<string> lines,
        List<PrtaDiagnostic> diagnostics)
    {
        PrtaMethod? current = null;
        var body = new List<string>();
        for (var i = 1; i < lines.Count; i++)
        {
            var trimmed = lines[i].Trim();
            if (trimmed.Length == 0)
            {
                body.Add(lines[i]);
                continue;
            }

            if (trimmed.StartsWith("::: end class", StringComparison.Ordinal)
                || string.Equals(trimmed, ":::", StringComparison.Ordinal))
            {
                break;
            }

            // 15.13.3：类块不得嵌套类块。
            if (trimmed.StartsWith("::: class", StringComparison.Ordinal))
            {
                diagnostics.Add(new PrtaDiagnostic("E_LEX", cls.Name, i + 1,
                    "类块不得嵌套 `::: class`：" + trimmed));
                continue;
            }

            if (!trimmed.StartsWith("::", StringComparison.Ordinal))
            {
                if (current is null)
                {
                    diagnostics.Add(new PrtaDiagnostic("E_LEX", cls.Name, i + 1,
                        "类体内只允许方法声明（15.13.3）：" + trimmed));
                }
                else
                {
                    body.Add(lines[i]);
                }

                continue;
            }

            var fence = trimmed.TrimStart(':').Trim();
            if (fence.StartsWith("end method", StringComparison.Ordinal))
            {
                CloseMethod(cls, current, body);
                current = null;
                body = [];
                continue;
            }

            if (current is not null)
            {
                diagnostics.Add(new PrtaDiagnostic("E_LEX", cls.Name, i + 1,
                    "方法体内不得再开 `::` 围栏（缺少 `:: end method`）：" + trimmed));
                continue;
            }

            current = OpenMethod(cls, fence, i, diagnostics);
        }

        if (current is not null)
        {
            diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", cls.Name, lines.Count,
                "方法缺少 `:: end method`：" + current.Name));
            CloseMethod(cls, current, body);
        }
    }

    private static PrtaMethod? OpenMethod(PrtaClass cls, string fence, int index, List<PrtaDiagnostic> diagnostics)
    {
        var open = fence.IndexOf('(', StringComparison.Ordinal);
        var close = fence.LastIndexOf(')');
        var name = (open < 0 ? fence : fence[..open]).Trim();
        if (!PrtaParser.IsIdentifier(name))
        {
            diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", cls.Name, index + 1, "方法名不是合法标识符：" + name));
            return null;
        }

        if (cls.FindMethod(name) is not null)
        {
            diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", cls.Name, index + 1, "方法名在类内重复：" + name));
            return null;
        }

        if (cls.Methods.Count >= MaxMethods)
        {
            diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", cls.Name, index + 1, "方法数超过上限 16（18.1）：" + cls.Name));
        }

        var parameters = new List<string>();
        var paramText = open < 0 || close < open ? string.Empty : fence[(open + 1)..close];
        foreach (var raw in SplitTopLevel(paramText))
        {
            var parameter = raw.Trim();
            if (parameter.Length == 0)
            {
                continue;
            }

            // 形参可带类型标注（15.13.3 的示范：`:: 加倍(倍数: Decimal)`），名字取冒号之前。
            var colon = parameter.IndexOf(':', StringComparison.Ordinal);
            if (colon > 0)
            {
                var typeName = parameter[(colon + 1)..].Trim();
                if (typeName.Length > 0 && !FieldTypes.Contains(typeName, StringComparer.Ordinal))
                {
                    diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", cls.Name, index + 1,
                        "形参类型必须是 13.1 的类型名之一：" + parameter));
                }

                parameter = parameter[..colon].Trim();
            }

            if (!PrtaParser.IsIdentifier(parameter))
            {
                diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", cls.Name, index + 1, "形参名不是合法标识符：" + parameter));
                continue;
            }

            if (parameters.Contains(parameter, StringComparer.Ordinal))
            {
                diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", cls.Name, index + 1, "形参名重复：" + parameter));
                continue;
            }

            parameters.Add(parameter);
        }

        if (parameters.Count > MaxParams)
        {
            diagnostics.Add(new PrtaDiagnostic("E_SIGNATURE", cls.Name, index + 1,
                "形参个数 " + parameters.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + " 超过上限 8："
                + name));
        }

        return new PrtaMethod(name, parameters, [], index);
    }

    private static void CloseMethod(PrtaClass cls, PrtaMethod? method, List<string> body)
    {
        if (method is null)
        {
            return;
        }

        if (cls.FindMethod(method.Name) is null)
        {
            cls.Methods.Add(method);
        }

        method.BodyLines.AddRange(body);
    }

    /// <summary>按逗号切分，括号与引号内的逗号不切（字段/形参表都用同一个切法）。</summary>
    private static List<string> SplitTopLevel(string text)
    {
        var result = new List<string>();
        var depth = 0;
        var inString = false;
        var start = 0;
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (c == '"')
            {
                inString = !inString;
                continue;
            }

            if (inString)
            {
                continue;
            }

            switch (c)
            {
                case '(' or '[':
                    depth++;
                    break;
                case ')' or ']':
                    depth--;
                    break;
                case ',' when depth == 0:
                    result.Add(text[start..i].Trim());
                    start = i + 1;
                    break;
            }
        }

        if (text[start..].Trim().Length > 0)
        {
            result.Add(text[start..].Trim());
        }

        return result;
    }
}
