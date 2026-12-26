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
    private static void AddZhPart1A(Dictionary<string, string> map)
    {
        // ───────────────────────── 通用 ─────────────────────────
        map["app.name"] = "DRT 阅读器";
        map["common.ok"] = "确定";
        map["common.cancel"] = "取消";
        map["common.close"] = "关闭";
        map["common.reset"] = "恢复默认";
        map["common.browse"] = "浏览…";
        map["common.refresh"] = "刷新";
        map["common.yes"] = "是";
        map["common.no"] = "否";
        // ───────────────────────── 标题栏 ─────────────────────────
        map["caption.minimize"] = "最小化";
        map["caption.maximize"] = "最大化";
        map["caption.restore"] = "还原";
        map["caption.close"] = "关闭";
        // ───────────────────────── 菜单：文件 ─────────────────────────
        map["menu.file"] = "文件(_F)";
        map["menu.file.new"] = "新建(_N)";
        map["menu.file.open"] = "打开(_O)…";
        map["menu.file.recent"] = "最近打开(_R)";
        map["tab.menu.close"] = "关闭标签";
        map["tab.menu.closeothers"] = "关闭其他标签";
        map["tab.menu.closeall"] = "关闭全部标签";
        map["tab.menu.copypath"] = "复制文件路径";
        map["menu.file.saveall"] = "全部保存";
        map["status.saveall.none"] = "所有文档均无未保存修改";
        map["status.saveall.done"] = "已保存 {0} 个文档";
        map["status.saveall.aborted"] = "保存全部已中止（有文档未保存或已取消）";
        map["status.tab.copiedpath"] = "已复制文件路径：{0}";
        map["status.tab.copypath.failed"] = "复制文件路径失败，请稍后重试";
        map["settings.resetall"] = "恢复默认设置";
        map["settings.resetall.tip"] = "恢复界面、编辑、语言与启动偏好默认值（保留最近打开与教程进度）";
        map["menu.file.recent.empty"] = "（暂无最近打开）";
        map["menu.file.recent.clear"] = "清除最近记录";
        map["menu.file.save"] = "保存(_S)";
        map["menu.file.saveas"] = "另存为(_A)…";
        map["menu.file.reload"] = "重新载入";
        map["menu.file.closetab"] = "关闭当前标签";
        map["menu.file.closeall"] = "关闭全部标签";
        map["menu.file.reopenclosed"] = "重新打开关闭的标签(_T)";
        map["status.reopen.none"] = "没有可重新打开的标签页";
        map["status.reopen.failed"] = "无法重新打开：{0}";
        map["status.reopen.done"] = "已重新打开：{0}";
        map["menu.file.export.html"] = "导出为 HTML…";
        map["menu.file.export.markdown"] = "导出为 Markdown…";
        map["menu.file.export.text"] = "导出为纯文本…";
        map["menu.file.attach.add"] = "嵌入附件…";
        map["menu.file.export.attachments"] = "导出内嵌附件…";
        map["menu.file.import.html"] = "从 HTML 新建文档…";
        map["menu.file.import.html.tip"] = "把网页或 Word 导出的 HTML 转成 PRT 文档（新标签打开）";
        map["menu.file.print"] = "打印…";
        map["menu.file.exit"] = "退出(_X)";
        // ───────────────────────── 菜单：编辑 ─────────────────────────
        map["menu.edit"] = "编辑(_E)";
        map["menu.edit.undo"] = "撤销";
        map["menu.edit.redo"] = "重做";
        map["menu.edit.cut"] = "剪切";
        map["menu.edit.copy"] = "复制";
        map["menu.edit.paste"] = "粘贴";
        map["menu.edit.selectline"] = "选中光标所在整行";
        map["menu.edit.find"] = "查找…";
        map["menu.edit.replace"] = "替换…";
        map["menu.edit.selectall"] = "全选";
    }

    private static void AddZhPart1B(Dictionary<string, string> map)
    {
        // ───────────────────────── 菜单：插入 / 视图 ─────────────────────────
        map["menu.insert"] = "插入(_I)";
        map["menu.insert.semantic"] = "语义框（13 类）";
        map["menu.insert.structure"] = "结构块";
        map["menu.insert.basic"] = "基础块";
        map["menu.view"] = "视图(_V)";
        map["menu.view.mode.editor"] = "仅源码编辑";
        map["menu.view.mode.split"] = "分栏（源码 + 可视化编辑）";
        map["menu.view.mode.preview"] = "可视化编辑";
        map["menu.view.outline"] = "显示目录面板";
        map["menu.view.problems"] = "显示诊断面板";
        map["menu.view.wordwrap"] = "编辑器自动换行";
        map["menu.view.zoomin"] = "放大";
        map["menu.view.zoomout"] = "缩小";
        map["menu.view.zoomreset"] = "重置缩放";
        map["menu.view.strict"] = "强制严格模式（忽略文档内 strict 声明）";
        // ───────────────────────── 菜单：主题 ─────────────────────────
        map["menu.theme"] = "主题(_T)";
        map["menu.theme.interface"] = "界面配色";
        map["menu.theme.interface.light"] = "浅色";
        map["menu.theme.interface.dark"] = "深色";
        map["menu.theme.preview"] = "预览主题（PRT 主题，标准第 12 章）";
        map["menu.theme.preview.follow"] = "跟随文档声明";
        map["menu.theme.preview.default"] = "default";
        map["menu.theme.preview.dark"] = "dark";
        map["menu.theme.preview.print"] = "print";
        map["menu.theme.preview.accessible"] = "accessible";
        // ───────────────────────── 菜单：设置 / 帮助 ─────────────────────────
        map["menu.settings"] = "设置(_S)";
        map["menu.settings.general"] = "总设置…";
        map["menu.settings.tutorial"] = "打开教程（内置）";
        map["menu.settings.authorguide"] = "打开作者指南（内置）";
        map["menu.help"] = "帮助(_H)";
        map["menu.help.sample"] = "打开示例文档…";
        map["menu.help.activation"] = "激活与授权…";
        map["menu.help.compliance"] = "符合性声明…";
        map["menu.help.security"] = "安全中心…";
        map["menu.help.shortcuts"] = "快捷键…";
        map["menu.help.about"] = "关于…";
        // ───────────────────────── 命令栏 ─────────────────────────
        map["toolbar.new"] = "新建";
        map["toolbar.new.tip"] = "新建文档（Ctrl+N）";
        map["toolbar.open"] = "打开";
        map["toolbar.open.tip"] = "打开文档（Ctrl+O）";
    }

    private static void AddZhPart1C(Dictionary<string, string> map)
    {
        map["toolbar.save"] = "保存";
        map["toolbar.save.tip"] = "保存（Ctrl+S）";
        map["toolbar.undo.tip"] = "撤销（Ctrl+Z）";
        map["toolbar.redo.tip"] = "重做（Ctrl+Y）";
        map["toolbar.find"] = "查找";
        map["toolbar.find.tip"] = "查找（Ctrl+F）";
        map["toolbar.replace"] = "替换";
        map["toolbar.replace.tip"] = "替换（Ctrl+H）";
        map["toolbar.mode.source"] = "源码";
        map["toolbar.mode.split"] = "分栏";
        map["toolbar.mode.preview"] = "可视化";
        map["toolbar.outline"] = "目录";
        map["toolbar.outline.tip"] = "显示 / 隐藏目录面板";
        map["toolbar.problems"] = "诊断";
        map["toolbar.problems.tip"] = "显示 / 隐藏诊断面板";
        map["toolbar.export.html.tip"] = "导出为 HTML 文件";
        map["toolbar.export.markdown.tip"] = "导出为 Markdown 文件";
        map["toolbar.export.text"] = "纯文本";
        map["toolbar.export.text.tip"] = "导出为纯文本文件";
        map["toolbar.print"] = "打印";
        map["toolbar.print.tip"] = "打印（Ctrl+P）";
        // ───────────────────────── 面板 ─────────────────────────
        map["panel.outline"] = "目录";
        map["panel.problems"] = "诊断";
        map["panel.problems.count"] = "错误 {0} · 警告 {1} · 提示 {2}";
        map["panel.problems.empty"] = "没有诊断问题";
        map["panel.problems.empty.filtered"] = "当前筛选下没有问题";
        map["panel.problems.filter.tip"] = "按严重度筛选";
        map["panel.problems.filter.all"] = "全部";
        map["panel.problems.filter.error"] = "错误";
        map["panel.problems.filter.warning"] = "警告";
        map["panel.problems.filter.info"] = "提示";
        map["panel.problems.copy"] = "复制这条诊断";
        map["panel.problems.copyall"] = "复制全部诊断";
        map["panel.problems.copied"] = "已复制 {0} 条诊断";
        map["panel.problems.none"] = "没有可跳转的诊断";
        map["panel.problems.file"] = "文件：{0}";
        // ───────────────────────── 状态栏 ─────────────────────────
        map["status.ready"] = "就绪";
        map["status.position"] = "行 {0}，列 {1}";
        map["status.chars"] = "{0} 字符";
        map["status.stats"] = "{0} 字符 · {1} 行 · {2} 词";
    }

    private static void AddZhPart1D(Dictionary<string, string> map)
    {
        map["status.diagnostics"] = "错误 {0} · 警告 {1}";
        map["status.diagnostics.tip"] = "打开诊断面板（Ctrl+Shift+M）";
        map["status.mode.editor"] = "源码";
        map["status.mode.split"] = "分栏";
        map["status.mode.preview"] = "可视化";
        map["status.interface.dark"] = "界面配色：深色";
        map["status.interface.light"] = "界面配色：浅色";
        map["status.zoom"] = "缩放：{0}%";
        map["status.wordwrap.on"] = "编辑器已启用自动换行";
        map["status.wordwrap.off"] = "编辑器已关闭自动换行";
        map["status.strict.forced"] = "已强制严格模式：文档内的 strict 声明被忽略";
        map["status.strict.follow"] = "严格模式：遵循文档内 strict 声明（未声明时为严格）";
        map["status.previewtheme"] = "预览主题：{0}";
        map["status.previewtheme.follow"] = "预览主题：跟随文档声明";
        map["status.settings.applied"] = "设置已应用";
        map["status.recent.cleared"] = "已清除最近打开记录";
        map["status.settings.preview"] = "设置预览中（点「确定」保存）";
        map["status.settings.reverted"] = "已放弃本次设置改动";
        map["status.language.restart"] = "语言已切换，重启程序后完全生效";
        map["status.splash.updated"] = "启动界面图片已更新";
        map["status.splash.reset"] = "已恢复内置启动界面";
        map["status.print.done"] = "已送出打印";
        map["status.print.cancelled"] = "已取消打印";
        map["status.bundled.missing"] = "{0}——请确认安装目录下的「帮助」文件夹完整。";
        map["status.bundled.opened"] = "已打开内置{0}：{1}";
        map["status.bundled.switched"] = "已切换到已打开的{0}";
        map["doc.authorguide"] = "作者指南";
        map["doc.authorguide.missing"] = "未随程序找到《PRT 作者指南》文件";
        map["status.tutorial.opened"] = "已打开互动教程：左边选课，右边读、试、看效果";
        map["status.conformance"] = "DRT v{0} · CORE · 计算已启用";
        map["status.comp.degraded"] = " · 含 COMP 降级";
        // ───────────────────────── 设置窗口 ─────────────────────────
        map["settings.title"] = "设置";
        map["settings.footer"] = "改动会立刻生效（预览）；点「确定」保存，取消或直接关闭则恢复原样。";
        map["settings.tab.appearance"] = "外观";
        map["settings.tab.editor"] = "编辑";
        map["settings.tab.startup"] = "启动与语言";
        map["settings.interface"] = "界面配色";
        map["settings.interface.light"] = "浅色";
        map["settings.interface.dark"] = "深色";
        map["settings.interface.hint"] = "影响菜单、面板等程序自身的样子；预览区会跟随界面配色（文档里另有声明时以文档为准）。";
        map["settings.previewtheme"] = "文档外观（预览主题）";
    }

    private static void AddZhPart1E(Dictionary<string, string> map)
    {
        map["settings.previewtheme.follow"] = "跟随文档里的声明（未声明时跟随界面）";
        map["settings.previewtheme.default"] = "默认（浅色）";
        map["settings.previewtheme.dark"] = "深色";
        map["settings.previewtheme.print"] = "打印（黑白）";
        map["settings.previewtheme.accessible"] = "高可读性（无障碍）";
        map["settings.previewtheme.hint"] = "只影响文档显示的样子，不改动文档内容。";
        map["settings.zoom"] = "缩放";
        map["settings.wordwrap"] = "长行自动折行显示（不插入换行）";
        map["settings.strict"] = "严格校验收发（发现写法问题就报错）";
        map["settings.strict.hint"] = "默认按「尽量显示」处理：能看懂的照常显示，看不懂的原样保留。勾选后改为严格模式，遇到问题会直接报错，适合定稿前检查。";
        map["settings.largefile"] = "允许打开超大文件";
        map["settings.largefile.hint"] = "未启用时，超过 1.75 MB 的文件拒绝打开，避免把超大文本一次性载入编辑器。启用后按正常流程打开。";
        map["settings.chineseFormatCheck"] = "启用中文格式检查";
        map["settings.chineseFormatCheck.hint"] = "开启后，诊断面板会提示中文文本格式问题（如中英文间缺空格、英文标点混用、省略号/破折号格式不规范等）。";
        map["settings.autoCorrectChinese"] = "自动纠正中文格式";
        map["settings.autoCorrectChinese.hint"] = "开启后，在写回源码时自动纠正可自动纠错的中文格式问题。";
        map["settings.safetyProtection"] = "启用安全保护";
        map["settings.safetyProtection.hint"] = "开启后，文件读写、剪贴板、打印等敏感行为都经安全运行时申报与审计。关闭相当于取下保护墙，请谨慎操作。";
        map["settings.viewmode"] = "默认显示方式";
        map["settings.viewmode.editor"] = "仅代码";
        map["settings.viewmode.split"] = "分栏";
        map["settings.viewmode.preview"] = "仅可视化";
        map["settings.viewmode.hint"] = "新建文档或打开程序时用哪种视图；工具栏与「视图」菜单里随时可以临时切换。";
        map["settings.splash.enable"] = "启动时显示启动界面";
        map["settings.splash.image"] = "启动界面图片";
        map["settings.splash.builtin"] = "内置图片";
        map["settings.splash.hint"] = "支持 PNG / JPG / BMP；建议使用 2:1 左右的横图（如 640×320）。图片会复制到程序所在文件夹，原文件删除或移动都不影响。";
        map["settings.language"] = "界面语言";
        map["settings.language.system"] = "跟随系统";
        map["settings.language.zh"] = "简体中文";
        map["settings.language.en"] = "English";
        map["settings.language.hint"] = "切换后菜单、对话框等在下一次启动时完全生效。";
        map["settings.defaultview.changed"] = "默认显示方式：{0}";
        map["settings.splash.failed"] = "启动图片设置失败：{0}";
        map["settings.save.failed"] = "设置未能保存：{0}";
        // ───────────────────────── 教程窗口 ─────────────────────────
        map["tutorial.title"] = "教程";
        map["tutorial.subtitle"] = "边做边学：左边选课，右边读、试、看效果";
        map["tutorial.lessons"] = "课程";
        map["tutorial.progress"] = "第 {0} / {1} 课";
        map["tutorial.snippet"] = "本课示例（可插入编辑器）";
    }

    private static void AddZhPart1F(Dictionary<string, string> map)
    {
        map["tutorial.demo"] = "效果预览（与本程序同一条渲染管线）";
        map["tutorial.insert"] = "插入到编辑器";
        map["tutorial.inserted"] = "已插入到你当前光标的位置";
        map["tutorial.no.editor"] = "没有打开的文档，请先新建或打开一个文档。";
        map["tutorial.prev"] = "上一课";
        map["tutorial.next"] = "下一课";
        map["tutorial.tab.lesson"] = "课程与练习";
        map["tutorial.tab.quiz"] = "结业测试";
        map["tutorial.practice"] = "动手练习";
        map["tutorial.practice.insert"] = "插入起始片段";
        map["tutorial.practice.check"] = "校验我的写法";
        map["tutorial.practice.answer"] = "看参考答案";
        map["tutorial.practice.passed"] = "✓ 全部通过，这一课完成了。";
        map["tutorial.practice.failed"] = "还差 {0} 项没通过：请照着下面的清单逐条改。";
        map["tutorial.practice.noeditor"] = "没有可校验的文档：请先把「起始片段」插入编辑器，改好后再来校验。";
        map["tutorial.practice.note"] = "参考要点";
        map["tutorial.practice.answerlabel"] = "参考答案";
        map["tutorial.practice.done"] = "本课练习已完成";
        map["tutorial.quiz.title"] = "结业测试";
        map["tutorial.quiz.subtitle"] = "覆盖各课的必记要点；答对 {0} 题即通过。";
        map["tutorial.quiz.submit"] = "交卷";
        map["tutorial.quiz.retake"] = "重做一遍";
        map["tutorial.quiz.score"] = "得分 {0} · 答对 {1} / {2} 题";
        map["tutorial.quiz.passed"] = "通过！可以开始写自己的文档了。";
        map["tutorial.quiz.failed"] = "未通过：把下面标红的题目对应的课程再读一遍，然后重做。";
        map["tutorial.quiz.best"] = "历史最好成绩：{0} 分";
        map["tutorial.quiz.unanswered"] = "未作答";
        map["tutorial.quiz.right"] = "✓ 正确";
        map["tutorial.quiz.wrong"] = "✗ 答错（正确选项：{0}）";
        map["tutorial.quiz.why"] = "解析";
        // ───────────────────────── 启动界面 ─────────────────────────
        map["splash.loading"] = "正在装载界面…";
        map["splash.version"] = "版本 {0}";
        // ───────────────────────── 打印 ─────────────────────────
        map["print.title"] = "打印预览";
        map["print.page"] = "第 {0} / {1} 页";
        map["print.header"] = "页眉（文档标题）";
        map["print.footer"] = "页脚（页码）";
        map["print.paper"] = "纸张";
        map["print.paper.a4"] = "A4";
        map["print.paper.a5"] = "A5";
        map["print.paper.letter"] = "Letter";
    }

    private static void AddZhPart1G(Dictionary<string, string> map)
    {
        map["print.orientation"] = "方向";
        map["print.orientation.portrait"] = "纵向";
        map["print.orientation.landscape"] = "横向";
        map["print.margin"] = "页边距";
        map["print.margin.narrow"] = "窄";
        map["print.margin.normal"] = "常规";
        map["print.margin.wide"] = "宽";
        map["print.monochrome"] = "黑白打印（省墨）";
        map["print.do"] = "打印…";
        map["print.prev"] = "上一页";
        map["print.next"] = "下一页";
        map["print.missing"] = "当前没有可打印的文档。";
        map["print.dialog.title"] = "打印";
        // ───────────────────────── 关于 ─────────────────────────
        map["about.title"] = "关于";
        map["about.tagline"] = "写文档、看文档，都在同一个窗口里完成。";
        map["about.credit"] = "编写：Dfrisc 俱乐部科技工作团　审定：中央工作局";
        map["about.version"] = "版本 {0}";
        map["about.spec"] = "符合 DRT v{0} CORE 等级 · 不声明 EXT · 计算按 COMP 章条款实现";
        map["about.feature.title"] = "功能一览";
        map["about.feature.1"] = "左边写、右边看：点哪一边，另一边自动跳到对应位置并高亮";
        map["about.feature.2"] = "标题、列表、表格、提示框、图片、按钮等常用写法都支持";
        map["about.feature.3"] = "能打开 .prt 文档与 .md 文件，也能把网页（HTML）转成文档";
        map["about.feature.4"] = "界面全部原生绘制，不使用 WebView 或任何浏览器内核";
        map["about.feature.5"] = "按 F1 打开随程序附带的《PRT 教程》，边做边学";
        map["about.license.title"] = "当前授权";
        map["about.license.hint"] = "授权只保存在程序同级目录；本机其他副本各自独立，互不影响。";
        map["about.button.compliance"] = "符合性声明";
        map["about.button.shortcuts"] = "快捷键";
        map["about.button.activation"] = "激活与授权…";
        // ───────────────────────── 激活 ─────────────────────────
        map["activation.title"] = "激活与授权";
        map["activation.subtitle"] = "离线激活 · RSA-2048 签名校验 · 全程不联网";
        map["activation.section.current"] = "当前授权";
        map["activation.section.issuer"] = "签发明细";
        map["activation.section.levels"] = "等级与权益";
        map["activation.section.code"] = "激活码";
        map["activation.code.hint"] = "由供应商离线签发，含用户名、邮箱、等级与有效期；整行粘贴即可。";
        map["activation.badge.none"] = "未激活";
        map["activation.badge.vip"] = "VIP";
        map["activation.issued.at"] = "签发时间";
        map["activation.quota"] = "授权量";
    }

    private static void AddZhPart1H(Dictionary<string, string> map)
    {
        map["activation.quota.value"] = "{0} 台设备";
    }

    private static void AddZhPart1(Dictionary<string, string> map)
    {
        AddZhPart1A(map); AddZhPart1B(map); AddZhPart1C(map); AddZhPart1D(map); AddZhPart1E(map); AddZhPart1F(map);
        AddZhPart1G(map); AddZhPart1H(map);
    }
}
