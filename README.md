# DRT · 一个会计算的纯文本文档格式

> **DRT（Dfrisc Rich Text）** 是一套纯文本的文档格式：像 Markdown 一样能直接读写，但自带结构化块、语义卡片、精确排版，以及一个**真正会执行**的计算层。
> 本仓库是这个格式的**规范**、它的**原生 Windows 阅读器 / 编辑器**，以及一套**从零开始的写作教程**。

> 编写：Dfrisc 俱乐部科技工作团　审定：中央工作局

<p align="center">
  <img src="docs/assets/pipeline.svg" alt="DRT 处理流水线：源文本 → 解析 → 文档模型 → 渲染 / 导出 / 计算" width="880">
</p>

<p align="center">
  <a href="../../releases"><img src="https://img.shields.io/badge/release-1.0.0-2f6f4f" alt="release"></a>
  <img src="https://img.shields.io/badge/.NET-8.0-512bd4" alt=".NET 8">
  <img src="https://img.shields.io/badge/platform-Windows%2010%2F11-0078d4" alt="Windows">
  <img src="https://img.shields.io/badge/UI-WPF%20原生%20·%20无%20WebView-6b4fbb" alt="WPF">
  <img src="https://img.shields.io/badge/依赖-零第三方%20NuGet-4c9a2a" alt="no nuget">
  <a href="LICENSE.md"><img src="https://img.shields.io/badge/license-DOCA-c58a2a" alt="license"></a>
</p>

---

## 它解决什么问题

写技术文档的人都遇到过这三种撕裂：

| 你想要的 | 通常的代价 |
| --- | --- |
| 正文排版好看 | 上 Markdown，但表格合并、题注、交叉引用、图目录全靠插件和约定 |
| 文档里有数字、有推导 | 手算后抄进正文，改一个数就要重算全篇，且没人知道哪一版是对的 |
| 打开就要能用 | 上 Web 技术栈，一个阅读器塞进整个浏览器内核，几百 MB 起 |

DRT 的做法是把这三件事合到一个格式里：

- **块是有类型的**。`::: note`、`::: table`、`::: figure`、`::: columns` 都是语法的一部分，不是约定——所以阅读器能确定地渲染，导出器能确定地转换，工具能确定地检查。
- **文档自己会算**。`::: run` 里的 DJA 指令由阅读器**真的执行**，结果用 `[[output:名称]]` 就地显示。改一行输入，全篇数字跟着变。
- **渲染器是原生的**。WPF 直接排版，没有 WebView、没有浏览器内核、没有 JS 引擎，发布目录 19 个文件、一个 exe 入口。

---

## 30 秒上手

1. 到 [Releases](../../releases) 下载 **安装包**（`DRT-Reader-1.0.0-setup.exe`）或 **便携包**（`DRT-Reader-1.0.0-win-x64-portable.zip`，解压后双击 `Start DRT Reader.cmd`，不装 .NET）。
2. 打开程序 → `文件 → 打开示例文档`，或直接双击任意 `.prt` 文件。
3. 想看写法？按 `F1` 打开内置教程（13 课，可逐课跟着练）。

写第一份文档只需要一个文本编辑器和一个 `.prt` 后缀：

```prt
# 我的第一份 DRT 文档

::: note 这是一张语义卡片
卡片把"这段是提醒"写进了语法，而不是靠加粗和缩进去暗示。
::: end note

本月支出合计：[[output:合计]] 元

::: run lang="pja" id="算账"
VAR    房租: Decimal = 2800
VAR    餐费: Decimal = 1650.50
VAR    交通: Decimal = 320.30
VAR    合计: Decimal = 0
ADD    合计, 房租, 餐费
ADD    合计, 合计, 交通
EMIT    @合计, 合计
::: end run
```

打开它，正文里那一行会显示 **4770.80**——不是手抄的数字，是每次打开时算出来的。顺带一提：DRT 的定点数是标准 12.2.1 的十进制语义，`0.1 + 0.2` 在这里就是 `0.30`，不是 `0.30000000000000004`。

---

## 它能做什么

| 能力 | 说明 |
| --- | --- |
| **结构化块** | 标题 / 段落 / 列表 / 任务清单 / 引用 / 代码（30 种语言别名归一）/ 公式（LaTeX 最小子集）/ 图表（bar / line / pie）/ 插图（视图内拖拽缩放）/ 表格 / 分栏 / 标签页 / 折叠块 / 章节 / 摘要 |
| **语义卡片 12 种** | CORE：`note` `warning` `danger` `attention` `example` `definition` `quote` `comment`；EXT：`info` `tip` `result` `task` |
| **表格** | 两种写法：管道表（`\|` 分隔）与声明式表格（`::: table` + `### 列名` + `Line 1 :: 格 :: 格`）；声明式支持列类型 / 列宽 / 对齐、表头分组、表尾、跨列 `^N` / 跨行 `vM`、列与单元格引用，两种写法按 9.3 双向转换 |
| **交叉引用** | 目录、脚注、术语链接、`[[ref:目标]]` 跳转、图表与公式自动编号、行内公式 `[[math:…]]` 随文排版 |
| **附件** | 8.6 附件存储区：打开时解析、编辑另存逐字节保留；菜单「嵌入附件…」把本地文件追加进附件区（已有附件逐字节不动，保存时落盘），「导出内嵌附件…」按原文件名导出；附件不进入任何导出目标 |
| **精确排版** | `::: style` 文档级样式（对齐 / 字体 / 字号 / 背景 / 水印），四套主题（default / dark / print / accessible） |
| **计算层 DJA** | `::: run` 解释执行：定点数（12.2.1 语义，`0.1 + 0.2` 恒等于 `0.30`）、条件、循环、集合、映射、自编写函数、端口输出、资源限额；附录 B 全部 57 个白名单函数、伪内存 / 指针 / 内存池、自定义类与方法调用、`type="prtui"` 交互组件（button / input / select / checkbox）与 click / change / submit 事件 |
| **导出** | HTML（保留行内样式与水印）、Markdown、纯文本 |
| **导入** | 菜单「文件 → 从 HTML 新建文档…」：把浏览器 / Word 导出的 HTML 转为 DRT（标题、段落、列表、引用、代码块、表格及 colspan/rowspan 合并、行内格式、链接、图片），输出首行带 `<DocType=DRT>` 并以未落盘新标签打开 |
| **最近打开** | 文件菜单「最近打开」记录最近 8 条成功打开 / 另存为的文档（去重、最新在前，列表随设置持久化），可点击重开或清除记录 |
| **编辑** | 可视化就地编辑（单击进编辑、表格 `Tab` / `Shift+Tab` 换格且末格自动补行、段末右箭头 / 段首左箭头跨块移动、块首 `Backspace` / 块末 `Delete` 并块、Shift 连选块、右键合并选中段落）、块级操作、拖放重排、查找替换、多步撤销、块属性面板；源码栏基于 AvalonEdit（行号、DRT 高亮、括号配对高亮、折叠、`Ctrl+G` 跳行、`Ctrl+/` 行注释、`Ctrl+D` 复制行 / 选区、`Ctrl+Shift+K` 删除行、`Ctrl+Shift+F` 独立源码查找条——即时查找 / 区分大小写 / 计数与回绕、`Ctrl+滚轮` 缩放） |
| **诊断与统计** | 面板逐行显示标准 21.4.5 单行文本 `<文件>:<行>:<列>: 严重度 代码: 消息`，四档过滤（档位跨会话保存）、多标签汇总按文件分组且跳转自动切换标签、`F8` / `Shift+F8` 跳转、右键复制；严格模式首个致命错误即停，宽松模式继续收集；状态栏显示位置、字符 / 行 / 词统计（中文按字、英文按词） |
| **可验证** | 内置 282 条启动自检（`--selftest`），覆盖解析 → 渲染 → 三格式导出 → 计算执行（白名单 / 伪内存 / 类 / 交互组件）→ 安装链路 |

---

## 它刻意不是什么

- **不是 Markdown 的超集**。语法相近，但块是闭合的、语义是显式的；`**粗体**`、`>` 引用、`|表格|` 这些习惯写法保留，其余按 DRT 的规则来（见[教程第 4 课](docs/DRT-教程.md)）。
- **不是 Web 应用**。没有 Electron、没有 WebView2、没有内嵌浏览器。UI 是 WPF，渲染是 WPF 的排版引擎，PDF 式的"所见即所得"靠原生控件做到。
- **不是全平台**。目前只做 Windows 10/11 x64。核心库（`Prt.Core` / `Prt.Prta.Engine`）是 `net8.0` 纯托管、无界面依赖，移植到别的宿主是可行的，但本仓库不含那样的前端。
- **不吹满分兼容**。对照 [DRT v6.2](standard/DRT-标准.md) 的声明等级是 **CORE**：EXT 的 chart、`[[math]]`、附件存储区与 equation 的 LaTeX 最小子集均已落地，但本版未做全量 EXT 交叉核验，仍保守记 CORE，不按等级声明 EXT / COMP；COMP 章的计算条款（白名单、伪内存、类、交互组件）已逐项实现，DSL 层与不安全块不在其列、也未实现。逐条结论见[标准对照表](docs/标准对照表.md)，不含糊。

---

## 架构：一次解析，四种去向

```
.prt 源文本
   │
   ├─ Text/          行列与偏移换算
   ├─ Parsing/       词法 + 块/行内解析（严格 / 宽松两种模式）
   ├─ Syntax/        文档模型：块树、行内树、表格模型、引用注册表
   ├─ Computation/   计算阶段：端口声明、运行块排序、按块执行与回滚
   │      └─ Prt.Prta.Engine  ← 同一份解析器 + 解释器（纯 net8.0，无 UI）
   ├─ Rendering/     主题、样式解析、编号、目录
   └─ Export/        HTML / Markdown / 纯文本
```

十个工程，依赖单向、无环：

| 工程 | 职责 |
| --- | --- |
| `Prt.Core` | 解析、模型、渲染、导出、计算阶段（`net8.0`，零界面依赖） |
| `Prt.Prta.Engine` | DJA 编译器（转译 JS 文本）与解释器（真执行），`net8.0` |
| `Prt.App` | WPF 阅读器 / 编辑器（编译成 DLL，由启动器加载） |
| `Perisc.Safety` | 安全模块：完整性校验、审计、申报通道（PSS 标准） |
| `Perisc.Safety.SafeGuard` | 宿主启动器，程序的**唯一 exe 入口** |
| `Prt.Prta` | DJA 命令行（`--compile` / `--run` / `--selftest`）与图形前端 |
| `Prt.Installer` / `Prt.Uninstaller` | 自研单文件安装器与卸载器 |
| `Prt.Tools.SelfTest` / `Prt.Tools.LicenseGen` | 自检驱动端、离线激活码签发端 |

---

## 从源码构建

需要 **.NET 8 SDK**（含 Windows Desktop 工作负载）。仓库**零第三方 NuGet 包**，`nuget.config` 清空了全部包源，可完全离线编译；唯一的第三方控件 AvalonEdit 以 DLL 形式放在 `libs/`。

```powershell
git clone https://github.com/yunfan007/drt-reader.git
cd drt-reader
dotnet build DRT.sln -c Release          # 10 个工程，应 0 警告 0 错误
dotnet run --project src\Prt.Prta -c Release -- --selftest   # DJA 7 项
```

跑完整自检（282 项，约 40 秒）：

```powershell
dotnet exec src\Prt.App\bin\Release\net8.0-windows\Prt.App.dll --selftest selftest-report.txt
```

自检报告会逐条写出用例名与实测值，最后一行是 `结果：通过 282 项，失败 0 项。`。发行物（单文件安装包、便携包）由维护者在发布分支上打包，成品见 [Releases](../../releases)。

> 安装包需从**浅路径**启动（全路径 > 100 字符时 Windows 会静默不启动，与中文无关）。原因与绕过办法见[部署文档](docs/部署文档.md) 4.3。

---

## 规范与教程

| 文档 | 内容 |
| --- | --- |
| [DRT 标准 v6.2](standard/DRT-标准.md) | 格式规范正文（现行）：语法、块、行内、计算层、安全、资源限制、附录 E 分级清单 |
| [PRT 标准 v4.6](standard/PRT-标准.md) | 上一版规范正文，只作对照保留；条款编号基本延续，引用以 v6.2 为准 |
| [PSS 标准 v3.0](standard/PSS标准.md) | 软体程式认证与安全化规范（本项目的安全模块按它接入） |
| [**从零开始写 DRT**](docs/教程-从零开始.md) | 新写的完整教程：装好到写出一份带计算与图表的正式文档，每步都可复制验证 |
| [DRT 教程（程序内 13 课）](docs/DRT-教程.md) | 轻量自学手册，配练习与结业测试，程序里可逐课打开 |
| [作者指南](docs/DRT-作者指南.md) | 写作约定：命名、编号、引用、卡片选用 |
| [使用指南](docs/使用指南.md) | 界面每一处怎么用 |
| [标准对照表](docs/标准对照表.md) / [符合性声明](docs/符合性声明.md) | 逐条对照的结论与缺项，不写"部分符合" |
| [设计取舍](docs/设计取舍.md) / [ADR](docs/ADR.md) | 为什么这样设计，放弃了什么 |

---

## 许可

内容与代码按 [Dfrisc 开放内容协议（DOCA）1.0](LICENSE.md) 授权。

## 状态

- 版本 **1.0.0**（声明等级 CORE；条款基准 DRT v6.2 / 2026-10-20）
- 启动自检 **282 项全通过**；仓库级构建 0 警告 0 错误
- 计算能力按 COMP 章条款逐项实现（白名单、伪内存、类、交互组件）；EXT 的 chart / `[[math]]` / 附件存储区 / equation 的 LaTeX 最小子集均已实现，但未做全量 EXT 交叉核验，等级仍保守声明 CORE，不按等级声明 EXT / COMP
- 已知缺口（G-1…G-8）逐条列在[标准对照表](docs/标准对照表.md)第六节




