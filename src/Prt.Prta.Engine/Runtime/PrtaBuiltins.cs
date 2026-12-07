using System.Globalization;
using System.Numerics;
using System.Text;

namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 白名单函数（DRT 标准附录 B）。受限运行里唯一允许调用的宿主能力集合。
/// <para>
/// **为什么单独成文件**：白名单是「能力边界」本身——列在这里的每个函数都是作者能碰到的全部宿主面。
/// 把它散在解释器里，边界就变成了「谁记得」；集中一处，才能对照附录 B 逐行核对、也才能在上位标准
/// 升版时看出增删了哪几个（17.4：白名单只随标准版本变更，实现不得私自扩容）。
/// </para>
/// <para>
/// **确定性**：全部函数不读时钟、不用随机数、不碰文件与网络、不依赖区域设置（17.3）。数值一律走
/// 12.2.1 的定点语义，日期一律按公历，字符串比较一律 <see cref="StringComparison.Ordinal"/>。
/// </para>
/// </summary>
internal static class PrtaBuiltins
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    /// <summary>非法实参个数（诊断用）。</summary>
    internal static readonly IReadOnlyDictionary<string, (int Min, int Max)> Arities =
        new Dictionary<string, (int, int)>(StringComparer.Ordinal)
        {
            // B.1 数值
            ["abs"] = (1, 1), ["round"] = (1, 1), ["floor"] = (1, 1), ["ceil"] = (1, 1),
            ["min"] = (2, 64), ["max"] = (2, 64), ["clamp"] = (3, 3), ["sum"] = (1, 1),
            ["avg"] = (1, 1), ["mod"] = (2, 2),
            // B.2 字符串
            ["length"] = (1, 1), ["upper"] = (1, 1), ["lower"] = (1, 1), ["strip"] = (1, 1),
            ["trim"] = (1, 1), ["substring"] = (3, 3), ["startsWith"] = (2, 2), ["endsWith"] = (2, 2),
            ["contains"] = (2, 2), ["split"] = (2, 2), ["join"] = (2, 2), ["replace"] = (3, 3),
            ["indexOf"] = (2, 2), ["lastIndexOf"] = (2, 2), ["padStart"] = (2, 3), ["padEnd"] = (2, 3),
            ["repeat"] = (2, 2), ["format"] = (2, 2),
            // B.3 集合
            ["range"] = (2, 2), ["keys"] = (1, 1), ["values"] = (1, 1), ["size"] = (1, 1),
            ["first"] = (1, 1), ["last"] = (1, 1), ["get"] = (3, 3), ["concat"] = (2, 2),
            ["reverse"] = (1, 1), ["unique"] = (1, 1), ["sort"] = (1, 3), ["filter"] = (2, 2),
            ["map"] = (2, 2), ["push"] = (2, 2), ["insert"] = (3, 3), ["setAt"] = (3, 3),
            ["removeAt"] = (2, 2), ["mapSet"] = (3, 3), ["mapRemove"] = (2, 2),
            // B.4 类型与通用
            ["type"] = (1, 1), ["str"] = (1, 1), ["bool"] = (1, 1), ["isNull"] = (1, 1),
            ["default"] = (2, 2),
            // B.5 日期时间
            ["date"] = (1, 1), ["dateFormat"] = (2, 2), ["dateAdd"] = (3, 3), ["dateDiff"] = (3, 3),
            ["datePart"] = (2, 2), ["dateIsLeap"] = (1, 1),
        };

    /// <summary>是否为附录 B 的白名单函数（原名小写）。</summary>
    internal static bool IsKnown(string name) => Arities.ContainsKey(name);

    /// <summary>
    /// 调用白名单函数。实参个数、类型与范围错误分别抛 <c>E_LEX</c> / <c>E_TYPE</c> / <c>E_NUM</c>，
    /// 预算类错误抛 <c>E_RESOURCE</c>（15.11.3 由端口显示为 <c>[错误] E_XXX: …</c>）。
    /// </summary>
    internal static PrtaValue Invoke(string name, IReadOnlyList<PrtaValue> args)
    {
        if (!Arities.TryGetValue(name, out var arity))
        {
            throw new PrtaRuntimeException("E_WHITELIST", "调用了非白名单函数：" + name);
        }

        if (args.Count < arity.Min || args.Count > arity.Max)
        {
            throw new PrtaRuntimeException(
                "E_LEX",
                name + " 的实参个数应为 " + Range(arity) + "，实际 " + args.Count.ToString(Invariant));
        }

        return Numeric(name, args) ?? Text(name, args) ?? Collection(name, args)
            ?? General(name, args) ?? DateValue(name, args)
            ?? throw new PrtaRuntimeException("E_WHITELIST", "调用了非白名单函数：" + name);
    }

    /// <summary>B.1 数值（附录 B）。</summary>
    private static PrtaValue? Numeric(string name, IReadOnlyList<PrtaValue> args) => name switch
    {
            "abs" => Abs(args[0]),
            "round" => FromBigInteger(RoundToInteger(args[0], RoundMode.NearestEven)),
            "floor" => FromBigInteger(RoundToInteger(args[0], RoundMode.Floor)),
            "ceil" => FromBigInteger(RoundToInteger(args[0], RoundMode.Ceiling)),
            "min" => Extreme(args, wantMax: false),
            "max" => Extreme(args, wantMax: true),
            "clamp" => Clamp(args),
            "sum" => SumOf(args[0]),
            "avg" => AverageOf(args[0]),
            "mod" => PrtaArithmetic.Modulo(args[0], args[1]),
        _ => null,
    };

    /// <summary>B.2 字符串（附录 B）。</summary>
    private static PrtaValue? Text(string name, IReadOnlyList<PrtaValue> args) => name switch
    {
            "length" => LengthOf(args[0]),
            "upper" => PrtaValue.FromString(RequireString(args[0], "upper").ToUpperInvariant()),
            "lower" => PrtaValue.FromString(RequireString(args[0], "lower").ToLowerInvariant()),
            "strip" => PrtaValue.FromString(RequireString(args[0], "strip").Trim()),
            "trim" => PrtaValue.FromString(RequireString(args[0], "trim").Trim()),
            "substring" => Substring(args),
            "startsWith" => PrtaValue.FromBoolean(RequireString(args[0], "startsWith")
                .StartsWith(RequireString(args[1], "startsWith"), StringComparison.Ordinal)),
            "endsWith" => PrtaValue.FromBoolean(RequireString(args[0], "endsWith")
                .EndsWith(RequireString(args[1], "endsWith"), StringComparison.Ordinal)),
            "contains" => PrtaValue.FromBoolean(
                args[0].Kind == PrtaValueKind.List
                    ? args[0].Items!.Any(item => PrtaArithmetic.Equal(item, args[1]))
                    : RequireString(args[0], "contains").Contains(RequireString(args[1], "contains"), StringComparison.Ordinal)),
            "split" => Split(args),
            "join" => Join(args),
            "replace" => PrtaValue.FromString(RequireString(args[0], "replace").Replace(
                RequireString(args[1], "replace"), RequireString(args[2], "replace"), StringComparison.Ordinal)),
            "indexOf" => PrtaValue.FromInteger(IndexOf(args, last: false)),
            "lastIndexOf" => PrtaValue.FromInteger(IndexOf(args, last: true)),
            "padStart" => Pad(args, atStart: true),
            "padEnd" => Pad(args, atStart: false),
            "repeat" => Repeat(args),
            "format" => FormatNumber(args),
        _ => null,
    };

    /// <summary>B.3 集合（附录 B）。</summary>
    private static PrtaValue? Collection(string name, IReadOnlyList<PrtaValue> args) => name switch
    {
            "range" => RangeList(args),
            "keys" => KeysOf(args[0]),
            "values" => ValuesOf(args[0]),
            "size" => SizeOf(args[0]),
            "first" => FirstOrLast(args[0], last: false),
            "last" => FirstOrLast(args[0], last: true),
            "get" => GetOrDefault(args),
            "concat" => Concat(args),
            "reverse" => ReverseOf(args[0]),
            "unique" => UniqueOf(args[0]),
            "sort" => SortOf(args),
            "filter" => FilterOf(args),
            "map" => MapOf(args),
            "push" => PushInto(args),
            "insert" => InsertInto(args),
            "setAt" => SetAt(args),
            "removeAt" => RemoveAt(args),
            "mapSet" => MapSet(args),
            "mapRemove" => MapRemove(args),
        _ => null,
    };

    /// <summary>B.4 类型与通用（附录 B）。</summary>
    private static PrtaValue? General(string name, IReadOnlyList<PrtaValue> args) => name switch
    {
            "type" => PrtaValue.FromString(args[0].TypeName()),
            "str" => PrtaValue.FromString(Stringify(args[0])),
            "bool" => PrtaValue.FromBoolean(args[0].IsTruthy()),
            "isNull" => PrtaValue.FromBoolean(args[0].Kind == PrtaValueKind.Null),
            "default" => args[0].Kind == PrtaValueKind.Null ? args[1] : args[0],
        _ => null,
    };

    /// <summary>B.5 日期时间（附录 B）。</summary>
    private static PrtaValue? DateValue(string name, IReadOnlyList<PrtaValue> args) => name switch
    {
            "date" => ParseDate(RequireString(args[0], "date")),
            "dateFormat" => FormatDateValue(args),
            "dateAdd" => AddToDate(args),
            "dateDiff" => DiffDate(args),
            "datePart" => DatePartOf(args),
            "dateIsLeap" => PrtaValue.FromBoolean(IsLeapYear(RequireInteger(args[0], "dateIsLeap"))),
        _ => null,
    };

    private static string Range((int Min, int Max) arity) =>
        arity.Min == arity.Max
            ? arity.Min.ToString(Invariant) + " 个"
            : arity.Min.ToString(Invariant) + "–" + arity.Max.ToString(Invariant) + " 个";

    // ───────────────────────── 类型与数值助手 ─────────────────────────

    /// <summary>数值统一提升为「×100 定点」的任意精度整数，使整数与定点可比、可算。</summary>
    private static BigInteger Scaled(PrtaValue value) => value.Kind switch
    {
        PrtaValueKind.Integer => new BigInteger(value.Integer) * PrtaDecimalMath.Scale,
        PrtaValueKind.Decimal => value.Scaled,
        _ => throw new PrtaRuntimeException("E_TYPE", "需要数值，实际为「" + value.TypeName() + "」"),
    };

    private static bool IsNumeric(PrtaValue value) =>
        value.Kind is PrtaValueKind.Integer or PrtaValueKind.Decimal;

    private static bool IsIntegral(PrtaValue value) => value.Kind switch
    {
        PrtaValueKind.Integer => true,
        PrtaValueKind.Decimal => (value.Scaled % PrtaDecimalMath.Scale).IsZero,
        _ => false,
    };

    private static PrtaValue FromBigInteger(BigInteger value) => PrtaValue.FromInteger((long)value);

    private static PrtaValue NumericResult(BigInteger scaled)
    {
        var integral = BigInteger.DivRem(scaled, PrtaDecimalMath.Scale, out var rest);
        return rest.IsZero && integral >= long.MinValue && integral <= long.MaxValue
            ? PrtaValue.FromInteger((long)integral)
            : PrtaValue.FromScaled(scaled);
    }

    private enum RoundMode { NearestEven, Floor, Ceiling }

    private static BigInteger RoundToInteger(PrtaValue value, RoundMode mode)
    {
        var scaled = Scaled(value);
        if (mode == RoundMode.NearestEven)
        {
            return PrtaDecimalMath.RoundDivide(scaled, PrtaDecimalMath.Scale);
        }

        var quotient = BigInteger.DivRem(scaled, PrtaDecimalMath.Scale, out var remainder);
        if (remainder.IsZero)
        {
            return quotient;
        }

        var negative = scaled.Sign < 0;
        return mode == RoundMode.Floor
            ? negative ? quotient - 1 : quotient
            : negative ? quotient : quotient + 1;
    }

    private static PrtaValue Abs(PrtaValue value)
    {
        if (value.Kind == PrtaValueKind.Integer)
        {
            return PrtaValue.FromInteger(value.Integer == long.MinValue ? long.MaxValue : Math.Abs(value.Integer));
        }

        return PrtaValue.FromScaled(BigInteger.Abs(Scaled(value)));
    }

    private static PrtaValue Extreme(IReadOnlyList<PrtaValue> args, bool wantMax)
    {
        foreach (var arg in args)
        {
            if (!IsNumeric(arg))
            {
                throw new PrtaRuntimeException("E_TYPE", "min/max 的实参须为数值，实际为「" + arg.TypeName() + "」");
            }
        }

        var best = args[0];
        for (var i = 1; i < args.Count; i++)
        {
            var cmp = PrtaArithmetic.Compare(args[i], best);
            if (wantMax ? cmp > 0 : cmp < 0)
            {
                best = args[i];
            }
        }

        return best;
    }

    private static PrtaValue Clamp(IReadOnlyList<PrtaValue> args)
    {
        if (PrtaArithmetic.Compare(args[0], args[1]) < 0)
        {
            return args[1];
        }

        return PrtaArithmetic.Compare(args[0], args[2]) > 0 ? args[2] : args[0];
    }

    private static PrtaValue SumOf(PrtaValue list)
    {
        var items = RequireList(list, "sum");
        BigInteger total = BigInteger.Zero;
        var allInteger = true;
        foreach (var item in items)
        {
            total += Scaled(item);
            allInteger &= item.Kind == PrtaValueKind.Integer;
        }

        return allInteger ? FromBigInteger(BigInteger.Divide(total, PrtaDecimalMath.Scale)) : NumericResult(total);
    }

    private static PrtaValue AverageOf(PrtaValue list)
    {
        var items = RequireList(list, "avg");
        if (items.Count == 0)
        {
            throw new PrtaRuntimeException("E_TYPE", "avg 的实参不能为空列表");
        }

        BigInteger total = BigInteger.Zero;
        foreach (var item in items)
        {
            total += Scaled(item);
        }

        // 12.2.1：平均后修约到两位小数（内部整数已是百分位，除以个数时再就近取偶）。
        return PrtaValue.FromScaled(PrtaDecimalMath.RoundDivide(total, items.Count));
    }

    // ───────────────────────── 字符串 ─────────────────────────

    private static string RequireString(PrtaValue value, string role) => value.Kind == PrtaValueKind.String
        ? value.Text ?? string.Empty
        : throw new PrtaRuntimeException("E_TYPE", role + " 需要 String，实际为「" + value.TypeName() + "」");

    private static List<PrtaValue> RequireList(PrtaValue value, string role) =>
        value.Kind == PrtaValueKind.List && value.Items is { } items
            ? items
            : throw new PrtaRuntimeException("E_TYPE", role + " 需要 List，实际为「" + value.TypeName() + "」");

    private static SortedDictionary<string, PrtaValue> RequireMap(PrtaValue value, string role) =>
        value.Kind == PrtaValueKind.Map && value.Entries is { } entries
            ? entries
            : throw new PrtaRuntimeException("E_TYPE", role + " 需要 Map，实际为「" + value.TypeName() + "」");

    private static long RequireInteger(PrtaValue value, string role) => value.Kind switch
    {
        PrtaValueKind.Integer => value.Integer,
        PrtaValueKind.Decimal => (long)RoundToInteger(value, RoundMode.NearestEven),
        _ => throw new PrtaRuntimeException("E_TYPE", role + " 需要 Integer，实际为「" + value.TypeName() + "」"),
    };

    private static PrtaValue LengthOf(PrtaValue value) => value.Kind switch
    {
        PrtaValueKind.String => PrtaValue.FromInteger(CodePoints(value.Text ?? string.Empty).Count),
        PrtaValueKind.List => PrtaValue.FromInteger(value.Items?.Count ?? 0),
        _ => throw new PrtaRuntimeException("E_TYPE", "length 需要 String 或 List，实际为「" + value.TypeName() + "」"),
    };

    /// <summary>按码点切分（12.2 的字符串长度与下标一律按码点计，不按 UTF-16 码元）。</summary>
    private static List<string> CodePoints(string text)
    {
        var list = new List<string>(text.Length);
        var index = 0;
        while (index < text.Length)
        {
            if (char.IsHighSurrogate(text[index]) && index + 1 < text.Length && char.IsLowSurrogate(text[index + 1]))
            {
                list.Add(text.Substring(index, 2));
                index += 2;
                continue;
            }

            list.Add(text[index].ToString());
            index++;
        }

        return list;
    }

    private static PrtaValue Substring(IReadOnlyList<PrtaValue> args)
    {
        var points = CodePoints(RequireString(args[0], "substring"));
        var start = RequireInteger(args[1], "substring");
        var count = RequireInteger(args[2], "substring");
        if (start < 0 || count < 0)
        {
            throw new PrtaRuntimeException("E_NUM", "substring 的 start / count 不得为负：start=" + start.ToString(Invariant) + " count=" + count.ToString(Invariant));
        }

        if (start >= points.Count || count == 0)
        {
            return PrtaValue.FromString(string.Empty);
        }

        var take = (int)Math.Min(count, points.Count - start);
        return PrtaValue.FromString(string.Concat(points.Skip((int)start).Take(take)));
    }

    private static PrtaValue Split(IReadOnlyList<PrtaValue> args)
    {
        var text = RequireString(args[0], "split");
        var separator = RequireString(args[1], "split");
        var result = PrtaValue.NewList();
        if (separator.Length == 0)
        {
            foreach (var point in CodePoints(text))
            {
                result.Items!.Add(PrtaValue.FromString(point));
            }

            return result;
        }

        foreach (var piece in text.Split(separator, StringSplitOptions.None))
        {
            result.Items!.Add(PrtaValue.FromString(piece));
        }

        return result;
    }

    private static PrtaValue Join(IReadOnlyList<PrtaValue> args)
    {
        var items = RequireList(args[0], "join");
        var separator = RequireString(args[1], "join");
        return PrtaValue.FromString(string.Join(separator, items.Select(Stringify)));
    }

    private static long IndexOf(IReadOnlyList<PrtaValue> args, bool last)
    {
        if (args[0].Kind == PrtaValueKind.List)
        {
            var items = RequireList(args[0], "indexOf");
            for (var i = last ? items.Count - 1 : 0; last ? i >= 0 : i < items.Count; i += last ? -1 : 1)
            {
                if (PrtaArithmetic.Equal(items[i], args[1]))
                {
                    return i;
                }
            }

            return -1;
        }

        var haystack = RequireString(args[0], "indexOf");
        var needle = RequireString(args[1], "indexOf");
        var at = last
            ? haystack.LastIndexOf(needle, StringComparison.Ordinal)
            : haystack.IndexOf(needle, StringComparison.Ordinal);
        return at < 0 ? -1 : CodePoints(haystack[..at]).Count;
    }

    private static PrtaValue Pad(IReadOnlyList<PrtaValue> args, bool atStart)
    {
        var text = RequireString(args[0], "padStart");
        var width = RequireInteger(args[1], "padStart");
        var pad = args.Count > 2 ? RequireString(args[2], "padStart") : " ";
        if (pad.Length == 0)
        {
            throw new PrtaRuntimeException("E_TYPE", "补齐字符不能为空串（padStart / padEnd）");
        }

        var points = CodePoints(text);
        if (width <= points.Count)
        {
            return args[0];
        }

        var padChars = CodePoints(pad);
        var sb = new StringBuilder();
        for (var i = 0; i < width - points.Count; i++)
        {
            sb.Append(padChars[i % padChars.Count]);
        }

        return PrtaValue.FromString(atStart ? sb + text : text + sb);
    }

    /// <summary><c>repeat</c>：结果长度上限 1 MiB（附录 B「repeat 预算」），超限立即报错、不产生部分结果。</summary>
    private static PrtaValue Repeat(IReadOnlyList<PrtaValue> args)
    {
        var text = RequireString(args[0], "repeat");
        var times = RequireInteger(args[1], "repeat");
        if (times < 0)
        {
            throw new PrtaRuntimeException("E_NUM", "repeat 的次数不得为负：" + times.ToString(Invariant));
        }

        const int limit = 1024 * 1024;
        if ((long)text.Length * times > limit)
        {
            throw new PrtaRuntimeException("E_RESOURCE", "repeat 的结果超过 1 MiB 上限：" + ((long)text.Length * times).ToString(Invariant) + " 字节");
        }

        return PrtaValue.FromString(string.Concat(Enumerable.Repeat(text, (int)times)));
    }

    /// <summary><c>format</c>：确定性模板 <c>%d</c> / <c>%f</c> / <c>%.Nf</c>，可选 <c>,</c> 千分组与定宽。</summary>
    private static PrtaValue FormatNumber(IReadOnlyList<PrtaValue> args)
    {
        var spec = RequireString(args[1], "format");
        var scaled = Scaled(args[0]);
        var grouping = false;
        var digits = -1;
        var width = 0;
        var i = 1;

        if (i < spec.Length && spec[i] == ',')
        {
            grouping = true;
            i++;
        }

        while (i < spec.Length && char.IsAsciiDigit(spec[i]))
        {
            width = (width * 10) + (spec[i] - '0');
            i++;
        }

        if (i < spec.Length && spec[i] == '.')
        {
            i++;
            digits = 0;
            while (i < spec.Length && char.IsAsciiDigit(spec[i]))
            {
                digits = (digits * 10) + (spec[i] - '0');
                i++;
            }
        }

        if (i >= spec.Length)
        {
            throw new PrtaRuntimeException("E_TYPE", "format 缺少转换符：" + spec);
        }

        var text = spec[i] switch
        {
            'd' => FormatInteger(scaled, grouping),
            'f' => FormatFixed(scaled, digits, grouping),
            _ => throw new PrtaRuntimeException("E_TYPE", "format 不认识的转换符：" + spec[i]),
        };

        if (width > text.Length)
        {
            text = text.PadLeft(width);
        }

        return PrtaValue.FromString(text);
    }

    private static string FormatInteger(BigInteger scaled, bool grouping)
    {
        var value = PrtaDecimalMath.RoundDivide(scaled, PrtaDecimalMath.Scale);
        return grouping ? value.ToString("N0", Invariant) : value.ToString(Invariant);
    }

    private static string FormatFixed(BigInteger scaled, int digits, bool grouping)
    {
        // Decimal 固定两位小数；N 超过范围时按两位处理（附录 B「数值格式化规则」）。
        if (digits < 0 || digits > 2)
        {
            digits = 2;
        }

        var negative = scaled.Sign < 0;
        var magnitude = BigInteger.Abs(scaled);
        var whole = BigInteger.DivRem(magnitude, PrtaDecimalMath.Scale, out var fraction);
        var fractionText = digits == 0
            ? string.Empty
            : PrtaDecimalMath.RoundDivide(fraction, BigInteger.Pow(10, 2 - digits)).ToString(Invariant)
                .PadLeft(digits, '0');
        var wholeText = grouping ? whole.ToString("N0", Invariant) : whole.ToString(Invariant);
        var text = digits == 0 ? wholeText : wholeText + "." + fractionText;
        return negative ? "-" + text : text;
    }

    /// <summary>str(v) 的确定性文本（附录 B B.4 的「str 输出规则」）。</summary>
    private static string Stringify(PrtaValue value) => value.Kind switch
    {
        PrtaValueKind.String => value.Text ?? string.Empty,
        PrtaValueKind.List => SerializeContainer(value, null),
        PrtaValueKind.Map => SerializeContainer(value, null),
        _ => value.ToDisplayText(),
    };

    private static string SerializeContainer(PrtaValue value, string? key)
    {
        var sb = new StringBuilder();
        if (key is not null)
        {
            sb.Append(Quote(key)).Append(':');
        }

        if (value.Kind == PrtaValueKind.List)
        {
            sb.Append('[');
            var first = true;
            foreach (var item in value.Items ?? [])
            {
                if (!first)
                {
                    sb.Append(',');
                }

                first = false;
                sb.Append(item.Kind is PrtaValueKind.List or PrtaValueKind.Map
                    ? SerializeContainer(item, null)
                    : QuoteIfString(item));
            }

            sb.Append(']');
            return sb.ToString();
        }

        sb.Append('{');
        var firstEntry = true;
        foreach (var pair in value.Entries ?? [])
        {
            if (!firstEntry)
            {
                sb.Append(',');
            }

            firstEntry = false;
            sb.Append(pair.Value.Kind is PrtaValueKind.List or PrtaValueKind.Map
                ? SerializeContainer(pair.Value, pair.Key)
                : Quote(pair.Key) + ":" + QuoteIfString(pair.Value));
        }

        sb.Append('}');
        return sb.ToString();
    }

    private static string QuoteIfString(PrtaValue value) =>
        value.Kind == PrtaValueKind.String ? Quote(value.Text ?? string.Empty) : Stringify(value);

    private static string Quote(string text)
    {
        var sb = new StringBuilder(text.Length + 2);
        sb.Append('"');
        foreach (var c in text)
        {
            switch (c)
            {
                case '"':
                    sb.Append("\\\"");
                    break;
                case '\\':
                    sb.Append("\\\\");
                    break;
                case '\n':
                    sb.Append("\\n");
                    break;
                case '\r':
                    sb.Append("\\r");
                    break;
                case '\t':
                    sb.Append("\\t");
                    break;
                default:
                    sb.Append(c);
                    break;
            }
        }

        sb.Append('"');
        return sb.ToString();
    }

    // ───────────────────────── 集合 ─────────────────────────

    private static PrtaValue RangeList(IReadOnlyList<PrtaValue> args)
    {
        var from = RequireInteger(args[0], "range");
        var to = RequireInteger(args[1], "range");
        const int limit = 1_000_000;
        if (Math.Abs(to - from) + 1 > limit)
        {
            throw new PrtaRuntimeException("E_RESOURCE", "range 的元素数超过上限 " + limit.ToString(Invariant));
        }

        var result = PrtaValue.NewList();
        for (var value = from; value <= to; value++)
        {
            result.Items!.Add(PrtaValue.FromInteger(value));
        }

        return result;
    }

    private static PrtaValue KeysOf(PrtaValue map)
    {
        var result = PrtaValue.NewList();
        foreach (var key in RequireMap(map, "keys").Keys)
        {
            result.Items!.Add(PrtaValue.FromString(key));
        }

        return result;
    }

    private static PrtaValue ValuesOf(PrtaValue map)
    {
        var result = PrtaValue.NewList();
        foreach (var pair in RequireMap(map, "values"))
        {
            result.Items!.Add(pair.Value);
        }

        return result;
    }

    private static PrtaValue SizeOf(PrtaValue value) => value.Kind switch
    {
        PrtaValueKind.List => PrtaValue.FromInteger(value.Items?.Count ?? 0),
        PrtaValueKind.Map => PrtaValue.FromInteger(value.Entries?.Count ?? 0),
        PrtaValueKind.String => PrtaValue.FromInteger(CodePoints(value.Text ?? string.Empty).Count),
        _ => throw new PrtaRuntimeException("E_TYPE", "size 需要 List 或 Map，实际为「" + value.TypeName() + "」"),
    };

    private static PrtaValue FirstOrLast(PrtaValue list, bool last)
    {
        var items = RequireList(list, last ? "last" : "first");
        if (items.Count == 0)
        {
            throw new PrtaRuntimeException("E_TYPE", (last ? "last" : "first") + " 的实参不能为空列表");
        }

        return last ? items[^1] : items[0];
    }

    private static PrtaValue GetOrDefault(IReadOnlyList<PrtaValue> args)
    {
        var entries = RequireMap(args[0], "get");
        var key = RequireString(args[1], "get");
        return entries.TryGetValue(key, out var found) ? found : args[2];
    }

    private static PrtaValue Concat(IReadOnlyList<PrtaValue> args)
    {
        var result = PrtaValue.NewList();
        result.Items!.AddRange(RequireList(args[0], "concat"));
        result.Items.AddRange(RequireList(args[1], "concat"));
        return result;
    }

    private static PrtaValue ReverseOf(PrtaValue list)
    {
        var source = RequireList(list, "reverse");
        var result = PrtaValue.NewList();
        for (var i = source.Count - 1; i >= 0; i--)
        {
            result.Items!.Add(source[i]);
        }

        return result;
    }

    private static PrtaValue UniqueOf(PrtaValue list)
    {
        var result = PrtaValue.NewList();
        foreach (var item in RequireList(list, "unique"))
        {
            if (!result.Items!.Any(existing => PrtaArithmetic.Equal(existing, item)))
            {
                result.Items!.Add(item);
            }
        }

        return result;
    }

    private static PrtaValue SortOf(IReadOnlyList<PrtaValue> args)
    {
        var source = RequireList(args[0], "sort");
        var key = args.Count > 1 && args[1].Kind != PrtaValueKind.Null ? RequireString(args[1], "sort") : null;
        var order = args.Count > 2 && args[2].Kind != PrtaValueKind.Null ? RequireString(args[2], "sort") : "asc";
        var descending = order switch
        {
            "asc" => false,
            "desc" => true,
            _ => throw new PrtaRuntimeException("E_TYPE", "sort 的 order 只能取 asc / desc，实际：" + order),
        };

        // 稳定排序：先按下标兜底，比较相同者保持原有先后（附录 B B.3）。
        var indexed = source.Select((item, i) => (Item: item, Index: i)).ToList();
        indexed.Sort((a, b) =>
        {
            var cmp = PrtaArithmetic.Compare(SortKey(a.Item, key), SortKey(b.Item, key));
            if (cmp == 0)
            {
                return a.Index.CompareTo(b.Index);
            }

            return descending ? -cmp : cmp;
        });

        var result = PrtaValue.NewList();
        result.Items!.AddRange(indexed.Select(pair => pair.Item));
        return result;
    }

    private static PrtaValue SortKey(PrtaValue item, string? key)
    {
        if (key is null)
        {
            return item;
        }

        if (item.Kind == PrtaValueKind.Map && item.Entries is { } entries && entries.TryGetValue(key, out var found))
        {
            return found;
        }

        throw new PrtaRuntimeException("E_TYPE", "sort 的排序键「" + key + "」在元素中不存在");
    }

    private static PrtaValue FilterOf(IReadOnlyList<PrtaValue> args)
    {
        var source = RequireList(args[0], "filter");
        var expression = RequireString(args[1], "filter");
        var result = PrtaValue.NewList();
        foreach (var item in source)
        {
            if (PrtaExpression.Evaluate(expression, item).IsTruthy())
            {
                result.Items!.Add(item);
            }
        }

        return result;
    }

    private static PrtaValue MapOf(IReadOnlyList<PrtaValue> args)
    {
        var source = RequireList(args[0], "map");
        var expression = RequireString(args[1], "map");
        var result = PrtaValue.NewList();
        foreach (var item in source)
        {
            result.Items!.Add(PrtaExpression.Evaluate(expression, item));
        }

        return result;
    }

    /// <summary>就地修改函数返回「空列表」以便作表达式尾位（附录 B B.3 的返回值栏）。</summary>
    private static PrtaValue PushInto(IReadOnlyList<PrtaValue> args)
    {
        RequireList(args[0], "push").Add(args[1]);
        return PrtaValue.NewList();
    }

    private static PrtaValue InsertInto(IReadOnlyList<PrtaValue> args)
    {
        var items = RequireList(args[0], "insert");
        var index = RequireInteger(args[1], "insert");
        if (index < 0 || index > items.Count)
        {
            throw new PrtaRuntimeException("E_TYPE", "insert 的下标越界：" + index.ToString(Invariant) + "（长度 " + items.Count.ToString(Invariant) + "）");
        }

        items.Insert((int)index, args[2]);
        return PrtaValue.NewList();
    }

    private static PrtaValue SetAt(IReadOnlyList<PrtaValue> args)
    {
        var items = RequireList(args[0], "setAt");
        var index = RequireInteger(args[1], "setAt");
        if (index < 0 || index >= items.Count)
        {
            throw new PrtaRuntimeException("E_TYPE", "setAt 的下标越界：" + index.ToString(Invariant) + "（长度 " + items.Count.ToString(Invariant) + "）");
        }

        items[(int)index] = args[2];
        return PrtaValue.NewList();
    }

    private static PrtaValue RemoveAt(IReadOnlyList<PrtaValue> args)
    {
        var items = RequireList(args[0], "removeAt");
        var index = RequireInteger(args[1], "removeAt");
        if (index < 0 || index >= items.Count)
        {
            throw new PrtaRuntimeException("E_TYPE", "removeAt 的下标越界：" + index.ToString(Invariant) + "（长度 " + items.Count.ToString(Invariant) + "）");
        }

        items.RemoveAt((int)index);
        return PrtaValue.NewList();
    }

    private static PrtaValue MapSet(IReadOnlyList<PrtaValue> args)
    {
        RequireMap(args[0], "mapSet")[RequireString(args[1], "mapSet")] = args[2];
        return PrtaValue.NewList();
    }

    private static PrtaValue MapRemove(IReadOnlyList<PrtaValue> args)
    {
        RequireMap(args[0], "mapRemove").Remove(RequireString(args[1], "mapRemove"));
        return PrtaValue.NewList();
    }

    // ───────────────────────── 日期时间 ─────────────────────────

    private static PrtaValue ParseDate(string text)
    {
        string[] formats =
        [
            "yyyy-MM-dd", "yyyy-MM-ddTHH:mm", "yyyy-MM-ddTHH:mm:ss",
            "yyyy/MM/dd", "yyyy-MM-dd HH:mm", "yyyy-MM-dd HH:mm:ss",
        ];
        if (DateTime.TryParseExact(text.Trim(), formats, Invariant, DateTimeStyles.None, out var value))
        {
            return PrtaValue.FromDate(DateTime.SpecifyKind(value, DateTimeKind.Unspecified));
        }

        throw new PrtaRuntimeException("E_NUM", "date 无法解析的日期文本：" + text);
    }

    private static PrtaValue FormatDateValue(IReadOnlyList<PrtaValue> args)
    {
        var value = RequireDate(args[0], "dateFormat");
        var spec = RequireString(args[1], "dateFormat");
        var sb = new StringBuilder();
        var i = 0;
        string[] tokens = ["YYYY", "MM", "DD", "HH", "mm", "ss"];
        while (i < spec.Length)
        {
            var matched = false;
            foreach (var token in tokens)
            {
                if (i + token.Length <= spec.Length && string.CompareOrdinal(spec, i, token, 0, token.Length) == 0)
                {
                    sb.Append(token switch
                    {
                        "YYYY" => value.Year.ToString("0000", Invariant),
                        "MM" => value.Month.ToString("00", Invariant),
                        "DD" => value.Day.ToString("00", Invariant),
                        "HH" => value.Hour.ToString("00", Invariant),
                        "mm" => value.Minute.ToString("00", Invariant),
                        _ => value.Second.ToString("00", Invariant),
                    });
                    i += token.Length;
                    matched = true;
                    break;
                }
            }

            if (!matched)
            {
                sb.Append(spec[i]);
                i++;
            }
        }

        return PrtaValue.FromString(sb.ToString());
    }

    private static PrtaValue AddToDate(IReadOnlyList<PrtaValue> args)
    {
        var value = RequireDate(args[0], "dateAdd");
        var amount = (int)RequireInteger(args[1], "dateAdd");
        var unit = RequireString(args[2], "dateAdd");
        return unit switch
        {
            "year" => PrtaValue.FromDate(AddMonthsClamped(value, amount * 12)),
            "month" => PrtaValue.FromDate(AddMonthsClamped(value, amount)),
            "day" => PrtaValue.FromDate(value.AddDays(amount)),
            "hour" => PrtaValue.FromDate(value.AddHours(amount)),
            "minute" => PrtaValue.FromDate(value.AddMinutes(amount)),
            "second" => PrtaValue.FromDate(value.AddSeconds(amount)),
            _ => throw new PrtaRuntimeException("E_TYPE", "dateAdd 的 unit 非法：" + unit),
        };
    }

    /// <summary>月份 / 年份运算：先只动月字段，再把日字段修约到目标月的最后一天（附录 B B.5）。</summary>
    private static DateTime AddMonthsClamped(DateTime value, int months)
    {
        var moved = value.AddMonths(months);
        return moved;
    }

    private static PrtaValue DiffDate(IReadOnlyList<PrtaValue> args)
    {
        var later = RequireDate(args[0], "dateDiff");
        var earlier = RequireDate(args[1], "dateDiff");
        var unit = RequireString(args[2], "dateDiff");
        switch (unit)
        {
            case "year":
                return PrtaValue.FromInteger(later.Year - earlier.Year);
            case "month":
                return PrtaValue.FromInteger(((later.Year - earlier.Year) * 12) + later.Month - earlier.Month);
            case "day":
                return PrtaValue.FromInteger((long)Math.Floor((later - earlier).TotalDays));
            case "hour":
                return PrtaValue.FromInteger((long)Math.Floor((later - earlier).TotalHours));
            case "minute":
                return PrtaValue.FromInteger((long)Math.Floor((later - earlier).TotalMinutes));
            case "second":
                return PrtaValue.FromInteger((long)Math.Floor((later - earlier).TotalSeconds));
            default:
                throw new PrtaRuntimeException("E_TYPE", "dateDiff 的 unit 非法：" + unit);
        }
    }

    private static PrtaValue DatePartOf(IReadOnlyList<PrtaValue> args)
    {
        var value = RequireDate(args[0], "datePart");
        var part = RequireString(args[1], "datePart");
        return part switch
        {
            "year" => PrtaValue.FromInteger(value.Year),
            "month" => PrtaValue.FromInteger(value.Month),
            "day" => PrtaValue.FromInteger(value.Day),
            "hour" => PrtaValue.FromInteger(value.Hour),
            "minute" => PrtaValue.FromInteger(value.Minute),
            "second" => PrtaValue.FromInteger(value.Second),
            "weekday" => PrtaValue.FromInteger(WeekdayIndex(value)),
            _ => throw new PrtaRuntimeException("E_TYPE", "datePart 的 part 非法：" + part),
        };
    }

    /// <summary>weekday：1 = 周一 … 7 = 周日（附录 B B.5）。</summary>
    private static long WeekdayIndex(DateTime value) => value.DayOfWeek == DayOfWeek.Sunday ? 7 : (long)value.DayOfWeek;

    private static bool IsLeapYear(long year) =>
        year % 4 == 0 && (year % 100 != 0 || year % 400 == 0);

    private static DateTime RequireDate(PrtaValue value, string role) => value.Kind == PrtaValueKind.Date
        ? value.Date
        : throw new PrtaRuntimeException("E_TYPE", role + " 需要 Date，实际为「" + value.TypeName() + "」");
}
