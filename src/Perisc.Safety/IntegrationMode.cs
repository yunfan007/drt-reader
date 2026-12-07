using System;

namespace Perisc.Safety;

/// <summary>
/// 接入模式（PSS 标准 3.7）：A = Native（原生全接入），B = Bridged（桥接全接入）。
/// <para>
/// 标准 3.7 规定「两种模式是全部」——不存在「只接一部分层」的接入方式，
/// 故本枚举**不**提供其它取值；任一种模式都要求四层齐备。
/// </para>
/// </summary>
public enum IntegrationMode { Native, Bridged }
