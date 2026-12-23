"""Plain text of a VietJack "Lý thuyết" page (headings, paragraphs, math as $LaTeX$), pictures marked [HÌNH]."""
import re
import sys

from pathlib import Path

sys.path.insert(0, str(Path(__file__).resolve().parent))
import collect_vietjack_quiz as c  # noqa: E402


def theory_text(url: str) -> str:
    page = re.sub(r"<script.*?</script>", "", c.fetch(url), flags=re.S)
    start = page.find("<h1")
    end = min([e for e in (page.find("Xem thêm", start), page.find("Bài tập ", page.find("</h1>", start) + 3000)) if e > 0]
              or [len(page)])
    end = page.find("Xem thêm", start) if page.find("Xem thêm", start) > 0 else len(page)
    root = c.parse("<div>" + page[start:end] + "</div>")
    lines: list[str] = []

    def walk(node):
        for child in node.children:
            if not isinstance(child, c.Node):
                continue
            if "ads" in child.attrs.get("class", "") or child.tag in ("iframe", "ins", "style"):
                continue
            if child.tag in ("p", "h2", "h3", "h4", "li", "table"):
                text = c.clean(c.text_of(child))
                if c.has(child, "img"):
                    text = (text + " [HÌNH]").strip()
                if text:
                    lines.append(text)
            else:
                walk(child)

    walk(root)
    return "\n".join(lines)


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8")
    print(theory_text(c.BASE + sys.argv[1]))


def condensed(url: str) -> list[str]:
    """Definitions, rules, notes: everything between the first numbered heading and the end, minus worked examples."""
    lines = theory_text(url).split("\n")
    begin = next((i for i, line in enumerate(lines) if re.match(r"^1\.\s", line)), 0)
    out, in_example = [], False
    for line in lines[begin:]:
        if re.match(r"^(Bài tập|Học tốt|Trắc nghiệm)\b", line) and out:
            break
        if re.match(r"^\d+\.\s", line) or re.match(r"^[a-z]\)\s*[A-ZĐÂÊÔƠƯ]", line) and not in_example:
            in_example = False
            out.append(line)
            continue
        if re.match(r"^(Ví dụ|Hướng dẫn giải|Lời giải|Giải)\b", line):
            in_example = True
            continue
        if re.match(r"^(Chú ý|Lưu ý|Nhận xét|Định lí|Quy tắc|Tính chất|Khái niệm|Định nghĩa|Hệ quả|Cách)", line):
            in_example = False
        if not in_example and line != "[HÌNH]":
            out.append(line)
    return out
