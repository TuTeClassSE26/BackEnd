"""Tag each curriculum requirement with a cognitive level.

The labels follow the four exam levels used by Bộ GDĐT and Vietjack matrices:
Nhận biết, Thông hiểu, Vận dụng, Vận dụng cao. The opening verb of a yêu cầu
cần đạt is the level the program itself wrote down. A later, harder verb does
not upgrade a sentence that starts with "Nhận biết được".
"""

from __future__ import annotations

import json
import re
from pathlib import Path

ROOT = Path(__file__).resolve().parent / "data"

RECOGNIZE = "Recognize"
UNDERSTAND = "Understand"
APPLY = "Apply"
APPLY_HIGH = "ApplyHigh"

HIGH_PHRASES = (
    "vận dụng cao",
    "vận dụng nâng cao",
    "vận dụng ở mức cao",
    "tình huống mới",
    "bài toán khó",
    "vấn đề phức tạp",
    "đánh giá được",
    "đề xuất được",
    "sáng tạo được",
    "không theo mẫu",
)

OPENERS: tuple[tuple[str, tuple[str, ...]], ...] = (
    (APPLY_HIGH, ("vận dụng cao", "vận dụng nâng cao")),
    (APPLY, (
        "thực hiện được", "tính được", "giải được", "giải quyết được", "vận dụng",
        "áp dụng", "vẽ được", "đo được", "sử dụng được", "biểu thị được",
        "biểu diễn được", "làm được", "chứng minh được", "tìm được", "viết được",
        "thực hành", "phân tích", "phát hiện", "liên hệ được", "thu thập",
        "sưu tầm", "khai thác", "hệ thống hoá", "hệ thống hóa", "thể hiện được",
        "chia sẻ được",
    )),
    (UNDERSTAND, (
        "hiểu được", "hiểu nghĩa", "hiểu nội dung", "hiểu điều", "mô tả được",
        "giải thích được", "phân biệt được", "so sánh được", "trình bày được",
        "tóm tắt", "diễn giải", "minh họa được", "minh hoạ được", "lí giải được",
        "lý giải được", "đọc hiểu", "nhận xét", "khẳng định được", "cảm nhận được",
        "giới thiệu được",
    )),
    (RECOGNIZE, (
        "nhận biết", "nhận diện", "nêu được", "kể được", "kể lại được", "liệt kê", "nhắc lại",
        "gọi tên", "phát biểu được", "đọc đúng", "đọc thành", "đọc trôi", "làm quen với",
    )),
)


def _clean(text: str) -> str:
    value = text.replace("\n", " ").strip().lower()
    value = value.replace("đươc", "được").replace("đuợc", "được")
    value = re.sub(r"^[\d\.\)\-\+\s]+", "", value)
    value = re.sub(r"^(hs|học sinh)\s+", "", value)
    return re.sub(r"\s+", " ", value).strip()


def _starts(text: str, phrase: str) -> bool:
    return text.startswith(phrase)


def classify_requirement(text: str | None) -> str | None:
    """Return Recognize, Understand, Apply, ApplyHigh, or None when the line is not an outcome."""
    raw = (text or "").strip()
    if len(raw) < 8:
        return None
    text = _clean(raw)
    if not text:
        return None
    if text.startswith((
        "năng lực", "mức độ", "yêu cầu cần đạt", "giao tiếp và hợp tác",
        "phát triển năng", "phát triển kĩ", "phát triển kỹ", "tự chủ và",
        "góp phần", "có ý thức", "a. năng lực", "b. năng lực",
    )) or "webcontent/" in text:
        return None
    if any(phrase in text for phrase in HIGH_PHRASES) and not text.startswith(("nhận biết", "nêu được")):
        return APPLY_HIGH
    opened = None
    for candidate, phrases in OPENERS:
        if any(_starts(text, phrase) for phrase in phrases):
            opened = candidate
            break
    if opened == RECOGNIZE:
        return RECOGNIZE
    if opened == UNDERSTAND and ("vận dụng được" in text or "vận dụng vào" in text):
        return APPLY
    if opened is not None:
        return opened
    if text.startswith("xác định được"):
        if any(word in text for word in ("số", "sai số", "tọa độ", "toạ độ", "nghiệm", "giá trị", "độ chính xác", "quy tròn")):
            return APPLY
        return RECOGNIZE
    if text.startswith("chỉ ra được"):
        if any(word in text for word in ("kết luận", "ý nghĩa", "nguyên nhân")):
            return UNDERSTAND
        return RECOGNIZE
    if text.startswith("đọc được"):
        if any(word in text for word in ("bản đồ", "biểu đồ", "số liệu", "lược đồ", "bảng")):
            return APPLY
        return RECOGNIZE
    if text.startswith(("giải quyết vấn", "bước đầu biết")):
        return APPLY if text.startswith("giải quyết") else RECOGNIZE
    if text.startswith(("biết sử dụng", "biết cách", "sử dụng")):
        return APPLY
    if text.startswith(("biết được", "biết các", "biết ", "nắm được", "nhớ")):
        return RECOGNIZE
    if text.startswith("ôn tập"):
        return APPLY if "vận dụng" in text else RECOGNIZE
    if text.startswith("củng cố"):
        return RECOGNIZE
    for candidate, phrases in OPENERS:
        if candidate == RECOGNIZE:
            continue
        if any(phrase in text for phrase in phrases):
            return candidate
    for _, phrases in OPENERS:
        if any(phrase in text for phrase in phrases):
            return RECOGNIZE
    return None


def requirement_text(item: dict) -> str:
    requirement = (item.get("requirement") or "").strip()
    return requirement or (item.get("name") or "").strip()


CHECKS = {
    "Nhận biết được khái niệm vectơ, vectơ bằng nhau, vectơ-không.": RECOGNIZE,
    "Biểu thị được một số đại lượng trong thực tiễn bằng vectơ.": APPLY,
    "Thực hiện được các phép toán trên vectơ: tổng và hiệu hai vectơ.": APPLY,
    "Nhận biết được toạ độ của vectơ đối với một hệ trục toạ độ.": RECOGNIZE,
    "Hiểu được khái niệm số gần đúng, sai số tuyệt đối.": UNDERSTAND,
    "Xác định được số gần đúng của một số với độ chính xác cho trước.": APPLY,
    "Xác định được tính đúng/sai của một mệnh đề toán học trong những trường hợp đơn giản.": RECOGNIZE,
    "Tính được số đặc trưng đo xu thế trung tâm cho mẫu số liệu không ghép nhóm.": APPLY,
    "Giải thích được ý nghĩa và vai trò của các số đặc trưng trong thực tiễn.": UNDERSTAND,
    "Chỉ ra được những kết luận nhờ ý nghĩa của số đặc trưng.": UNDERSTAND,
    "Phát hiện và lí giải được số liệu không chính xác.": APPLY,
    "Biết sử dụng máy tính cầm tay để tính toán với các số gần đúng.": APPLY,
    "Giải quyết được một số vấn đề thực tiễn gắn với phép toán trên tập hợp.": APPLY,
    "Vận dụng được kiến thức vào tình huống mới.": APPLY_HIGH,
    "Ôn tập và vận dụng nội dung: Bài tập cuối chương IV.": APPLY,
    "Năng lực địa lí:": None,
    "1. Mức độ/yêu cầu cần đạt": None,
    "Giao tiếp và hợp tác trong làm việc nhóm.": None,
    "Liên hệ được thực tế địa phương về các mùa trong năm.": APPLY,
    "Nhận xét và giải thích sự phân bố các vành đai động đất.": UNDERSTAND,
    "Đọc được bản đồ vành đai động đất, núi lửa.": APPLY,
    "Trình bày đươc đặc điểm chủ yếu của nước băng tuyết và nước ngầm.": UNDERSTAND,
    "Phân tích ảnh hưởng của toàn cầu hoá kinh tế đối với các nước.": APPLY,
    "Phát triển năng lực địa lí.": None,
    "Mô tả được cách giải tam giác và vận dụng được vào việc giải một số bài toán có nội dung thực tiễn.": APPLY,
}


def main() -> None:
    failed = [f"{text} -> {classify_requirement(text)!r}, expected {expected!r}"
              for text, expected in CHECKS.items()
              if classify_requirement(text) != expected]
    if failed:
        raise SystemExit("Classifier checks failed:\n" + "\n".join(failed))

    counts = {RECOGNIZE: 0, UNDERSTAND: 0, APPLY: 0, APPLY_HIGH: 0, None: 0}
    for path in ROOT.rglob("*.json"):
        data = json.loads(path.read_text(encoding="utf-8"))
        for chapter in data.get("chapters", []):
            for lesson in chapter.get("lessons", []):
                for item in lesson.get("knowledge", []):
                    level = classify_requirement(requirement_text(item))
                    item["cognitiveLevel"] = level
                    counts[level] += 1
        path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    print(
        "Recognize={Recognize} Understand={Understand} Apply={Apply} ApplyHigh={ApplyHigh} null={none}".format(
            none=counts[None], **{key: counts[key] for key in (RECOGNIZE, UNDERSTAND, APPLY, APPLY_HIGH)}
        )
    )


if __name__ == "__main__":
    main()
