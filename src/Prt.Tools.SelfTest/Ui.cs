namespace Prt.Tools.SelfTest;

/// <summary>控制台输出的统一门面：中文标题、配色、提示与暂停。</summary>
internal static class Ui
{
    /// <summary>步骤标题（默认色）。</summary>
    public static void Title(string text)
    {
        Console.WriteLine();
        Console.WriteLine("  " + text);
        Console.WriteLine("  " + new string('-', Math.Min(60, text.Length + 4)));
    }

    /// <summary>次要信息（灰色）。</summary>
    public static void Info(string text) => Write(text, ConsoleColor.Gray);

    /// <summary>成功（绿色）。</summary>
    public static void Ok(string text) => Write(text, ConsoleColor.Green);

    /// <summary>警示（黄色）。</summary>
    public static void Warn(string text) => Write(text, ConsoleColor.Yellow);

    /// <summary>失败（红色）。</summary>
    public static void Error(string text) => Write(text, ConsoleColor.Red);

    /// <summary>
    /// 提示并读一行；**输入流结束**（管道 / 重定向读到尾）时返回 null——
    /// 调用方必须据此退出：把 null 当空串会变成"没人按键却一直在问"的空转。
    /// </summary>
    public static string? Prompt(string label)
    {
        Console.Write("  " + label);
        return Console.ReadLine();
    }

    /// <summary>等一个回车，便于看清结果。</summary>
    public static void Pause()
    {
        Console.Write("  回车继续…");
        _ = Console.ReadLine();
    }

    private static void Write(string text, ConsoleColor color)
    {
        var previous = Console.ForegroundColor;
        Console.ForegroundColor = color;
        Console.WriteLine("  " + text);
        Console.ForegroundColor = previous;
    }
}
