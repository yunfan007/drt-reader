using System.Buffers.Binary;
using System.Numerics;
using System.Text;

namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 伪内存里的值编码（13.12.3）：类型标记 + 载荷，全部小端序。
/// <para>
/// 标记字节是唯一的类型依据——<c>Integer</c> 与 <c>Decimal</c> 靠标记区分，
/// 未写入处的 <c>00</c> 不表示任何类型，因此「<c>MEM_ALLOC</c> 之后直接 <c>MEM_LOAD</c>」必须失败，
/// 而不是读出一个 0。这条是往返无损与「字节可复现」的共同前提。
/// </para>
/// </summary>
internal static class PrtaMemoryCodec
{
    private static readonly Encoding Utf8 = new UTF8Encoding(false, true);

    /// <summary>把 <paramref name="value"/> 写到 <paramref name="offset"/> 起；返回写出的字节数。</summary>
    public static int Write(PrtaMemory.Block block, int offset, PrtaValue value, PrtaMemory memory, PrtaObjectRegistry objects)
    {
        var span = block.Data.AsSpan();
        switch (value.Kind)
        {
            case PrtaValueKind.Null:
                return 0;
            case PrtaValueKind.Boolean:
                Require(block, offset, 2);
                span[offset] = PrtaLayout.TagBoolean;
                span[offset + 1] = value.Boolean ? (byte)1 : (byte)0;
                return 2;
            case PrtaValueKind.Integer:
                Require(block, offset, 9);
                span[offset] = PrtaLayout.TagInteger;
                BinaryPrimitives.WriteInt64LittleEndian(span[(offset + 1)..], value.Integer);
                return 9;
            case PrtaValueKind.Decimal:
                WriteDecimal(block, offset, value, span);
                return 9;
            case PrtaValueKind.String:
                return WriteString(block, offset, value.Text ?? string.Empty, span);
            case PrtaValueKind.Date:
                Require(block, offset, 9);
                span[offset] = PrtaLayout.TagDate;
                BinaryPrimitives.WriteInt64LittleEndian(span[(offset + 1)..], PackDate(value.Date));
                return 9;
            case PrtaValueKind.Pointer:
                Require(block, offset, 9);
                span[offset] = PrtaLayout.TagPointer;
                BinaryPrimitives.WriteInt64LittleEndian(span[(offset + 1)..], value.Address);
                return 9;
            case PrtaValueKind.List:
            case PrtaValueKind.Map:
            case PrtaValueKind.Object:
                Require(block, offset, 9);
                span[offset] = TagOfHandleKind(value.Kind);
                BinaryPrimitives.WriteInt64LittleEndian(span[(offset + 1)..],
                    value.Kind == PrtaValueKind.Object ? objects.HandleOf(value) : memory.HandleOf(value));
                return 9;
            default:
                throw new PrtaRuntimeException("E_TYPE", "无法写入伪内存的类型：" + value.TypeName());
        }
    }

    private static void WriteDecimal(PrtaMemory.Block block, int offset, PrtaValue value, Span<byte> span)
    {
        Require(block, offset, 9);
        if (value.Scaled < long.MinValue || value.Scaled > long.MaxValue)
        {
            throw new PrtaRuntimeException("E_NUM", "定点数超出 8 字节载荷所能表示的范围：" + PrtaValue.FormatScaled(value.Scaled));
        }

        span[offset] = PrtaLayout.TagDecimal;
        BinaryPrimitives.WriteInt64LittleEndian(span[(offset + 1)..], (long)value.Scaled);
    }

    private static int WriteString(PrtaMemory.Block block, int offset, string text, Span<byte> span)
    {
        var bytes = Utf8.GetBytes(text);
        if (bytes.Length > ushort.MaxValue)
        {
            throw new PrtaRuntimeException("E_MEM", "字符串的 UTF-8 字节数超过 65535，无法写入伪内存");
        }

        Require(block, offset, PrtaLayout.StringHeaderSize + bytes.Length);
        span[offset] = PrtaLayout.TagString;
        BinaryPrimitives.WriteUInt16LittleEndian(span[(offset + 1)..], (ushort)bytes.Length);
        bytes.CopyTo(span[(offset + PrtaLayout.StringHeaderSize)..]);
        return PrtaLayout.StringHeaderSize + bytes.Length;
    }

    /// <summary>按标记字节读出一个值；标记非法、长度越界、UTF-8 不合法一律 <c>E_MEM</c>。</summary>
    public static PrtaValue Read(PrtaMemory.Block block, int offset, PrtaMemory memory, PrtaObjectRegistry objects)
    {
        var span = block.Data.AsSpan();
        Require(block, offset, 1);
        var tag = span[offset];
        switch (tag)
        {
            case PrtaLayout.TagString:
                return ReadString(block, offset, span);
            case PrtaLayout.TagInteger:
                Require(block, offset, 9);
                return PrtaValue.FromInteger(BinaryPrimitives.ReadInt64LittleEndian(span[(offset + 1)..]));
            case PrtaLayout.TagDecimal:
                Require(block, offset, 9);
                return PrtaValue.FromScaled(BinaryPrimitives.ReadInt64LittleEndian(span[(offset + 1)..]));
            case PrtaLayout.TagDate:
                Require(block, offset, 9);
                return PrtaValue.FromDate(UnpackDate(BinaryPrimitives.ReadInt64LittleEndian(span[(offset + 1)..])));
            case PrtaLayout.TagBoolean:
                Require(block, offset, 2);
                return span[offset + 1] switch
                {
                    0 => PrtaValue.FromBoolean(false),
                    1 => PrtaValue.FromBoolean(true),
                    _ => throw new PrtaRuntimeException("E_MEM", "布尔标记后的字节不是 00/01"),
                };
            case PrtaLayout.TagList:
                Require(block, offset, 9);
                return memory.ValueOfHandle(BinaryPrimitives.ReadInt64LittleEndian(span[(offset + 1)..]));
            case PrtaLayout.TagMap:
                Require(block, offset, 9);
                return memory.ValueOfHandle(BinaryPrimitives.ReadInt64LittleEndian(span[(offset + 1)..]));
            case PrtaLayout.TagPointer:
                Require(block, offset, 9);
                return PrtaValue.FromPointer((uint)BinaryPrimitives.ReadInt64LittleEndian(span[(offset + 1)..]));
            case PrtaLayout.TagObject:
                Require(block, offset, 9);
                return objects.ByHandle(BinaryPrimitives.ReadInt64LittleEndian(span[(offset + 1)..]));
            default:
                throw new PrtaRuntimeException("E_MEM", "伪内存处的类型标记非法："
                                                       + tag.ToString(System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    private static PrtaValue ReadString(PrtaMemory.Block block, int offset, Span<byte> span)
    {
        Require(block, offset, PrtaLayout.StringHeaderSize);
        var length = BinaryPrimitives.ReadUInt16LittleEndian(span[(offset + 1)..]);
        Require(block, offset, PrtaLayout.StringHeaderSize + length);
        try
        {
            return PrtaValue.FromString(Utf8.GetString(span.Slice(offset + PrtaLayout.StringHeaderSize, length)));
        }
        catch (DecoderFallbackException)
        {
            throw new PrtaRuntimeException("E_MEM", "伪内存里的字符串不是合法 UTF-8");
        }
    }

    /// <summary>日期打包见 13.12.3：<c>(((((年×13 + 月)×32 + 日)×24 + 时)×60 + 分)×60 + 秒</c>。</summary>
    public static long PackDate(DateTime value) =>
        ((((((long)value.Year * 13 + value.Month) * 32 + value.Day) * 24 + value.Hour) * 60 + value.Minute) * 60) + value.Second;

    public static DateTime UnpackDate(long packed)
    {
        if (packed < 0)
        {
            throw new PrtaRuntimeException("E_MEM", "日期载荷为负，不是合法编码");
        }

        var second = (int)(packed % 60);
        packed /= 60;
        var minute = (int)(packed % 60);
        packed /= 60;
        var hour = (int)(packed % 24);
        packed /= 24;
        var day = (int)(packed % 32);
        packed /= 32;
        var month = (int)(packed % 13);
        var year = (int)(packed / 13);
        if (year < 1 || year > 9999 || month is < 1 or > 12 || day < 1 || hour > 23 || minute > 59)
        {
            throw new PrtaRuntimeException("E_MEM", "日期载荷不是合法的年月日时分秒");
        }

        try
        {
            return new DateTime(year, month, day, hour, minute, second);
        }
        catch (ArgumentOutOfRangeException)
        {
            throw new PrtaRuntimeException("E_MEM", "日期载荷不是合法日期");
        }
    }

    private static byte TagOfHandleKind(PrtaValueKind kind) => kind switch
    {
        PrtaValueKind.List => PrtaLayout.TagList,
        PrtaValueKind.Map => PrtaLayout.TagMap,
        _ => PrtaLayout.TagObject,
    };

    private static void Require(PrtaMemory.Block block, int offset, int size)
    {
        if (offset < 0 || size < 0 || offset + size > block.Length)
        {
            throw new PrtaRuntimeException("E_MEM", "访问区间越出块边界");
        }
    }
}
