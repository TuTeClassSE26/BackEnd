# Kho dữ liệu lộ trình – Toán 9 Kết nối tri thức

Dữ liệu thật của **kho chung** lộ trình: mọi giáo viên đều dùng, cộng với kho riêng của từng người (câu hỏi trong bài
tập đã giao + thẻ kiến thức tự tạo).

| File | Nội dung | Dùng cho |
|---|---|---|
| `data/kntt-toan-9.json` | 384 câu trắc nghiệm (MCQ + Đúng/Sai), 42 nguồn | quiz, checkpoint, bingo, nối (câu MCQ), kiểm tra đầu vào / tổng kết |
| `data/kntt-toan-9-cards.json` | 166 thẻ kiến thức đã duyệt | flashcard, trò nối, điền chỗ trống |

`LearningBankSeeder` (Order 67) nạp cả hai file, chạy cả khi seed lần đầu lẫn khi "targeted repair" lúc khởi động.

- Câu hỏi nằm ở bảng `LearningSharedQuestions` (+ `LearningSharedQuestionOptions`), không thuộc giáo viên hay lớp nào.
  Câu hỏi gắn sẵn nút kiến thức (yêu cầu cần đạt) và mức tư duy.
- Thẻ là `LearningKnowledgeCards` có `TeacherId = null`: giáo viên thấy nhãn "Kho chung", dùng được nhưng không sửa / xoá.
  Lộ trình lấy thẻ riêng của giáo viên trước, thẻ chung sau.
- Trước đây dữ liệu này nằm trong tài khoản giáo viên demo (`teacher@tuteclass.local`): 42 bài tập Closed của lớp
  **Toán 9A** trong thư mục "Kho lộ trình – Toán 9 KNTT" và 166 thẻ của giáo viên. Seeder xoá mềm các bài tập / thư mục đó
  và chuyển thẻ sang kho chung (giữ id) để không bị lặp.
- Id cố định (băm từ mã câu/thẻ, giống id cũ): chạy lại sẽ cập nhật tại chỗ, không nhân bản; lộ trình cũ vẫn khớp nguồn.

## Nguồn

- Câu hỏi: trang "Trắc nghiệm Toán 9 Kết nối tri thức" của VietJack, mỗi bài một trang
  (`https://vietjack.com/toan-9-kn/trac-nghiem-bai-…jsp`), cùng "Trắc nghiệm tổng hợp Chương N" dành cho các bài
  Luyện tập chung / Bài tập cuối chương. Mức NB/TH/VD lấy theo mục của trang. Câu có hình bị bỏ qua.
- Thẻ: trang "Lý thuyết Toán 9 Kết nối tri thức" (`ly-thuyet-bai-…jsp`). Khi lý thuyết chỉ có hình
  (bảng giá trị lượng giác, công thức diện tích hình quạt…), thẻ lấy theo lời giải của câu hỏi cùng bài.
  Công thức trong thẻ viết bằng ký tự Unicode vì màn flashcard / điền chỗ trống hiển thị văn bản thuần.
- Đề kiểm tra chương của VietJack không dùng được vì đáp án bị ẩn.

## Quy trình (Python 3, chạy trong thư mục này)

```
python -I -X utf8 collect_vietjack_quiz.py raw       # tải + phân tích trang bài → raw/<mã bài>.json (cache trong %TEMP%)
python -I -X utf8 collect_vietjack_quiz.py summary   # trang tổng hợp chương → raw/<mã chương>.review.json
python -I -X utf8 collect_vietjack_quiz.py build     # raw + decisions.json → data/kntt-toan-9.json, in độ phủ < 3 câu
python -I -X utf8 collect_vietjack_quiz.py cards     # cards.json → data/kntt-toan-9-cards.json (kiểm tra giới hạn)
python -I -X utf8 collect_vietjack_quiz.py rubrics   # data/kntt-toan-9.json + lời giải raw → AI_Services/data/seed_rubrics/9/math
```

`rubrics` đưa kho này vào **kho tri thức (RAG) của AI service**: mỗi câu là một tài liệu trắc nghiệm (đề, phương án, đáp án
đã soát, lời giải VietJack, mức độ, chương / bài, yêu cầu cần đạt). AI service tự embed file mới khi khởi động; sinh đề và
sinh barem Toán 9 dùng chúng làm ví dụ tham khảo. Câu đã sửa đáp án không mang lời giải VietJack (lời giải đó giải ra đáp án sai).
Chạy lại sau mỗi lần `build`.

Trang VietJack chỉ chia Nhận biết / Thông hiểu / Vận dụng. Khoá `level` trong `decisions.json` nâng những câu đã soát là
**Vận dụng cao** (`ApplyHigh`: nhiều bước hoặc cách giải không theo mẫu — đặt ẩn phụ, bất đẳng thức, tham số, Viète với biểu
thức không đối xứng, chứng minh hình nhiều bước). Hiện có 10 câu.

`decisions.json` là phần **đã soát tay**: gán câu → yêu cầu cần đạt, sửa đáp án VietJack ghi sai (đối chiếu lời giải và
tự tính lại), bỏ câu thiếu hình / lỗi đề / nhiều đáp án đúng, sửa chữ trong đề. Mọi câu trong `raw/` phải được gán hoặc bỏ,
nếu không `build` báo lỗi.

## Độ phủ

`build` in các yêu cầu cần đạt có dưới 3 câu. Còn trống chủ yếu: yêu cầu dùng máy tính cầm tay, các hoạt động thực hành
trải nghiệm (chương 6, 12), ôn tập cuối năm, và một số yêu cầu của Luyện tập chung / Bài tập cuối chương. Nguồn bổ sung tiếp
theo nên dùng: phần trắc nghiệm trong "Giải SGK/SBT Toán 9 KNTT – Bài tập cuối chương" (có lời giải công khai).
