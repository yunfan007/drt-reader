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
internal static partial class PrtaBuiltins
{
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
