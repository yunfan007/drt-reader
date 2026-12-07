using System;

namespace Perisc.Safety;

/// <summary>许可范围的比对方式（4.7.1）。</summary>
public enum MatchMode { Exact, PathPrefix, HostSuffix, HostPortRange }
