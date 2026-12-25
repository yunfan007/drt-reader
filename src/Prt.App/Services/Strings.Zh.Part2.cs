using System.Collections.Generic;

namespace Prt.App.Services;

/// <summary>
/// 界面词条表（中文 / English）。
/// <para>
/// 约定：键用「区域.名称」的点分小写形式；两套表的**键集合必须完全一致**——
/// 自检用例「界面词条中英一致」会逐键核对，缺条即失败。
/// 词条里的占位符用 <c>{0}</c> / <c>{1}</c>；排版用全角标点由中文表自行决定。
/// </para>
/// </summary>
internal static partial class Strings
{
    private static void AddZhPart2A(Dictionary<string, string> map)
    {
        map["activation.issuer"] = "签发人";
        map["activation.reason"] = "签发理由";
        map["activation.used"] = "本副本已激活 {0} 次";
        map["activation.seats.exceeded"] = "授权量 {0} 台 · 本副本已激活 {1} 次（已超出授权量，请核对是否在多台设备上重复激活）";
        map["activation.file"] = "授权文件";
        map["activation.file.hint"] = "{0}（只对本副本生效，本机其他副本不受影响）";
        map["activation.paste"] = "粘贴";
        map["activation.clear"] = "清空";
        map["activation.activate"] = "激活";
        map["activation.message.ok"] = "激活成功：{0} <{1}> · {2} · {3}";
        map["activation.message.seats"] = " · 授权量 {0} 台";
        map["activation.message.used"] = " · 本副本已激活 {0} 次";
        map["activation.message.notsaved"] = "激活本次运行已生效，但授权文件写入失败，重启后会恢复为未激活。{0}";
        map["activation.message.failed"] = "激活失败：{0}";
        map["activation.level.free"] = "Free";
        map["activation.level.free.suffix"] = "（免费）";
        map["activation.level.free.desc"] = "最多 2 个标签页；导出仅纯文本";
        map["activation.level.vip"] = "VIP";
        map["activation.level.vip.suffix"] = "（限时）";
        map["activation.level.vip.desc"] = "限时激活码在界面上显示为 VIP：按到期日享有标准或专业权益";
        map["activation.level.perpetual"] = "永久授权";
        map["activation.level.perpetual.desc"] = "永久码显示签发等级：Standard（标准）/ Professional（专业，全部功能）";
        map["activation.none"] = "（未填写）";
        // ───────────────────────── 授权摘要（状态栏 / 关于 / 激活） ─────────────────────────
        map["license.level.free"] = "Free（免费版）：最多 2 个标签页，导出仅纯文本";
        map["license.level.standard"] = "Standard（标准版）：标签页数量不限，导出 HTML / 纯文本。限时激活码在界面上显示为 VIP";
        map["license.level.professional"] = "Professional（专业版）：全部功能（标签页不限，导出 HTML / Markdown / 纯文本）。限时激活码在界面上显示为 VIP";
        map["license.expiry.perpetual"] = "永久有效";
        map["license.expiry.date"] = "有效期至 {0}";
        map["license.summary.issuer"] = "签发人 {0}";
        // ───────────────────────── 预览右键菜单：命令 ─────────────────────────
        map["menu.preview.gotosource"] = "切换到源码栏对应位置";
        map["menu.preview.editblock"] = "可视化编辑此块（双击同效）";
        map["menu.preview.properties"] = "块属性…（改写块头参数）";
        map["menu.preview.blockops"] = "整块操作（源码级）";
        map["menu.preview.copyblock"] = "复制此块源码到剪贴板";
        map["menu.preview.cutblock"] = "剪切此块到剪贴板";
        map["menu.preview.pasteblock"] = "在该块之后粘贴剪贴板内容";
        map["menu.preview.indent"] = "提高层级（Tab：整块缩进）";
        map["menu.preview.outdent"] = "降低层级（Shift+Tab：整块反缩进）";
        map["menu.preview.tobreak"] = "转为分隔线（---）";
        map["menu.preview.tocontents"] = "转为目录指令（[[contents]]）";
    }

    private static void AddZhPart2B(Dictionary<string, string> map)
    {
        map["menu.preview.unwrap"] = "解开容器（去围栏 / 去引用前缀）";
        map["menu.preview.demote"] = "章节：降为上一章的下一级";
        map["menu.preview.promote"] = "章节：升到上一层";
        map["menu.preview.insertrel"] = "插入块（相对选中 / 落点块）";
        map["menu.preview.insertatcursor"] = "插入框（插入到源码栏光标处）";
        map["menu.preview.editsource"] = "编辑此块源码（含块头 / 围栏）";
        map["menu.preview.editmeta"] = "编辑文档属性源码（文首 meta）";
        map["menu.preview.editwhole"] = "编辑整篇源码（逃生口，不切换视图）";
        map["menu.preview.wrap"] = "包裹此块进…（容器 / 结构块）";
        map["menu.preview.convert"] = "此块（可视编辑）：类型 / 上下移";
        map["menu.preview.moveup"] = "整块上移";
        map["menu.preview.movedown"] = "整块下移";
        map["menu.preview.structure"] = "结构操作（以右键落点为准）";
        map["menu.preview.table.insertrow.above"] = "表格：在上方插入行";
        map["menu.preview.table.insertrow.below"] = "表格：在下方插入行";
        map["menu.preview.table.insertcol.left"] = "表格：在左侧插入列";
        map["menu.preview.table.insertcol.right"] = "表格：在右侧插入列";
        map["menu.preview.table.delrow"] = "表格：删除本行";
        map["menu.preview.table.delcol"] = "表格：删除本列";
        map["menu.preview.table.deltable"] = "表格：删除整张表";
        map["menu.preview.table.align.left"] = "表格：本列左对齐";
        map["menu.preview.table.align.center"] = "表格：本列居中";
        map["menu.preview.table.align.right"] = "表格：本列右对齐";
        map["menu.preview.table.tofull"] = "表格：转为完整表格（::: table）";
        map["menu.preview.table.topipe"] = "表格：转为管道表格";
        map["menu.preview.table.merge.left"] = "表格：与左侧格合并（跨列 ++）";
        map["menu.preview.table.merge.up"] = "表格：与上方格合并（跨行 ^^）";
        map["menu.preview.table.splitrow"] = "表格：拆开本行合并";
        map["menu.preview.table.splittable"] = "表格：拆开整张表的合并";
        map["menu.preview.list.insert.above"] = "列表：在上方插入条目";
        map["menu.preview.list.insert.below"] = "列表：在下方插入条目";
        map["menu.preview.list.delete"] = "列表：删除本条目";
        map["menu.preview.list.bullet"] = "列表：改为无序标记";
        map["menu.preview.list.ordered"] = "列表：改为有序标记（按位置续号）";
        map["menu.preview.list.taskunchecked"] = "列表：改为任务（未完成）";
        map["menu.preview.list.taskchecked"] = "列表：改为任务（已完成）";
        map["menu.preview.col.insert.left"] = "分栏：在左侧插入栏";
        map["menu.preview.col.insert.right"] = "分栏：在右侧插入栏";
        map["menu.preview.col.delete"] = "分栏：删除本栏";
        map["menu.preview.tab.insert.before"] = "标签页：在之前插入页签";
    }

    private static void AddZhPart2C(Dictionary<string, string> map)
    {
        map["menu.preview.tab.insert.after"] = "标签页：在之后插入页签";
        map["menu.preview.tab.delete"] = "标签页：删除本页签";
        map["menu.preview.insertpara.above"] = "在此块上方插入段落";
        map["menu.preview.insertpara.below"] = "在此块下方插入段落";
        map["menu.preview.deleteblock"] = "删除当前块";
        map["menu.preview.figure.replace"] = "插图：替换图片与说明文字…";
        map["menu.preview.figure.captionadd"] = "插图：加题注";
        map["menu.preview.figure.captiondel"] = "插图：删题注";
        map["menu.preview.docprops"] = "文档属性（::: meta）…";
        map["menu.preview.contentsprops"] = "目录指令（[[contents]]）属性…";
        map["menu.preview.footnotepanel"] = "脚注面板…";
        map["menu.preview.refresh"] = "刷新预览";
        // ───────────────────────── 预览右键菜单：状态提示 ─────────────────────────
        map["status.preview.nolocate"] = "该块在预览中无法定位可编辑内容（如章节标题来自块内标题行），请在源码栏修改。";
        map["status.preview.noelement"] = "未找到该块在预览中的呈现元素（可能所在区域尚未展开），请先在源码栏修改。";
        map["status.preview.entered"] = "已进入可视化编辑（预览滚动已锁定）：Ctrl+Enter 或点击外部提交，Esc 取消";
        map["status.preview.cellnoelement"] = "未找到该单元格在预览中的呈现元素，请先在源码栏修改。";
        map["status.preview.cellentered"] = "已进入单元格编辑：Tab / Shift+Tab 换格，Ctrl+Enter 或点击外部提交，Esc 取消";
        map["status.preview.celllast"] = "已是表格最后一格（加行请用右键「插入行」或源码栏）";
        map["status.preview.cellfirst"] = "已是表格第一格";
        map["status.preview.writeback.refused"] = "未写回：{0}";
        map["status.preview.writeback.tryesc"] = "未写回：{0}。请调整内容或按 Esc 放弃。";
        map["status.preview.tokenlocked"] = "该令牌（{0}）的载荷就是源码原文，按标准必须逐字保留，不能改。";
        map["status.preview.tokenrefused"] = "改不了该令牌：{0}";
        map["status.preview.tokenunchanged"] = "未改动该令牌：{0}";
        map["status.preview.tokenchanged"] = "令牌载荷已改：{0} → {1}（提交后写入源码）";
        map["status.preview.tokenmoved"] = "令牌位置已调整（提交后写入源码）";
        map["status.preview.nolinesource"] = "未写回：无法定位该块所在的源码行";
        map["status.preview.noprefix"] = "未写回：无法确定该容器块的逐行前缀，请在源码栏修改";
        map["status.preview.badspan"] = "未写回：该块的源码区间无效";
        map["status.preview.codecommitted"] = "代码 / 公式内容已提交";
        map["status.preview.singlelineonly"] = "未写回：该文字只能是单行，请调整内容或按 Esc 放弃。";
        map["status.preview.cancelled"] = "已取消可视化编辑";
        map["status.preview.clicktarget"] = "请先在预览中点击要操作的位置。";
        // ───────────────────────── 预览编辑：提交 / 拒绝状态 ─────────────────────────
        map["status.preview.noeditable"] = "该块本身没有可就地编辑的文字：插图请双击题注、表格请双击单元格、容器块请双击其中的段落；块头属性请用右键「块属性…」，其余请在源码栏修改。";
        map["status.preview.cellcommitted"] = "单元格已提交";
        map["status.preview.editmoved"] = "上一处编辑未写回，已放弃（源码未改）；现在编辑新落点。";
        map["status.preview.committed"] = "可视化编辑已提交";
        map["status.preview.refused.esc"] = "未写回：{0}。可右键选『编辑此块源码』就地改写（不切换视图模式），或按 Esc 放弃。";
        map["status.preview.refused.paramquote"] = "未写回：该文字取自 `{0}=\"…\"` 参数，内容不能含英文双引号；请改用中文引号，或按 Esc 放弃。";
        map["status.preview.captioncommitted"] = "插图题注已提交";
    }

    private static void AddZhPart2D(Dictionary<string, string> map)
    {
        map["status.preview.headingcommitted"] = "章节标题已提交";
        map["status.preview.fencechanged"] = "代码正文含围栏行：已把围栏换成 {0} 后写回（一次撤销可回退）";
        map["status.preview.paragraphinserted"] = "已在该块之后插入段落";
        map["status.preview.blockdeleted"] = "已删除该块（含其内容）";
        map["status.preview.newparagraph"] = "新段落";
        map["status.preview.sourceblockmissing"] = "无法定位该块的源码区间，请在源码栏修改。";
        // ───────────────────────── 预览令牌：载荷面板 ─────────────────────────
        map["menu.preview.token.editpayload"] = "改{0}载荷";
        map["preview.token.tooltip"] = "单击选中 · 双击改载荷 · 按住拖动换位置 · Delete 整体删除";
        // ───────────────────────── 预览编辑：拒绝原因（并入「未写回」提示） ─────────────────────────
        map["reason.preview.cellindex"] = "单元格序号越界";
        map["reason.preview.tablemerged"] = "该表格含合并单元格（跨行 / 跨列 / `++` / `^^`），单元格文字编辑无法定位，请在源码栏修改";
        map["reason.preview.notatable"] = "该块不是可编辑的表格类型";
        map["reason.preview.rowindex"] = "行序号越界";
        map["reason.preview.rowlocate"] = "无法定位该表格行在源码中的位置";
        map["reason.preview.rowmismatch"] = "该行的单元格数与源码分段不一致，请在源码栏修改";
        map["reason.preview.colindex"] = "列序号越界";
        map["reason.preview.listitem.subblocks"] = "该条目已有子块：条目正文只能单行（多行会变成新的子块，下次编辑只剩正文）。请分别编辑各个子块，或用「插入块 → 插入到该块内部」加子块，或右键「编辑此块源码」。";
        map["reason.preview.listitem.singleline"] = "条目正文只能单行：多行会被解析成该条目的子块（下次编辑只剩正文）。请双击正文逐行改，或右键「插入块 → 插入到该块内部」插入子块，或用「编辑此块源码」。";
        map["reason.preview.tokenindex"] = "编辑面里没有第 {0} 个令牌";
        map["reason.preview.nolinesource"] = "无法定位该块所在的源码行";
        map["reason.preview.paramnolocate"] = "块头的 {0} 参数值无法定位（引号未闭合？），请在源码栏修改";
        map["reason.preview.parammissing"] = "该块的块头没有 `{0}=` 参数，预览中定位不到要改写的文字，请在源码栏修改";
        map["reason.preview.headingsource"] = "无法在预览中定位该章节的标题来源，请在源码栏修改";
        map["reason.preview.headinginnerline"] = "该章节标题来自块内标题行，预览中无法定位，请在源码栏修改";
        map["reason.preview.badspan"] = "该块的源码区间无效";
        map["reason.preview.multilineprefix"] = "该块跨多行且位于带前缀的容器内（如引用块），逐行前缀无法自动补回，请在源码栏修改";
        map["reason.preview.fenceconflict"] = "正文里同时出现以三个反引号与三个波浪开头的行：PRT 的代码围栏按「行首三个同种字符」闭合（标准 8.2 / 8.7），两种标记都被占用时无法表达——请改写这两行";
        map["reason.preview.fencemarkerused"] = "正文里已经出现另一种围栏标记的行，换标记也避不开——请改写这些行";
        map["reason.preview.fencenolocate"] = "无法定位该块的首行围栏";
        map["reason.preview.fenceline"] = "内容中出现与围栏相同的行（三个 {0}），会提前结束该代码块";
        map["reason.preview.closerline"] = "内容中出现结束围栏行（`:::` / `::: end`），会提前结束该块";
        map["reason.preview.notsection"] = "该块不是章节块（`::: section`）：章节层级只对章节块有效。";
        // ───────────────────────── 预览菜单：插入位置 / 片段分组 ─────────────────────────
        map["menu.preview.insertpos.above"] = "在上方插入…";
        map["menu.preview.insertpos.below"] = "在下方插入…";
        map["menu.preview.insertpos.end"] = "追加到所在容器末尾…";
        map["menu.preview.insertpos.inside"] = "插入到该块内部…（需容器）";
        map["menu.preview.group.basic"] = "基础块（标准 8.2）";
        map["menu.preview.group.semantic"] = "语义框（标准 8.3）";
        map["menu.preview.group.inline"] = "行内格式（标准 7.1）";
        map["menu.preview.group.structure"] = "结构块（标准 8.5）";
        map["menu.preview.group.compute"] = "计算与指令（标准 11 章）";
    }

    private static void AddZhPart2E(Dictionary<string, string> map)
    {
        // ───────────────────────── 块类型名称（预览转换 / 源码行菜单共用） ─────────────────────────
        map["menu.kind.heading1"] = "标题 1";
        map["menu.kind.heading2"] = "标题 2";
        map["menu.kind.heading3"] = "标题 3";
        map["menu.kind.heading4"] = "标题 4";
        map["menu.kind.heading5"] = "标题 5";
        map["menu.kind.heading6"] = "标题 6";
        map["menu.kind.bullet"] = "无序列表项";
        map["menu.kind.ordered"] = "有序列表项";
        map["menu.kind.task"] = "任务清单项";
        map["menu.kind.quote"] = "引用行";
        map["menu.kind.code"] = "包成代码块";
        map["menu.kind.plain"] = "普通段落（去标记）";
        map["menu.kind.plain.strip"] = "去掉行首标记（普通段落）";
        map["menu.kind.code.source"] = "代码块";
        // ───────────────────────── 源码栏编辑菜单（右键） ─────────────────────────
        map["menu.line.visual"] = "这一行（可视编辑）";
        map["menu.line.moveup"] = "整行上移";
        map["menu.line.movedown"] = "整行下移";
        map["menu.line.indent"] = "缩进（有选区则整段缩进，Tab 等效）";
        map["menu.line.outdent"] = "反缩进（Shift+Tab 等效）";
        map["menu.insertbox"] = "插入框";
        map["menu.insertbox.hint"] = "提示：选中文本后插入 = 包裹该段；空白行插入 = 生成空骨架";
        map["menu.insertbox.wrap"] = "插入框（包裹选中内容）";
        map["menu.insertbox.skeleton"] = "插入框（插入空骨架）";
        map["status.menus.wrapwhat"] = "将把选中的整行内容包进所选框类型";
        map["status.menus.skeletonwhat"] = "将在光标处另起一段并插入所选框类型的空骨架";
        map["status.menus.innermost"] = "已经是最内层";
        map["status.menus.outermost"] = "已经是最外层";
        map["status.menus.indented"] = "已提高层级（缩进）";
        map["status.menus.outdented"] = "已降低层级（反缩进）";
        map["status.menus.alreadyform"] = "这一行已经是该形态";
        map["status.menus.linechanged"] = "已改写当前行：{0}";
        map["status.menus.firstline"] = "已经是第一行";
        map["status.menus.lastline"] = "已经是最后一行";
        map["status.menus.linemovedup"] = "已上移一行";
        map["status.menus.linemovedown"] = "已下移一行";
        map["status.menus.lineselected"] = "已选中第 {0} 行";
        map["status.menus.inserted"] = "已插入：{0}";
        // ───────────────────────── 就地源码小窗（逃生口）标签 ─────────────────────────
        map["sourceedit.label.block"] = "整块源码：{0}";
        map["sourceedit.label.meta"] = "文档属性（meta 块）";
        map["sourceedit.label.head"] = "文首源码（meta / 文档属性）";
    }

    private static void AddZhPart2F(Dictionary<string, string> map)
    {
        map["sourceedit.label.whole"] = "整篇源码（逃生口）";
        map["sourceedit.nohead"] = "文首没有可编辑的源码（文档属性写在文首的 `::: meta` 块里），请改用「编辑整篇源码」。";
        // ───────────────────────── 查找 / 替换状态 ─────────────────────────
        map["status.find.nohits"] = "无命中";
        map["status.find.counter"] = "{0} / {1} 处";
        map["status.find.notfound"] = "未找到：{0}";
        map["status.find.hits"] = "第 {0} / {1} 处命中";
        map["status.find.noreplace"] = "未找到可替换的内容";
        map["status.find.replaced"] = "已替换 {0} 处";
        // ───────────────────────── 预览编辑：合并 / 拆分块 ─────────────────────────
        map["reason.merge.splitstart"] = "光标已在块首：Shift+Enter 是从**光标所在行**拆段，请把光标移到要拆开的那一行。";
        map["reason.merge.splitend"] = "光标所在行之后没有可拆的内容：请把光标移到要拆开的那一行。";
        map["status.merge.split"] = "已拆成两块（可 Ctrl+Z 回退）";
        map["reason.merge.first"] = "已是第一块：块首 Backspace 需要上一块才能合并。";
        map["reason.merge.last"] = "已是最后一块：块末 Delete 需要下一块才能合并。";
        map["reason.merge.crosscontainer"] = "上一块与本块不在同一个容器里：跨容器合并会改变文档层级，请在源码栏处理。";
        map["reason.merge.notsamekind"] = "「{0}」与「{1}」不是同类普通块，合并会改坏结构：请在源码栏处理，或用「编辑此块源码」。";
        map["reason.merge.norange"] = "无法定位该块的源码区间，请在源码栏修改。";
        map["reason.merge.notadjacent"] = "两块在源码上不相邻（中间还隔着内容），不能合并。";
        map["status.merge.merged"] = "已并入上一块（可 Ctrl+Z 回退）";
        map["status.merge.mergednext"] = "已并入下一块（可 Ctrl+Z 回退）";
        map["reason.merge.selectionnone"] = "请先选中至少两个块（Shift 连选）再合并。";
        map["reason.merge.selectionkind"] = "只有顶层普通段落能合并：标题、列表、容器与结构块的合并会改变层级或语义。";
        map["reason.merge.selectionnotadjacent"] = "选中的段落并不连续，合并会把中间未选中的块一起吞掉。";
        map["status.merge.selection"] = "已把 {0} 个选中段落合并为一段（可 Ctrl+Z 回退）";
        map["menu.merge.selection"] = "合并选中的段落";
        map["status.merge.ime"] = "输入法正在组合文字：请先完成输入再离开编辑面。";
        map["status.merge.dragging"] = "正在拖动块：拖放过程中不能提交编辑。";
        // ───────────────────────── 预览编辑：类型转换 / 包裹 ─────────────────────────
        map["reason.convert.noline"] = "该块没有源码行，无法定位：请在源码栏操作。";
        map["reason.convert.noselection"] = "没有选中的块。";
        map["reason.convert.notfound"] = "选中块在文档树中未找到。";
        map["reason.convert.discontinuous"] = "选中的块在源码上不连续（中间夹着未选中的块）：包裹会把未选中的内容一起包进去。";
        map["reason.convert.norange"] = "无法定位选中块的源码区间：请在源码栏操作。";
        map["status.convert.wrapped"] = "已把 {0} 个块包进容器（可 Ctrl+Z 回退）";
        map["reason.convert.figure"] = "插图需要图片语法与题注：把普通块包进去只会得到解析错误。请用「插入块 → 结构块 → 图」插入空骨架再填。";
        map["reason.convert.equation"] = "公式需要公式体：请用「插入块 → 结构块 → 公式」插入空骨架再填。";
        map["reason.convert.table"] = "表格需要表格行：请用「插入块 → 结构块 → 完整表格」插入空骨架再填，或用「表格：转为完整表格」转换已有表格。";
        map["reason.convert.pipe"] = "管道表格需要表格行：请用「插入块 → 基础块 → 管道表格」插入空骨架再填。";
        map["reason.convert.compute"] = "计算块 / 指令需要语句或表达式：请用「插入块 → 计算与指令」插入空骨架再填。";
        map["reason.convert.inline"] = "行内格式只作用于文字：请先选中文字，或在源码栏用「插入框」包裹。";
        map["reason.convert.base"] = "基础块（标题 / 列表 / 引用 / 代码 / 分隔线）请用「此块（可视编辑）」里的形态切换，或直接就地改。";
        map["reason.convert.unknown"] = "未知的片段：{0}";
    }

    private static void AddZhPart2G(Dictionary<string, string> map)
    {
        map["reason.convert.firstchapter"] = "这是最前面的一章（没有上一个同级章节可降入）：请在源码栏调整嵌套。";
        map["reason.convert.outermost"] = "它已经在最外层了（父容器不是章节），没有上一层可升。";
        map["reason.convert.sectionchildren"] = "章节块含子块：转成目录会把整章内容一起删掉。请对具体段落用这一项，或用「插入块 → 计算与指令 → 目录」。";
        map["reason.convert.haschildren"] = "该块含子块：转成目录会把子块一起删掉。请先解开容器，或用「插入块 → 计算与指令 → 目录」。";
        map["status.convert.tocontents"] = "已转为目录指令（可 Ctrl+Z 回退）";
        map["reason.convert.emptyfence"] = "围栏内没有内容：解开后没有可留下的行。";
        map["status.convert.unwrapped"] = "已解开容器（可 Ctrl+Z 回退）";
        map["reason.convert.emptyquote"] = "引用框内没有内容：解开后没有可留下的行。";
        map["status.convert.unquoted"] = "已解开引用（可 Ctrl+Z 回退）";
        map["reason.convert.notunwrap"] = "该块不是可解开的容器（只有围栏容器与引用块有「外层」可去掉）。";
        // ───────────────────────── 预览编辑：片段插入 ─────────────────────────
        map["reason.snippet.unknown"] = "未知的片段：{0}";
        map["reason.snippet.noline"] = "该块没有源码行，无法定位。";
        map["reason.snippet.inlinewrap"] = "行内片段要作用在文字上：请先选中文字，或在源码栏用「插入框」包裹。";
        map["status.snippet.below"] = "已在下方插入「{0}」（可 Ctrl+Z 回退）";
        map["status.snippet.at"] = "已在{0}插入「{1}」（可 Ctrl+Z 回退）";
        map["reason.snippet.noblockline"] = "无法定位该块的起始行。";
        map["reason.snippet.notcontainer"] = "该块不是容器：不能在它内部插入新块。";
        map["reason.snippet.itemrange"] = "无法定位列表条目的子块区间。";
        map["reason.snippet.containend"] = "无法定位容器末尾。";
        map["reason.snippet.prefix"] = "容器内没有逐行前缀记录：宁可不插，也不把新块写到容器外面。";
        map["reason.snippet.badposition"] = "未知的插入位置。";
        map["snippet.position.above"] = "上方";
        map["snippet.position.below"] = "下方";
        map["snippet.position.end"] = "末尾";
        map["snippet.position.inside"] = "内部";
        map["status.snippet.multiselect"] = "已选中多个块：片段将依次插到每个块上。";
        map["status.snippet.none"] = "没有可插入的块。";
        // ───────────────────────── 结构操作：表格 / 列表 / 分栏 / 标签页 ─────────────────────────
        map["reason.struct.rowindex"] = "行序号越界，请重新点击目标单元格。";
        map["status.struct.rowindex"] = "行序号越界，请重新点击目标单元格。";
        map["status.struct.rowinserted.above"] = "已在上方插入一行（可 Ctrl+Z 回退）";
        map["status.struct.rowinserted.below"] = "已在下方插入一行（可 Ctrl+Z 回退）";
        map["reason.struct.onerow"] = "表格只剩一行，不能再删。";
        map["status.struct.rowdeleted"] = "已删除该行（可 Ctrl+Z 回退）";
        map["status.struct.colinserted.left"] = "已在左侧插入一列（可 Ctrl+Z 回退）";
        map["status.struct.colinserted.right"] = "已在右侧插入一列（可 Ctrl+Z 回退）";
        map["reason.struct.onecol"] = "表格只剩一列，不能再删。";
        map["status.struct.coldeleted"] = "已删除该列（可 Ctrl+Z 回退）";
        map["status.struct.needcell"] = "请先点击表格内的单元格。";
        map["status.struct.tabledeleted"] = "已删除整个表格（可 Ctrl+Z 回退）";
        map["reason.struct.mergedrow"] = "该行含跨行合并（`^^`）：无法定位列边界，请在源码栏修改。";
    }

    private static void AddZhPart2H(Dictionary<string, string> map)
    {
        map["reason.struct.mismatchline"] = "表格第 {0} 行的分段数与列数不符：单元格文字编辑无法定位，请在源码栏修改。";
        map["reason.struct.segcount"] = "表格第 {0} 行的分段数是 {1}，列数是 {2}：两者不一致，请在源码栏修改。";
        map["reason.struct.colindex"] = "列序号越界，请重新点击目标单元格。";
        map["reason.struct.nosourceline"] = "无法定位该行的源码行。";
        map["status.struct.colrewritten"] = "已重写该列（可 Ctrl+Z 回退）";
        map["status.struct.needitem"] = "请先点击列表项。";
        map["reason.struct.itemlocate"] = "无法定位该列表项的源码区间，请在源码栏修改。";
        map["content.newitem"] = "新条目";
        map["status.struct.iteminserted.above"] = "已在上方插入列表项（可 Ctrl+Z 回退）";
        map["status.struct.iteminserted.below"] = "已在下方插入列表项（可 Ctrl+Z 回退）";
        map["status.struct.itemdeleted"] = "已删除该列表项（可 Ctrl+Z 回退）";
        map["reason.struct.itemline"] = "无法定位该列表项的起始行。";
        map["reason.struct.itemmarker"] = "无法定位该列表项的标记（`-` / 数字 / `[x]`）。";
        map["content.newcolumn"] = "新栏";
        map["status.struct.layoutcol.left"] = "已在左侧插入分栏（可 Ctrl+Z 回退）";
        map["status.struct.layoutcol.right"] = "已在右侧插入分栏（可 Ctrl+Z 回退）";
        map["reason.struct.onecolumn"] = "分栏只剩一个，不能再删。";
        map["status.struct.layoutcol.deleted"] = "已删除该分栏（可 Ctrl+Z 回退）";
        map["content.newtab"] = "新标签";
        map["status.struct.tabinserted.before"] = "已在其前插入标签页（可 Ctrl+Z 回退）";
        map["status.struct.tabinserted.after"] = "已在其后插入标签页（可 Ctrl+Z 回退）";
        map["status.struct.tabdeleted"] = "已删除该标签页（可 Ctrl+Z 回退）";
        map["reason.struct.needlayout"] = "请先点击分栏 / 标签页结构。";
        map["reason.struct.layouthead"] = "无法定位布局块头行，请在源码栏检查。";
        map["reason.struct.colsparam"] = "无法定位分栏参数（width / gap），请在源码栏检查。";
        map["reason.struct.insertline"] = "无法定位插入行。";
        map["reason.struct.rangeinvalid"] = "源码行范围无效。";
        map["reason.struct.blockline"] = "无法定位该块的起始行。";
        map["reason.struct.emptyspan"] = "该块的源码行范围为空。";
        // ───────────────────────── 表格与列表：标记 / 对齐 / 合并 ─────────────────────────
        map["status.table.markerchanged"] = "已把列表标记改为{0}（可 Ctrl+Z 回退）";
        map["table.marker.bullet"] = "圆点（-）";
        map["table.marker.ordered"] = "数字（1.）";
        map["table.marker.taskunchecked"] = "未勾选任务（[ ]）";
        map["table.marker.taskchecked"] = "已勾选任务（[x]）";
        map["table.marker.plain"] = "无标记（纯文本行）";
        map["reason.table.itemline"] = "无法定位该列表项的起始行。";
        map["reason.table.itemmarker"] = "无法定位该列表项的标记（`-` / 数字 / `[x]`）。";
        map["reason.table.sepline"] = "无法定位表格分隔行（`| --- |`）。";
        map["reason.table.segindex"] = "分段序号越界，请重新点击目标单元格。";
        map["status.table.alignmentchanged"] = "已把第 {0} 列的对齐改为{1}（可 Ctrl+Z 回退）";
    }

    private static void AddZhPart2I(Dictionary<string, string> map)
    {
        map["table.alignment.left"] = "左对齐";
        map["table.alignment.center"] = "居中";
        map["table.alignment.right"] = "右对齐";
        map["reason.table.noseparator"] = "该表格缺少分隔行（`| --- |`）：无法定位列边界，请在源码栏修改。";
        map["reason.table.notable"] = "目标不是表格。";
        map["reason.table.headerparams"] = "该表带块头参数（{0}），转成管道表会丢掉它们；请先在属性面板里去掉，或在源码栏转换。";
        map["reason.table.lossy"] = "转成管道表会丢掉：{0}（9.3 的反方向本来就有损）；请保留完整表，或在源码栏手工改写。";
        map["reason.table.declaredmerge"] = "完整表的合并写在单元格行尾（`^N` / `vM`），右键合并只处理管道表；请在源码栏改这个标记。";
        map["status.table.converted.full"] = "已转为完整表格（可 Ctrl+Z 回退）";
        map["status.table.converted.pipe"] = "已转为管道表格（可 Ctrl+Z 回退）";
        map["reason.table.norange"] = "无法定位该表格的源码区间，请在源码栏修改。";
        map["reason.table.badline"] = "第 {0} 行不是表格行（不以 `|` 开头）。";
        map["reason.table.nobody"] = "表格没有正文行。";
        map["reason.table.mergeleft"] = "已经是第一格：左边没有可合并的单元格。";
        map["reason.table.mergeup"] = "已经是第一行：上方没有可合并的单元格。";
        map["reason.table.rowread"] = "无法读取该行内容。";
        map["reason.table.segindex2"] = "分段序号越界，请重新点击目标单元格。";
        map["reason.table.cellcontent"] = "这一格有内容（{0}），合并会把内容丢掉：请先清空它，或在源码栏合并。";
        map["status.table.merged.left"] = "已与左侧单元格合并（可 Ctrl+Z 回退）";
        map["status.table.merged.up"] = "已与上方单元格合并（可 Ctrl+Z 回退）";
        map["reason.table.nomerges.all"] = "该表格没有合并单元格。";
        map["reason.table.nomerges.row"] = "该行没有合并单元格。";
        map["status.table.split"] = "已拆开 {0} 处合并（可 Ctrl+Z 回退）";
        map["status.table.needitem2"] = "请先点击列表项。";
        map["status.table.needcell.align"] = "请先点击要对齐的单元格。";
        map["status.table.needcell.form"] = "请先点击要格式化的单元格。";
        map["status.table.needcell.merge"] = "请先点击要合并的单元格。";
        map["status.table.needcell.split"] = "请先点击要拆开的单元格。";
        map["reason.table.linerange"] = "无法定位该行的源码区间。";
        // ───────────────────────── 可视化编辑：块选区 / 块级剪贴板 / 拖放 / 属性面板 / 源码通道 ─────────────────────────
        map["status.selection.cleared.count"] = "已取消块选中（{0} 个）";
        map["status.selection.cleared"] = "已取消块选中";
        map["status.selection.many"] = "已选中 {0} 个块（第 {1}–{2} 行）";
        map["status.selection.describe"] = "已选中 {0}（第 {1} 行）";
        map["status.selection.hint"] = "{0}：Delete 删除 · Ctrl+C/X/V 剪贴板 · Tab/Shift+Tab 层级 · Esc 取消";
        map["status.selection.none"] = "请先在预览中选中块（单击选中 · Ctrl 加选 · Shift 连选）";
        map["status.selection.pastetarget"] = "请先在预览中选中或点击要粘贴到的位置。";
        map["status.selection.unchanged"] = "没有变化";
        map["status.selection.deleted"] = "已删除 {0} 个块（连同各自子树）";
        map["reason.selection.norange"] = "无法定位选中块的源码区间，请在源码栏修改。";
        map["reason.selection.nocopy"] = "无法定位选中块的源码区间，未复制。";
    }

    private static void AddZhPart2J(Dictionary<string, string> map)
    {
        map["status.clip.copied.many"] = "已复制 {0} 个块的源码到剪贴板";
        map["reason.block.norange"] = "无法定位该块的源码区间，请在源码栏修改。";
        map["reason.block.nosourceline"] = "无法定位该块所在的源码行";
        map["reason.block.noheaderfields"] = "该块在块头行上没有可编辑属性（属性面板只改写块头参数），请在源码栏修改。";
        map["reason.block.notinlayout"] = "无法定位该块在文档中的位置。";
        map["status.block.deleted"] = "已删除该块（含其内容）";
        map["status.component.failed"] = "交互操作未生效：{0}";
        map["status.block.thematic"] = "已转为分隔线";
        map["status.blockpanel.opened"] = "已打开块属性面板：改完点「应用」写回块头行，Esc 关闭";
        map["status.blockpanel.unchanged"] = "属性没有变化";
        map["status.blockpanel.written"] = "块属性已写回";
        map["status.nowrite"] = "未写回：{0}";
        map["note.blockpanel.equation"] = "公式按《PRT 标准》第 13 章降级为代码块呈现，本实现不渲染数学符号（内容逐字保留）。";
        map["note.blockpanel.compute"] = "计算块：`run` / `func` 由本实现的 PRTA 引擎执行，结果经 `EMIT` 写入端口、显示在正文 `[[output:端口]]` 处；`set` / `if` / `loop` 不是标准构造（报 PRT0021），不执行。参数改动只改源码文本。";
        map["clip.copy.blocks"] = "复制所选块到剪贴板";
        map["clip.paste.after"] = "粘贴剪贴板文本到该块之后";
        map["status.clip.denied"] = "未获剪贴板许可，未复制（源码未改动）。";
        map["status.clip.copied"] = "已复制该块源码到剪贴板";
        map["status.clip.cut"] = "已剪切该块到剪贴板";
        map["status.clip.empty"] = "剪贴板里没有可粘贴的文本。";
        map["status.clip.pasted"] = "已粘贴到该块之后";
        map["status.drag.moved"] = "已移动该块（Ctrl+Z 可回退）";
        map["reason.drag.self"] = "落点就是被拖动的块本身：没有变化。";
        map["reason.drag.selfsubtree"] = "不能把块拖进它自己的子树里（那会形成自包含）。";
        map["reason.drag.norange"] = "无法定位被拖动块的源码区间，请在源码栏修改。";
        map["reason.drag.emptysource"] = "被拖动的块没有可搬运的源码。";
        map["reason.drag.inside"] = "落点在被拖动块的区间内部：请拖到目标块的上方 / 下方，或拖进目标容器。";
        map["reason.drag.notargetline"] = "目标块没有可定位的源码行，请在源码栏修改。";
        map["reason.drag.targetline"] = "无法定位目标块所在的源码行。";
        map["reason.drag.targetrange"] = "无法定位目标块的源码区间。";
        map["reason.drag.notcontainer"] = "「{0}」不是能装块的容器：请拖到它的上方 / 下方，或拖进容器 / 列表条目。";
        map["reason.drag.stale"] = "被拖动的块已不在原处（文档可能刚被改过）：请重新拖动。";
        map["reason.drag.noplace"] = "这里放不下：请拖到某个块的上方 / 下方，或拖进容器 / 列表条目。";
        map["status.convert.clickblock"] = "请先在预览中点击要操作的块。";
        map["status.convert.alreadyform"] = "该块已是此形态";
        map["status.convert.rewritten"] = "已改写为{0}";
        map["reason.convert.multiline"] = "该块跨多行或类型不适合整体改写，请直接在预览中编辑文字，或在源码栏转换。";
        map["reason.move.crosscontainer"] = "相邻块不在同一个容器里：跨容器移动会改变层级，请用「插入到该块内部」或源码栏。";
        map["reason.ast.notparsed"] = "文档尚未解析完成，暂无法执行此操作。";
        map["reason.ast.roundtrip"] = "该编辑触发了会改变文档结构的回读差异，已取消，请在源码栏执行。";
    }

    private static void AddZhPart2K(Dictionary<string, string> map)
    {
        map["status.ast.failed"] = "未能完成编辑：{0}";
        map["status.ast.serialize"] = "源码序列化失败，已取消本次编辑：{0}";
        map["status.ast.recheck"] = "回读校验失败，已取消本次编辑：{0}";
        map["status.meta.written"] = "文档属性已写回 `meta`（一次撤销可回退）";
        map["status.meta.added"] = "已在文首补上 `meta` 并写入文档属性（一次撤销可回退）";
    }

    private static void AddZhPart2(Dictionary<string, string> map)
    {
        AddZhPart2A(map); AddZhPart2B(map); AddZhPart2C(map); AddZhPart2D(map); AddZhPart2E(map); AddZhPart2F(map);
        AddZhPart2G(map); AddZhPart2H(map); AddZhPart2I(map); AddZhPart2J(map); AddZhPart2K(map);
    }
}
