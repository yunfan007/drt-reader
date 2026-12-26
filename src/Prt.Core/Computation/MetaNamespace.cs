using Prt.Core.Parsing;
using Prt.Core.Structure;
using Prt.Prta.Engine.Runtime;

namespace Prt.Core.Computation;

/// <summary>
/// 把文档元数据转换成 <see cref="PrtaMetaValues"/>（标准 8.1 / 14.9）：
/// 元信息命名空间、<c>page.title</c>、<c>page.date</c> 都是编译期只读快照。
/// </summary>
internal static class MetaNamespace
{
    public static PrtaMetaValues Build(PrtMetadata metadata)
    {
        var meta = new Dictionary<string, PrtaValue>(StringComparer.Ordinal);
        AddString(meta, "title", metadata.Title);
        AddString(meta, "subtitle", metadata.Subtitle);
        AddAuthors(meta, metadata.Authors);
        AddString(meta, "version", metadata.Version);
        AddDate(meta, metadata.Date);
        AddString(meta, "timezone", metadata.Timezone);
        AddString(meta, "lang", metadata.Language);
        AddString(meta, "theme", metadata.Theme);
        AddStrings(meta, "tags", metadata.Tags);
        AddBool(meta, "toc", metadata.Toc);
        AddString(meta, "numeration", metadata.Numeration is { } numbering ? NumberingName(numbering) : null);
        AddString(meta, "page", metadata.Page);
        AddString(meta, "margin", metadata.Margin);
        AddBool(meta, "strict", metadata.Strict);
        AddGlossary(meta, metadata.Glossary);
        foreach (var pair in metadata.Custom)
        {
            meta["custom." + pair.Key] = PrtaValue.FromString(pair.Value);
        }

        var hasPageDate = ParsingHelpers.TryParseMetaDate(metadata.Date, out var pageDate);
        return new PrtaMetaValues
        {
            Meta = meta,
            PageTitle = metadata.Title is { } title ? PrtaValue.FromString(title) : null,
            PageDate = hasPageDate ? PrtaValue.FromDate(pageDate) : null,
        };
    }

    private static void AddString(Dictionary<string, PrtaValue> meta, string key, string? value)
    {
        if (value is not null)
        {
            meta[key] = PrtaValue.FromString(value);
        }
    }

    private static void AddBool(Dictionary<string, PrtaValue> meta, string key, bool? value)
    {
        if (value is { } flag)
        {
            meta[key] = PrtaValue.FromBoolean(flag);
        }
    }

    private static void AddDate(Dictionary<string, PrtaValue> meta, string? raw)
    {
        if (raw is null)
        {
            return;
        }

        // 宽松模式下非法日期仍原样显示（8.1）；元信息命名空间保留原文，page.date 不注入。
        meta["date"] = ParsingHelpers.TryParseMetaDate(raw, out var date)
            ? PrtaValue.FromDate(date)
            : PrtaValue.FromString(raw);
    }

    private static void AddAuthors(Dictionary<string, PrtaValue> meta, List<string> authors)
    {
        if (authors.Count == 1)
        {
            meta["author"] = PrtaValue.FromString(authors[0]);
        }
        else if (authors.Count > 1)
        {
            meta["author"] = StringList(authors);
        }
    }

    private static void AddStrings(Dictionary<string, PrtaValue> meta, string key, List<string> values)
    {
        if (values.Count > 0)
        {
            meta[key] = StringList(values);
        }
    }

    private static void AddGlossary(Dictionary<string, PrtaValue> meta, List<GlossaryEntry> glossary)
    {
        if (glossary.Count == 0)
        {
            return;
        }

        var list = PrtaValue.NewList();
        foreach (var entry in glossary)
        {
            var item = PrtaValue.NewMap();
            item.Entries!["term"] = PrtaValue.FromString(entry.Term);
            item.Entries!["def"] = PrtaValue.FromString(entry.Definition);
            list.Items!.Add(item);
        }

        meta["glossary"] = list;
    }

    private static PrtaValue StringList(IReadOnlyList<string> values)
    {
        var list = PrtaValue.NewList();
        foreach (var value in values)
        {
            list.Items!.Add(PrtaValue.FromString(value));
        }

        return list;
    }

    private static string NumberingName(NumberingStyle style) => style switch
    {
        NumberingStyle.Mixed => "mixed",
        NumberingStyle.Cn => "cn",
        NumberingStyle.Arabic => "arabic",
        NumberingStyle.Roman => "roman",
        _ => "none",
    };
}