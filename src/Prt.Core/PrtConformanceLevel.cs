namespace Prt.Core;

/// <summary>PRT 符合性功能等级（标准 14.3）。</summary>
public enum PrtConformanceLevel
{
    /// <summary>核心：基础行内标记、语义块、基础结构、样式、降级。</summary>
    Core,
    /// <summary>扩展：CORE + 章节编号、交叉引用、完整表格、布局块、主题定制、术语链接、脚注等。</summary>
    Ext,
    /// <summary>计算：EXT + 变量、条件、循环、受限运行与全部白名单函数。本实现不支持。</summary>
    Comp,
}
