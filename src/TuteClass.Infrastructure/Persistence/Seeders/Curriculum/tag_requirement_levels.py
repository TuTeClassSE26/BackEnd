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


# Second pass. Many lines are written without "được" ("Giải hệ…", "Luyện tập…")
# or as a topic ("Đặc điểm dân cư…"). Scraped boilerplate stays None.

NON_OUTCOME_STARTS = (
    "năng lực", "mức độ", "yêu cầu cần đạt", "mục tiêu", "phẩm chất", "phát triển",
    "giao tiếp và hợp tác", "giao tiếp:", "tự chủ", "tự học", "góp phần", "có cơ hội",
    "hình thành và phát triển", "hình thành năng lực", "tích hợp", "về mức", "về năng",
    "về kiến thức", "về kĩ năng", "về kỹ năng", "về phẩm chất", "về thái độ", "kiến thức:",
    "kĩ năng:", "kỹ năng:", "thái độ:", "học về", "được học về", "trong bài học", "thông qua",
    "sau bài học", "sau khi học", "giúp hs", "giúp học sinh", "bài học giúp", "hs sẽ",
    "a. ", "b. ", "c. ", "1. ", "2. ", "3. ", "ham học", "trung thực", "trách nhiệm", "chăm chỉ",
    "nhân ái", "yêu nước", "yêu thích", "có ý thức", "có trách nhiệm", "có thái độ",
    "tư duy và lập luận", "mô hình hoá toán học:", "mô hình hóa toán học:", "giải quyết vấn đề và sáng tạo",
    "giải quyết vấn đề toán học:", "sử dụng công cụ", "nhận thức khoa học", "tìm hiểu tự nhiên",
    "tìm hiểu địa lí:", "nhận thức và tư duy", "vận dụng kiến thức, kĩ năng đã học:",
    "tạo- trộn", "bộ giáo án", "hỗ trợ zalo", "tổng đài", "công ty", "số giấy", "hình thức thanh toán",
    "loạt bài", "giáo án", "liên hệ bản quyền", "chính sách bảo mật", "điều khoản", "tải xuống",
    "xem thêm", "unit ", "lesson ", "tập 1", "tập 2", "tuần ", "tiết ", "chủ đề ", "chủ điểm",
    "lưu ý", "chuẩn bị", "phương pháp", "thiết bị", "học liệu", "hoạt động khởi động",
)

NON_OUTCOME_EXACT = {
    "value", "stop and check", "preview", "the real world", "optional video", "review", "unit opener",
    "kiến thức ngữ văn", "phẩm chất", "năng lực", "tự đánh giá",
}

# English skill sections are real lesson outcomes even though they are one word.
ENGLISH_SECTIONS = (
    (RECOGNIZE, ("vocabulary", "pronunciation", "the sound", "phonics", "words")),
    (UNDERSTAND, ("grammar", "language focus", "reading", "listening", "comprehension")),
    (APPLY, ("writing", "speaking", "communication", "project", "everyday english", "culture", "clil")),
)

BARE_OPENERS: tuple[tuple[str, tuple[str, ...]], ...] = (
    (APPLY, (
        "giải ", "tính ", "tìm ", "luyện tập", "luyện ", "rèn luyện", "rèn kĩ", "rèn kỹ", "thực hiện",
        "vẽ ", "lập ", "viết ", "viết:", "chứng minh", "biến đổi", "rút gọn", "đo ", "sử dụng",
        "ứng dụng", "tiến hành", "thiết lập", "thiết kế", "xây dựng", "tạo ", "tạo được", "kết nối",
        "lựa chọn", "chọn được", "đặt được", "đặt câu", "đặt tính", "đếm", "thành lập", "tính toán",
        "thực hành", "làm ", "hoàn thành", "soạn", "lập trình", "nói ", "nói:", "nói và nghe",
        "nghe và nói", "nghe – viết", "nghe - viết", "nghe-viết", "trao đổi", "thảo luận",
        "trình bày bài", "kể chuyện", "đóng vai", "sắp xếp", "điền", "ghép", "dự đoán", "đề xuất",
        "biểu diễn", "biểu thị", "ước lượng", "quy đồng", "phân tích", "chuyển đổi", "kiểm tra",
        "xử lí", "xử lý", "cài đặt", "chỉnh sửa", "định dạng", "nhập", "lưu ", "chèn", "khai báo",
        "điều khiển", "lắp", "pha ", "điều chế", "cân bằng", "quan sát", "thí nghiệm", "dựa vào",
        "căn cứ", "từ ", "bài tập", "ôn luyện", "ứng xử", "bày tỏ", "tham gia", "vận dụng",
        "áp dụng", "thể hiện", "liên hệ", "đánh giá", "rút ra", "tóm tắt", "hệ thống",
        "cộng ", "trừ ", "nhân ", "chia ", "sắp ", "nhẩm", "ghi chép", "đưa được", "điều chỉnh",
        "tạo lập", "kết hợp", "đối thoại", "đăng ký", "đăng kí", "gửi ", "phát biểu ý kiến", "nêu ý kiến", "trình bày ý kiến",
    )),
    (UNDERSTAND, (
        "hiểu", "trình bày", "mô tả", "giải thích", "so sánh", "phân biệt", "phân loại", "nhận xét",
        "khái quát", "thấy được", "lấy được", "lấy ví dụ", "nêu ví dụ", "mở rộng", "tìm hiểu",
        "đọc hiểu", "đọc và hiểu", "đọc – hiểu", "đọc - hiểu", "trả lời", "nắm vững", "cảm nhận",
        "lí giải", "lý giải", "chỉ ra", "xác định", "giới thiệu", "minh hoạ", "minh họa",
        "diễn đạt", "diễn giải", "suy luận", "rút ra", "đọc: ", "đọc ", "chia sẻ", "hình thành",
    )),
    (RECOGNIZE, (
        "nhận dạng", "nhận ra", "nhận biết", "kể tên", "kể ", "nêu", "biết", "nhớ", "nắm",
        "ngắt nghỉ", "làm quen", "học được", "gọi đúng", "gọi tên", "liệt kê", "phát âm",
        "ghi nhớ", "tái hiện", "nhắc lại", "củng cố", "ôn tập",
    )),
)

TOPIC_STARTS: tuple[tuple[str, tuple[str, ...]], ...] = (
    (APPLY, ("bài toán", "các bài toán", "ứng dụng", "bài tập", "luyện tập", "thực hành", "phương trình",
             "hệ phương trình", "bất phương trình", "phép tính", "phép cộng", "phép trừ", "phép nhân",
             "phép chia", "cách tính", "cách giải", "cách vẽ", "cách viết", "cách làm", "cách lập")),
    (UNDERSTAND, ("đặc điểm", "vai trò", "ý nghĩa", "nguyên nhân", "quá trình", "mối quan hệ",
                  "quan hệ", "sự ", "ảnh hưởng", "tác động", "hoạt động", "chính sách", "nội dung",
                  "giá trị", "diễn biến", "kết quả", "hệ quả", "cơ chế", "nguyên lí", "nguyên lý",
                  "tình hình", "thành tựu", "bối cảnh", "hoàn cảnh", "biện pháp", "giải pháp",
                  "nghệ thuật", "chủ đề", "thông điệp", "bài học", "tác dụng", "sự khác nhau",
                  "điểm giống", "những nét", "nét đặc sắc", "tri thức", "kiến thức về", "biến đổi",
                  "xu hướng", "chức năng", "thế mạnh", "hạn chế")),
    (RECOGNIZE, ("khái niệm", "định nghĩa", "kí hiệu", "ký hiệu", "công thức", "tên gọi", "cấu trúc",
                 "cấu tạo", "tính chất", "một số", "các ", "những ", "định lí", "định lý", "quy tắc",
                 "dấu hiệu", "thành phần", "vị trí", "danh từ", "động từ", "tính từ", "từ ", "câu ",
                 "vần", "âm ", "chữ", "số ", "hình ", "đơn vị", "bảng", "thể loại", "tác giả",
                 "tác phẩm", "văn bản", "đoạn trích", "truyện", "bài thơ", "khối", "đường", "góc")),
)


AFFECTIVE_STARTS = (
    "bồi dưỡng", "giáo dục", "rèn tính", "rèn luyện tính", "biết ơn", "biết yêu", "yêu quý",
    "trân trọng", "kính trọng", "tự hào", "có tinh thần", "tôn trọng", "quý trọng", "nhận thức đúng",
    "hiểu và có ý thức", "hiểu và biết ơn", "thêm yêu", "khơi gợi", "khơi dậy", "hứng thú",
    "chính sách hủy", "chính sách đổi", "chính sách thanh toán", "sau khi kết thúc", "hs cần",
    "học sinh cần", "nội dung ôn tập", "nội dung:", "tổ chức thực hiện", "sản phẩm:",
    "ý thức", "bảng tra cứu", "(", "...", "…", "yêu ", "các nhóm", "nhóm hs", "gv ", "giáo viên",
    "tiếp nhận nhiệm vụ", "chủ động", "tích cực", "bước 1", "bước 2", "bước 3", "bước 4", "hình ảnh", "tranh ảnh",
)


def _strip_marker(raw: str) -> str:
    """Drop bullets and lesson-plan prefixes: "− ", "● ", "a) Mục tiêu: HS ", "YCCĐ 2. "."""
    value = re.sub(r"^[\s\-–−‒●•○◦▪■□*+·>­]+", "", raw.strip())
    value = re.sub(r"^[a-dA-D][\)\.]\s+", "", value)
    value = re.sub(r"^(mục tiêu|nội dung|yêu cầu)\s*:\s*", "", value, flags=re.IGNORECASE)
    value = re.sub(r"^yccđ\s*\d*\s*[\.:]?\s*", "", value, flags=re.IGNORECASE)
    value = re.sub(r"^(hs|học sinh)\s+", "", value, flags=re.IGNORECASE)
    return value.strip()


def _english_section(value: str) -> str | None:
    """"Unit 1 B Grammar", "Writing", "Language focus 1a" → level of that skill section."""
    section = re.sub(r"^(unit|lesson)\s*\d+\s*(lesson\s*\d+\s*)?[a-z]?\s*[:\.\-–]?\s*", "", value)
    for candidate, names in ENGLISH_SECTIONS:
        if section.startswith(names):
            return candidate
    return None


def is_non_outcome(text: str | None) -> bool:
    """Scraped headers, competency blurbs and site boilerplate: not a yêu cầu cần đạt."""
    raw = (text or "").strip()
    if len(raw) < 4:
        return True
    value = _clean(raw).strip(" .:;‒–-­­")
    if not value or value in NON_OUTCOME_EXACT:
        return True
    if any(token in value for token in ("http", "vietjack", "zalo", "webcontent/", "tailieugiaovien", "@")):
        return True
    if _english_section(value) is not None:
        return False
    if value.startswith(NON_OUTCOME_STARTS) or value.startswith(AFFECTIVE_STARTS):
        return True
    if value in {"kiến thức", "kĩ năng", "kỹ năng", "thái độ", "năng lực chung", "năng lực đặc thù"}:
        return True
    if re.match(r"^(bài|chương|phần|mục|tuần|tiết)\s*[\divxlc]+\s*[:\.\-–]", value):
        return True
    if raw.rstrip().endswith(":") and len(value.split()) <= 8:
        return True
    return False


REVIEW_SKILL_WORDS = (
    "kĩ năng", "kỹ năng", "rèn luyện", "luyện tập", "giải", "tính", "thực hiện", "áp dụng", "vận dụng",
    "bài tập", "đo ", "ước lượng", "đếm", "viết số", "so sánh", "cộng", "trừ", "nhân", "chia",
)
REVIEW_LESSONS = ("bài tập", "luyện tập", "ôn tập", "kiểm tra", "em làm được", "em ôn lại", "em vui học")


def _review_level(value: str, lesson: str) -> str:
    """"Ôn tập/Củng cố …" practises skills (Apply) unless it only recalls knowledge."""
    if any(word in value for word in REVIEW_SKILL_WORDS) or any(word in lesson for word in REVIEW_LESSONS):
        return APPLY
    return RECOGNIZE


MATH_REVIEW_LESSONS = ("bài tập cuối chương", "ôn tập chương", "ôn tập cuối năm", "bài tập ôn tập cuối năm", "ôn tập cuối")


def _math_apply_high(value: str, lesson: str) -> bool:
    """Toán: Vận dụng cao = solve with a whole chapter / year, or non-routine problems (CT 2018 "phức hợp, không quen
    thuộc"). A single lesson applied to a standard real-life model stays Vận dụng; "(đơn giản…)" never goes up."""
    if "đơn giản" in value:
        return False
    if "phức hợp" in value or "không quen thuộc" in value:
        return True
    if "tổng hợp, liên kết" in value or "nội dung tổng hợp" in value:
        return True
    if "kiến thức đã học" in value and any(w in value for w in ("trong năm", "cả năm", "ở chương", "trong chương"))             and any(w in value for w in ("giải quyết", "để giải", "giải các")):
        return True
    review = any(word in lesson for word in MATH_REVIEW_LESSONS)
    return review and value.startswith("vận dụng") and "giải quyết" in value and ("thực tiễn" in value or "thực tế" in value)


def classify_item(text: str | None, lesson_name: str | None = None, subject: str | None = None) -> str | None:
    """Opener rules first; then bare verbs, topic nouns and lesson context for real outcomes."""
    level = _classify_item(text, lesson_name, subject)
    # A "+ …" line is one skill listed under a review lesson, not the synthesis itself.
    single_skill = (text or "").lstrip().startswith("+")
    if subject == "toan" and level in (APPLY, UNDERSTAND) and not single_skill             and _math_apply_high(_clean(text or ""), _clean(lesson_name or "")):
        return APPLY_HIGH
    return level


def _classify_item(text: str | None, lesson_name: str | None = None, subject: str | None = None) -> str | None:
    level = classify_requirement(text)
    if level == RECOGNIZE and _clean(text or "").startswith(("ôn tập", "củng cố")):
        return _review_level(_clean(text or ""), _clean(lesson_name or ""))
    if level is not None:
        return level
    text = _strip_marker(text or "")
    if lesson_name and _clean(text).strip(" .") == _clean(lesson_name).strip(" ."):
        # The lesson's only node repeats its title: classify the title's topic.
        text = re.sub(r"^\s*(bài|chương|phần|tiết)\s*[\dIVXLC]+[a-zA-Z]?\s*[:\.\-–]\s*", "", text, flags=re.IGNORECASE) or text
    if is_non_outcome(text):
        return None
    level = classify_requirement(text)
    if level is not None:
        return level
    value = _clean(text).strip(" .:;‒–-­­")
    lesson = _clean(lesson_name or "")

    english = _english_section(value)
    if english is not None:
        return english
    if any(phrase in value for phrase in HIGH_PHRASES):
        return APPLY_HIGH
    practice = any(word in lesson for word in ("luyện tập", "bài tập", "ôn tập", "thực hành", "trải nghiệm", "dự án", "kiểm tra", "em làm được"))
    # Longest opener wins, so "giải thích" beats "giải " and "đọc hiểu" beats "đọc ".
    matches = [(len(phrase), candidate) for candidate, phrases in BARE_OPENERS for phrase in phrases if value.startswith(phrase)]
    if matches:
        candidate = max(matches)[1]
        if candidate == RECOGNIZE and value.startswith(("ôn tập", "củng cố")):
            return _review_level(value, lesson)
        return candidate
    if practice:
        return APPLY
    title_only = value == lesson.strip(" .:;") or lesson.startswith(("hướng dẫn tự học", "đọc", "text "))
    if title_only or (subject in ("ngu-van", "tieng-anh") and len(value.split()) <= 8 and not value.startswith(TOPIC_STARTS[2][1])):
        return UNDERSTAND
    for candidate, phrases in TOPIC_STARTS:
        if value.startswith(phrases):
            return candidate
    for candidate, phrases in BARE_OPENERS:
        if any(f" {phrase.strip()} " in f" {value} " for phrase in phrases if len(phrase.strip()) > 3):
            return candidate
    return RECOGNIZE if len(value.split()) <= 12 else UNDERSTAND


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


# (text, lesson name, subject) -> level for the second pass.
ITEM_CHECKS = {
    # Vận dụng cao (Toán): whole chapter / year, or "phức hợp, không quen thuộc"; one lesson + standard model stays Apply.
    ("Hệ thống các kiến thức đã học trong chương và cung cấp một số bài tập có nội dung tổng hợp, liên kết các kiến thức, kĩ năng đã học trong chương.", "Bài tập cuối chương 1", "toan"): APPLY_HIGH,
    ("Vận dụng được các kiến thức đã học trong năm học để giải quyết một số vấn đề thực tiễn.", "Bài tập ôn tập cuối năm", "toan"): APPLY_HIGH,
    ("Vận dụng phương trình bậc hai một ẩn và định lí Viète giải quyết một số vấn đề thực tiễn.", "Bài tập cuối chương 6", "toan"): APPLY_HIGH,
    ("Giải quyết được một số vấn đề thực tiễn (phức hợp, không quen thuộc) gắn với tỉ số lượng giác.", "Bài 12", "toan"): APPLY_HIGH,
    ("Giải quyết một số vấn đề thực tiễn gắn với hàm số y = ax 2 (a ≠ 0).", "Bài 18: Hàm số y = ax 2 (a ≠ 0)", "toan"): APPLY,
    ("Giải quyết được một số vấn đề thực tiễn (đơn giản, quen thuộc) gắn với tỉ số lượng giác.", "Bài tập cuối chương 4", "toan"): APPLY,
    ("Vận dụng các tính chất của góc nội tiếp để làm các bài toán hình học đơn giản.", "Bài tập cuối chương 9", "toan"): APPLY,
    ("+ Vận dụng các phép tính lũy thừa với số mũ tự nhiên của số hữu tỉ trong tính toán và giải quyết một số vấn đề thực tiễn.", "Bài tập cuối chương 1", "toan"): APPLY,
    ("Giải hệ hai phương trình bậc nhất hai ẩn bằng phương pháp thế và phương pháp cộng đại số.", "Bài 2: Giải hệ hai phương trình bậc nhất hai ẩn", "toan"): APPLY,
    ("Luyện tập giải các phương trình quy về phương trình bậc nhất một ẩn.", "Luyện tập chung", "toan"): APPLY,
    ("Tìm nghiệm của hệ hai phương trình bậc nhất hai ẩn bằng MTCT.", "Bài 2", "toan"): APPLY,
    ("Cộng nhẩm, trừ nhẩm trong một số trường hợp đơn giản.", "Cộng nhẩm, trừ nhẩm", "toan"): APPLY,
    ("Hình chóp tứ giác đều.", "Bài tập cuối chương 4", "toan"): APPLY,
    ("Giải thích một số hệ thức giữa cạnh và góc trong tam giác vuông.", "Bài 12", "toan"): UNDERSTAND,
    ("Đặc điểm dân cư Ô-xtrây-li-a.", "Bài 20", "dia-ly"): UNDERSTAND,
    ("Tự tình (II)", "Tự tình (II)", "ngu-van"): UNDERSTAND,
    ("Unit 1 B Grammar", "Unit 1 B Grammar", "tieng-anh"): UNDERSTAND,
    ("Unit 5 A Vocabulary", "Unit 5 A Vocabulary", "tieng-anh"): RECOGNIZE,
    ("Unit 6 H Writing", "Unit 6 H Writing", "tieng-anh"): APPLY,
    ("Kể tên một số bãi biển, cảng biển của vùng duyên hải miền Trung.", "Bài 9", "dia-ly"): RECOGNIZE,
    ("Khái niệm chất đồng đẳng và dãy đồng đẳng.", "Bài 13", "hoa-hoc"): RECOGNIZE,
    ("Bài 66: Hình thoi", "Bài 66: Hình thoi", "toan"): RECOGNIZE,
    ("Ôn tập kĩ năng giải phương trình và bất phương trình bậc nhất một ẩn.", "Bài tập cuối chương 2", "toan"): APPLY,
    ("Ôn tập kiến thức chương 6", "Bài tập cuối chương 6", "toan"): APPLY,
    ("Củng cố kiến thức về thơ trữ tình.", "Thực hành đọc: Thời gian", "ngu-van"): RECOGNIZE,
    ("− Giao tiếp và hợp tác: Sử dụng ngôn ngữ khoa học.", "Bài 20", "hoa-hoc"): None,
    ("Năng lực tự chủ và tự học: Biết chủ động, tích cực.", "Bài 1", "ngu-van"): None,
    ("Bồi dưỡng tình yêu thương với người thân trong gia đình.", "Đọc", "ngu-van"): None,
    ("Hỗ trợ zalo: VietJack Official", "Bài 1", "ngu-van"): None,
    ("Unit 5 Lesson 1", "Unit 5 Lesson 1", "tieng-anh"): None,
    ("1. Mức độ yêu cầu cần đạt", "Bài 1", "ngu-van"): None,
}


def main() -> None:
    failed = [f"{text} -> {classify_requirement(text)!r}, expected {expected!r}"
              for text, expected in CHECKS.items()
              if classify_requirement(text) != expected]
    failed += [f"{text} [{lesson}] -> {classify_item(text, lesson, subject)!r}, expected {expected!r}"
               for (text, lesson, subject), expected in ITEM_CHECKS.items()
               if classify_item(text, lesson, subject) != expected]
    if failed:
        raise SystemExit("Classifier checks failed:\n" + "\n".join(failed))

    counts = {RECOGNIZE: 0, UNDERSTAND: 0, APPLY: 0, APPLY_HIGH: 0, None: 0}
    for path in ROOT.rglob("*.json"):
        data = json.loads(path.read_text(encoding="utf-8"))
        for chapter in data.get("chapters", []):
            for lesson in chapter.get("lessons", []):
                for item in lesson.get("knowledge", []):
                    level = classify_item(requirement_text(item), lesson.get("name"), data.get("subjectSlug"))
                    if level is None and item.get("cognitiveLevel") is not None:
                        # Kept by clean_requirement_junk.py (rescued outcome or lesson-title row).
                        level = item["cognitiveLevel"]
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
