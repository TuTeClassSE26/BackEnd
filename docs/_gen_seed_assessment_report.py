import csv
import collections
from pathlib import Path
from statistics import mean

root = Path(__file__).resolve().parent
rows = list(csv.DictReader((root / "seed-assessment-detail-raw.csv").open(encoding="utf-8-sig")))

PERSONA = {
    "Minh Anh": ("Excellent", "Xuất sắc / lên dần"),
    "Bảo Khang": ("GoodWeakApply", "Giỏi nhưng yếu Apply (đặc biệt Ch2)"),
    "Thảo Vy": ("Improving", "Khá, tiến bộ theo thời gian"),
    "Hoàng Phúc": ("AverageWeakChapters", "Trung bình, lệch chương (yếu Ch1/Ch2)"),
    "Ngọc Lan": ("Weak", "Kém / LowAcademic"),
    "Quang Huy": ("FairAbsent", "Khá + vắng nhiều"),
    "Mai Chi": ("PartialOnly", "Chỉ làm ~2 đề đầu"),
    "Đức Anh": ("StrongCh3WeakCh1", "Giỏi căn (ch05), yếu Ch1"),
    "Phương Linh": ("StableFair", "Khá ổn định"),
    "Gia Hân": ("None", "Không attempt"),
}

by_stu: dict[str, list] = collections.OrderedDict()
for r in rows:
    by_stu.setdefault(r["student"], []).append(r)

exams_meta: dict[str, dict] = collections.OrderedDict()
for r in rows:
    if r["exam"] not in exams_meta:
        exams_meta[r["exam"]] = {
            "total": r["exam_total"],
            "submitted": r["submitted"],
            "questions": {},
        }
    exams_meta[r["exam"]]["questions"][int(r["q"])] = {
        "content": r["question"],
        "cognitive": r["cognitive"],
        "knowledge": r["knowledge"],
        "code": r["knowledge_code"],
        "q_max": r["q_max"],
    }

cog_order = ["Recognize", "Understand", "Apply"]
out: list[str] = []
out.append("# Báo cáo chi tiết seed đánh giá học sinh — Toán 9A")
out.append("")
out.append(
    "Nguồn: DB Docker sau seed `2026.11.05.3`. "
    "Đưa file này cho agent khác để chỉnh persona/seed sát thực tế hơn."
)
out.append("")
out.append("## 1. Ma trận persona (code seed)")
out.append("")
out.append("| Học sinh | Persona code | Ý đồ thiết kế |")
out.append("|---|---|---|")
for name, (code, desc) in PERSONA.items():
    out.append(f"| {name} | `{code}` | {desc} |")
out.append("")
out.append("## 2. Catalog đề (câu hỏi / mức tư duy / kiến thức)")
out.append("")
for exam, meta in exams_meta.items():
    out.append(f"### {exam}")
    out.append(f"- Tổng điểm đề (raw): **{meta['total']}**")
    out.append("")
    out.append("| # | Cognitive | Knowledge code | Knowledge name | Nội dung câu |")
    out.append("|---|---|---|---|---|")
    for qn, q in sorted(meta["questions"].items()):
        out.append(
            f"| {qn} | {q['cognitive']} | `{q['code']}` | {q['knowledge']} | {q['content']} |"
        )
    out.append("")

out.append("## 3. Chi tiết từng học sinh")
out.append("")

for student, items in by_stu.items():
    persona = PERSONA.get(student, ("?", "?"))
    out.append(f"### {student}")
    out.append(f"- Persona: `{persona[0]}` — {persona[1]}")
    exams: dict[str, dict] = collections.OrderedDict()
    for r in items:
        exams.setdefault(r["exam"], {"meta": r, "answers": []})["answers"].append(r)
    scores = [float(e["meta"]["score_on_10"]) for e in exams.values()]
    tb = round(mean(scores), 2) if scores else "—"
    mn = min(scores) if scores else "—"
    mx = max(scores) if scores else "—"
    out.append(f"- Số đề đã chấm: **{len(exams)}** · TB /10: **{tb}** · Min/Max: {mn}/{mx}")
    out.append("")

    cog = {c: {"ok": 0, "n": 0} for c in cog_order}
    for r in items:
        c = r["cognitive"] or "Recognize"
        cog.setdefault(c, {"ok": 0, "n": 0})
        cog[c]["n"] += 1
        if r["result"] == "OK":
            cog[c]["ok"] += 1
    out.append("| Mức tư duy (toàn bộ đề) | Đúng/Tổng | Tỷ lệ |")
    out.append("|---|---|---|")
    for c in cog_order:
        n = cog[c]["n"]
        ok = cog[c]["ok"]
        rate = f"{round(100 * ok / n)}%" if n else "—"
        out.append(f"| {c} | {ok}/{n} | {rate} |")
    out.append("")

    for exam, pack in exams.items():
        m = pack["meta"]
        ans = sorted(pack["answers"], key=lambda x: int(x["q"]))
        ok_n = sum(1 for a in ans if a["result"] == "OK")
        out.append(f"#### {exam}")
        out.append(
            f"- Nộp: `{m['submitted']}` · Raw `{m['raw_score']}/{m['exam_total']}` · "
            f"**{m['score_on_10']}/10** · Đúng {ok_n}/{len(ans)} câu"
        )
        ec: dict[str, dict] = collections.defaultdict(lambda: {"ok": 0, "n": 0})
        for a in ans:
            ec[a["cognitive"]]["n"] += 1
            if a["result"] == "OK":
                ec[a["cognitive"]]["ok"] += 1
        bits = [f"{c} {ec[c]['ok']}/{ec[c]['n']}" for c in cog_order if ec[c]["n"]]
        out.append("- Theo mức tư duy trong đề: " + "; ".join(bits))
        out.append("")
        out.append("| # | KQ | Cognitive | Điểm | Knowledge | Câu |")
        out.append("|---|---|---|---|---|---|")
        for a in ans:
            mark = "OK" if a["result"] == "OK" else "SAI"
            out.append(
                f"| {a['q']} | {mark} | {a['cognitive']} | {a['q_earned']}/{a['q_max']} | "
                f"`{a['knowledge_code']}` | {a['question']} |"
            )
        out.append("")

for name, (code, desc) in PERSONA.items():
    if name not in by_stu:
        out.append(f"### {name}")
        out.append(f"- Persona: `{code}` — {desc}")
        out.append("- **Không có attempt đã chấm**.")
        out.append("")

out.append("## 4. Bảng tổng hợp điểm /10 theo đề")
out.append("")
exam_names = list(exams_meta.keys())
shorts = [f"E{i + 1}" for i in range(len(exam_names))]
out.append("| Học sinh | " + " | ".join(shorts) + " | TB | #đề |")
out.append("|---|" + "|".join(["---"] * (len(shorts) + 2)) + "|")
for student in PERSONA:
    items = by_stu.get(student, [])
    score_map = {r["exam"]: r["score_on_10"] for r in items}
    vals = [score_map.get(e, "—") for e in exam_names]
    nums = [float(score_map[e]) for e in exam_names if e in score_map]
    tb = round(mean(nums), 1) if nums else "—"
    out.append(
        f"| {student} | " + " | ".join(str(v) for v in vals) + f" | {tb} | {len(nums)} |"
    )
out.append("")
out.append("### Chú thích cột E")
for i, name in enumerate(exam_names):
    out.append(f"- **E{i + 1}**: {name}")
out.append("")
out.append("## 5. Checklist chỉnh seed (cho agent)")
out.append("")
out.append("1. Khớp persona kỳ vọng với tỷ lệ Recognize / Understand / Apply và điểm theo `ch01`…`ch07`.")
out.append("2. Mai Chi: chỉ vài đề đầu; Gia Hân: 0 đề.")
out.append("3. Bảo Khang: Apply thấp hơn Recognize; yếu hơn ở Ch2.")
out.append("4. Đức Anh: ch05 cao, ch01 thấp.")
out.append("5. Tránh chuỗi full 10 không tự nhiên; phân bố điểm lớp nên có phân tán.")
out.append("6. CSV thô: `docs/seed-assessment-detail-raw.csv`.")
out.append("")

target = root / "SEED_ASSESSMENT_STUDENT_DETAIL.md"
target.write_text("\n".join(out), encoding="utf-8")
print(f"wrote {target} ({target.stat().st_size} bytes)")
print(f"students={len(by_stu)} exams={len(exam_names)} rows={len(rows)}")
