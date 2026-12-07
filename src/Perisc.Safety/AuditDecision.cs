using System;

namespace Perisc.Safety;

/// <summary>审计裁决（7.4）：含 undeclared 与 escalation。</summary>
public enum AuditDecision { Allow, Deny, Ask, Undeclared, Escalation }
