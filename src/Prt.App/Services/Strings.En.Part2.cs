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
    private static void AddEnPart2A(Dictionary<string, string> map)
    {
        map["activation.issuer"] = "Issued by";
        map["activation.reason"] = "Reason";
        map["activation.used"] = "Activated {0} time(s) in this copy";
        map["activation.seats.exceeded"] = "Seats {0} · activated {1} time(s) in this copy (beyond the licensed count — check for repeat activation on several machines)";
        map["activation.file"] = "License file";
        map["activation.file.hint"] = "{0} (applies to this copy only; other copies on this machine are unaffected)";
        map["activation.paste"] = "Paste";
        map["activation.clear"] = "Clear";
        map["activation.activate"] = "Activate";
        map["activation.message.ok"] = "Activated: {0} <{1}> · {2} · {3}";
        map["activation.message.seats"] = " · {0} device(s)";
        map["activation.message.used"] = " · activated {0} time(s) in this copy";
        map["activation.message.notsaved"] = "Active for this session, but the license file could not be written; activation will be lost after a restart. {0}";
        map["activation.message.failed"] = "Activation failed: {0}";
        map["activation.level.free"] = "Free";
        map["activation.level.free.suffix"] = "(free)";
        map["activation.level.free.desc"] = "Up to 2 tabs; plain-text export only";
        map["activation.level.vip"] = "VIP";
        map["activation.level.vip.suffix"] = "(time-limited)";
        map["activation.level.vip.desc"] = "Time-limited codes show as VIP: Standard or Professional benefits until the expiry date";
        map["activation.level.perpetual"] = "Perpetual";
        map["activation.level.perpetual.desc"] = "Perpetual codes show the issued edition: Standard or Professional (all features)";
        map["activation.none"] = "(not specified)";
        // ───────────────────────── License summary (status bar / About / Activation) ─────────────────────────
        map["license.level.free"] = "Free: up to 2 tabs, plain-text export only";
        map["license.level.standard"] = "Standard: unlimited tabs, export to HTML / plain text. Time-limited codes are shown as VIP";
        map["license.level.professional"] = "Professional: all features (unlimited tabs, export to HTML / Markdown / plain text). Time-limited codes are shown as VIP";
        map["license.expiry.perpetual"] = "Perpetual";
        map["license.expiry.date"] = "valid until {0}";
        map["license.summary.issuer"] = "issued by {0}";
        // ───────────────────────── Preview context menu: commands ─────────────────────────
        map["menu.preview.gotosource"] = "Jump to this block in the source pane";
        map["menu.preview.editblock"] = "Edit this block visually (same as double-click)";
        map["menu.preview.properties"] = "Block properties… (rewrite header parameters)";
        map["menu.preview.blockops"] = "Block operations (source-level)";
        map["menu.preview.copyblock"] = "Copy this block's source to clipboard";
        map["menu.preview.cutblock"] = "Cut this block to clipboard";
        map["menu.preview.pasteblock"] = "Paste clipboard content after this block";
        map["menu.preview.indent"] = "Increase level (Tab: indent the whole block)";
        map["menu.preview.outdent"] = "Decrease level (Shift+Tab: outdent the whole block)";
        map["menu.preview.tobreak"] = "Convert to thematic break (---)";
        map["menu.preview.tocontents"] = "Convert to contents directive ([[contents]])";
    }

    private static void AddEnPart2B(Dictionary<string, string> map)
    {
        map["menu.preview.unwrap"] = "Unwrap container (remove fence / quote prefix)";
        map["menu.preview.demote"] = "Section: demote under the previous section";
        map["menu.preview.promote"] = "Section: promote to the upper level";
        map["menu.preview.insertrel"] = "Insert block (relative to selection / target block)";
        map["menu.preview.insertatcursor"] = "Insert box (at the source-pane caret)";
        map["menu.preview.editsource"] = "Edit this block's source (header / fences included)";
        map["menu.preview.editmeta"] = "Edit document-property source (leading meta)";
        map["menu.preview.editwhole"] = "Edit whole document source (escape hatch, no view switch)";
        map["menu.preview.wrap"] = "Wrap this block in… (container / structure block)";
        map["menu.preview.convert"] = "This block (visual edit): type / move up-down";
        map["menu.preview.moveup"] = "Move block up";
        map["menu.preview.movedown"] = "Move block down";
        map["menu.preview.structure"] = "Structure operations (based on the right-click target)";
        map["menu.preview.table.insertrow.above"] = "Table: insert row above";
        map["menu.preview.table.insertrow.below"] = "Table: insert row below";
        map["menu.preview.table.insertcol.left"] = "Table: insert column to the left";
        map["menu.preview.table.insertcol.right"] = "Table: insert column to the right";
        map["menu.preview.table.delrow"] = "Table: delete this row";
        map["menu.preview.table.delcol"] = "Table: delete this column";
        map["menu.preview.table.deltable"] = "Table: delete the whole table";
        map["menu.preview.table.align.left"] = "Table: align this column left";
        map["menu.preview.table.align.center"] = "Table: center this column";
        map["menu.preview.table.align.right"] = "Table: align this column right";
        map["menu.preview.table.tofull"] = "Table: convert to full table (::: table)";
        map["menu.preview.table.topipe"] = "Table: convert to pipe table";
        map["menu.preview.table.merge.left"] = "Table: merge with the cell on the left (column ++)";
        map["menu.preview.table.merge.up"] = "Table: merge with the cell above (row ^^)";
        map["menu.preview.table.splitrow"] = "Table: split this row's merge";
        map["menu.preview.table.splittable"] = "Table: split all merges in this table";
        map["menu.preview.list.insert.above"] = "List: insert item above";
        map["menu.preview.list.insert.below"] = "List: insert item below";
        map["menu.preview.list.delete"] = "List: delete this item";
        map["menu.preview.list.bullet"] = "List: use bullet marker";
        map["menu.preview.list.ordered"] = "List: use ordered marker (numbered by position)";
        map["menu.preview.list.taskunchecked"] = "List: use task marker (unchecked)";
        map["menu.preview.list.taskchecked"] = "List: use task marker (checked)";
        map["menu.preview.col.insert.left"] = "Columns: insert column to the left";
        map["menu.preview.col.insert.right"] = "Columns: insert column to the right";
        map["menu.preview.col.delete"] = "Columns: delete this column";
        map["menu.preview.tab.insert.before"] = "Tabs: insert tab before";
    }

    private static void AddEnPart2C(Dictionary<string, string> map)
    {
        map["menu.preview.tab.insert.after"] = "Tabs: insert tab after";
        map["menu.preview.tab.delete"] = "Tabs: delete this tab";
        map["menu.preview.insertpara.above"] = "Insert paragraph above this block";
        map["menu.preview.insertpara.below"] = "Insert paragraph below this block";
        map["menu.preview.deleteblock"] = "Delete the current block";
        map["menu.preview.figure.replace"] = "Figure: replace image and caption text…";
        map["menu.preview.figure.captionadd"] = "Figure: add caption";
        map["menu.preview.figure.captiondel"] = "Figure: remove caption";
        map["menu.preview.docprops"] = "Document properties (::: meta)…";
        map["menu.preview.contentsprops"] = "Contents directive ([[contents]]) properties…";
        map["menu.preview.footnotepanel"] = "Footnote panel…";
        map["menu.preview.refresh"] = "Refresh preview";
        // ───────────────────────── Preview context menu: status messages ─────────────────────────
        map["status.preview.nolocate"] = "This block has no visual edit target in the preview (e.g. a heading coming from an inner heading line); edit it in the source pane.";
        map["status.preview.noelement"] = "No rendered element found for this block in the preview (its region may not be expanded yet); edit it in the source pane first.";
        map["status.preview.entered"] = "Visual editing entered (preview scroll locked): Ctrl+Enter or click outside to commit, Esc to cancel";
        map["status.preview.cellnoelement"] = "No rendered element found for this cell in the preview; edit it in the source pane first.";
        map["status.preview.cellentered"] = "Cell editing entered: Tab / Shift+Tab moves between cells, Ctrl+Enter or click outside commits, Esc cancels";
        map["status.preview.celllast"] = "Already at the last cell (to add a row, use the context menu or the source pane)";
        map["status.preview.cellfirst"] = "Already at the first cell";
        map["status.preview.writeback.refused"] = "Not written back: {0}";
        map["status.preview.writeback.tryesc"] = "Not written back: {0}. Adjust the content or press Esc to give up.";
        map["status.preview.tokenlocked"] = "The payload of this token ({0}) is the literal source text and, per the standard, must be kept verbatim; it cannot be changed.";
        map["status.preview.tokenrefused"] = "This token cannot be changed: {0}";
        map["status.preview.tokenunchanged"] = "Token unchanged: {0}";
        map["status.preview.tokenchanged"] = "Token payload changed: {0} → {1} (written to source on commit)";
        map["status.preview.tokenmoved"] = "Token position adjusted (written to source on commit)";
        map["status.preview.nolinesource"] = "Not written back: cannot locate the source line of this block";
        map["status.preview.noprefix"] = "Not written back: cannot determine the per-line prefix of this container block; edit it in the source pane";
        map["status.preview.badspan"] = "Not written back: this block's source range is invalid";
        map["status.preview.codecommitted"] = "Code / formula content committed";
        map["status.preview.singlelineonly"] = "Not written back: this text can only be a single line; adjust it or press Esc to give up.";
        map["status.preview.cancelled"] = "Visual editing cancelled";
        map["status.preview.clicktarget"] = "Click the position you want to act on in the preview first.";
        // ───────────────────────── Preview editing: commit / refusal status ─────────────────────────
        map["status.preview.noeditable"] = "This block has no text to edit in place: for figures double-click the caption, for tables double-click a cell, for containers double-click a paragraph inside; change header parameters via the right-click menu 'Block properties…', otherwise edit in the source pane.";
        map["status.preview.cellcommitted"] = "Cell committed";
        map["status.preview.editmoved"] = "The previous edit was not written back and has been discarded (source unchanged); editing the new target now.";
        map["status.preview.committed"] = "Visual edit committed";
        map["status.preview.refused.esc"] = "Not written back: {0}. Right-click and choose 'Edit this block's source' to rewrite it in place (no view switch), or press Esc to give up.";
        map["status.preview.refused.paramquote"] = "Not written back: this text comes from the `{0}=\"…\"` parameter, whose value cannot contain an English double quote; use Chinese quotes instead, or press Esc to give up.";
        map["status.preview.captioncommitted"] = "Figure caption committed";
    }

    private static void AddEnPart2D(Dictionary<string, string> map)
    {
        map["status.preview.headingcommitted"] = "Section heading committed";
        map["status.preview.fencechanged"] = "The code body contains fence lines: fences converted to {0} and written back (one undo step)";
        map["status.preview.paragraphinserted"] = "Paragraph inserted after this block";
        map["status.preview.blockdeleted"] = "Block deleted (with its content)";
        map["status.preview.newparagraph"] = "New paragraph";
        map["status.preview.sourceblockmissing"] = "Cannot locate this block's source range; edit it in the source pane.";
        // ───────────────────────── Preview tokens: payload panel ─────────────────────────
        map["menu.preview.token.editpayload"] = "Edit {0} payload";
        map["preview.token.tooltip"] = "Click to select · double-click to edit payload · drag to move · Delete to remove";
        // ───────────────────────── Preview editing: refusal reasons (folded into the 'Not written back' notice) ─────────────────────────
        map["reason.preview.cellindex"] = "Cell index out of range";
        map["reason.preview.tablemerged"] = "This table has merged cells (row / column / `++` / `^^`); cell text editing cannot be located, edit it in the source pane";
        map["reason.preview.notatable"] = "This block is not an editable table type";
        map["reason.preview.rowindex"] = "Row index out of range";
        map["reason.preview.rowlocate"] = "Cannot locate this table row in the source";
        map["reason.preview.rowmismatch"] = "This row's cell count does not match the source segments; edit it in the source pane";
        map["reason.preview.colindex"] = "Column index out of range";
        map["reason.preview.listitem.subblocks"] = "This item already has child blocks: the item body can only be a single line (extra lines become new child blocks, so the next edit would see only the body). Edit the child blocks separately, or use 'Insert block → inside this block' to add one, or right-click 'Edit this block's source'.";
        map["reason.preview.listitem.singleline"] = "The item body can only be a single line: extra lines are parsed as child blocks of the item (so the next edit would see only the body). Double-click each line to edit, or use right-click 'Insert block → inside this block' to add a child block, or use 'Edit this block's source'.";
        map["reason.preview.tokenindex"] = "The edit surface has no token #{0}";
        map["reason.preview.nolinesource"] = "Cannot locate the source line of this block";
        map["reason.preview.paramnolocate"] = "The value of header parameter {0} cannot be located (unclosed quote?); edit it in the source pane";
        map["reason.preview.parammissing"] = "This block's header has no `{0}=` parameter; the preview cannot locate the text to rewrite, edit it in the source pane";
        map["reason.preview.headingsource"] = "Cannot locate this section's heading source in the preview; edit it in the source pane";
        map["reason.preview.headinginnerline"] = "This section's heading comes from an inner heading line; the preview cannot locate it, edit it in the source pane";
        map["reason.preview.badspan"] = "This block's source range is invalid";
        map["reason.preview.multilineprefix"] = "This block spans multiple lines inside a prefixed container (e.g. a quote); per-line prefixes cannot be restored automatically, edit it in the source pane";
        map["reason.preview.fenceconflict"] = "The body has lines starting with three backticks and three tildes at once: PRT code fences close on 'three identical characters at line start' (spec 8.2 / 8.7), so when both markers are taken it cannot be expressed — please rewrite those two lines";
        map["reason.preview.fencemarkerused"] = "The body already contains lines using the other fence marker, so switching markers does not help — please rewrite those lines";
        map["reason.preview.fencenolocate"] = "Cannot locate this block's opening fence";
        map["reason.preview.fenceline"] = "The content contains a line identical to the fence (three {0}); it would close the code block early";
        map["reason.preview.closerline"] = "The content contains a closing fence line (`:::` / `::: end`); it would close the block early";
        map["reason.preview.notsection"] = "This block is not a section block (`::: section`): section levels only apply to section blocks.";
        // ───────────────────────── Preview menu: insert positions / snippet groups ─────────────────────────
        map["menu.preview.insertpos.above"] = "Insert above…";
        map["menu.preview.insertpos.below"] = "Insert below…";
        map["menu.preview.insertpos.end"] = "Append to the end of the containing container…";
        map["menu.preview.insertpos.inside"] = "Insert inside this block… (needs a container)";
        map["menu.preview.group.basic"] = "Basic blocks (spec 8.2)";
        map["menu.preview.group.semantic"] = "Semantic boxes (spec 8.3)";
        map["menu.preview.group.inline"] = "Inline formatting (spec 7.1)";
        map["menu.preview.group.structure"] = "Structure blocks (spec 8.5)";
        map["menu.preview.group.compute"] = "Compute & directives (spec ch. 11)";
    }

    private static void AddEnPart2E(Dictionary<string, string> map)
    {
        // ───────────────────────── Block kind names (preview convert / source line menu share) ─────────────────────────
        map["menu.kind.heading1"] = "Heading 1";
        map["menu.kind.heading2"] = "Heading 2";
        map["menu.kind.heading3"] = "Heading 3";
        map["menu.kind.heading4"] = "Heading 4";
        map["menu.kind.heading5"] = "Heading 5";
        map["menu.kind.heading6"] = "Heading 6";
        map["menu.kind.bullet"] = "Bullet list item";
        map["menu.kind.ordered"] = "Ordered list item";
        map["menu.kind.task"] = "Task list item";
        map["menu.kind.quote"] = "Quote line";
        map["menu.kind.code"] = "Wrap as code block";
        map["menu.kind.plain"] = "Plain paragraph (strip markers)";
        map["menu.kind.plain.strip"] = "Strip leading markers (plain paragraph)";
        map["menu.kind.code.source"] = "Code block";
        // ───────────────────────── Source-pane editing menu (right-click) ─────────────────────────
        map["menu.line.visual"] = "This line (visual editing)";
        map["menu.line.moveup"] = "Move line up";
        map["menu.line.movedown"] = "Move line down";
        map["menu.line.indent"] = "Indent (with a selection, indent the whole block; Tab works the same)";
        map["menu.line.outdent"] = "Outdent (Shift+Tab works the same)";
        map["menu.insertbox"] = "Insert box";
        map["menu.insertbox.hint"] = "Tip: inserting with text selected wraps that text; inserting on an empty line creates an empty skeleton";
        map["menu.insertbox.wrap"] = "Insert box (wrap selection)";
        map["menu.insertbox.skeleton"] = "Insert box (insert empty skeleton)";
        map["status.menus.wrapwhat"] = "The selected line's content will be wrapped in the chosen box type";
        map["status.menus.skeletonwhat"] = "A new paragraph will be started at the caret and an empty skeleton of the chosen box type inserted";
        map["status.menus.innermost"] = "Already at the innermost level";
        map["status.menus.outermost"] = "Already at the outermost level";
        map["status.menus.indented"] = "Level increased (indented)";
        map["status.menus.outdented"] = "Level decreased (outdented)";
        map["status.menus.alreadyform"] = "This line already has that form";
        map["status.menus.linechanged"] = "Current line rewritten: {0}";
        map["status.menus.firstline"] = "Already on the first line";
        map["status.menus.lastline"] = "Already on the last line";
        map["status.menus.linemovedup"] = "Line moved up";
        map["status.menus.linemovedown"] = "Line moved down";
        map["status.menus.lineselected"] = "Line {0} selected";
        map["status.menus.inserted"] = "Inserted: {0}";
        // ───────────────────────── In-place source mini-editor (escape hatch) labels ─────────────────────────
        map["sourceedit.label.block"] = "Block source: {0}";
        map["sourceedit.label.meta"] = "Document properties (meta block)";
        map["sourceedit.label.head"] = "Leading source (meta / document properties)";
    }

    private static void AddEnPart2F(Dictionary<string, string> map)
    {
        map["sourceedit.label.whole"] = "Whole document source (escape hatch)";
        map["sourceedit.nohead"] = "There is no editable leading source (document properties live in the leading `::: meta` block); use 'Edit whole document source' instead.";
        // ───────────────────────── Find / replace status ─────────────────────────
        map["status.find.nohits"] = "No matches";
        map["status.find.counter"] = "{0} / {1} matches";
        map["status.find.notfound"] = "Not found: {0}";
        map["status.find.hits"] = "Match {0} of {1}";
        map["status.find.noreplace"] = "Nothing found to replace";
        map["status.find.replaced"] = "Replaced {0} occurrences";
        // ───────────────────────── Preview editing: merge / split blocks ─────────────────────────
        map["reason.merge.splitstart"] = "The caret is already at the start of the block: Shift+Enter splits from the caret's line, so move the caret to the line you want to split.";
        map["reason.merge.splitend"] = "There is no content to split below the caret's line: move the caret to the line you want to split.";
        map["status.merge.split"] = "Split into two blocks (Ctrl+Z to undo)";
        map["reason.merge.first"] = "This is already the first block: Backspace at the block start needs a previous block to merge with.";
        map["reason.merge.last"] = "This is already the last block: Delete at the block end needs a next block to merge with.";
        map["reason.merge.crosscontainer"] = "The previous block and this block are not in the same container: merging across containers would change the document hierarchy — handle it in the source pane.";
        map["reason.merge.notsamekind"] = "“{0}” and “{1}” are not plain blocks of the same kind; merging would damage the structure — handle it in the source pane, or use “Edit this block's source”.";
        map["reason.merge.norange"] = "Cannot locate this block's source range; edit it in the source pane.";
        map["reason.merge.notadjacent"] = "The two blocks are not adjacent in the source (other content lies between them) and cannot be merged.";
        map["status.merge.merged"] = "Merged into the previous block (Ctrl+Z to undo)";
        map["status.merge.mergednext"] = "Merged into the next block (Ctrl+Z to undo)";
        map["reason.merge.selectionnone"] = "Select at least two blocks (Shift+click) before merging.";
        map["reason.merge.selectionkind"] = "Only top-level paragraphs can be merged: headings, lists, containers and structural blocks would change level or meaning.";
        map["reason.merge.selectionnotadjacent"] = "The selected paragraphs are not consecutive; merging would swallow unselected blocks in between.";
        map["status.merge.selection"] = "Merged {0} selected paragraphs into one (Ctrl+Z to undo)";
        map["menu.merge.selection"] = "Merge selected paragraphs";
        map["status.merge.ime"] = "The IME is still composing text: finish the input before leaving the edit surface.";
        map["status.merge.dragging"] = "A block is being dragged: edits cannot be committed during a drag.";
        // ───────────────────────── Preview editing: convert / wrap ─────────────────────────
        map["reason.convert.noline"] = "This block has no source line to locate; operate in the source pane instead.";
        map["reason.convert.noselection"] = "No blocks are selected.";
        map["reason.convert.notfound"] = "The selected block was not found in the document tree.";
        map["reason.convert.discontinuous"] = "The selected blocks are not contiguous in the source (unselected blocks lie between them): wrapping would pull the unselected content in too.";
        map["reason.convert.norange"] = "Cannot locate the source range of the selection; operate in the source pane instead.";
        map["status.convert.wrapped"] = "Wrapped {0} block(s) in a container (Ctrl+Z to undo)";
        map["reason.convert.figure"] = "A figure needs image syntax and a caption: wrapping a plain block in it only produces a parse error. Use Insert block → Structural → Figure to insert an empty skeleton and fill it in.";
        map["reason.convert.equation"] = "An equation needs an equation body: use Insert block → Structural → Equation to insert an empty skeleton and fill it in.";
        map["reason.convert.table"] = "A table needs table rows: use Insert block → Structural → Full table to insert an empty skeleton and fill it in, or use “Table: convert to full table” on an existing table.";
        map["reason.convert.pipe"] = "A pipe table needs table rows: use Insert block → Basic → Pipe table to insert an empty skeleton and fill it in.";
        map["reason.convert.compute"] = "Compute blocks / directives need a statement or expression: use Insert block → Compute & directives to insert an empty skeleton and fill it in.";
        map["reason.convert.inline"] = "Inline formatting only applies to text: select some text first, or wrap it with an insert box in the source pane.";
        map["reason.convert.base"] = "Basic blocks (heading / list / quote / code / thematic break): use the form switch under “This block (visual editing)”, or edit it in place directly.";
        map["reason.convert.unknown"] = "Unknown snippet: {0}";
    }

    private static void AddEnPart2G(Dictionary<string, string> map)
    {
        map["reason.convert.firstchapter"] = "This is the first chapter (there is no previous sibling chapter to demote into): adjust the nesting in the source pane.";
        map["reason.convert.outermost"] = "It is already at the outermost level (its parent is not a chapter), so there is no level to promote to.";
        map["reason.convert.sectionchildren"] = "This section block contains child blocks: turning it into a table of contents would delete the whole chapter. Use this item on a specific paragraph, or use Insert block → Compute & directives → Table of contents.";
        map["reason.convert.haschildren"] = "This block contains child blocks: converting it to a table of contents would delete those children too. Unwrap the container first, or use Insert block → Compute & directives → Table of contents.";
        map["status.convert.tocontents"] = "Converted to a table-of-contents directive (Ctrl+Z to undo)";
        map["reason.convert.emptyfence"] = "The fence contains no content: there are no lines to keep after unwrapping.";
        map["status.convert.unwrapped"] = "Container unwrapped (Ctrl+Z to undo)";
        map["reason.convert.emptyquote"] = "The quote box contains no content: there are no lines to keep after unwrapping.";
        map["status.convert.unquoted"] = "Quote unwrapped (Ctrl+Z to undo)";
        map["reason.convert.notunwrap"] = "This block is not a container that can be unwrapped (only fenced containers and quote blocks have an outer layer to remove).";
        // ───────────────────────── Preview editing: snippet insertion ─────────────────────────
        map["reason.snippet.unknown"] = "Unknown snippet: {0}";
        map["reason.snippet.noline"] = "This block has no source line to locate.";
        map["reason.snippet.inlinewrap"] = "Inline snippets act on text: select some text first, or wrap it with an insert box in the source pane.";
        map["status.snippet.below"] = "Inserted '{0}' below (Ctrl+Z to undo)";
        map["status.snippet.at"] = "Inserted '{1}' {0} (Ctrl+Z to undo)";
        map["reason.snippet.noblockline"] = "Cannot locate this block's first line.";
        map["reason.snippet.notcontainer"] = "This block is not a container: a new block cannot be inserted inside it.";
        map["reason.snippet.itemrange"] = "Cannot locate the child range of the list item.";
        map["reason.snippet.containend"] = "Cannot locate the end of the container.";
        map["reason.snippet.prefix"] = "No per-line prefix is recorded for this container: better not to insert than to write the new block outside the container.";
        map["reason.snippet.badposition"] = "Unknown insert position.";
        map["snippet.position.above"] = "above";
        map["snippet.position.below"] = "below";
        map["snippet.position.end"] = "at the end";
        map["snippet.position.inside"] = "inside";
        map["status.snippet.multiselect"] = "Multiple blocks are selected: the snippet will be inserted into each one in turn.";
        map["status.snippet.none"] = "No block to insert into.";
        // ───────────────────────── Structure ops: table / list / columns / tabs ─────────────────────────
        map["reason.struct.rowindex"] = "Row index out of range; click the target cell again.";
        map["status.struct.rowindex"] = "Row index out of range; click the target cell again.";
        map["status.struct.rowinserted.above"] = "Row inserted above (Ctrl+Z to undo)";
        map["status.struct.rowinserted.below"] = "Row inserted below (Ctrl+Z to undo)";
        map["reason.struct.onerow"] = "The table has only one row left; it cannot be deleted.";
        map["status.struct.rowdeleted"] = "Row deleted (Ctrl+Z to undo)";
        map["status.struct.colinserted.left"] = "Column inserted to the left (Ctrl+Z to undo)";
        map["status.struct.colinserted.right"] = "Column inserted to the right (Ctrl+Z to undo)";
        map["reason.struct.onecol"] = "The table has only one column left; it cannot be deleted.";
        map["status.struct.coldeleted"] = "Column deleted (Ctrl+Z to undo)";
        map["status.struct.needcell"] = "Click a table cell first.";
        map["status.struct.tabledeleted"] = "Whole table deleted (Ctrl+Z to undo)";
        map["reason.struct.mergedrow"] = "This row contains a row-span merge (`^^`): column boundaries cannot be located; edit it in the source pane.";
    }

    private static void AddEnPart2H(Dictionary<string, string> map)
    {
        map["reason.struct.mismatchline"] = "Table line {0} has a segment count that does not match the column count: cell text editing cannot be located; edit it in the source pane.";
        map["reason.struct.segcount"] = "Table line {0} has {1} segments but {2} columns: they do not match; edit it in the source pane.";
        map["reason.struct.colindex"] = "Column index out of range; click the target cell again.";
        map["reason.struct.nosourceline"] = "Cannot locate this line's source.";
        map["status.struct.colrewritten"] = "Column rewritten (Ctrl+Z to undo)";
        map["status.struct.needitem"] = "Click a list item first.";
        map["reason.struct.itemlocate"] = "Cannot locate this list item's source range; edit it in the source pane.";
        map["content.newitem"] = "New item";
        map["status.struct.iteminserted.above"] = "List item inserted above (Ctrl+Z to undo)";
        map["status.struct.iteminserted.below"] = "List item inserted below (Ctrl+Z to undo)";
        map["status.struct.itemdeleted"] = "List item deleted (Ctrl+Z to undo)";
        map["reason.struct.itemline"] = "Cannot locate this list item's first line.";
        map["reason.struct.itemmarker"] = "Cannot locate this list item's marker (`-` / number / `[x]`).";
        map["content.newcolumn"] = "New column";
        map["status.struct.layoutcol.left"] = "Column inserted to the left (Ctrl+Z to undo)";
        map["status.struct.layoutcol.right"] = "Column inserted to the right (Ctrl+Z to undo)";
        map["reason.struct.onecolumn"] = "The layout has only one column left; it cannot be deleted.";
        map["status.struct.layoutcol.deleted"] = "Column deleted (Ctrl+Z to undo)";
        map["content.newtab"] = "New tab";
        map["status.struct.tabinserted.before"] = "Tab inserted before (Ctrl+Z to undo)";
        map["status.struct.tabinserted.after"] = "Tab inserted after (Ctrl+Z to undo)";
        map["status.struct.tabdeleted"] = "Tab deleted (Ctrl+Z to undo)";
        map["reason.struct.needlayout"] = "Click a columns/tabs structure first.";
        map["reason.struct.layouthead"] = "Cannot locate the layout header line; check the source pane.";
        map["reason.struct.colsparam"] = "Cannot locate the column parameters (width / gap); check the source pane.";
        map["reason.struct.insertline"] = "Cannot locate the insertion line.";
        map["reason.struct.rangeinvalid"] = "The source line range is invalid.";
        map["reason.struct.blockline"] = "Cannot locate this block's first line.";
        map["reason.struct.emptyspan"] = "This block's source line range is empty.";
        // ───────────────────────── Table & list: markers / alignment / merge ─────────────────────────
        map["status.table.markerchanged"] = "List marker changed to {0} (Ctrl+Z to undo)";
        map["table.marker.bullet"] = "bullet (-)";
        map["table.marker.ordered"] = "number (1.)";
        map["table.marker.taskunchecked"] = "unchecked task ([ ])";
        map["table.marker.taskchecked"] = "checked task ([x])";
        map["table.marker.plain"] = "no marker (plain line)";
        map["reason.table.itemline"] = "Cannot locate this list item's first line.";
        map["reason.table.itemmarker"] = "Cannot locate this list item's marker (`-` / number / `[x]`).";
        map["reason.table.sepline"] = "Cannot locate the table separator line (`| --- |`).";
        map["reason.table.segindex"] = "Segment index out of range; click the target cell again.";
        map["status.table.alignmentchanged"] = "Alignment of column {0} changed to {1} (Ctrl+Z to undo)";
    }

    private static void AddEnPart2I(Dictionary<string, string> map)
    {
        map["table.alignment.left"] = "left";
        map["table.alignment.center"] = "center";
        map["table.alignment.right"] = "right";
        map["reason.table.noseparator"] = "This table has no separator line (`| --- |`): column boundaries cannot be located; edit it in the source pane.";
        map["reason.table.notable"] = "The target is not a table.";
        map["reason.table.headerparams"] = "This table carries header parameters ({0}); converting it to a pipe table would lose them — remove them in the properties panel first, or convert in the source pane.";
        map["reason.table.lossy"] = "Converting to a pipe table would lose: {0} (the reverse direction is lossy by design, 9.3); keep the full table or edit it in the source pane.";
        map["reason.table.declaredmerge"] = "Full tables express merges as a trailing `^N` / `vM` on the cell; the merge menu only handles pipe tables — edit the marker in the source pane.";
        map["status.table.converted.full"] = "Converted to a full table (Ctrl+Z to undo)";
        map["status.table.converted.pipe"] = "Converted to a pipe table (Ctrl+Z to undo)";
        map["reason.table.norange"] = "Cannot locate this table's source range; edit it in the source pane.";
        map["reason.table.badline"] = "Line {0} is not a table row (it does not start with `|`).";
        map["reason.table.nobody"] = "The table has no body rows.";
        map["reason.table.mergeleft"] = "This is already the first cell: there is no cell to the left to merge with.";
        map["reason.table.mergeup"] = "This is already the first row: there is no cell above to merge with.";
        map["reason.table.rowread"] = "Cannot read this row's content.";
        map["reason.table.segindex2"] = "Segment index out of range; click the target cell again.";
        map["reason.table.cellcontent"] = "This cell has content ({0}); merging would discard it: clear it first, or merge in the source pane.";
        map["status.table.merged.left"] = "Merged with the left cell (Ctrl+Z to undo)";
        map["status.table.merged.up"] = "Merged with the cell above (Ctrl+Z to undo)";
        map["reason.table.nomerges.all"] = "This table has no merged cells.";
        map["reason.table.nomerges.row"] = "This row has no merged cells.";
        map["status.table.split"] = "Split {0} merge(s) (Ctrl+Z to undo)";
        map["status.table.needitem2"] = "Click a list item first.";
        map["status.table.needcell.align"] = "Click the cell to align first.";
        map["status.table.needcell.form"] = "Click the cell to format first.";
        map["status.table.needcell.merge"] = "Click the cell to merge first.";
        map["status.table.needcell.split"] = "Click the cell to split first.";
        map["reason.table.linerange"] = "Cannot locate this row's source range.";
        // ───────────────────────── Visual editing: block selection / block clipboard / drag & drop / properties / source channel ─────────────────────────
        map["status.selection.cleared.count"] = "Block selection cleared ({0} blocks)";
        map["status.selection.cleared"] = "Block selection cleared";
        map["status.selection.many"] = "Selected {0} blocks (lines {1}–{2})";
        map["status.selection.describe"] = "Selected {0} (line {1})";
        map["status.selection.hint"] = "{0}: Delete to remove · Ctrl+C/X/V clipboard · Tab/Shift+Tab level · Esc to cancel";
        map["status.selection.none"] = "Select a block in the preview first (click to select · Ctrl to add · Shift for a range)";
        map["status.selection.pastetarget"] = "Select a block in the preview, or click where the paste should go.";
        map["status.selection.unchanged"] = "No change";
        map["status.selection.deleted"] = "Deleted {0} blocks (together with their subtrees)";
        map["reason.selection.norange"] = "Cannot locate the selected block's source range; edit it in the source pane.";
        map["reason.selection.nocopy"] = "Cannot locate the selected block's source range; nothing was copied.";
    }

    private static void AddEnPart2J(Dictionary<string, string> map)
    {
        map["status.clip.copied.many"] = "Source of {0} blocks copied to the clipboard";
        map["reason.block.norange"] = "Cannot locate this block's source range; edit it in the source pane.";
        map["reason.block.nosourceline"] = "Cannot locate this block's source line";
        map["reason.block.noheaderfields"] = "This block has no editable properties on its header line (the properties panel only rewrites header parameters); edit it in the source pane.";
        map["reason.block.notinlayout"] = "Cannot locate this block in the document.";
        map["status.block.deleted"] = "Block deleted (with its content)";
        map["status.component.failed"] = "The interaction did not take effect: {0}";
        map["status.block.thematic"] = "Converted to a thematic break";
        map["status.blockpanel.opened"] = "Block properties panel opened: click Apply to write back to the header line, Esc to close";
        map["status.blockpanel.unchanged"] = "Properties unchanged";
        map["status.blockpanel.written"] = "Block properties written back";
        map["status.nowrite"] = "Not written back: {0}";
        map["note.blockpanel.equation"] = "Equations are presented as code blocks per Chapter 13 of the PRT Standard; this implementation does not render mathematical symbols (content is kept verbatim).";
        map["note.blockpanel.compute"] = "Compute blocks degrade per Chapter 13: no evaluation, no interpretation of conditions or loops, the source is kept in full (editing parameters only changes the source text).";
        map["clip.copy.blocks"] = "Copy the selected block to the clipboard";
        map["clip.paste.after"] = "Paste clipboard text after this block";
        map["status.clip.denied"] = "Clipboard permission denied; nothing was copied (source unchanged).";
        map["status.clip.copied"] = "Block source copied to the clipboard";
        map["status.clip.cut"] = "Block cut to the clipboard";
        map["status.clip.empty"] = "There is no text on the clipboard to paste.";
        map["status.clip.pasted"] = "Pasted after this block";
        map["status.drag.moved"] = "Block moved (Ctrl+Z to undo)";
        map["reason.drag.self"] = "The drop point is the dragged block itself: nothing changed.";
        map["reason.drag.selfsubtree"] = "A block cannot be dropped into its own subtree (that would make it self-containing).";
        map["reason.drag.norange"] = "Cannot locate the dragged block's source range; edit it in the source pane.";
        map["reason.drag.emptysource"] = "The dragged block has no source text to move.";
        map["reason.drag.inside"] = "The drop point is inside the dragged block's range: drop it above/below the target block, or into the target container.";
        map["reason.drag.notargetline"] = "The target block has no locatable source line; edit it in the source pane.";
        map["reason.drag.targetline"] = "Cannot locate the target block's source line.";
        map["reason.drag.targetrange"] = "Cannot locate the target block's source range.";
        map["reason.drag.notcontainer"] = "“{0}” cannot contain blocks: drop above/below it, or into a container / list item.";
        map["reason.drag.stale"] = "The dragged block is no longer in place (the document may have just changed): please drag again.";
        map["reason.drag.noplace"] = "It does not fit here: drop above/below a block, or into a container / list item.";
        map["status.convert.clickblock"] = "Click the block you want to work with in the preview first.";
        map["status.convert.alreadyform"] = "The block already has this form";
        map["status.convert.rewritten"] = "Rewritten as {0}";
        map["reason.convert.multiline"] = "This block spans multiple lines, or its type is unsuitable for wholesale rewriting; edit the text directly in the preview, or convert it in the source pane.";
        map["reason.move.crosscontainer"] = "The adjacent blocks are not in the same container: moving across containers changes the level; use “Insert inside this block” or the source pane.";
        map["reason.ast.notparsed"] = "The document has not finished parsing; this action is unavailable for now.";
        map["reason.ast.roundtrip"] = "This edit produced a round-trip difference that would change the document structure; it was cancelled — please use the source pane.";
    }

    private static void AddEnPart2K(Dictionary<string, string> map)
    {
        map["status.ast.failed"] = "Edit not completed: {0}";
        map["status.ast.serialize"] = "Source serialization failed; this edit was cancelled: {0}";
        map["status.ast.recheck"] = "Round-trip verification failed; this edit was cancelled: {0}";
        map["status.meta.written"] = "Document properties written back to `meta` (one undo to revert)";
        map["status.meta.added"] = "Added `meta` at the top of the document and wrote the document properties (one undo to revert)";
    }

    private static void AddEnPart2(Dictionary<string, string> map)
    {
        AddEnPart2A(map); AddEnPart2B(map); AddEnPart2C(map); AddEnPart2D(map); AddEnPart2E(map); AddEnPart2F(map);
        AddEnPart2G(map); AddEnPart2H(map); AddEnPart2I(map); AddEnPart2J(map); AddEnPart2K(map);
    }
}
