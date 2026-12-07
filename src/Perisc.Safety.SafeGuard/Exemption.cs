using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Perisc.Safety.SafeGuard;

/// <summary>
/// 一条误报豁免（6.2.4 三）：用户确认为误报后登记，仅对同一规则与同一对象生效。
/// </summary>
internal sealed class Exemption
{
    public Exemption(string programId, string rule, string target, string evidence, string reason, DateTimeOffset time)
    {
        ProgramId = programId;
        Rule = rule;
        Target = target;
        Evidence = evidence;
        Reason = reason;
        Time = time;
    }

    public string ProgramId { get; set; }
    public string Rule { get; set; }
    public string Target { get; set; }

    /// <summary>核对凭据（6.2.3 的 sha256 摘要）；登记时须与事件证据一致。</summary>
    public string Evidence { get; set; }

    public string Reason { get; set; }
    public DateTimeOffset Time { get; set; }
}
