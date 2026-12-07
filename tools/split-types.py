#!/usr/bin/env python3
"""把一个文件里的多个**顶层类型**拆成"一文件一职责"（PSS 11.5 D-06）。

背景
----
`tools/selfscore.py` 的 D-06 按标准 11.5 的措辞统计「一个文件多个类」：只算**顶层**类型
（嵌套的私有辅助类型属于同一个职责，不计）。当前仓库里这样的文件有 79 个，它们让 D-06 判 3，
而 11.3 的档位表要求 A-（`r_maint ≤ 4%`）时扣分 ≤ 2 —— 即 D-06 必须归零。

本脚本做的正是标准说的那件事：**一文件一职责**。它不做任何语义改动：
  · 每个被搬走的类型**连同它的文档注释与特性**原样搬到 `<类型名>.cs`；
  · 命名空间、using 指令原样复制，因此**没有任何调用点需要改**（C# 的命名空间跨文件合并）；
  · 原文件按下面的规则保留一个"主人"类型，纯聚合文件（没有主人）整体删除。

保留规则（保守）
--------------
1. 文件里有 `partial` 类型 → 它留在原文件（`DocumentView.*.cs` 这类分部文件属于这一类）；
2. 否则类型名 == 文件名 → 它留在原文件；
3. 否则（纯聚合文件，如 `Blocks.cs` / `Types.cs` / `Inlines.cs`）→ 删掉原文件，每个类型一个文件；
4. 若同一文件里有两个**同名**顶层类型（分部类的另一种写法），放弃"无主人"方案，改为保留最大的那个，
   避免生成同名文件互相覆盖。

安全措施
--------
· 默认 `--dry-run`，只打印计划；要真正落盘必须显式 `--apply`；
· 目标文件名已存在时**跳过该类型**并告警（绝不覆盖既有文件）；
· 含 `#if` 的文件整体跳过（预处理指令会让按行切分不安全）；
· `--only <substr>` 可只处理匹配的文件，便于小步验证；
· 幂等：顶层类型 ≤ 1 的文件不动，重复运行不会二次拆。
"""

from __future__ import annotations

import argparse
import os
import re
import sys
from dataclasses import dataclass

TYPE_DECL = re.compile(
    r"^(?P<indent>[ \t]*)(?P<mods>(?:(?:public|internal|private|protected|sealed|static|abstract|"
    r"partial|readonly|ref|unsafe|file)[ \t]+)*)"
    r"\b(?P<kind>class|struct|record(?:\s+class|\s+struct)?|interface|enum)\s+(?P<name>[A-Za-z_]\w*)",
    re.M)

NAMESPACE = re.compile(r"(?m)^namespace\s+([\w\.]+)\s*;")
USING = re.compile(r"(?m)^using\s+[^;]+;\s*$")


def blank_strings_and_comments(code: str) -> str:
    """把字符串与注释替换成空格，保持长度与换行不变——之后才能安全地配对花括号。"""
    out = list(code)
    i, n = 0, len(code)
    while i < n:
        c = code[i]
        nxt = code[i + 1] if i + 1 < n else ""
        if c == "/" and nxt == "/":
            while i < n and code[i] != "\n":
                out[i] = " "
                i += 1
        elif c == "/" and nxt == "*":
            out[i] = out[i + 1] = " "
            i += 2
            while i < n and not (code[i] == "*" and i + 1 < n and code[i + 1] == "/"):
                if code[i] != "\n":
                    out[i] = " "
                i += 1
            if i < n:
                out[i] = " "
                if i + 1 < n:
                    out[i + 1] = " "
                i += 2
        elif c == '"':
            # 逐字字符串 @"..." 与内插字符串 $"..." 都按普通字符串处理（转义 \" 需跳过）
            verbatim = i > 0 and code[i - 1] == "@"
            out[i] = " "
            i += 1
            while i < n:
                if not verbatim and code[i] == "\\":
                    out[i] = " "
                    if i + 1 < n and code[i + 1] != "\n":
                        out[i + 1] = " "
                    i += 2
                    continue
                if code[i] == '"':
                    if verbatim and i + 1 < n and code[i + 1] == '"':
                        out[i] = out[i + 1] = " "
                        i += 2
                        continue
                    out[i] = " "
                    i += 1
                    break
                if code[i] != "\n":
                    out[i] = " "
                i += 1
        elif c == "'":
            out[i] = " "
            i += 1
            while i < n:
                if code[i] == "\\":
                    out[i] = " "
                    if i + 1 < n:
                        out[i + 1] = " "
                    i += 2
                    continue
                if code[i] == "'":
                    out[i] = " "
                    i += 1
                    break
                if code[i] != "\n":
                    out[i] = " "
                i += 1
        else:
            i += 1
    return "".join(out)


def depth_at(blanked: str, index: int) -> int:
    return blanked.count("{", 0, index) - blanked.count("}", 0, index)


def match_brace(blanked: str, open_index: int) -> int:
    depth = 0
    for i in range(open_index, len(blanked)):
        if blanked[i] == "{":
            depth += 1
        elif blanked[i] == "}":
            depth -= 1
            if depth == 0:
                return i
    return -1


def line_bounds(code: str, index: int) -> tuple[int, int]:
    start = code.rfind("\n", 0, index) + 1
    end = code.find("\n", index)
    return start, (len(code) if end < 0 else end)


def line_number(code: str, index: int) -> int:
    return code.count("\n", 0, index) + 1


@dataclass
class TopType:
    name: str
    kind: str
    is_partial: bool
    start: int          # 含前置文档注释 / 特性行的起点
    end: int            # 含结尾花括号（或分号）的终点（不含换行）
    line: int
    length: int


def top_level_types(code: str) -> list[TopType]:
    blanked = blank_strings_and_comments(code)
    found: list[TopType] = []
    for m in TYPE_DECL.finditer(blanked):
        if depth_at(blanked, m.start()) != 0:
            continue
        # 前置：连续的文档注释 / 普通注释 / 特性行
        start, _ = line_bounds(code, m.start())
        while True:
            prev_end = start - 1
            if prev_end <= 0:
                break
            prev_start = code.rfind("\n", 0, prev_end) + 1
            stripped = code[prev_start:prev_end].strip()
            if stripped.startswith("///") or stripped.startswith("//") or stripped.startswith("["):
                start = prev_start
                continue
            break

        # 声明行内先出现 `;` 且没有 `{` → 是 record / enum 的单行形态。
        # 注意：`;` 必须找**圆括号/方括号/尖括号深度为 0** 的那个——
        # `record TokenField(string Name, string Label, string Value, bool Required);`
        # 这类主构造函数跨行声明，第一个 `;` 可能落在参数表内部，按它切会截断声明
        # （实测：会产出 CS1514「应为 {」）。
        brace = blanked.find("{", m.start())
        semi = find_statement_semicolon(blanked, m.start(), brace)
        if semi >= 0 and (brace < 0 or semi < brace):
            _, semi_end = line_bounds(code, semi)
            end = semi_end
        else:
            if brace < 0:
                continue
            close = match_brace(blanked, brace)
            if close < 0:
                continue
            _, close_line_end = line_bounds(code, close)
            end = close_line_end

        found.append(TopType(
            name=m.group("name"),
            kind=m.group("kind"),
            is_partial="partial" in m.group("mods"),
            start=start,
            end=end,
            line=line_number(code, m.start()),
            length=end - start))
    return found


def find_statement_semicolon(blanked: str, start: int, limit: int) -> int:
    """从 start 起找声明结束的 `;`：只在圆括号 / 方括号 / 尖括号都闭合的位置才算。

    这样 `record TokenField(string A, string B);` 与
    `record Foo<T>(T Value) where T : class;` 都不会被参数表里的符号骗到。
    """
    end = limit if limit >= 0 else len(blanked)
    paren = bracket = angle = 0
    for i in range(start, end):
        c = blanked[i]
        if c == "(":
            paren += 1
        elif c == ")":
            paren -= 1
        elif c == "[":
            bracket += 1
        elif c == "]":
            bracket -= 1
        elif c == "<":
            angle += 1
        elif c == ">":
            angle = max(0, angle - 1)
        elif c == ";" and paren == 0 and bracket == 0 and angle == 0:
            return i
    return -1


def read_source(path: str) -> str:
    """读源码并剥掉 UTF-8 BOM。

    不剥 BOM 的后果实测过：`InstallOptions.cs` 首行是 `\\ufeffnamespace …`，
    `^namespace` 匹配不上，脚本会把它误判成"不是文件级命名空间"而跳过。
    """
    with open(path, encoding="utf-8-sig") as handle:
        return handle.read()


def split_file(path: str, root: str, apply: bool) -> list[str]:
    code = read_source(path)
    rel = os.path.relpath(path, root)

    if "#if" in code or "#region" in code:
        return [f"跳过（含预处理指令或 #region）：{rel}"]

    types = top_level_types(code)
    if len(types) <= 1:
        return []

    ns = NAMESPACE.search(code)
    if not ns:
        return [f"跳过（不是文件级命名空间）：{rel}"]

    # using 指令可能写在 namespace **之前**，也可能写在它之后（本仓两种都有：
    # Structure/DocumentStructure.cs 就是 namespace 在前、using 在后）。因此取
    # 「第一个顶层类型之前」的全部 using，两种写法都覆盖；新文件统一放在 namespace 之前。
    head_limit = min(t.start for t in types)
    usings = [m.group(0).strip() for m in USING.finditer(code[:head_limit])]
    header = "\n".join(usings)
    ns_line = f"namespace {ns.group(1)};"

    base = os.path.splitext(os.path.basename(path))[0]

    # 按**名字**分组：同名的泛型 / 非泛型伴生声明（`SafeResult` 与 `SafeResult<T>`）是同一个
    # 名字的两种 arity，属同一个职责，必须搬进同一个文件、也必须一起留在原处。
    groups: dict[str, list[TopType]] = {}
    for t in types:
        groups.setdefault(t.name, []).append(t)
    names = list(groups)

    keeper_name: str | None = None
    partial_names = [t.name for t in types if t.is_partial]
    if len(set(partial_names)) == 1:
        keeper_name = partial_names[0]
    elif base in groups:
        keeper_name = base

    plan: list[str] = []
    for name in names:
        if name == keeper_name:
            continue
        target = os.path.join(os.path.dirname(path), name + ".cs")
        if os.path.exists(target):
            plan.append(f"跳过（目标已存在）：{rel} → {name}.cs")
            continue
        bodies = "\n\n".join(code[t.start:t.end].rstrip() for t in groups[name])
        content = (header + "\n\n" if header else "") + ns_line + "\n\n" + bodies + "\n"
        extra = "（含同名伴生声明 %d 处）" % len(groups[name]) if len(groups[name]) > 1 else ""
        plan.append(f"拆出 {name}{extra} → {os.path.basename(target)}")
        if apply:
            with open(target, "w", encoding="utf-8", newline="\n") as handle:
                handle.write(content)

    movers = [t for name in names if name != keeper_name for t in groups[name]]

    if keeper_name is None:
        plan.append(f"删除原文件（纯聚合，{len(names)} 个名字 / {len(types)} 处声明）：{rel}")
        if apply:
            os.remove(path)
        return plan

    # 原文件只留 keeper：把被搬走的区段整段删除（从后往前，避免下标漂移）
    if movers:
        kept = code
        for t in sorted(movers, key=lambda x: -x.start):
            end = t.end
            if end < len(kept) and kept[end] == "\n":
                end += 1
            kept = kept[:t.start] + kept[end:]
        kept = re.sub(r"\n{3,}", "\n\n", kept)
        if not kept.endswith("\n"):
            kept += "\n"
        plan.append(f"原文件只留 {keeper_name}：{rel}")
        if apply:
            with open(path, "w", encoding="utf-8", newline="\n") as handle:
                handle.write(kept)
    return plan


def discover(root: str, only: str | None) -> list[tuple[str, str]]:
    """按**评分脚本同源**的口径找出多顶层类型文件。

    直接 import `selfscore`：发现口径只能有一处实现，否则"拆了不该拆的、漏了该拆的"
    （实测过：自己写一份正则去 walk，会与评分脚本差出 27 个文件）。
    返回值是 (绝对路径, 相对路径) 列表。
    """
    sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
    import selfscore  # noqa: PLC0415  （同目录工具，按需导入）

    out: list[tuple[str, str]] = []
    for f in selfscore.collect():
        if only and only not in f.rel.replace("\\", "/"):
            continue
        depths = selfscore.depth_map(f.code)
        tops = [m for m in selfscore.TYPE_DECL.finditer(f.code) if depths[m.start()] == 0]
        if len(tops) > 1:
            out.append((os.path.join(root, f.rel.replace("/", os.sep)), f.rel))
    return sorted(out, key=lambda pair: pair[1])


def main(argv: list[str]) -> int:
    parser = argparse.ArgumentParser(description="PSS 11.5 D-06：把多顶层类型文件拆成「一文件一职责」")
    parser.add_argument("--root", default=".", help="仓库根目录（默认当前目录）")
    parser.add_argument("--apply", action="store_true", help="真正落盘（默认只打印计划）")
    parser.add_argument("--only", default=None, help="只处理路径里含该子串的文件")
    args = parser.parse_args(argv)

    root = os.path.abspath(args.root)
    if not os.path.isdir(os.path.join(root, "src")):
        print(f"找不到源码目录：{os.path.join(root, 'src')}", file=sys.stderr)
        return 2

    targets = discover(root, args.only)

    print(f"{'应用' if args.apply else '试运行'}：待处理文件 {len(targets)} 个")
    changed = 0
    skipped = 0
    for path, rel in targets:
        plan = split_file(path, root, args.apply)
        if not plan:
            skipped += 1
            print(f"\n== {rel}\n   跳过（本脚本的扫描与评分脚本口径不一致，请人工确认）")
            continue
        changed += 1
        print(f"\n== {rel}")
        for line in plan:
            print("   " + line)

    print(f"\n合计涉及文件 {changed} 个，另有 {skipped} 个需人工确认。")
    if not args.apply:
        print("（试运行结束；加 --apply 才落盘）")
    return 0


if __name__ == "__main__":
    raise SystemExit(main(sys.argv[1:]))
