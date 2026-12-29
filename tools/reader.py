#!/usr/bin/env python3
"""Local, dependency-free multi-book reading helper. No AI or network calls."""

import argparse
import json
import posixpath
import re
import sys
import unicodedata
import zipfile
from datetime import date
from html.parser import HTMLParser
from pathlib import Path
from urllib.parse import unquote
from xml.etree import ElementTree as ET


ROOT = Path(__file__).resolve().parents[1]
EXTENSIONS = {".epub", ".txt"}
PROGRESS_NAME = "reading_progress.json"
CHAPTER_RE = re.compile(
    r"^\s*第\s*([0-9０-９零〇一二两三四五六七八九十百千万]+)\s*章\s*(.*?)\s*$"
)


class ReadingError(Exception):
    pass


def fail(message):
    raise ReadingError(message)


def json_output(value):
    print(json.dumps(value, ensure_ascii=False, indent=2))


def read_json(path):
    if not path.exists():
        return None
    try:
        return json.loads(path.read_text(encoding="utf-8-sig"))
    except (OSError, ValueError) as exc:
        fail(f"无法读取进度文件 {path.name}：{exc}")


def save_json(path, data):
    temp = path.with_suffix(".json.tmp")
    temp.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    temp.replace(path)


def book_dirs(root):
    return sorted(p for p in root.glob("novel-*")
                  if p.is_dir() and p.resolve().is_relative_to(root.resolve()))


def book_title(folder):
    progress = read_json(folder / PROGRESS_NAME)
    if progress and isinstance(progress.get("book"), str) and progress["book"].strip():
        return progress["book"]
    return folder.name.removeprefix("novel-")


def clean_title(title):
    title = title.strip().strip("《》").strip()
    if not title or any(c in title for c in '<>:"/\\|?*') or title.endswith("."):
        fail("书名为空或含有不适合作为 Windows 目录名称的字符，请指定有效书名。")
    return title


def resolve_book(root, name):
    name = name.strip().strip("《》").strip()
    matches = [
        p for p in book_dirs(root)
        if name.casefold() in {book_title(p).casefold(), p.name.casefold()}
    ]
    if len(matches) != 1:
        fail("没有唯一匹配的小说。请先使用 list 查看书籍，或明确指定书名。")
    return matches[0]


def sources(folder):
    source_dir = folder / "novel"
    if not source_dir.is_dir():
        return []
    return sorted(p for p in source_dir.iterdir() if p.is_file() and p.suffix.lower() in EXTENSIONS)


def source_file(folder):
    found = sources(folder)
    if len(found) != 1:
        fail(f"{folder.name} 中需要且只能有一份 EPUB/TXT 原文；当前有 {len(found)} 份，请确认版本。")
    return found[0]


def _tag(element, name):
    return element.tag.rsplit("}", 1)[-1] == name


def epub_package(zipped):
    container = ET.fromstring(zipped.read("META-INF/container.xml"))
    opf_name = next((e.get("full-path") for e in container.iter() if _tag(e, "rootfile")), None)
    if not opf_name:
        fail("EPUB 缺少内容清单。")
    return opf_name, ET.fromstring(zipped.read(opf_name))


def source_title(path):
    if path.suffix.lower() == ".epub":
        with zipfile.ZipFile(path) as zipped:
            _, package = epub_package(zipped)
            for item in package.iter():
                if _tag(item, "title") and item.text and item.text.strip():
                    return item.text.strip()
    return path.stem


def list_books(root):
    result = []
    for folder in book_dirs(root):
        state = read_json(folder / PROGRESS_NAME) or {}
        found = sources(folder)
        status = ("needs_source" if not found else "needs_version_selection" if len(found) > 1
                  else "needs_initialization" if not state else "ready")
        result.append({
            "book": book_title(folder),
            "directory": folder.name,
            "sources": [p.name for p in found],
            "status": status,
            "current_chapter": state.get("current_chapter"),
            "current_chapter_finished": state.get("current_chapter_finished"),
            "spoiler_safe_through_chapter": state.get("spoiler_safe_through_chapter"),
        })
    return {
        "books": result,
        "unfiled_sources": sorted(p.name for p in root.iterdir()
                                  if p.is_file() and p.suffix.lower() in EXTENSIONS),
    }


def initialize(root, source_name, name=None):
    root = root.resolve()
    source = (root / source_name).resolve()
    if not source.is_relative_to(root) or not source.is_file() or source.suffix.lower() not in EXTENSIONS:
        fail("请指定本项目中已存在的 EPUB 或 TXT 文件。")
    title = clean_title(name or source_title(source))
    folder = root / f"novel-{title}"
    if not folder.resolve().is_relative_to(root):
        fail("目标目录超出本项目范围。")
    if folder.exists() and not folder.is_dir():
        fail("目标目录名已被文件占用。")
    for candidate in book_dirs(root):
        if book_title(candidate).casefold() == title.casefold() and candidate.resolve() != folder.resolve():
            fail("同名小说已存在于其他目录，请确认后使用现有书籍。")
    destination = folder / "novel" / source.name
    if source != destination.resolve() and source.parent != root:
        fail("只允许初始化根目录中的新原文，或已有目标小说目录内的原文。")
    existing = sources(folder)
    if any(p.resolve() != source for p in existing) or (destination.exists() and destination.resolve() != source):
        fail("该小说已有其他原文或同名文件，停止以避免覆盖，请确认版本。")
    progress = read_json(folder / PROGRESS_NAME)
    if progress and progress.get("book") != title:
        fail("目标目录已有不同书名的进度文件，停止以避免混用。")
    (folder / "novel").mkdir(parents=True, exist_ok=True)
    (folder / "archive").mkdir(exist_ok=True)
    if source != destination.resolve():
        source.rename(destination)
    if progress is None:
        progress = {
            "book": title,
            "current_chapter": None,
            "current_chapter_finished": None,
            "spoiler_safe_through_chapter": None,
            "updated_on": date.today().isoformat(),
        }
        save_json(folder / PROGRESS_NAME, progress)
    return {"book": title, "directory": folder.name, "source": destination.name, "progress": progress}


def progress_state(folder):
    value = read_json(folder / PROGRESS_NAME)
    if value is None:
        fail("该小说尚未初始化进度。")
    return value


def set_progress(folder, chapter, status, today=None):
    if chapter < 1:
        fail("章节必须是正整数。")
    state = progress_state(folder)
    finished = {"reading": False, "finished": True, "unknown": None}[status]
    state.update(current_chapter=chapter, current_chapter_finished=finished,
                 spoiler_safe_through_chapter=chapter if finished else chapter - 1,
                 updated_on=today or date.today().isoformat())
    save_json(folder / PROGRESS_NAME, state)
    return state


def limit_for(folder, end=None, permission=None):
    state = progress_state(folder)
    safe = state.get("spoiler_safe_through_chapter")
    if permission is not None:
        if permission < 1:
            fail("临时授权章节必须是正整数。")
        safe = max(safe or 0, permission)
    if not isinstance(safe, int):
        fail("阅读进度尚未明确，请先记录进度。")
    if safe < 1:
        fail("尚无可以无剧透分析的完整章节。")
    if end is None:
        return safe
    if end > safe:
        fail(f"所请求的第 {end} 章超出当前允许范围（第 {safe} 章）。")
    if end < 1:
        fail("章节必须是正整数。")
    return end


def chinese_number(raw):
    raw = unicodedata.normalize("NFKC", raw)
    if raw.isdecimal():
        return int(raw)
    digits = dict(zip("零〇一二两三四五六七八九", (0, 0, 1, 2, 2, 3, 4, 5, 6, 7, 8, 9)))
    units = {"十": 10, "百": 100, "千": 1000}
    if all(c in digits for c in raw):
        return int("".join(str(digits[c]) for c in raw))
    total = section = number = 0
    for c in raw:
        if c in digits:
            number = digits[c]
        elif c in units:
            section += (number or 1) * units[c]
            number = 0
        elif c == "万":
            total += (section + number or 1) * 10000
            section = number = 0
        else:
            fail(f"无法解析章节编号：{raw}")
    return total + section + number


def heading(line):
    # A short standalone heading, not an ordinary long narrative paragraph.
    # Chapter titles may legitimately contain quotation marks and punctuation.
    if len(line) > 100:
        return None
    match = CHAPTER_RE.match(line)
    if not match:
        return None
    return chinese_number(match.group(1)), line.strip()


class BlockParser(HTMLParser):
    BLOCKS = {"h1", "h2", "h3", "h4", "h5", "h6", "p", "div", "li", "section", "article", "blockquote", "pre"}
    SKIP = {"script", "style", "head", "title", "nav"}

    def __init__(self):
        super().__init__(convert_charrefs=True)
        self.chunks = []
        self.text = []
        self.skipping = []

    def flush(self):
        text = " ".join("".join(self.text).split())
        if text:
            self.chunks.append(text)
        self.text = []

    def handle_starttag(self, tag, attrs):
        if tag in self.SKIP:
            if not self.skipping:
                self.flush()
            self.skipping.append(tag)
            return
        if self.skipping:
            return
        if tag in self.BLOCKS:
            self.flush()
        elif tag == "br":
            self.text.append(" ")

    def handle_endtag(self, tag):
        if self.skipping:
            if tag == self.skipping[-1]:
                self.skipping.pop()
            return
        if tag in self.BLOCKS:
            self.flush()

    def handle_data(self, data):
        if not self.skipping:
            self.text.append(data)


def epub_blocks(path):
    with zipfile.ZipFile(path) as zipped:
        opf_name, package = epub_package(zipped)
        content = {}
        for item in package.iter():
            if _tag(item, "item"):
                content[item.get("id")] = item.get("href")
        for item in package.iter():
            if not _tag(item, "itemref"):
                continue
            href = content.get(item.get("idref"))
            if not href:
                fail("EPUB 阅读顺序引用缺失。")
            entry = posixpath.normpath(posixpath.join(posixpath.dirname(opf_name), unquote(href.split("#", 1)[0])))
            if not entry.lower().endswith((".xhtml", ".html", ".htm")):
                continue
            raw = zipped.read(entry)
            try:
                data = raw.decode("utf-8-sig")
            except UnicodeDecodeError:
                fail("EPUB 包含非 UTF-8 的章节文件，需先核实编码。")
            parser = BlockParser()
            parser.feed(data)
            parser.close()
            parser.flush()
            yield from parser.chunks


def text_blocks(path):
    raw = path.read_bytes()
    encodings = ("utf-16", "utf-8-sig", "gb18030") if raw.startswith((b"\xff\xfe", b"\xfe\xff")) else ("utf-8-sig", "gb18030")
    for encoding in encodings:
        try:
            text = raw.decode(encoding)
            return (line.strip() for line in text.splitlines() if line.strip())
        except UnicodeDecodeError:
            continue
    fail("无法识别 TXT 编码；请转换为 UTF-8。")


def chapters(path, through):
    blocks = epub_blocks(path) if path.suffix.lower() == ".epub" else text_blocks(path)
    current = None
    previous = 0
    for line in blocks:
        marker = heading(line)
        if marker is not None:
            number, title = marker
            if number <= previous:
                fail(f"检测到重复或重置的章节编号（第 {number} 章），请确认原文版本。")
            if current is not None:
                yield current
            if number > through:
                return
            current = {"number": number, "title": title, "paragraphs": []}
            previous = number
        elif current is not None:
            current["paragraphs"].append(line)
    if current is not None:
        yield current


def selected_chapters(folder, start, end):
    if start < 1 or end < start:
        fail("请输入有效的连续章节范围。")
    # Check the whole selected range before returning any result.
    result = [c for c in chapters(source_file(folder), end) if c["number"] >= start]
    actual = [c["number"] for c in result]
    if actual != list(range(start, end + 1)):
        missing = sorted(set(range(start, end + 1)) - set(actual))
        fail(f"章节编号不连续或无法识别，缺失章节示例：{missing[:12]}。不会按文件顺序猜测。")
    return result


def format_read(folder, start, end):
    return "\n\n".join(
        c["title"] + "\n" + "\n".join(c["paragraphs"])
        for c in selected_chapters(folder, start, end)
    )


def format_search(folder, start, end, terms, context, maximum):
    terms = [term.strip() for term in terms if term.strip()]
    if not terms:
        fail("至少提供一个检索词。")
    if context < 0 or context > 8 or maximum < 1:
        fail("检索上下文或返回数量设置无效。")
    results = []
    count = 0
    # Validate range before emitting results, even if the maximum is reached.
    for chapter in selected_chapters(folder, start, end):
        paras = chapter["paragraphs"]
        hit_ids = [i for i, para in enumerate(paras) if any(t in para for t in terms)]
        if not hit_ids:
            continue
        count += len(hit_ids)
        if len(results) >= maximum:
            continue
        ids = sorted({j for i in hit_ids for j in range(max(0, i-context), min(len(paras), i+context+1))})
        results.append({"chapter": chapter["number"], "title": chapter["title"],
                        "hits": len(hit_ids),
                        "passages": [{"paragraph": i+1, "text": paras[i]} for i in ids]})
    return {"searched_through": end, "matching_paragraphs": count,
            "returned_chapters": len(results), "matches": results}


def main(argv=None, root=ROOT):
    cli = argparse.ArgumentParser(description="小说阅读助手 V1.1 本地辅助工具")
    sub = cli.add_subparsers(dest="command", required=True)
    sub.add_parser("list", help="列出小说和独立阅读进度")
    init = sub.add_parser("init", help="初始化新小说")
    init.add_argument("--source", required=True)
    init.add_argument("--book")
    progress = sub.add_parser("progress", help="查看或更新阅读进度")
    progress.add_argument("--book", required=True)
    progress.add_argument("--chapter", type=int)
    progress.add_argument("--status", choices=["unknown", "reading", "finished"], default="unknown")
    for command in ("read", "search"):
        p = sub.add_parser(command, help="按防剧透范围读取或检索原文")
        p.add_argument("--book", required=True)
        p.add_argument("--start", type=int, default=1 if command == "search" else None, required=command == "read")
        p.add_argument("--end", type=int, required=command == "read")
        p.add_argument("--allow-through", type=int, help="仅在用户明确授权后临时扩大范围")
        if command == "search":
            p.add_argument("--term", action="append", required=True)
            p.add_argument("--context", type=int, default=1)
            p.add_argument("--limit", type=int, default=30)
    args = cli.parse_args(argv)
    root = Path(root)
    if args.command == "list":
        json_output(list_books(root))
    elif args.command == "init":
        json_output(initialize(root, args.source, args.book))
    else:
        folder = resolve_book(root, args.book)
        if args.command == "progress":
            if args.chapter is None:
                json_output(progress_state(folder))
            else:
                json_output(set_progress(folder, args.chapter, args.status))
        else:
            end = limit_for(folder, args.end, args.allow_through)
            if args.command == "read":
                print(format_read(folder, args.start, end))
            else:
                json_output(format_search(folder, args.start, end, args.term, args.context, args.limit))


if __name__ == "__main__":
    if hasattr(sys.stdout, "reconfigure"):
        sys.stdout.reconfigure(encoding="utf-8")
        sys.stderr.reconfigure(encoding="utf-8")
    try:
        main()
    except (ReadingError, OSError, ValueError, KeyError, zipfile.BadZipFile, ET.ParseError) as exc:
        print(f"错误：{exc}", file=sys.stderr)
        sys.exit(1)
