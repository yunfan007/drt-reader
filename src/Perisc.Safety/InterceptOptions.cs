using System;

namespace Perisc.Safety;

/// <summary>InterceptClient 配置（4.7）：categories 传 null 表示覆盖 3.6 全部行为项。</summary>
public sealed class InterceptOptions
{
    public InterceptOptions(IReadOnlyList<string>? categories = null)
    {
        Categories = categories;
    }

    public IReadOnlyList<string>? Categories { get; internal set; }
}
