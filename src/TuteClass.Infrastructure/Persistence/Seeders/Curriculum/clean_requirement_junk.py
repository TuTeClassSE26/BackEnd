"""Remove scraped junk from curriculum knowledge rows without moving any knowledge code.

A knowledge code is "<lesson>.kNN" where NN is the row's position. Deleting a row would
shift every later code and break questions tagged with them, so each kept row is pinned
with an explicit "index" before junk is dropped. The seeder uses "index" when present.

Junk is what tag_requirement_levels.classify_item leaves as None: competency blurbs,
lesson-plan headers, site boilerplate. A real outcome hidden behind a header
("Năng lực đặc thù: Trình bày được …") is rescued instead of dropped. A lesson left with
nothing gets one row made from its own title.

Run after tag_requirement_levels.py:  python clean_requirement_junk.py [--dry-run]
"""

from __future__ import annotations

import json
import re
import sys
from pathlib import Path

from tag_requirement_levels import (
    OPENERS,
    _clean,
    _strip_marker,
    classify_item,
    classify_requirement,
    is_non_outcome,
    requirement_text,
)

ROOT = Path(__file__).resolve().parent / "data"

GENERIC_COMPETENCY = (
    "giao tiếp", "hợp tác", "tự chủ", "tự học", "phẩm chất", "chăm chỉ", "trung thực",
    "trách nhiệm", "nhân ái", "yêu nước", "ngôn ngữ", "thẩm mĩ", "thẩm mỹ", "tin học",
)
HEADER_MARKERS = ("năng lực", "nhận thức", "tìm hiểu", "vận dụng kiến thức", "mức độ", "về kiến thức", "kiến thức:")
GENERIC_OUTCOMES = (
    "giải quyết được vấn đề", "vận dụng kiến thức, kĩ năng đã học", "vận dụng kiến thức, kỹ năng đã học",
    "thu thập thông tin liên quan đến bài học", "diễn giải câu trả lời được đưa ra", "vận dụng kiến thức đã học",
)
OPENER_PHRASES = sorted({phrase for _, phrases in OPENERS for phrase in phrases}, key=len, reverse=True)


def rescue(text: str) -> str | None:
    """Return the outcome inside a competency/header line, or None when it is only a blurb."""
    value = _strip_marker(text)
    lower = value.lower()
    if not lower.startswith(HEADER_MARKERS) and not lower.startswith(("+", "-")):
        return None
    positions = [(lower.find(phrase), phrase) for phrase in OPENER_PHRASES if lower.find(phrase) > 0]
    if positions:
        start = min(positions)[0]
    elif lower.startswith("năng lực ") and ":" not in lower[:60]:
        start = len("năng lực ")
    else:
        return None
    header = lower[:start]
    if any(word in header for word in GENERIC_COMPETENCY):
        return None
    outcome = value[start:].strip(" :;,.-+")
    head, colon, tail = outcome.partition(":")
    if colon and len(head) < 60 and classify_requirement(tail.strip()) is not None:
        outcome = tail.strip(" :;,.-+")  # "Vận dụng kiến thức, kĩ năng địa lí: Sưu tầm …"
    if outcome.lower().rstrip(" .") in GENERIC_OUTCOMES:
        return None
    if len(outcome) < 20 or classify_requirement(outcome) is None or is_non_outcome(outcome):
        return None
    return outcome[0].upper() + outcome[1:]


LESSON_PREFIX = re.compile(
    r"^\s*(giáo án\s+.*?(?=(bài|chương|tiết)\s*\d))?(tập\s*\d+\s*[–\-]\s*)?((bài|chương|phần|tiết|unit)\s*[\dIVXLC]+[a-zA-Z]?\s*[:\.\-–]\s*)?",
    re.IGNORECASE,
)
# English textbook section lessons that carry no requirement text of their own.
ENGLISH_SECTION_TITLES = {
    "stop and check": "Apply", "review": "Apply", "review and practice": "Apply", "culture": "Apply", "science": "Apply", "the real world": "Apply", "project": "Apply",
    "unit opener": "Recognize", "preview": "Recognize", "word skills": "Understand",
}


def _section(title: str) -> str:
    """"Unit 3 E Word skills" -> "word skills"; "Unit 4 Review" -> "review"."""
    return re.sub(r"^unit\s*\d+\s*(?:[a-z]\s+)?", "", title.lower()).strip()


def title_outcome(lesson_name: str) -> str | None:
    """A usable knowledge name from a lesson title, or None for headers like "Lesson 4"."""
    title = LESSON_PREFIX.sub("", lesson_name).strip(" :.-–")
    title = re.sub(r"\s*\(?trang\s+\d+(\s*[,\-–]\s*\d+)*\)?$", "", title, flags=re.IGNORECASE).strip()
    if _section(title) in ENGLISH_SECTION_TITLES:
        return title
    if len(title) < 2 or (len(title) >= 4 and is_non_outcome(title)):
        return None
    return title


def clean_lesson(lesson: dict, subject: str | None, stats: dict) -> None:
    items = lesson.get("knowledge") or []
    if not items:
        return
    kept = []
    for position, item in enumerate(items, start=1):
        item.setdefault("index", position)
        if item.get("cognitiveLevel") is not None:
            kept.append(item)
            continue
        outcome = rescue(requirement_text(item))
        if outcome is not None:
            item["name"] = outcome
            item.pop("requirement", None)
            item["cognitiveLevel"] = classify_item(outcome, lesson.get("name"), subject)
            kept.append(item)
            stats["rescued"] += 1
        else:
            stats["removed"] += 1
    if not kept:
        title = title_outcome(lesson.get("name") or "")
        if title is not None:
            kept.append({
                "name": title,
                "cognitiveLevel": ENGLISH_SECTION_TITLES.get(_section(title))
                or classify_item(title, lesson.get("name"), subject)
                or "Understand",
                "index": items[0]["index"],
            })
            stats["from_title"] += 1
        else:
            stats["empty_lessons"] += 1
    if all(item["index"] == position for position, item in enumerate(kept, start=1)):
        for item in kept:
            item.pop("index", None)
    lesson["knowledge"] = [_ordered(item) for item in kept]


def _ordered(item: dict) -> dict:
    keys = ("name", "requirement", "cognitiveLevel", "index")
    return {key: item[key] for key in keys if key in item} | {k: v for k, v in item.items() if k not in keys}


def main() -> None:
    dry_run = "--dry-run" in sys.argv
    stats = {"removed": 0, "rescued": 0, "from_title": 0, "empty_lessons": 0}
    for path in sorted(ROOT.rglob("*.json")):
        data = json.loads(path.read_text(encoding="utf-8"))
        for chapter in data.get("chapters", []):
            for lesson in chapter.get("lessons", []):
                clean_lesson(lesson, data.get("subjectSlug"), stats)
        if not dry_run:
            path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(("[dry-run] " if dry_run else "") + " ".join(f"{key}={value}" for key, value in stats.items()))


if __name__ == "__main__":
    main()
