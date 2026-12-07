using System;

namespace Perisc.Safety;

/// <summary>模块状态（6.1.4）：Unavailable 必须 fail-closed。</summary>
public enum ModuleState { Unavailable, Degraded, Ready }
