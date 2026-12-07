using System;

namespace Perisc.Safety;

/// <summary>审计写入失败时的策略（2.6.1）；默认 Buffer。</summary>
public enum AuditFailurePolicy { Deny, Buffer, Escalate }
