# 架构决策记录（ADR）

本文件只记"做过选择、且以后可能被质疑"的决定。每条四段：背景 / 决定 / alternatives 与代价 / 现在的证据在哪。
编排细节（命名、拆分、妥协）在[设计取舍](设计取舍.md)，这里只放不得随意推翻的那几条。

---

## ADR-1 PRTA 保留并修好，不撤下

**背景**：早期版本的 PRTA 处于"编译成功、产物空壳"状态——`BuildStatement` 写完了但零调用，
`default` 分支把 `LOAD / ADD / MUL / EMIT` 全部降级成 `// [E_TRANSPILE] 未翻译的指令`，
而诊断检查点排在生成之前，于是 `ok=true` 把空壳当成功展示。

**决定**：保留 PRTA，做两件事——把 `AppendFunction` 的 `default` 分支接回 `BuildStatement`；
把诊断检查点移到 `GenerateDocument` 之后，任何一条 `E_TRANSPILE` 都让 `ok=false` 且不返回 JS。

**放弃的方案**：直接撤下 PRTA（界面上删掉计算块入口）。代价是撤下要同时改行为清单、符合性声明、
教程与三处 UI 文案，且 `::: run` 在 v4.0 之后是标准里唯一的计算入口——撤下等于宣告"不支持计算"，
比"修好主路径"丢得更多。

**证据**：`src/Prt.Prta/PrtaCodeGenerator.cs`；`src/Prt.Prta/PrtaCli.cs` 的 `--selftest` 7 项
（含"产物含 dec.add / dec.sub / dec.mul"、"不认识的指令判失败"、"ELSE 先于 IF 判失败且不抛异常"）。

---

## ADR-2 主程序保持 DLL，不改成 exe

**背景**：`Prt.App` 以 `UseAppHost=false` 编译成 `Prt.App.dll`，双击入口是 `Perisc.Safety.SafeGuard.exe`。
"改成 exe 更直观"是每轮都会出现的建议。

**决定**：不改。启动器是唯一入口，负责启动前完整性校验（`Safe.data` 基准）、监护、800 ms 图形启动阶段；
主程序不自己起来，也不自己校验自己。

**放弃的方案**：把 `Prt.App` 编成 apphost exe。代价：完整性校验与"先校验后加载"的顺序失去宿主，
校验就变成"程序自己说自己没被改"——安全模型从"外部监护"降级为"自证"，与本项目的威胁模型冲突。
另外发布目录里会出现两个 exe，"唯一入口"这条验收线直接失效。

**证据**：`docs/部署文档.md` 4.0 节目录布局；发布脚本的唯一入口检查
（`阅读器\ → 唯一入口 Perisc.Safety.SafeGuard.exe ＋ 主程序 Prt.App.dll`）；
`docs/设计取舍.md` 第 3 条。

---

## ADR-3 审计降级的可见出口设计成"计数 + pending + 启动提示 + 可导出事实"

**背景**：审计 / 护栏 / 配置迁移三处对异常的处理是吞掉继续跑（方向正确：审计写不进去不该让主程序崩），
但吞完没有任何出口——注释被当成"合规"。早先的自评口径 D-09 只认"完全空 catch"，
于是 50 处纯注释 catch 全部合法通过。

**决定**：可降级的分支一律接四条出口，缺一不算：① 内存计数（`SafetyDiagnostics`，`Interlocked`）；
② pending 落盘（崩溃后能恢复并补记）；③ 启动时若上轮有降级，提示一次；④ "审计写不进去"本身
记成一条可导出的事实（`audit-degradation-summary`）。必须传播的（拿不到密钥、校验基准缺失）仍然 `throw`。

**放弃的方案**：让这些分支直接 `throw`。代价：审计目录只读、磁盘满、权限被改这几种常见情形
会变成"阅读器打不开"，把可用性换成"绝不忍错"，与安全模块"降级可用、但降级必须留痕"的定位相反。

**证据**：`src/Perisc.Safety/SafetyDiagnostics.cs`；`AuditStore` 的 `DegradationEvents` /
`AdoptedPendingCount` / `DescribeDegradation()`；`App.OnStartup` 的一次性提示；自检用例 38b/38c/38d。

---

## ADR-4 标准基准定在 DRT v6.2，等级声明保持 CORE

**背景**：仓库里的现行标准文本已升到 **DRT v6.2**（2026-10-20，Dfrisc-GTS-26001，PRT→DRT / PRTA→DJA / PRTS→DSL 的更名版），
v4.6（2026-10-18）只作历史副本保留。本 ADR 最初按 v4.6 定基准，v6.2 迁移时复核，结论与取舍不变，仅换基准文件与项数。

**决定**：以 v6.2 为基准逐条核定，结论是**声明 CORE**：E.1 的 30 项 CORE 全在位；EXT 17 项功能已全部落地
（chart、`[[math]]`、附件存储区 8.6、equation 的 LaTeX 最小子集均已在位），但本版未做全量 EXT 交叉核验，等级仍保守记 CORE。计算层（COMP 章）的白名单、伪内存与指针、
自定义类与实例、交互组件与事件、资源上限已按条款逐项实现并有用例覆盖，但等级仍记 CORE，故不按等级声明 EXT / COMP——**条款实现在位、等级不声明**，偏差与已实现项都逐条写进对照表。
DSL 与安全块作为可选层单独一栏，均不声明等级。

**放弃的方案**：① 维持 EXT 声明并只改版本号——13/17 的 EXT 覆盖率写不成"符合"，一旦被按条款追问就是虚报；
② 直接在等级栏写 COMP——与 21.3 的递增规则冲突，属自相矛盾；③ 旧口径"COMP 按 13 章降级为原文输出"——
已重新推导为三问（`::: run` / `[[output:ID]]` / 旧语法是不是合法语法），旧声明无法沿用。

**证据**：`docs/标准对照表.md`（E.1 30 CORE + 17 EXT + 13 COMP、E.2 18 行、偏差 G-1…G-8）；
`src/Prt.Core/PrtCapabilities.cs`（`Level=Core`、`SpecificationVersion="6.2"`）；
`docs/符合性声明.md` 第一节与第四节；自检 263 项（含计算层与交互组件用例）。
