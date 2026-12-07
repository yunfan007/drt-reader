using System.Globalization;
using Prt.Prta.Engine.Compiler;

namespace Prt.Prta.Engine.Runtime;

/// <summary>
/// 解释器的伪内存指令部分（13.12、20.7.1、20.7.2）：<c>MEM_*</c>、<c>PTR_*</c>、<c>POOL_*</c>。
/// <para>
/// 这组指令的共同前置是把操作数**归一化成地址**：<c>Pointer</c> 直接用，<c>Integer</c> 当作 32 位
/// 无符号地址（13.12.1 允许直接给定整数地址），<c>null</c> 视为空地址；其它类型 <c>E_TYPE</c>。
/// 归一化之后才进块内寻址，因此「空指针」「块外地址」「已释放块」都在同一处收敛成 <c>E_MEM</c>。
/// </para>
/// </summary>
internal sealed partial class PrtaInterpreter
{
    /// <summary>本组指令的操作码判定（供 <see cref="ExecuteContainerOrIo"/> 分派）。</summary>
    private static bool IsMemoryOpcode(string opcode) => opcode switch
    {
        "MEM_ALLOC" or "MEM_FREE" or "MEM_LEN" or "MEM_COPY" or "MEM_LOAD_B" or "MEM_STORE_B"
            or "MEM_LOAD" or "MEM_STORE" or "MEM_LOAD_I8" or "MEM_LOAD_I16" or "MEM_LOAD_I32"
            or "MEM_LOAD_I64" or "MEM_LOAD_U8" or "MEM_LOAD_U16" or "MEM_LOAD_U32"
            or "MEM_STORE_I8" or "MEM_STORE_I16" or "MEM_STORE_I32" or "MEM_STORE_I64" => true,
        _ => opcode.StartsWith("PTR_", StringComparison.Ordinal)
             || opcode.StartsWith("POOL_", StringComparison.Ordinal),
    };

    private void ExecuteMemory(ParsedInstruction instruction, PrtaFrame frame)
    {
        if (ExecuteMemoryBlock(instruction, frame)
            || ExecuteMemoryAccess(instruction, frame)
            || ExecutePointerOrPool(instruction, frame))
        {
            return;
        }

        throw new PrtaRuntimeException("E_LEX", "未知的伪内存指令：" + instruction.Opcode);
    }

    /// <summary>块级操作：建块、释放、长度、整块复制（20.7.1、20.7.3）。</summary>
    private bool ExecuteMemoryBlock(ParsedInstruction instruction, PrtaFrame frame)
    {
        switch (instruction.Opcode)
        {
            case "MEM_ALLOC":
                ExecuteMemoryAlloc(instruction, frame);
                return true;
            case "MEM_FREE":
                frame.Memory.Free(FrameAddress(Read(instruction, 0, frame)));
                return true;
            case "MEM_LEN":
                Write(instruction.Operands[0], frame, PrtaValue.FromInteger(
                    frame.Memory.ResolveBase(FrameAddress(Read(instruction, 1, frame))).Length));
                return true;
            case "MEM_COPY":
                ExecuteMemoryCopy(instruction, frame);
                return true;
            default:
                return false;
        }
    }

    /// <summary>按宽度读写：字节、定宽整数、值类型（20.7.2）。</summary>
    private bool ExecuteMemoryAccess(ParsedInstruction instruction, PrtaFrame frame)
    {
        switch (instruction.Opcode)
        {
            case "MEM_LOAD_B":
            case "MEM_LOAD_U8":
                Write(instruction.Operands[0], frame, PrtaValue.FromInteger(ReadByte(instruction, frame)));
                return true;
            case "MEM_STORE_B":
            case "MEM_STORE_I8":
                StoreInteger(instruction, frame, 1);
                return true;
            case "MEM_LOAD":
                ExecuteMemoryLoadValue(instruction, frame);
                return true;
            case "MEM_STORE":
                ExecuteMemoryStoreValue(instruction, frame);
                return true;
            case "MEM_LOAD_I8":
                Write(instruction.Operands[0], frame, PrtaValue.FromInteger(LoadSigned(instruction, frame, 1)));
                return true;
            case "MEM_LOAD_I16":
                Write(instruction.Operands[0], frame, PrtaValue.FromInteger(LoadSigned(instruction, frame, 2)));
                return true;
            case "MEM_LOAD_I32":
                Write(instruction.Operands[0], frame, PrtaValue.FromInteger(LoadSigned(instruction, frame, 4)));
                return true;
            case "MEM_LOAD_I64":
                Write(instruction.Operands[0], frame, PrtaValue.FromInteger(LoadSigned(instruction, frame, 8)));
                return true;
            case "MEM_LOAD_U16":
                Write(instruction.Operands[0], frame, PrtaValue.FromInteger(LoadUnsigned(instruction, frame, 2)));
                return true;
            case "MEM_LOAD_U32":
                Write(instruction.Operands[0], frame, PrtaValue.FromInteger(LoadUnsigned(instruction, frame, 4)));
                return true;
            case "MEM_STORE_I16":
                StoreInteger(instruction, frame, 2);
                return true;
            case "MEM_STORE_I32":
                StoreInteger(instruction, frame, 4);
                return true;
            case "MEM_STORE_I64":
                StoreInteger(instruction, frame, 8);
                return true;
            default:
                return false;
        }
    }

    /// <summary>指针与内存池（20.7.2 的地址参考、18.1 的池容量上限）。</summary>
    private static bool ExecutePointerOrPool(ParsedInstruction instruction, PrtaFrame frame)
    {
        switch (instruction.Opcode)
        {
            case "PTR_ADD":
                ExecutePointerOffset(instruction, frame, forward: true);
                return true;
            case "PTR_SUB":
                ExecutePointerOffset(instruction, frame, forward: false);
                return true;
            case "PTR_DIFF":
                ExecutePointerDiff(instruction, frame);
                return true;
            case "PTR_CMP":
                ExecutePointerCompare(instruction, frame);
                return true;
            case "PTR_TO_INT":
                Write(instruction.Operands[0], frame, PrtaValue.FromInteger(AddressOf(Read(instruction, 1, frame))));
                return true;
            case "POOL_NEW":
                Write(instruction.Operands[0], frame, PrtaValue.FromPointer(
                    frame.Memory.AllocatePool(RequireCount(Read(instruction, 1, frame), "池容量"))));
                return true;
            case "POOL_ALLOC":
                ExecutePoolAllocate(instruction, frame);
                return true;
            case "POOL_FREE":
                ExecutePoolFree(instruction, frame);
                return true;
            case "POOL_RESET":
                PrtaMemory.PoolReset(RequirePool(instruction, frame, 0));
                return true;
            case "POOL_LEN":
                Write(instruction.Operands[0], frame, PrtaValue.FromInteger(RequirePool(instruction, frame, 1).Capacity));
                return true;
            default:
                return false;
        }
    }

    private static void ExecuteMemoryAlloc(ParsedInstruction instruction, PrtaFrame frame)
    {
        var length = RequireCount(Read(instruction, 1, frame), "块长度");
        var align = 1;
        if (instruction.Operands.Count > 2)
        {
            // 20.7.1：第三操作数 al 只接受立即数 1、2、4、…、1024（2 的幂且不超过上限）。
            align = RequireAlign(instruction.Operands[2]);
        }

        Write(instruction.Operands[0], frame, PrtaValue.FromPointer(frame.Memory.Allocate(length, align)));
    }

    private static int RequireAlign(Operand operand)
    {
        if (operand.Kind != OperandKind.Immediate
            || !int.TryParse(operand.Detail, NumberStyles.None, CultureInfo.InvariantCulture, out var align)
            || align < 1
            || align > PrtaLayout.AlignMax
            || (align & (align - 1)) != 0)
        {
            throw new PrtaRuntimeException("E_NUM", "对齐量必须是 1、2、4、…、1024 的立即数，实际为：" + operand.Text);
        }

        return align;
    }

    private void ExecuteMemoryCopy(ParsedInstruction instruction, PrtaFrame frame)
    {
        var source = FrameAddress(Read(instruction, 0, frame));
        var destination = FrameAddress(Read(instruction, 1, frame));
        var length = RequireCount(Read(instruction, 2, frame), "复制长度");
        frame.Memory.Copy(source, destination, length);

        // 20.7.1：MEM_COPY 按复制的字节数计步（每字节 1 步，指令本身那 1 步已计）。
        if (length > 0)
        {
            ChargeSteps(length);
        }
    }

    private void ExecuteMemoryLoadValue(ParsedInstruction instruction, PrtaFrame frame)
    {
        var address = FrameAddress(Read(instruction, 1, frame));
        var offset = RequireCount(Read(instruction, 2, frame), "偏移量");
        var (block, start) = Located(frame, address, offset, 1);
        Write(instruction.Operands[0], frame, PrtaMemoryCodec.Read(block, start, frame.Memory, _objects));
    }

    private void ExecuteMemoryStoreValue(ParsedInstruction instruction, PrtaFrame frame)
    {
        var address = FrameAddress(Read(instruction, 0, frame));
        var offset = RequireCount(Read(instruction, 1, frame), "偏移量");
        var value = Read(instruction, 2, frame);
        var (block, start) = Located(frame, address, offset, 1);
        PrtaMemoryCodec.Write(block, start, value, frame.Memory, _objects);
    }

    private static long ReadByte(ParsedInstruction instruction, PrtaFrame frame)
    {
        var address = FrameAddress(Read(instruction, 1, frame));
        var offset = RequireCount(Read(instruction, 2, frame), "偏移量");
        var (block, start) = Located(frame, address, offset, 1);
        return block.Data[start];
    }

    /// <summary>按宽度读小端序整数并做符号扩展（`MEM_LOAD_S*`）。</summary>
    private static long LoadSigned(ParsedInstruction instruction, PrtaFrame frame, int width) =>
        ReadInteger(instruction, frame, width, signed: true);

    private static long LoadUnsigned(ParsedInstruction instruction, PrtaFrame frame, int width) =>
        ReadInteger(instruction, frame, width, signed: false);

    private static long ReadInteger(ParsedInstruction instruction, PrtaFrame frame, int width, bool signed)
    {
        var address = FrameAddress(Read(instruction, 1, frame));
        var offset = RequireCount(Read(instruction, 2, frame), "偏移量");
        var (block, start) = Located(frame, address, offset, width);
        long value = 0;
        for (var i = width - 1; i >= 0; i--)
        {
            value = (value << 8) | block.Data[start + i];
        }

        if (signed && width < 8 && (value & (1L << ((width * 8) - 1))) != 0)
        {
            value -= 1L << (width * 8);
        }

        return value;
    }

    /// <summary><c>MEM_STORE_I*</c>：按宽度截断低位写入（13.12.8 的「静默截断」）。</summary>
    private static void StoreInteger(ParsedInstruction instruction, PrtaFrame frame, int width)
    {
        var address = FrameAddress(Read(instruction, 0, frame));
        var offset = RequireCount(Read(instruction, 1, frame), "偏移量");
        var value = Read(instruction, 2, frame);
        if (value.Kind != PrtaValueKind.Integer)
        {
            throw new PrtaRuntimeException("E_TYPE", "写入原生整数需要 Integer，实际为「" + value.TypeName() + "」");
        }

        var (block, start) = Located(frame, address, offset, width);
        for (var i = 0; i < width; i++)
        {
            block.Data[start + i] = (byte)(value.Integer >> (i * 8));
        }
    }

    private static void ExecutePointerOffset(ParsedInstruction instruction, PrtaFrame frame, bool forward)
    {
        var value = Read(instruction, 1, frame);
        var address = AddressOf(value);
        var delta = RequireInteger(Read(instruction, 2, frame), "偏移量");
        var result = forward ? address + delta : address - delta;
        if (value.Kind == PrtaValueKind.Pointer && value.AddressSpace == PrtaAddressSpace.Pool)
        {
            throw new PrtaRuntimeException("E_TYPE", "池地址不得交给 PTR_ADD / PTR_SUB（13.12.6）");
        }

        Write(instruction.Operands[0], frame, PrtaValue.FromPointer((uint)result));
    }

    private static void ExecutePointerDiff(ParsedInstruction instruction, PrtaFrame frame)
    {
        var left = Read(instruction, 1, frame);
        var right = Read(instruction, 2, frame);
        var leftAddress = FrameAddress(left);
        var rightAddress = FrameAddress(right);

        // 20.7.1：两个操作数应落在同一在册块内，否则 E_MEM。
        var (leftBlock, _) = frame.Memory.Resolve(leftAddress);
        var (rightBlock, _) = frame.Memory.Resolve(rightAddress);
        if (!ReferenceEquals(leftBlock, rightBlock))
        {
            throw new PrtaRuntimeException("E_MEM", "PTR_DIFF 的两个地址不在同一块内");
        }

        Write(instruction.Operands[0], frame, PrtaValue.FromInteger((long)leftAddress - rightAddress));
    }

    private static void ExecutePointerCompare(ParsedInstruction instruction, PrtaFrame frame)
    {
        var left = AddressOf(Read(instruction, 1, frame));
        var right = AddressOf(Read(instruction, 2, frame));
        var result = left < right ? -1 : left > right ? 1 : 0;
        Write(instruction.Operands[0], frame, PrtaValue.FromInteger((long)result));
    }

    private static void ExecutePoolAllocate(ParsedInstruction instruction, PrtaFrame frame)
    {
        var pool = RequirePool(instruction, frame, 1);
        var length = RequireCount(Read(instruction, 2, frame), "池内区块长度");
        var offset = frame.Memory.PoolAllocate(pool, length);
        Write(instruction.Operands[0], frame, PrtaValue.FromPoolPointer(pool.Address, offset));
    }

    private static void ExecutePoolFree(ParsedInstruction instruction, PrtaFrame frame)
    {
        var pool = RequirePool(instruction, frame, 0);
        var chunk = Read(instruction, 1, frame);
        if (chunk.Kind != PrtaValueKind.Pointer || chunk.AddressSpace != PrtaAddressSpace.Pool)
        {
            throw chunk.Kind == PrtaValueKind.Pointer
                ? new PrtaRuntimeException("E_TYPE", "POOL_FREE 的第二个操作数必须是池地址（帧地址不得跨用）")
                : new PrtaRuntimeException("E_MEM", "POOL_FREE 需要池地址，实际为「" + chunk.TypeName() + "」");
        }

        if (chunk.PoolAddress != pool.Address)
        {
            throw new PrtaRuntimeException("E_MEM", "池地址不属于该池（跨池归还）");
        }

        PrtaMemory.PoolFree(pool, (int)chunk.Address);
    }

    private static PrtaMemory.Pool RequirePool(ParsedInstruction instruction, PrtaFrame frame, int index)
    {
        var value = Read(instruction, index, frame);
        if (value.Kind == PrtaValueKind.Null)
        {
            throw new PrtaRuntimeException("E_MEM", "内存池句柄为空");
        }

        if (value.Kind == PrtaValueKind.Pointer && value.AddressSpace == PrtaAddressSpace.Pool)
        {
            throw new PrtaRuntimeException("E_TYPE", "池地址不能当作池句柄使用（13.12.6）");
        }

        if (value.Kind != PrtaValueKind.Pointer)
        {
            throw new PrtaRuntimeException("E_TYPE", "需要内存池句柄，实际为「" + value.TypeName() + "」");
        }

        return frame.Memory.ResolvePool(value.Address);
    }

    /// <summary>把操作数归一化成帧地址：指针取地址、整数当地址、空指针为 0。</summary>
    private static uint FrameAddress(PrtaValue value)
    {
        if (value.Kind == PrtaValueKind.Pointer)
        {
            if (value.AddressSpace == PrtaAddressSpace.Pool)
            {
                throw new PrtaRuntimeException("E_TYPE", "池地址不得交给 MEM_* 指令（13.12.6）");
            }

            return value.Address;
        }

        if (value.Kind == PrtaValueKind.Null)
        {
            return 0;
        }

        if (value.Kind == PrtaValueKind.Integer && value.Integer is >= 0 and <= PrtaLayout.AddressMax)
        {
            return (uint)value.Integer;
        }

        throw new PrtaRuntimeException("E_TYPE", "需要地址（Pointer 或 0–4294967295 的 Integer），实际为「"
                                                 + value.Kind + "」");
    }

    /// <summary>地址本身（不解析块）：<c>PTR_TO_INT</c> / <c>PTR_CMP</c> 用，允许空地址。</summary>
    private static uint AddressOf(PrtaValue value) =>
        value.Kind == PrtaValueKind.Null ? 0 : FrameAddress(value);

    /// <summary>
    /// 定位到块内的具体字节：地址为空、越过块尾、已释放都在这里落成 <c>E_MEM</c>。
    /// </summary>
    private static (PrtaMemory.Block Block, int Offset) Located(
        PrtaFrame frame,
        uint address,
        int offset,
        int width)
    {
        if (address == 0)
        {
            throw new PrtaRuntimeException("E_MEM", "空指针不能解引用");
        }

        var (block, start) = frame.Memory.Resolve(address);
        if (start + offset + width > block.Length)
        {
            throw new PrtaRuntimeException("E_MEM", "解引用区间越出块边界");
        }

        return (block, start + offset);
    }

    private static int RequireCount(PrtaValue value, string role)
    {
        if (value.Kind != PrtaValueKind.Integer)
        {
            throw new PrtaRuntimeException("E_TYPE", role + "必须是 Integer，实际为「" + value.TypeName() + "」");
        }

        if (value.Integer < 0 || value.Integer > int.MaxValue)
        {
            throw new PrtaRuntimeException("E_NUM", role + "超出可表示范围：" + value.Integer.ToString(CultureInfo.InvariantCulture));
        }

        return (int)value.Integer;
    }

    private static long RequireInteger(PrtaValue value, string role) =>
        value.Kind == PrtaValueKind.Integer
            ? value.Integer
            : throw new PrtaRuntimeException("E_TYPE", role + "必须是 Integer，实际为「" + value.TypeName() + "」");
}
