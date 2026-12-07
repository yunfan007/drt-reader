namespace Perisc.Safety;

/// <summary>特权等级（4.8.1）：随程序包发行、计入发布包哈希的行为范围声明，运行时只读。</summary>
public enum PrivilegeLevel
{
    /// <summary>不申报任何敏感行为范围。</summary>
    None = 0,

    /// <summary>仅申报常规用户范围内的行为。</summary>
    Restricted = 1,

    /// <summary>可申报驱动器根范围（`C:\`、`/`）的行为（4.3「禁止驱动器根」的唯一例外）。</summary>
    ReadRoot = 2,

    /// <summary>可申报全系统范围的行为。</summary>
    FullSystem = 3,
}
