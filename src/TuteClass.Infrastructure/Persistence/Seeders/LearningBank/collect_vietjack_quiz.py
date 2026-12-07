"""Collect real multiple-choice / true-false questions from VietJack for the learning-path question bank.

Source: the public "Trắc nghiệm Toán 9 Kết nối tri thức" pages (one page per lesson). Questions are kept as written
(text + MathML converted to LaTeX `$...$`), with the level from the page section (Nhận biết / Thông hiểu / Vận dụng),
the answer key and the source URL. Questions with pictures are skipped (the bank stores text only).

Usage:
    python collect_vietjack_quiz.py raw            # fetch + parse every lesson page into raw/<lessonCode>.json
    python collect_vietjack_quiz.py raw --only kntt.toan.9.ch01.b01

The knowledge node of each question (the "yêu cầu cần đạt") is chosen by hand in data/<lessonCode>.json; see
README.md next to this file.
"""

from __future__ import annotations

import argparse
import html
import json
import re
import sys
import time
import urllib.request
from html.parser import HTMLParser
from pathlib import Path

HERE = Path(__file__).resolve().parent
CURRICULUM = HERE.parent / "Curriculum" / "data" / "kntt" / "toan" / "9.json"
RAW = HERE / "raw"
CACHE = Path.home() / "AppData" / "Local" / "Temp" / "tuteclass-vietjack-quiz"
BASE = "https://vietjack.com/toan-9-kn/"
INDEX = BASE + "trac-nghiem-toan-lop-9.jsp"

LEVELS = {"nhận biết": "Recognize", "thông hiểu": "Understand", "vận dụng": "Apply"}


# ── HTTP ──────────────────────────────────────────────────────────────────────

def fetch(url: str) -> str:
    CACHE.mkdir(parents=True, exist_ok=True)
    cached = CACHE / re.sub(r"[^a-zA-Z0-9.-]", "_", url.split("//", 1)[-1])
    if cached.exists():
        return cached.read_text(encoding="utf-8")
    request = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0 (TuteClass seed collector)"})
    with urllib.request.urlopen(request, timeout=30) as response:
        text = response.read().decode("utf-8", errors="ignore")
    cached.write_text(text, encoding="utf-8")
    time.sleep(0.5)
    return text


# ── Tiny DOM ──────────────────────────────────────────────────────────────────

class Node:
    def __init__(self, tag: str, attrs: dict[str, str] | None = None, parent: "Node | None" = None):
        self.tag = tag
        self.attrs = attrs or {}
        self.parent = parent
        self.children: list["Node | str"] = []


VOID = {"br", "img", "hr", "meta", "link", "input", "mspace", "none", "mprescripts"}


class TreeBuilder(HTMLParser):
    def __init__(self) -> None:
        super().__init__(convert_charrefs=True)
        self.root = Node("root")
        self.current = self.root

    def handle_starttag(self, tag, attrs):
        node = Node(tag, {k: v or "" for k, v in attrs}, self.current)
        self.current.children.append(node)
        if tag not in VOID:
            self.current = node

    def handle_startendtag(self, tag, attrs):
        self.current.children.append(Node(tag, {k: v or "" for k, v in attrs}, self.current))

    def handle_endtag(self, tag):
        node = self.current
        while node is not None and node.tag != tag:
            node = node.parent
        if node is not None and node.parent is not None:
            self.current = node.parent

    def handle_data(self, data):
        self.current.children.append(data)


def parse(fragment: str) -> Node:
    builder = TreeBuilder()
    builder.feed(fragment)
    return builder.root


# ── MathML → LaTeX ────────────────────────────────────────────────────────────

SYMBOLS = {
    "−": "-", "–": "-", "×": "\\times ", "·": "\\cdot ", "⋅": "\\cdot ", "÷": "\\div ", "≠": "\\ne ", "≤": "\\le ",
    "≥": "\\ge ", "≈": "\\approx ", "∈": "\\in ", "∉": "\\notin ", "∅": "\\varnothing ", "∞": "\\infty ", "π": "\\pi ",
    "α": "\\alpha ", "β": "\\beta ", "γ": "\\gamma ", "°": "^{\\circ}", "∘": "^{\\circ}", "⇒": "\\Rightarrow ",
    "⇔": "\\Leftrightarrow ", "→": "\\to ", "±": "\\pm ", "∠": "\\angle ", "△": "\\triangle ", "Δ": "\\Delta ",
    "∆": "\\Delta ", "⊥": "\\perp ", "∥": "\\parallel ", "//": "\\parallel ", "≡": "\\equiv ", "∼": "\\sim ",
    "∪": "\\cup ", "∩": "\\cap ", "⊂": "\\subset ", "ℝ": "\\mathbb{R}", "√": "\\sqrt{}", "⁡": "", "⁡": "",
    "⁢": "", "⁣": "", " ": " ", "{": "\\{", "}": "\\}", "%": "\\%", "…": "\\ldots ", "⋯": "\\cdots ",
    "′": "'", "^": "\\hat{}", "‾": "",
}


def tex_text(text: str) -> str:
    return "".join(SYMBOLS.get(ch, ch) for ch in text)


def m(node: "Node | str") -> str:
    if isinstance(node, str):
        return tex_text(node.strip()) if node.strip() else ""
    kids = [c for c in node.children if not (isinstance(c, str) and not c.strip())]
    tag = node.tag
    inner = lambda: "".join(m(c) for c in kids)  # noqa: E731
    arg = lambda i: "{" + (m(kids[i]) if i < len(kids) else "") + "}"  # noqa: E731
    if tag in ("math", "mrow", "mstyle", "semantics", "mpadded", "mphantom", "root"):
        return inner()
    if tag == "annotation":
        return ""
    if tag in ("mi", "mn", "mo"):
        text = "".join(c for c in node.children if isinstance(c, str)).strip()
        if tag == "mi" and len(text) > 1 and text.isalpha() and text in ("sin", "cos", "tan", "cot", "log", "ln"):
            return "\\" + text + " "
        return tex_text(text)
    if tag == "mtext":
        text = "".join(c for c in node.children if isinstance(c, str))
        return "\\text{" + text.replace(" ", " ") + "}" if text.strip() else " "
    if tag == "mspace":
        return "\\ "
    if tag == "msup":
        return arg(0) + "^" + arg(1)
    if tag == "msub":
        return arg(0) + "_" + arg(1)
    if tag == "msubsup":
        return arg(0) + "_" + arg(1) + "^" + arg(2)
    if tag == "mfrac":
        return "\\frac" + arg(0) + arg(1)
    if tag == "msqrt":
        return "\\sqrt{" + inner() + "}"
    if tag == "mroot":
        return "\\sqrt[" + m(kids[1]) + "]" + arg(0)
    if tag == "mover":
        accent = m(kids[1]) if len(kids) > 1 else ""
        base = arg(0)
        if accent in ("\\hat{}", "^"):
            return "\\widehat" + base
        if accent in ("¯", "-", "‾", ""):
            return "\\overline" + base
        if accent in ("\\to ", "→"):
            return "\\overrightarrow" + base
        if accent in ("⌢", "⏜"):
            return "\\overset{\\frown}" + base
        return "\\overset{" + accent + "}" + base
    if tag == "munder":
        return "\\underset" + arg(1) + arg(0)
    if tag == "munderover":
        return arg(0) + "_" + arg(1) + "^" + arg(2)
    if tag == "mfenced":
        open_, close = node.attrs.get("open", "("), node.attrs.get("close", ")")
        separators = node.attrs.get("separators", ",")
        body = (separators[:1] or ",").join(m(c) for c in kids) if len(kids) > 1 else inner()
        if open_ == "{" and close == "":
            return "\\left\\{" + body + "\\right."
        return "\\left" + fence(open_) + body + "\\right" + fence(close)
    if tag == "mtable":
        rows = ["&".join(m(cell) for cell in [k for k in row.children if isinstance(k, Node)])
                for row in kids if isinstance(row, Node)]
        return "\\begin{array}{l}" + "\\\\".join(rows) + "\\end{array}"
    if tag in ("mtr", "mlabeledtr", "mtd"):
        return inner()
    if tag == "menclose":
        return inner()
    return inner()


def fence(ch: str) -> str:
    return {"{": "\\{", "}": "\\}", "": ".", "|": "|", "[": "[", "]": "]", "(": "(", ")": ")"}.get(ch, ch or ".")


def latex_of(node: Node) -> str:
    tex = re.sub(r"\s+", " ", m(node)).strip()
    tex = tex.replace("\\left(\\right)", "()")
    return tex


# ── HTML → text ───────────────────────────────────────────────────────────────

def text_of(node: "Node | str") -> str:
    if isinstance(node, str):
        return node
    if node.tag == "math":
        return " $" + latex_of(node) + "$ "
    if node.tag == "br":
        return "\n"
    if node.tag in ("script", "style", "ins", "iframe"):
        return ""
    return "".join(text_of(c) for c in node.children)


def clean(text: str) -> str:
    text = text.replace(" ", " ")
    pieces = text.split("$")
    if len(pieces) % 2 == 0:  # unbalanced: leave as is
        pieces = [text]
    out = ""
    for index, piece in enumerate(pieces):
        if index % 2 == 1:
            math = piece.strip()
            if not math:
                continue
            if out and not out[-1].isspace() and out[-1] not in "([{":
                out += " "
            out += "$" + math + "$"
            nxt = pieces[index + 1] if index + 1 < len(pieces) else ""
            if nxt and not nxt[0].isspace() and nxt[0] not in ".,;:?!)]}":
                out += " "
        else:
            out += piece
    out = re.sub(r"[ \t]+", " ", out)
    out = re.sub(r" *\n *", "\n", out)
    out = re.sub(r"\$ +([.,;:?!)])", r"$\1", out)
    return out.strip()


def norm(text: str) -> str:
    """Comparable form of an answer: no spaces, $, \\left/\\right, braces, final dot; unicode minus → '-'."""
    text = text.replace("−", "-").replace("–", "-")
    text = re.sub(r"\\(left|right|text|mathrm)", "", text)
    text = re.sub(r"[\s${}]", "", text)
    return text.rstrip(".").lower()


def key_mismatch(q: dict) -> str | None:
    """Flag an MCQ whose explanation ends on another option's value than the key (VietJack typos)."""
    explanation = norm(q.get("explanation", ""))
    if not explanation:
        return None
    contents = {o["label"]: norm(o["content"]) for o in q["options"]}
    keyed = next(o["label"] for o in q["options"] if o["correct"])
    stated = re.search(r"đápán(?:đúng)?(?:là)?:?([a-d])", explanation)
    if stated and stated.group(1).upper() != keyed:
        return f"key {keyed} but text says {stated.group(1).upper()}"
    tail = explanation[-160:]
    if len(contents[keyed]) >= 2 and contents[keyed] in tail:
        return None
    others = [label for label, c in contents.items() if label != keyed and len(c) >= 2 and c in tail
              and not any(c in contents[o] for o in contents if o != label)]
    if len(others) == 1:
        return f"key {keyed} but explanation ends on {others[0]}"
    return None


def has(node: Node, tag: str) -> bool:
    return any(isinstance(c, Node) and (c.tag == tag or has(c, tag)) for c in node.children)


# ── Page → questions ──────────────────────────────────────────────────────────

QUESTION_START = re.compile(r"^\s*Câu\s*(\d+)\s*[.:]\s*", re.I)
CHOICE = re.compile(r"^\s*([A-D])\s*[.)]\s*(.*)$", re.S)
STATEMENT = re.compile(r"^\s*([a-d])\s*\)\s*(.*)$", re.S)
KEY = re.compile(r"Đáp án(?: đúng)?(?: là)?\s*:?\s*([A-D])\b", re.I)
TF_KEY = re.compile(r"^\s*([a-d])\s*\)\s*(Đúng|Sai)\b", re.I)


def blocks(page: str) -> list[Node]:
    """Top-level <p>/<section>/<table> blocks of the article, ads removed."""
    start = page.find("Phần I.")
    if start < 0:
        start = page.find("Câu 1")
    end_marks = [page.find(mark, start) for mark in ("Xem thêm các bài", "Xem thêm câu hỏi trắc nghiệm", "Xem thêm bài tập")]
    end = min([e for e in end_marks if e > 0], default=len(page))
    body = page[start:end]
    body = re.sub(r"<script.*?</script>", "", body, flags=re.S)
    body = re.sub(r"<iframe.*?</iframe>", "", body, flags=re.S)
    root = parse("<div>" + body + "</div>")
    out: list[Node] = []

    def walk(node: Node) -> None:
        for child in node.children:
            if not isinstance(child, Node):
                continue
            cls = child.attrs.get("class", "")
            if "ads" in cls:
                continue
            if child.tag in ("p", "section", "table", "h2", "h3", "h4", "ul", "ol"):
                out.append(child)
            else:
                walk(child)

    walk(root)
    return out


def parse_page(page: str, url: str) -> list[dict]:
    questions: list[dict] = []
    level = None
    part = "MCQ"
    current: dict | None = None

    def flush() -> None:
        nonlocal current
        if current and current.get("ok", True):
            questions.append(current)
        current = None

    for block in blocks(page):
        text = clean(text_of(block))
        low = text.lower()
        if block.tag == "section":
            if current is None:
                continue
            answer_text = clean(text_of(block)).replace("Hiển thị đáp án", "").strip()
            current["explanation"] = answer_text
            if current["type"] == "MCQ":
                key = KEY.search(answer_text)
                if key:
                    for option in current["options"]:
                        option["correct"] = option["label"] == key.group(1).upper()
            else:
                for line in answer_text.split("\n"):
                    hit = TF_KEY.match(line)
                    if hit:
                        for option in current["options"]:
                            if option["label"] == hit.group(1).lower():
                                option["correct"] = hit.group(2).lower() == "đúng"
            if has(block, "img"):
                current["explanationHasImage"] = True
            flush()
            continue

        if re.match(r"^phần\s+ii\b", low):
            flush()
            part = "TRUE_FALSE"
            level = None
            continue
        if re.match(r"^phần\s+(iii|iv)\b", low):
            flush()
            part = "SKIP"
            continue
        if part == "SKIP":
            continue
        heading = re.match(r"^(?:[ivx]+\s*\.\s*)?(nhận biết|thông hiểu|vận dụng)\b", low)
        if heading and len(text) < 40:
            flush()
            level = LEVELS[heading.group(1)]
            continue

        start = QUESTION_START.match(text) or (part == "TRUE_FALSE" and re.match(r"^\s*Câu hỏi\s*\d*\s*[.:]\s*", text))
        if start:
            flush()
            current = {
                # True/false items restart at "Câu 1" on some pages: number them 101, 102, ... to stay unique.
                "number": (100 + sum(q["type"] == "TRUE_FALSE" for q in questions) + 1) if part == "TRUE_FALSE"
                else int(start.group(1)),
                "type": part,
                "level": level,
                "content": text[start.end():].strip(),
                "options": [],
                "source": url,
            }
            if has(block, "img") or block.tag == "table":
                current["ok"] = False
            continue
        if current is None:
            continue
        if has(block, "img") or block.tag == "table":
            current["ok"] = False
            continue
        choice = CHOICE.match(text) if current["type"] == "MCQ" else STATEMENT.match(text)
        if choice and (current["type"] == "MCQ" or True):
            label = choice.group(1)
            body = choice.group(2).strip()
            # "A. x; B. y" on one line
            if current["type"] == "MCQ" and re.search(r"\s[B-D]\s*\.\s", body):
                parts = re.split(r"\s(?=[B-D]\s*\.\s)", text)
                for chunk in parts:
                    hit = CHOICE.match(chunk)
                    if hit:
                        current["options"].append({"label": hit.group(1), "content": strip_end(hit.group(2)), "correct": False})
                continue
            current["options"].append({"label": label if current["type"] == "MCQ" else label.lower(),
                                       "content": strip_end(body), "correct": False})
        elif not current["options"]:
            current["content"] += "\n" + text
    flush()

    good = []
    for q in questions:
        q.pop("ok", None)
        if q["type"] == "MCQ":
            if len(q["options"]) < 2 or len(q["options"]) > 4 or sum(o["correct"] for o in q["options"]) != 1:
                continue
            flag = key_mismatch(q)
            if flag:
                q["flag"] = flag
        elif len(q["options"]) < 2 or "explanation" not in q:
            continue
        else:
            # True/false items mix levels; the page gives none.
            q["level"] = q["level"] or "Understand"
        good.append(q)
    return good


def strip_end(text: str) -> str:
    return re.sub(r"\s+", " ", text).strip().rstrip(";").strip()


# ── Lessons ───────────────────────────────────────────────────────────────────

def lesson_pages() -> dict[int, str]:
    page = fetch(INDEX)
    out: dict[int, str] = {}
    for href, title in re.findall(r'<a[^>]+href="([^"]+)"[^>]*>(.*?)</a>', page, re.S):
        title = html.unescape(re.sub("<[^>]+>", "", title)).strip()
        hit = re.match(r"Trắc nghiệm Bài (\d+):", title)
        if hit and "toan-9-kn/trac-nghiem-bai-" in href:
            out.setdefault(int(hit.group(1)), BASE + href.rsplit("/", 1)[-1])
    return out


def curriculum_lessons() -> list[dict]:
    data = json.loads(CURRICULUM.read_text(encoding="utf-8"))
    out = []
    for ci, chapter in enumerate(data["chapters"], start=1):
        for li, lesson in enumerate(chapter["lessons"], start=1):
            hit = re.match(r"Bài (\d+)\s*:", lesson["name"])
            if not hit:
                continue
            code = f"kntt.toan.9.ch{ci:02d}.b{li:02d}"
            knowledge = [
                {"code": f"{code}.k{(k.get('index') or ki):02d}", "name": k["name"], "level": k.get("cognitiveLevel")}
                for ki, k in enumerate(lesson.get("knowledge", []), start=1)
            ]
            out.append({"code": code, "number": int(hit.group(1)), "name": lesson["name"], "chapter": chapter["name"],
                        "knowledge": knowledge})
    return out


def summary_pages() -> dict[int, str]:
    """Book chapter number → "Trắc nghiệm tổng hợp Toán 9 Chương N" page."""
    page = fetch(INDEX)
    out: dict[int, str] = {}
    for href, title in re.findall(r'<a[^>]+href="([^"]+)"[^>]*>(.*?)</a>', page, re.S):
        title = html.unescape(re.sub("<[^>]+>", "", title)).strip()
        hit = re.match(r"Trắc nghiệm tổng hợp Toán 9 Chương (\d+)", title)
        if hit and "toan-9-kn/" in href:
            out.setdefault(int(hit.group(1)), BASE + href.rsplit("/", 1)[-1])
    return out


def collect_summaries() -> None:
    """Chapter review pages feed the "Luyện tập chung" / "Bài tập cuối chương" lessons of that chapter."""
    data = json.loads(CURRICULUM.read_text(encoding="utf-8"))
    pages = summary_pages()
    for ci, chapter in enumerate(data["chapters"], start=1):
        hit = re.match(r"Chương (\d+)\s*:", chapter["name"])
        if not hit or int(hit.group(1)) not in pages:
            continue
        url = pages[int(hit.group(1))]
        knowledge = []
        for li, lesson in enumerate(chapter["lessons"], start=1):
            if re.match(r"Bài \d+\s*:", lesson["name"]):
                continue
            for ki, k in enumerate(lesson.get("knowledge", []), start=1):
                knowledge.append({"code": f"kntt.toan.9.ch{ci:02d}.b{li:02d}.k{(k.get('index') or ki):02d}",
                                  "name": f"{lesson['name']}: {k['name']}", "level": k.get("cognitiveLevel")})
        code = f"kntt.toan.9.ch{ci:02d}.review"
        questions = parse_page(fetch(url), url)
        (RAW / f"{code}.json").write_text(json.dumps(
            {"code": code, "name": f"Trắc nghiệm tổng hợp {chapter['name']}", "chapter": chapter["name"], "url": url,
             "knowledge": knowledge, "questions": questions}, ensure_ascii=False, indent=1), encoding="utf-8")
        print(f"{code}: {len(questions)} questions, {len(knowledge)} YCCĐ in practice lessons")


DECISIONS = HERE / "decisions.json"
OUTPUT = HERE / "data" / "kntt-toan-9.json"


def build() -> None:
    """raw/*.json + decisions.json → data/kntt-toan-9.json (the file the C# seeder reads)."""
    decisions = json.loads(DECISIONS.read_text(encoding="utf-8"))
    sources = []
    errors: list[str] = []
    per_node: dict[str, int] = {}
    for path in sorted(RAW.glob("*.json")):
        raw = json.loads(path.read_text(encoding="utf-8"))
        code = raw["code"]
        decision = decisions.get(code)
        if decision is None:
            errors.append(f"{code}: no decision")
            continue
        chapter_code = code.rsplit(".", 1)[0] if code.endswith(".review") else code.rsplit(".", 1)[0]
        node_of: dict[int, str] = {}
        for node, numbers in decision["map"].items():
            full = f"{code}.{node}" if not code.endswith(".review") else f"{chapter_code}.{node}"
            if not code.endswith(".review"):
                full = f"{code}.{node}"
            for n in numbers:
                if n in node_of:
                    errors.append(f"{code} q{n}: mapped twice")
                node_of[n] = full
        known = {k["code"] for k in raw["knowledge"]}
        for full in set(node_of.values()):
            if full not in known:
                errors.append(f"{code}: unknown knowledge {full}")
        skip = set(decision.get("skip", []))
        questions = []
        for q in raw["questions"]:
            n = q["number"]
            if n in skip:
                continue
            if n not in node_of:
                errors.append(f"{code} q{n}: not mapped")
                continue
            content = q["content"]
            options = [dict(o) for o in q["options"]]
            for target, (old, new) in decision.get("text", {}).items():
                number, _, part = target.partition(".")
                if int(number) != n:
                    continue
                if part:
                    option = next(o for o in options if o["label"] == part[-1])
                    if old not in option["content"]:
                        errors.append(f"{code} q{n}: text fix not found in {part}")
                    option["content"] = option["content"].replace(old, new)
                else:
                    if old not in content:
                        errors.append(f"{code} q{n}: text fix not found")
                    content = content.replace(old, new)
            if str(n) in decision.get("key", {}):
                letter = decision["key"][str(n)]
                for o in options:
                    o["correct"] = o["label"] == letter
            if str(n) in decision.get("tf", {}):
                for o in options:
                    o["correct"] = o["label"] in decision["tf"][str(n)]
            level_fix = decision.get("level", {}).get(str(n))
            if level_fix and level_fix not in ("Recognize", "Understand", "Apply", "ApplyHigh"):
                errors.append(f"{code} q{n}: unknown level {level_fix}")
            if q["type"] == "MCQ" and sum(o["correct"] for o in options) != 1:
                errors.append(f"{code} q{n}: MCQ must have one key")
            for text in [content] + [o["content"] for o in options]:
                if text.count("$") % 2:
                    errors.append(f"{code} q{n}: unbalanced $ in {text[:40]!r}")
            per_node[node_of[n]] = per_node.get(node_of[n], 0) + 1
            questions.append({
                "key": f"{code}.q{n}",
                "knowledgeCode": node_of[n],
                # VietJack pages only have Nhận biết / Thông hiểu / Vận dụng: "level" raises reviewed ones to ApplyHigh.
                "level": decision.get("level", {}).get(str(n), q["level"]),
                "type": q["type"],
                "content": content,
                "options": [{"label": o["label"], "content": o["content"], "isCorrect": o["correct"]} for o in options],
                "corrected": str(n) in decision.get("key", {}) or str(n) in decision.get("tf", {}),
            })
        title = ("Trắc nghiệm " + raw["name"]) if not code.endswith(".review") else raw["name"]
        sources.append({"code": code, "title": title, "chapter": raw["chapter"], "url": raw["url"], "questions": questions})

    if errors:
        print("\n".join(errors))
        raise SystemExit(1)
    OUTPUT.parent.mkdir(exist_ok=True)
    OUTPUT.write_text(json.dumps({"series": "kntt", "subject": "toan", "grade": 9, "sources": sources},
                                 ensure_ascii=False, indent=1), encoding="utf-8")
    total = sum(len(s["questions"]) for s in sources)
    print(f"{OUTPUT.name}: {len(sources)} sources, {total} questions, {len(per_node)} knowledge nodes")
    # Coverage of every knowledge node of the seeded lessons (regular + practice).
    data = json.loads(CURRICULUM.read_text(encoding="utf-8"))
    for ci, chapter in enumerate(data["chapters"], start=1):
        for li, lesson in enumerate(chapter["lessons"], start=1):
            for ki, k in enumerate(lesson.get("knowledge", []), start=1):
                full = f"kntt.toan.9.ch{ci:02d}.b{li:02d}.k{(k.get('index') or ki):02d}"
                count = per_node.get(full, 0)
                if count < 3:
                    print(f"  {count} câu  {full}  {lesson['name'][:40]} | {k['name'][:70]}")


CARDS = HERE / "cards.json"
CARDS_OUTPUT = HERE / "data" / "kntt-toan-9-cards.json"
LIMITS = {"term": 300, "definition": 600, "match": 200, "blank": 100, "example": 600, "hint": 300}


def build_cards() -> None:
    """cards.json (hand-written from the theory pages) → data/kntt-toan-9-cards.json, with the seeder's limits checked."""
    source = json.loads(CARDS.read_text(encoding="utf-8"))
    known = {}
    data = json.loads(CURRICULUM.read_text(encoding="utf-8"))
    for ci, chapter in enumerate(data["chapters"], start=1):
        for li, lesson in enumerate(chapter["lessons"], start=1):
            for ki, k in enumerate(lesson.get("knowledge", []), start=1):
                known[f"ch{ci:02d}.b{li:02d}.k{(k.get('index') or ki):02d}"] = (lesson["name"], k["name"])
    errors, cards, per_node = [], [], {}
    for lesson_code, lesson in source["lessons"].items():
        rights = set()
        for index, card in enumerate(lesson["cards"], start=1):
            node = f"{lesson_code}.{card['k']}"
            where = f"{node} #{index} {card['term'][:30]!r}"
            if node not in known:
                errors.append(f"{where}: unknown knowledge node")
            for field, limit in LIMITS.items():
                if len(card.get(field) or "") > limit:
                    errors.append(f"{where}: {field} longer than {limit}")
            definition, blank = card["definition"], card.get("blank") or ""
            if blank and (blank.lower() not in definition.lower() or len(blank) >= len(definition)):
                errors.append(f"{where}: blank {blank!r} is not part of the definition")
            if "$" in definition + card.get("match", ""):
                errors.append(f"{where}: no LaTeX in cards (plain-text screens)")
            right = (card.get("match") or definition).strip().lower()
            if right in rights:
                errors.append(f"{where}: matching text repeated in the lesson")
            rights.add(right)
            per_node[node] = per_node.get(node, 0) + 1
            cards.append({
                "key": f"kntt.toan.9.{lesson_code}.card{index:02d}",
                "knowledgeCode": f"kntt.toan.9.{node}",
                "term": card["term"], "definition": definition, "matchText": card.get("match"),
                "blankKeyword": blank or None, "example": card.get("example"), "hint": card.get("hint"),
                "source": lesson["url"],
            })
    if errors:
        print("\n".join(errors))
        raise SystemExit(1)
    CARDS_OUTPUT.write_text(json.dumps({"series": "kntt", "subject": "toan", "grade": 9, "cards": cards},
                                       ensure_ascii=False, indent=1), encoding="utf-8")
    print(f"{CARDS_OUTPUT.name}: {len(cards)} cards on {len(per_node)} knowledge nodes")
    for node, (lesson, name) in known.items():
        if node.split(".k")[0] in source["lessons"] and node not in per_node:
            print(f"  no card: {node} {lesson[:30]} | {name[:70]}")


# ── Knowledge base for the AI service (RAG) ───────────────────────────────────

# Seed rubrics of AI_Services (same layout as data/seed_rubrics/10/phys); the API embeds new files at startup.
RUBRICS_OUT = HERE.parents[5] / "AI_Services" / "data" / "seed_rubrics" / "9" / "math" / "kntt_trac_nghiem"
LEVEL_VI = {"Recognize": "Nhận biết", "Understand": "Thông hiểu", "Apply": "Vận dụng", "ApplyHigh": "Vận dụng cao"}


def _lesson_title(name: str) -> str:
    """'Luyện tập chung: Nhận biết …' → the knowledge text only (raw knowledge names carry the lesson as prefix)."""
    return name.split(": ", 1)[1] if ": " in name and len(name.split(": ", 1)[0]) < 40 else name


def rubrics(out_dir: Path) -> None:
    """data/kntt-toan-9.json (reviewed questions) + raw explanations → AI seed rubrics, one file per source page.

    Every question becomes a "mcq" knowledge document (true/false items keep their four statements as options a–d):
    problem, options, reviewed answer, VietJack solution, level, chapter / lesson and the "yêu cầu cần đạt" it tests.
    A question whose key was corrected keeps no VietJack solution: it explains the wrong answer.
    """
    data = json.loads(OUTPUT.read_text(encoding="utf-8"))
    out_dir.mkdir(parents=True, exist_ok=True)
    total = 0
    for source in data["sources"]:
        raw = json.loads((RAW / f"{source['code']}.json").read_text(encoding="utf-8"))
        by_number = {q["number"]: q for q in raw["questions"]}
        knowledge = {k["code"]: _lesson_title(k["name"]) for k in raw["knowledge"]}
        lesson = raw["name"].replace("Trắc nghiệm tổng hợp ", "")
        if source["code"].endswith(".review"):
            lesson = f"Ôn tập {raw['chapter'].split(':')[0]}"
        items = []
        for q in source["questions"]:
            number = int(q["key"].rsplit(".q", 1)[1])
            original = by_number[number]
            requirement = knowledge.get(q["knowledgeCode"]) or lesson
            options = {o["label"]: o["content"] for o in q["options"]}
            if q["type"] == "TRUE_FALSE":
                answer = "; ".join(f"{o['label']}) {'Đúng' if o['isCorrect'] else 'Sai'}" for o in q["options"])
                correct = None
            else:
                right = next(o for o in q["options"] if o["isCorrect"])
                answer = f"Đáp án {right['label']}: {right['content']}"
                correct = right["label"]
            solution = "" if q.get("corrected") else (original.get("explanation") or "").strip()
            # "Đáp án đúng là: B" heads every VietJack solution; the explanation is what follows.
            explanation = re.sub(r"^Đáp án(?: đúng)?(?: là)?\s*:[^\n]*\n?", "", solution).strip() or None
            items.append({
                "$schema_version": "1.1.0",
                "id": f"TOAN_9_KNTT_TN_{source['code'].split('.', 3)[3].upper().replace('.', '_')}_Q{number:03d}",
                "metadata": {
                    "subject": "Toán",
                    "grade": 9,
                    "topic": source["chapter"],
                    "sub_topic": lesson,
                    "difficulty_level": LEVEL_VI[q["level"]],
                    "question_type": "mcq",
                    "source_type": "TN",
                    "source_url": source["url"],
                    "source_provider": "VietJack",
                },
                "search_context": {
                    "keywords": [requirement, lesson.split(": ", 1)[-1]],
                    "embedding_text": f"Môn: Toán 9. {lesson}. {requirement}",
                },
                "raw_data": {"raw_problem": q["content"], "options": options, "official_solution": solution},
                "distilled_rubric": {
                    "core_concept": requirement,
                    "final_answer": answer,
                    "correct_option": correct,
                    "explanation": explanation,
                    "common_pitfalls": [],
                },
            })
        target = out_dir / f"{source['code'].split('.', 3)[3].replace('.', '_')}.json"
        target.write_text(json.dumps(items, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
        total += len(items)
    print(f"{out_dir}: {len(data['sources'])} files, {total} documents")


def main() -> None:
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser()
    parser.add_argument("command", choices=["raw", "summary", "build", "cards", "rubrics"])
    parser.add_argument("--only", default=None)
    parser.add_argument("--out", default=None, help="rubrics: output folder (default: AI_Services seed rubrics)")
    args = parser.parse_args()
    if args.command == "rubrics":
        rubrics(Path(args.out) if args.out else RUBRICS_OUT)
        return

    RAW.mkdir(exist_ok=True)
    if args.command == "summary":
        collect_summaries()
        return
    if args.command == "build":
        build()
        return
    if args.command == "cards":
        build_cards()
        return
    pages = lesson_pages()
    for lesson in curriculum_lessons():
        if args.only and not lesson["code"].startswith(args.only):
            continue
        url = pages.get(lesson["number"])
        if not url:
            print(f"{lesson['code']}: no VietJack page for Bài {lesson['number']}")
            continue
        questions = parse_page(fetch(url), url)
        (RAW / f"{lesson['code']}.json").write_text(
            json.dumps({**lesson, "url": url, "questions": questions}, ensure_ascii=False, indent=1), encoding="utf-8")
        mcq = sum(q["type"] == "MCQ" for q in questions)
        print(f"{lesson['code']} Bài {lesson['number']}: {mcq} MCQ, {len(questions) - mcq} TF, "
              f"{len(lesson['knowledge'])} YCCĐ")


if __name__ == "__main__":
    main()
