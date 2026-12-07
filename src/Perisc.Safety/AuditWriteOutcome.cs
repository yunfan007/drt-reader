using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Threading;

namespace Perisc.Safety;

/// <summary>审计写入结果（模块内部）。</summary>
internal enum AuditWriteOutcome
{
    Written,    // 已即时落盘
    Buffered,   // 已进入待写队列（降级）
    Failed      // 按策略应拒绝（Deny）或已永久不可用
}
