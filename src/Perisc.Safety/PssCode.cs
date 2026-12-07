using System;

namespace Perisc.Safety;

/// <summary>错误码全集（4.8）：十值，不得自造。</summary>
public enum PssCode
{
    Ok = 0,
    NoModule,           // 模块库不可用（未安装、被禁用、加载失败）
    Denied,             // 未申报 / 用户拒绝 / 被拦截层阻断
    Timeout,            // 申报未在限时内返回，按拒绝处理
    BadArg,             // 行为编号不存在、对象粒度过粗、理由为空
    AuditUnavailable,   // 审计不可写：按 AuditFailurePolicy 处理
    GuardUnavailable,   // 守护服务未运行或 IPC 不通（等级封顶 B+）
    Limit,              // 申报频率过高、许可数超限（12.2）
    ApiMismatch,        // API 版本不匹配（7.2）
    Internal,           // 实现内部错误（不得用于表达业务拒绝）
    PrivilegeRequired,  // 申报触及范围超出本程序声明的特权等级（4.8）
    TrustRequired,      // 受信任模式下首次授权仍需用户裁决（4.7.2）
}
