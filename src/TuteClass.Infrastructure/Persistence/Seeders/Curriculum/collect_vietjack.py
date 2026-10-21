"""Build curriculum JSON from public Vietjack lesson-plan outlines.

Only the table of contents and the knowledge bullets under "1. Kiến thức"
(or the equivalent heading) are kept. Teaching steps are not stored.
"""

from __future__ import annotations

import argparse
import hashlib
import html
import json
import re
import threading
import time
import urllib.error
import urllib.parse
import urllib.request
from concurrent.futures import ThreadPoolExecutor, as_completed
from pathlib import Path

from generate_catalog import OFFERINGS, ROOT, program_label

HERE = Path(__file__).resolve().parent
MANIFEST = HERE / "vietjack_slices.txt"
CACHE = Path.home() / "AppData" / "Local" / "Temp" / "tuteclass-vietjack"
BASE = "https://vietjack.com"

SERIES_FROM_SLUG = {
    "ket-noi": "kntt",
    "canh-dieu": "cd",
    "chan-troi": "ctst",
}
SERIES_FILE_SUFFIX = {"kntt": "kntt", "cd": "cd", "ctst": "ctst"}
SUBJECT_FROM_SLUG = {
    "toan": "toan",
    "ngu-van": "ngu-van",
    "tieng-viet": "ngu-van",
    "tieng-anh": "tieng-anh",
    "tin-hoc": "tin-hoc",
    "vat-li": "vat-ly",
    "vat-ly": "vat-ly",
    "hoa-hoc": "hoa-hoc",
    "sinh-hoc": "sinh-hoc",
    "lich-su": "lich-su",
    "dia-li": "dia-ly",
    "dia-ly": "dia-ly",
    "khoa-hoc-tu-nhien": "khtn",
    "lich-su-va-dia-li": "lsdl",
    "lich-su-dia-li": "lsdl",
}
BOOK_RE = re.compile(
    r"giao-an-((?:khoa-hoc-tu-nhien|lich-su-va-dia-li|lich-su-dia-li|tieng-viet|"
    r"tieng-anh|ngu-van|tin-hoc|vat-li|vat-ly|hoa-hoc|sinh-hoc|lich-su|dia-li|dia-ly|toan))"
    r"(?:-lop)?-(\d{1,2})-(ket-noi|canh-dieu|chan-troi)\.jsp"
)
CHAPTER_TEXT = re.compile(
    r"^(Chương|Chủ đề|Chủ điểm|Tuần|Phần|Hoạt động thực hành|Bài tập ôn tập)\b",
    re.IGNORECASE,
)
STOP_TEXT = re.compile(
    r"^(2[\.\)]|3[\.\)]|II[\.\s]|Năng lực chung|2\.\s*Năng lực|2\.\s*Về năng lực|"
    r"Về năng lực|Về kĩ năng|2\.\s*Kĩ năng|2\.\s*Năng lực chung|Phẩm chất)",
    re.IGNORECASE,
)
START_TEXT = re.compile(
    r"^(1[\.\)]\s*)?(Kiến thức|Về kiến thức|Năng lực đặc thù)\b",
    re.IGNORECASE,
)
TAG_RE = re.compile(r"<[^>]+>")
LINK_RE = re.compile(r'href="([^"]+)"[^>]*>([\s\S]*?)</a>', re.IGNORECASE)
P_RE = re.compile(r"<p\b[^>]*>([\s\S]*?)</p>", re.IGNORECASE)

PHYSICS = ("vật lí", "vật lý", "lực", "chuyển động", "năng lượng", "nhiệt", "điện", "quang", "ánh sáng", "âm thanh", "từ ")
CHEMISTRY = ("hóa", "hoá", "chất", "phản ứng", "axit", "bazơ", "muối", "kim loại", "nguyên tử", "phân tử", "dung dịch")
BIOLOGY = ("sinh", "tế bào", "di truyền", "thực vật", "động vật", "cơ thể", "sinh vật", "hệ sinh thái")
HISTORY = ("lịch sử", "khởi nghĩa", "chiến tranh", "cách mạng", "triều", "vua", "thế kỉ", "thế kỷ")
GEOGRAPHY = ("địa lí", "địa lý", "bản đồ", "khí hậu", "dân cư", "địa hình", "kinh tế")

_fetch_lock = threading.Lock()
_last_fetch = 0.0


def clean_text(value: str) -> str:
    value = TAG_RE.sub(" ", value)
    value = html.unescape(value)
    value = value.replace("\xa0", " ")
    return re.sub(r"\s+", " ", value).strip()


def fetch(url: str) -> str | None:
    global _last_fetch
    parts = urllib.parse.urlsplit(url)
    url = urllib.parse.urlunsplit((
        parts.scheme,
        parts.netloc,
        urllib.parse.quote(parts.path, safe="/%"),
        parts.query,
        "",
    ))
    CACHE.mkdir(parents=True, exist_ok=True)
    path = CACHE / (hashlib.sha1(url.encode("utf-8")).hexdigest() + ".html")
    if path.exists():
        cached = path.read_text(encoding="utf-8", errors="ignore")
        if cached == "404":
            return None
        if len(cached) > 800:
            return cached
    for attempt in range(3):
        with _fetch_lock:
            wait = 0.2 - (time.time() - _last_fetch)
            if wait > 0:
                time.sleep(wait)
            _last_fetch = time.time()
        request = urllib.request.Request(url, headers={"User-Agent": "Mozilla/5.0 TuteClassCurriculum/1.0"})
        try:
            with urllib.request.urlopen(request, timeout=40) as response:
                raw = response.read()
            text = raw.decode("utf-8", errors="ignore")
            path.write_text(text, encoding="utf-8")
            return text
        except urllib.error.HTTPError as error:
            if error.code == 404:
                path.write_text("404", encoding="utf-8")
                return None
            time.sleep(1.2 * (attempt + 1))
        except (urllib.error.URLError, TimeoutError, UnicodeError, OSError):
            time.sleep(1.2 * (attempt + 1))
    return None


def absolute(href: str) -> str:
    if href.startswith("http"):
        return href.split("#")[0]
    href = href.split("#")[0]
    if href.startswith("../"):
        return BASE + "/" + href[3:]
    if href.startswith("/"):
        return BASE + href
    return BASE + "/" + href


def series_of_href(href: str) -> str | None:
    lower = href.lower().split("?")[0]
    if lower.endswith("-kntt.jsp"):
        return "kntt"
    if lower.endswith("-cd.jsp"):
        return "cd"
    if lower.endswith("-ctst.jsp"):
        return "ctst"
    return None


def book_folder(url: str) -> str:
    name = url.rsplit("/", 1)[-1]
    name = re.sub(r"-(ket-noi|canh-dieu|chan-troi)\.jsp$", "", name, flags=re.IGNORECASE)
    return name + "/"


def parse_knowledge(page: str) -> list[str]:
    paragraphs = [clean_text(part) for part in P_RE.findall(page)]
    paragraphs = [part for part in paragraphs if part]
    start = next((index for index, part in enumerate(paragraphs) if START_TEXT.match(part)), None)
    if start is None:
        start = next(
            (
                index
                for index, part in enumerate(paragraphs)
                if re.fullmatch(r"I\.\s*(MỤC TIÊU|YÊU CẦU CẦN ĐẠT)", part, flags=re.IGNORECASE)
            ),
            None,
        )
    if start is None:
        return []
    bullets: list[str] = []
    for part in paragraphs[start + 1 :]:
        if STOP_TEXT.match(part) or part.startswith("II.") or part.startswith("II "):
            break
        if START_TEXT.match(part) or re.fullmatch(r"I\.\s*(MỤC TIÊU|YÊU CẦU CẦN ĐẠT)", part, flags=re.IGNORECASE):
            continue
        part = re.sub(r"^[–\-•·*]+\s*", "", part).strip()
        lowered = part.lower()
        if "học xong bài" in lowered or "sau khi học xong" in lowered or "hs đạt các yêu cầu" in lowered:
            continue
        if lowered.startswith("hình thành năng lực") or lowered.startswith("rèn luyện ph"):
            continue
        if len(part) < 8 or "quảng cáo" in lowered:
            continue
        if part and part not in bullets:
            bullets.append(part)
        if len(bullets) >= 12:
            break
    return bullets


UNIT_TEXT = re.compile(r"^Unit\s+\d+\s*:", re.IGNORECASE)
BAI_TEXT = re.compile(r"^Bài\s+\d+\s*:", re.IGNORECASE)


def detect_folder(page: str, series: str) -> str | None:
    suffix = {"kntt": "-kntt.jsp", "cd": "-cd.jsp", "ctst": "-ctst.jsp"}[series]
    counts: dict[str, int] = {}
    for href, _inner in LINK_RE.findall(page):
        lower = href.lower().split("?")[0]
        if "/giao-an/" in href or not lower.endswith(suffix):
            continue
        match = re.search(r"(giao-an-[a-z0-9-]+)/", href)
        if match:
            folder = match.group(1) + "/"
            counts[folder] = counts.get(folder, 0) + 1
    if not counts:
        return None
    return max(counts, key=counts.get)


def parse_book(page: str, series: str, folder: str | None = None) -> list[dict]:
    folder = detect_folder(page, series) or folder
    if not folder:
        return []
    records: list[tuple[str, str]] = []
    seen: set[str] = set()
    for href, inner in LINK_RE.findall(page):
        if folder not in href:
            continue
        detected = series_of_href(href)
        if detected not in {None, series}:
            continue
        if "hoc-ki" in href or href.endswith("index.jsp"):
            continue
        text = clean_text(inner)
        if not text or text.lower() in {"trang trước", "trang sau", "xem thử", "xem thử."}:
            continue
        if re.search(r"đề thi|powerpoint|giáo án điện tử|bài giảng", text, flags=re.IGNORECASE):
            continue
        if href in seen:
            continue
        seen.add(href)
        records.append((href, text))
    has_structural = any(CHAPTER_TEXT.match(text) or "/chuong-" in href for href, text in records)
    chapters: list[dict] = []
    current: dict | None = None
    started = False
    pending: list[dict] = []
    for href, text in records:
        is_chapter = "/chuong-" in href or bool(CHAPTER_TEXT.match(text) or UNIT_TEXT.match(text))
        if not has_structural and BAI_TEXT.match(text):
            is_chapter = True
        if is_chapter:
            current = {"name": re.sub(r"\s+", " ", text), "lessons": [], "url": absolute(href)}
            chapters.append(current)
            started = True
            continue
        if "Giáo án" in text and "Bài" not in text:
            continue
        lesson = {"name": text, "url": absolute(href), "knowledge": []}
        if not started:
            pending.append(lesson)
            continue
        current["lessons"].append(lesson)
    if not chapters and pending:
        lesson_like = sum(1 for lesson in pending if re.match(r"^(Bài|Luyện tập|Tiết)\b", lesson["name"]))
        if lesson_like >= 3 and lesson_like * 2 >= len(pending):
            chapters.append({"name": "Nội dung", "lessons": pending})
    for chapter in chapters:
        if not chapter["lessons"]:
            chapter["lessons"].append({"name": chapter["name"], "url": chapter.get("url", ""), "knowledge": []})
    return [chapter for chapter in chapters if chapter["lessons"]]


def knowledge_items(bullets: list[str], lesson_name: str) -> list[dict]:
    if not bullets:
        bullets = [f"Ôn tập và vận dụng nội dung: {lesson_name}."]
    items = []
    for bullet in bullets:
        name = bullet if len(bullet) <= 255 else bullet[:252].rstrip() + "…"
        item = {"name": name}
        if len(bullet) > 255:
            item["requirement"] = bullet[:2000]
        items.append(item)
    return items


def discover_books() -> list[dict]:
    pages = [f"{BASE}/giao-an/giao-an-lop-{grade}.jsp" for grade in range(1, 13)]
    pages += [
        f"{BASE}/giao-an/giao-an-lop-{grade}-{series}.jsp"
        for grade in range(1, 13)
        for series in ("ket-noi", "canh-dieu", "chan-troi")
    ]
    found: dict[tuple, dict] = {}
    for url in pages:
        page = fetch(url)
        if not page:
            continue
        for href, _inner in LINK_RE.findall(page):
            match = BOOK_RE.search(href)
            if not match:
                continue
            raw_subject, grade_text, raw_series = match.groups()
            subject = SUBJECT_FROM_SLUG[raw_subject]
            grade = int(grade_text)
            series = SERIES_FROM_SLUG[raw_series]
            if subject in {"khtn", "lsdl"}:
                key = (series, subject, grade)
            elif subject not in OFFERINGS or grade not in OFFERINGS[subject]:
                continue
            else:
                key = (series, subject, grade)
            found[key] = {
                "series": series,
                "subject": subject,
                "grade": grade,
                "url": absolute(href),
            }
    return list(found.values())


def assign_strand(chapter: dict, kind: str) -> str | None:
    text = " ".join([chapter["name"], *(lesson["name"] for lesson in chapter["lessons"])]).lower()
    if kind == "khtn":
        scores = {
            "vat-ly": sum(word in text for word in PHYSICS),
            "hoa-hoc": sum(word in text for word in CHEMISTRY),
            "sinh-hoc": sum(word in text for word in BIOLOGY),
        }
    else:
        scores = {
            "lich-su": sum(word in text for word in HISTORY),
            "dia-ly": sum(word in text for word in GEOGRAPHY),
        }
    subject, score = max(scores.items(), key=lambda item: item[1])
    return subject if score > 0 else None


def fill_knowledge(chapters: list[dict]) -> tuple[int, int]:
    lessons = [lesson for chapter in chapters for lesson in chapter["lessons"] if lesson["url"]]

    def load(lesson: dict) -> int:
        try:
            page = fetch(lesson["url"]) if lesson.get("url") else None
            bullets = parse_knowledge(page) if page else []
        except Exception:
            bullets = []
        lesson["knowledge"] = knowledge_items(bullets, lesson["name"])
        return 1 if bullets else 0

    filled = 0
    with ThreadPoolExecutor(max_workers=4) as pool:
        futures = [pool.submit(load, lesson) for lesson in lessons]
        for future in as_completed(futures):
            filled += future.result()
    for chapter in chapters:
        for lesson in chapter["lessons"]:
            lesson.pop("url", None)
            if "knowledge" not in lesson:
                lesson["knowledge"] = knowledge_items([], lesson["name"])
    return filled, len(lessons)


def write_slice(series: str, subject: str, grade: int, chapters: list[dict]) -> None:
    payload = {
        "seriesCode": series,
        "subjectSlug": subject,
        "grade": grade,
        "programLabel": program_label(subject, grade),
        "chapters": chapters,
    }
    path = ROOT / series / subject / f"{grade}.json"
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(payload, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    relative = f"{series}/{subject}/{grade}.json"
    existing = set()
    if MANIFEST.exists():
        existing = {line.strip() for line in MANIFEST.read_text(encoding="utf-8").splitlines() if line.strip()}
    existing.add(relative)
    MANIFEST.write_text("\n".join(sorted(existing)) + "\n", encoding="utf-8")


def chapters_for_subject(chapters: list[dict], subject: str) -> list[dict]:
    copied = []
    for chapter in chapters:
        if chapter.get("subject") not in {None, subject}:
            continue
        copied.append({
            "name": chapter["name"],
            "lessons": [
                {"name": lesson["name"], "knowledge": lesson["knowledge"]}
                for lesson in chapter["lessons"]
            ],
        })
    return copied


def fallback_book(series: str, subject: str, grade: int) -> dict | None:
    series_slugs = {
        "kntt": ["ket-noi-tri-thuc", "ket-noi"],
        "cd": ["canh-dieu"],
        "ctst": ["chan-troi-sang-tao", "chan-troi"],
    }[series]
    names = {
        "vat-ly": ["vat-li"],
        "dia-ly": ["dia-li", "dia-ly"],
        "lich-su": ["lich-su"],
        "ngu-van": ["tieng-viet", "ngu-van"] if grade <= 5 else ["ngu-van"],
        "khtn": ["khoa-hoc-tu-nhien"],
        "lsdl": ["lich-su-va-dia-li", "lich-su-dia-li"],
    }.get(subject, [subject])
    for name in names:
        for series_slug in series_slugs:
            for url in (
                f"{BASE}/giao-an/giao-an-{name}-{grade}-{series_slug}.jsp",
                f"{BASE}/giao-an/giao-an-{name}-lop-{grade}-{series_slug}.jsp",
                f"{BASE}/giao-an-{name}-{grade}/giao-an-{name}-{grade}-{series_slug}.jsp",
                f"{BASE}/giao-an-{name}-lop-{grade}/giao-an-{name}-lop-{grade}-{series_slug}.jsp",
            ):
                page = fetch(url)
                if page and parse_book(page, series):
                    return {"series": series, "subject": subject, "grade": grade, "url": url}
    return None


def expected_books() -> list[tuple[str, str, int]]:
    rows = []
    for series in ("kntt", "cd", "ctst"):
        for subject, grades in OFFERINGS.items():
            for grade in grades:
                rows.append((series, subject, grade))
    return rows


def missing_books() -> list[dict]:
    manifest: set[str] = set()
    if MANIFEST.exists():
        manifest = {line.strip() for line in MANIFEST.read_text(encoding="utf-8").splitlines() if line.strip()}
    books = []
    for series, subject, grade in expected_books():
        relative = f"{series}/{subject}/{grade}.json"
        if relative in manifest:
            continue
        found = fallback_book(series, subject, grade)
        if found:
            books.append(found)
        else:
            print(f"still missing {relative}", flush=True)
    return books


def collect(only: str | None) -> None:
    if only == "missing":
        books = missing_books()
        direct = {(book["series"], book["subject"], book["grade"]) for book in books}
        print(f"books {len(books)}", flush=True)
        write_books(books, direct)
        return
    books = discover_books()
    if only:
        series, subject, grade_text = only.split(":")
        grade = int(grade_text)
        books = [book for book in books if book["series"] == series and book["subject"] == subject and book["grade"] == grade]
        if not books:
            fallback = fallback_book(series, subject, grade)
            books = [fallback] if fallback else []
    else:
        have = {(book["series"], book["subject"], book["grade"]) for book in books}
        for series, subject, grade in expected_books():
            if (series, subject, grade) in have:
                continue
            fallback = fallback_book(series, subject, grade)
            if fallback:
                books.append(fallback)
                have.add((series, subject, grade))
        for series in ("kntt", "cd", "ctst"):
            for grade in range(6, 10):
                if any((series, subject, grade) in have for subject in ("vat-ly", "hoa-hoc", "sinh-hoc")):
                    continue
                fallback = fallback_book(series, "khtn", grade)
                if fallback:
                    books.append(fallback)
            for grade in (4, 5):
                if any((series, subject, grade) in have for subject in ("lich-su", "dia-ly")):
                    continue
                fallback = fallback_book(series, "lsdl", grade)
                if fallback:
                    books.append(fallback)
    direct = {(book["series"], book["subject"], book["grade"]) for book in books if book["subject"] not in {"khtn", "lsdl"}}
    print(f"books {len(books)}", flush=True)
    write_books(books, direct)


def write_books(books: list[dict], direct: set[tuple]) -> None:
    for index, book in enumerate(books, start=1):
        page = fetch(book["url"])
        if not page:
            print(f"miss {book['url']}", flush=True)
            continue
        chapters = parse_book(page, book["series"], book_folder(book["url"]))
        if not chapters:
            print(f"empty {book['series']} {book['subject']} {book['grade']}", flush=True)
            continue
        filled, total = fill_knowledge(chapters)
        if book["subject"] == "khtn":
            grouped: dict[str, list] = {"vat-ly": [], "hoa-hoc": [], "sinh-hoc": []}
            for chapter in chapters:
                strand = assign_strand(chapter, "khtn")
                if strand:
                    grouped[strand].append(chapter)
            for subject, group in grouped.items():
                if not group or (book["series"], subject, book["grade"]) in direct:
                    continue
                write_slice(book["series"], subject, book["grade"], chapters_for_subject(group, subject))
        elif book["subject"] == "lsdl":
            grouped = {"lich-su": [], "dia-ly": []}
            for chapter in chapters:
                strand = assign_strand(chapter, "lsdl")
                if strand and (book["series"], strand, book["grade"]) not in direct:
                    grouped[strand].append(chapter)
            for subject, group in grouped.items():
                if group:
                    write_slice(book["series"], subject, book["grade"], chapters_for_subject(group, subject))
        else:
            write_slice(book["series"], book["subject"], book["grade"], chapters_for_subject(chapters, book["subject"]))
        print(
            f"[{index}/{len(books)}] {book['series']} {book['subject']} {book['grade']}: "
            f"{len(chapters)} chapters, {total} lessons, {filled} with outcomes",
            flush=True,
        )


def self_test() -> None:
    lesson = (HERE / "_sample_lesson.html").read_text(encoding="utf-8", errors="ignore")
    index = (HERE / "_sample_index.html").read_text(encoding="utf-8", errors="ignore")
    bullets = parse_knowledge(lesson)
    chapters = parse_book(index, "kntt", "giao-an-toan-9/")
    lessons = sum(len(chapter["lessons"]) for chapter in chapters)
    report = HERE / "_self_test.txt"
    report.write_text(
        f"bullets {len(bullets)}\n" + "\n".join(bullets) + f"\nchapters {len(chapters)} lessons {lessons}\n"
        + "\n".join(f"{chapter['name']} ({len(chapter['lessons'])})" for chapter in chapters),
        encoding="utf-8",
    )
    if len(bullets) < 3 or len(chapters) < 10:
        raise SystemExit(f"self-test failed: {len(bullets)} bullets, {len(chapters)} chapters")
    print(f"self-test ok: {len(bullets)} bullets, {len(chapters)} chapters, {lessons} lessons")


if __name__ == "__main__":
    parser = argparse.ArgumentParser()
    parser.add_argument("--self-test", action="store_true")
    parser.add_argument("--only", help="series:subject:grade, for example kntt:toan:9")
    parser.add_argument("--missing", action="store_true")
    args = parser.parse_args()
    if args.self_test:
        self_test()
    else:
        collect("missing" if args.missing else args.only)
