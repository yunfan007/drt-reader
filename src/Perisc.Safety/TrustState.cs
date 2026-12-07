namespace Perisc.Safety;

/// <summary>受信任模式状态（4.7）：模块一持有的、按程序（ProgramId）记录的布尔状态，程序侧只读。</summary>
public enum TrustState
{
    /// <summary>默认：off，每次敏感行为按清单裁决并按需弹窗。</summary>
    Off = 0,

    /// <summary>用户手动开启：清单内 `ask` 项免除重复弹窗，首次授权仍弹窗。</summary>
    On = 1,

    /// <summary>已撤销：因行为清单 / 运行体 / 模块版本变更而失效，需重新开启。</summary>
    Revoked = 2,
}
