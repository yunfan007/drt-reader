namespace Prt.Tools.LicenseGen;

/// <summary>
/// `gen` 子命令的命令行入参。原先这些值散在 <c>CommandGen</c> 的九个局部变量里，
/// 解析与使用挤在同一个方法中（D-06 口径下超过 60 行代码）。抽成一个纯数据对象后，
/// 「解析」与「生成并输出」各成一处，两边都短且各自可测。
/// </summary>
internal sealed record GenOptions
{
    public string? Name { get; set; }

    public string? Email { get; set; }

    public string? Level { get; set; }

    public int? Days { get; set; }

    public bool Perpetual { get; set; }

    public string? KeyPath { get; set; }

    public string? Issuer { get; set; }

    public int Seats { get; set; } = 1;

    public string? Reason { get; set; }

    public string? OutFile { get; set; }
}
