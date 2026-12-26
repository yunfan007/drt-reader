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
    private static void AddEnPart1A(Dictionary<string, string> map)
    {
        // ───────────────────────── Common ─────────────────────────
        map["app.name"] = "DRT Reader";
        map["common.ok"] = "OK";
        map["common.cancel"] = "Cancel";
        map["common.close"] = "Close";
        map["common.reset"] = "Restore default";
        map["common.browse"] = "Browse…";
        map["common.refresh"] = "Refresh";
        map["common.yes"] = "Yes";
        map["common.no"] = "No";
        // ───────────────────────── Caption bar ─────────────────────────
        map["caption.minimize"] = "Minimize";
        map["caption.maximize"] = "Maximize";
        map["caption.restore"] = "Restore";
        map["caption.close"] = "Close";
        // ───────────────────────── Menu: File ─────────────────────────
        map["menu.file"] = "File";
        map["menu.file.new"] = "New";
        map["menu.file.open"] = "Open…";
        map["menu.file.recent"] = "Recent Files";
        map["tab.menu.close"] = "Close Tab";
        map["tab.menu.closeothers"] = "Close Other Tabs";
        map["tab.menu.closeall"] = "Close All Tabs";
        map["tab.menu.copypath"] = "Copy File Path";
        map["menu.file.saveall"] = "Save All";
        map["status.saveall.none"] = "All documents are already saved";
        map["status.saveall.done"] = "Saved {0} document(s)";
        map["status.saveall.aborted"] = "Save All stopped (a document was not saved or was cancelled)";
        map["status.tab.copiedpath"] = "File path copied: {0}";
        map["status.tab.copypath.failed"] = "Could not copy the file path; try again later";
        map["settings.resetall"] = "Restore Defaults";
        map["settings.resetall.tip"] = "Restore appearance, editing, language and startup defaults (keeps recent files and tutorial progress)";
        map["menu.file.recent.empty"] = "(No recent files)";
        map["menu.file.recent.clear"] = "Clear Recent List";
        map["menu.file.save"] = "Save";
        map["menu.file.saveas"] = "Save as…";
        map["menu.file.reload"] = "Reload";
        map["menu.file.closetab"] = "Close tab";
        map["menu.file.closeall"] = "Close all tabs";
        map["menu.file.reopenclosed"] = "Reopen Closed Tab";
        map["status.reopen.none"] = "No closed tabs to reopen";
        map["status.reopen.failed"] = "Could not reopen: {0}";
        map["status.reopen.done"] = "Reopened: {0}";
        map["menu.file.export.html"] = "Export as HTML…";
        map["menu.file.export.markdown"] = "Export as Markdown…";
        map["menu.file.export.text"] = "Export as plain text…";
        map["menu.file.attach.add"] = "Embed attachments…";
        map["menu.file.export.attachments"] = "Export embedded attachments…";
        map["menu.file.import.html"] = "New document from HTML…";
        map["menu.file.import.html.tip"] = "Convert HTML exported from a web page or Word into a PRT document (opens in a new tab)";
        map["menu.file.print"] = "Print…";
        map["menu.file.exit"] = "Exit";
        // ───────────────────────── Menu: Edit ─────────────────────────
        map["menu.edit"] = "Edit";
        map["menu.edit.undo"] = "Undo";
        map["menu.edit.redo"] = "Redo";
        map["menu.edit.cut"] = "Cut";
        map["menu.edit.copy"] = "Copy";
        map["menu.edit.paste"] = "Paste";
        map["menu.edit.selectline"] = "Select current line";
        map["menu.edit.find"] = "Find…";
        map["menu.edit.replace"] = "Replace…";
        map["menu.edit.selectall"] = "Select all";
    }

    private static void AddEnPart1B(Dictionary<string, string> map)
    {
        // ───────────────────────── Menu: Insert / View ─────────────────────────
        map["menu.insert"] = "Insert";
        map["menu.insert.semantic"] = "Callouts (13 kinds)";
        map["menu.insert.structure"] = "Structure blocks";
        map["menu.insert.basic"] = "Basic blocks";
        map["menu.view"] = "View";
        map["menu.view.mode.editor"] = "Source only";
        map["menu.view.mode.split"] = "Split (source + visual editing)";
        map["menu.view.mode.preview"] = "Visual editing";
        map["menu.view.outline"] = "Show outline panel";
        map["menu.view.problems"] = "Show diagnostics panel";
        map["menu.view.wordwrap"] = "Wrap long lines in the editor";
        map["menu.view.zoomin"] = "Zoom in";
        map["menu.view.zoomout"] = "Zoom out";
        map["menu.view.zoomreset"] = "Reset zoom";
        map["menu.view.strict"] = "Force strict mode (ignore the document's strict declaration)";
        // ───────────────────────── Menu: Theme ─────────────────────────
        map["menu.theme"] = "Theme";
        map["menu.theme.interface"] = "Interface colors";
        map["menu.theme.interface.light"] = "Light";
        map["menu.theme.interface.dark"] = "Dark";
        map["menu.theme.preview"] = "Preview theme (PRT themes, specification chapter 12)";
        map["menu.theme.preview.follow"] = "Follow the document";
        map["menu.theme.preview.default"] = "default";
        map["menu.theme.preview.dark"] = "dark";
        map["menu.theme.preview.print"] = "print";
        map["menu.theme.preview.accessible"] = "accessible";
        // ───────────────────────── Menu: Settings / Help ─────────────────────────
        map["menu.settings"] = "Settings";
        map["menu.settings.general"] = "Preferences…";
        map["menu.settings.tutorial"] = "Open the tutorial (built in)";
        map["menu.settings.authorguide"] = "Open the author guide (built in)";
        map["menu.help"] = "Help";
        map["menu.help.sample"] = "Open the sample document…";
        map["menu.help.activation"] = "Activation…";
        map["menu.help.compliance"] = "Conformance statement…";
        map["menu.help.security"] = "Security Center…";
        map["menu.help.shortcuts"] = "Keyboard shortcuts…";
        map["menu.help.about"] = "About…";
        // ───────────────────────── Command bar ─────────────────────────
        map["toolbar.new"] = "New";
        map["toolbar.new.tip"] = "New document (Ctrl+N)";
        map["toolbar.open"] = "Open";
        map["toolbar.open.tip"] = "Open a document (Ctrl+O)";
    }

    private static void AddEnPart1C(Dictionary<string, string> map)
    {
        map["toolbar.save"] = "Save";
        map["toolbar.save.tip"] = "Save (Ctrl+S)";
        map["toolbar.undo.tip"] = "Undo (Ctrl+Z)";
        map["toolbar.redo.tip"] = "Redo (Ctrl+Y)";
        map["toolbar.find"] = "Find";
        map["toolbar.find.tip"] = "Find (Ctrl+F)";
        map["toolbar.replace"] = "Replace";
        map["toolbar.replace.tip"] = "Replace (Ctrl+H)";
        map["toolbar.mode.source"] = "Source";
        map["toolbar.mode.split"] = "Split";
        map["toolbar.mode.preview"] = "Visual";
        map["toolbar.outline"] = "Outline";
        map["toolbar.outline.tip"] = "Show / hide the outline panel";
        map["toolbar.problems"] = "Issues";
        map["toolbar.problems.tip"] = "Show / hide the diagnostics panel";
        map["toolbar.export.html.tip"] = "Export as an HTML file";
        map["toolbar.export.markdown.tip"] = "Export as a Markdown file";
        map["toolbar.export.text"] = "Text";
        map["toolbar.export.text.tip"] = "Export as a plain-text file";
        map["toolbar.print"] = "Print";
        map["toolbar.print.tip"] = "Print (Ctrl+P)";
        // ───────────────────────── Panels ─────────────────────────
        map["panel.outline"] = "Outline";
        map["panel.problems"] = "Diagnostics";
        map["panel.problems.count"] = "{0} errors · {1} warnings · {2} hints";
        map["panel.problems.empty"] = "No diagnostics";
        map["panel.problems.empty.filtered"] = "Nothing matches the current filter";
        map["panel.problems.filter.tip"] = "Filter by severity";
        map["panel.problems.filter.all"] = "All";
        map["panel.problems.filter.error"] = "Errors";
        map["panel.problems.filter.warning"] = "Warnings";
        map["panel.problems.filter.info"] = "Hints";
        map["panel.problems.copy"] = "Copy this diagnostic";
        map["panel.problems.copyall"] = "Copy all diagnostics";
        map["panel.problems.copied"] = "{0} diagnostics copied";
        map["panel.problems.none"] = "No diagnostic to jump to";
        map["panel.problems.file"] = "File: {0}";
        // ───────────────────────── Status bar ─────────────────────────
        map["status.ready"] = "Ready";
        map["status.position"] = "Line {0}, column {1}";
        map["status.chars"] = "{0} characters";
        map["status.stats"] = "{0} chars · {1} lines · {2} words";
    }

    private static void AddEnPart1D(Dictionary<string, string> map)
    {
        map["status.diagnostics"] = "{0} errors · {1} warnings";
        map["status.diagnostics.tip"] = "Open the diagnostics panel (Ctrl+Shift+M)";
        map["status.mode.editor"] = "Source";
        map["status.mode.split"] = "Split";
        map["status.mode.preview"] = "Visual";
        map["status.interface.dark"] = "Interface colors: dark";
        map["status.interface.light"] = "Interface colors: light";
        map["status.zoom"] = "Zoom: {0}%";
        map["status.wordwrap.on"] = "Line wrapping enabled";
        map["status.wordwrap.off"] = "Line wrapping disabled";
        map["status.strict.forced"] = "Strict mode forced: the document's strict declaration is ignored";
        map["status.strict.follow"] = "Strict mode: follows the document (strict when not declared)";
        map["status.previewtheme"] = "Preview theme: {0}";
        map["status.previewtheme.follow"] = "Preview theme: follow the document";
        map["status.settings.applied"] = "Settings applied";
        map["status.recent.cleared"] = "Recent file list cleared";
        map["status.settings.preview"] = "Previewing settings (press OK to keep them)";
        map["status.settings.reverted"] = "Settings changes discarded";
        map["status.language.restart"] = "Language changed; restart the app to apply it everywhere";
        map["status.splash.updated"] = "Startup image updated";
        map["status.splash.reset"] = "Built-in startup image restored";
        map["status.print.done"] = "Sent to the printer";
        map["status.print.cancelled"] = "Printing cancelled";
        map["status.bundled.missing"] = "{0} — please check that the Help folder in the installation directory is complete.";
        map["status.bundled.opened"] = "Opened the built-in {0}: {1}";
        map["status.bundled.switched"] = "Switched to the open {0}";
        map["doc.authorguide"] = "author guide";
        map["doc.authorguide.missing"] = "The built-in PRT author guide was not found";
        map["status.tutorial.opened"] = "Tutorial opened: pick a lesson on the left, then read, try and watch the result";
        map["status.conformance"] = "DRT v{0} · CORE · computation enabled";
        map["status.comp.degraded"] = " · COMP degraded";
        // ───────────────────────── Settings window ─────────────────────────
        map["settings.title"] = "Settings";
        map["settings.footer"] = "Changes take effect at once (preview). Press OK to keep them; Cancel or closing the window restores the previous state.";
        map["settings.tab.appearance"] = "Appearance";
        map["settings.tab.editor"] = "Editing";
        map["settings.tab.startup"] = "Startup & language";
        map["settings.interface"] = "Interface colors";
        map["settings.interface.light"] = "Light";
        map["settings.interface.dark"] = "Dark";
        map["settings.interface.hint"] = "Affects the app shell (menus, panels). The preview follows the interface colors unless the document declares its own theme.";
        map["settings.previewtheme"] = "Document appearance (preview theme)";
    }

    private static void AddEnPart1E(Dictionary<string, string> map)
    {
        map["settings.previewtheme.follow"] = "Follow the document (otherwise follow the interface)";
        map["settings.previewtheme.default"] = "Default (light)";
        map["settings.previewtheme.dark"] = "Dark";
        map["settings.previewtheme.print"] = "Print (monochrome)";
        map["settings.previewtheme.accessible"] = "Accessible (high readability)";
        map["settings.previewtheme.hint"] = "Only changes how documents look; the file itself is never modified.";
        map["settings.zoom"] = "Zoom";
        map["settings.wordwrap"] = "Wrap long lines in the editor (no line breaks are inserted)";
        map["settings.strict"] = "Strict validation (report any problem as an error)";
        map["settings.strict.hint"] = "By default the reader is lenient: what it understands is rendered, the rest is kept as-is. Enable strict mode to fail fast — useful before a final review.";
        map["settings.largefile"] = "Allow opening large files";
        map["settings.largefile.hint"] = "When disabled, files larger than 1.75 MB are refused to avoid loading a huge document into the editor at once. Enable it in Settings → Editing to open large files normally.";
        map["settings.chineseFormatCheck"] = "Enable Chinese format check";
        map["settings.chineseFormatCheck.hint"] = "When enabled, the diagnostics panel will report Chinese text format issues (missing space between Chinese and English, English punctuation in Chinese text, non-standard ellipsis/dash, etc.).";
        map["settings.autoCorrectChinese"] = "Auto-correct Chinese format";
        map["settings.autoCorrectChinese.hint"] = "When enabled, auto-correctable Chinese format issues will be fixed automatically when writing back to source.";
        map["settings.safetyProtection"] = "Enable safety protection";
        map["settings.safetyProtection.hint"] = "When enabled, sensitive actions (file read/write, clipboard, printing, etc.) are declared to and audited by the Safety Runtime. Disabling it removes the protection wall — use with caution.";
        map["settings.viewmode"] = "Default view";
        map["settings.viewmode.editor"] = "Source only";
        map["settings.viewmode.split"] = "Split";
        map["settings.viewmode.preview"] = "Visual only";
        map["settings.viewmode.hint"] = "The view used for new documents and at startup. You can switch at any time from the toolbar or the View menu.";
        map["settings.splash.enable"] = "Show a startup screen";
        map["settings.splash.image"] = "Startup image";
        map["settings.splash.builtin"] = "Built-in image";
        map["settings.splash.hint"] = "PNG / JPG / BMP; a landscape image around 2:1 (e.g. 640×320) works best. The image is copied into the folder the app lives in, so moving or deleting the original file is harmless.";
        map["settings.language"] = "Interface language";
        map["settings.language.system"] = "Follow the system";
        map["settings.language.zh"] = "简体中文";
        map["settings.language.en"] = "English";
        map["settings.language.hint"] = "Menus and dialogs fully switch to the new language the next time the app starts.";
        map["settings.defaultview.changed"] = "Default view: {0}";
        map["settings.splash.failed"] = "Could not set the startup image: {0}";
        map["settings.save.failed"] = "Settings could not be saved: {0}";
        // ───────────────────────── Tutorial window ─────────────────────────
        map["tutorial.title"] = "Tutorial";
        map["tutorial.subtitle"] = "Learn by doing: pick a lesson on the left, read, try, and watch the result";
        map["tutorial.lessons"] = "Lessons";
        map["tutorial.progress"] = "Lesson {0} of {1}";
        map["tutorial.snippet"] = "This lesson's example (can be inserted)";
    }

    private static void AddEnPart1F(Dictionary<string, string> map)
    {
        map["tutorial.demo"] = "Rendered result (same pipeline as the app)";
        map["tutorial.insert"] = "Insert into the editor";
        map["tutorial.inserted"] = "Inserted at your caret";
        map["tutorial.no.editor"] = "No document is open — create or open one first.";
        map["tutorial.prev"] = "Previous";
        map["tutorial.next"] = "Next";
        map["tutorial.tab.lesson"] = "Lessons & practice";
        map["tutorial.tab.quiz"] = "Final test";
        map["tutorial.practice"] = "Hands-on practice";
        map["tutorial.practice.insert"] = "Insert the starting snippet";
        map["tutorial.practice.check"] = "Check my writing";
        map["tutorial.practice.answer"] = "Show the answer";
        map["tutorial.practice.passed"] = "✓ All checks passed — this lesson is complete.";
        map["tutorial.practice.failed"] = "{0} check(s) still failing — fix them one by one.";
        map["tutorial.practice.noeditor"] = "Nothing to check: insert the starting snippet into the editor first, then edit it and come back.";
        map["tutorial.practice.note"] = "Key points";
        map["tutorial.practice.answerlabel"] = "Answer";
        map["tutorial.practice.done"] = "Practice completed";
        map["tutorial.quiz.title"] = "Final test";
        map["tutorial.quiz.subtitle"] = "Covers the must-remember points of every lesson; pass with {0} correct.";
        map["tutorial.quiz.submit"] = "Submit";
        map["tutorial.quiz.retake"] = "Retake";
        map["tutorial.quiz.score"] = "Score {0} · {1} of {2} correct";
        map["tutorial.quiz.passed"] = "Passed! You are ready to write your own documents.";
        map["tutorial.quiz.failed"] = "Not passed — reread the lessons behind the questions marked in red, then retake.";
        map["tutorial.quiz.best"] = "Best score so far: {0}";
        map["tutorial.quiz.unanswered"] = "Not answered";
        map["tutorial.quiz.right"] = "✓ correct";
        map["tutorial.quiz.wrong"] = "✗ wrong (correct option: {0})";
        map["tutorial.quiz.why"] = "Why";
        // ───────────────────────── Startup screen ─────────────────────────
        map["splash.loading"] = "Loading the interface…";
        map["splash.version"] = "Version {0}";
        // ───────────────────────── Printing ─────────────────────────
        map["print.title"] = "Print preview";
        map["print.page"] = "Page {0} of {1}";
        map["print.header"] = "Header (document title)";
        map["print.footer"] = "Footer (page number)";
        map["print.paper"] = "Paper";
        map["print.paper.a4"] = "A4";
        map["print.paper.a5"] = "A5";
        map["print.paper.letter"] = "Letter";
    }

    private static void AddEnPart1G(Dictionary<string, string> map)
    {
        map["print.orientation"] = "Orientation";
        map["print.orientation.portrait"] = "Portrait";
        map["print.orientation.landscape"] = "Landscape";
        map["print.margin"] = "Margins";
        map["print.margin.narrow"] = "Narrow";
        map["print.margin.normal"] = "Normal";
        map["print.margin.wide"] = "Wide";
        map["print.monochrome"] = "Monochrome (saves ink)";
        map["print.do"] = "Print…";
        map["print.prev"] = "Previous";
        map["print.next"] = "Next";
        map["print.missing"] = "There is no document to print.";
        map["print.dialog.title"] = "Print";
        // ───────────────────────── About ─────────────────────────
        map["about.title"] = "About";
        map["about.tagline"] = "Write and read documents in one and the same window.";
        map["about.credit"] = "Developed by the Dfrisc Club Technology Corps · Approved by the Central Working Bureau";
        map["about.version"] = "Version {0}";
        map["about.spec"] = "Complies with DRT v{0} CORE · EXT not declared · computation implemented per the COMP chapter";
        map["about.feature.title"] = "Highlights";
        map["about.feature.1"] = "Write on the left, read on the right: clicking either side jumps to and highlights the matching position";
        map["about.feature.2"] = "Headings, lists, tables, callouts, images and buttons are all supported";
        map["about.feature.3"] = "Opens .prt documents and .md files, and converts web pages (HTML) into documents";
        map["about.feature.4"] = "Everything is rendered natively — no WebView or browser engine";
        map["about.feature.5"] = "Press F1 for the bundled PRT tutorial and learn by doing";
        map["about.license.title"] = "Current license";
        map["about.license.hint"] = "The license is kept next to the executable; other copies on this machine stay independent.";
        map["about.button.compliance"] = "Conformance statement";
        map["about.button.shortcuts"] = "Shortcuts";
        map["about.button.activation"] = "Activation…";
        // ───────────────────────── Activation ─────────────────────────
        map["activation.title"] = "Activation and licensing";
        map["activation.subtitle"] = "Offline activation · RSA-2048 signature check · No network access";
        map["activation.section.current"] = "Current license";
        map["activation.section.issuer"] = "Issuer details";
        map["activation.section.levels"] = "Editions and benefits";
        map["activation.section.code"] = "Activation code";
        map["activation.code.hint"] = "Issued offline by the supplier with user name, e-mail, edition and expiry; paste the whole line.";
        map["activation.badge.none"] = "Not activated";
        map["activation.badge.vip"] = "VIP";
        map["activation.issued.at"] = "Issued";
        map["activation.quota"] = "Seats";
    }

    private static void AddEnPart1H(Dictionary<string, string> map)
    {
        map["activation.quota.value"] = "{0} device(s)";
    }

    private static void AddEnPart1(Dictionary<string, string> map)
    {
        AddEnPart1A(map); AddEnPart1B(map); AddEnPart1C(map); AddEnPart1D(map); AddEnPart1E(map); AddEnPart1F(map);
        AddEnPart1G(map); AddEnPart1H(map);
    }
}
