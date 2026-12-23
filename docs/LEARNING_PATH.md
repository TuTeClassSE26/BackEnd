# Lộ trình học cá nhân (Learning Path) — Backend

> Tài liệu ngữ cảnh cho người/Agent tiếp tục phát triển tính năng. Đọc hết mục 1–5 trước khi sửa code.
> Phía AI: [AI-Services/docs/LEARNING_PATH.md](../../AI-Services/docs/LEARNING_PATH.md).
> Cập nhật lần cuối: 2026-11-14 (v2: kiểm tra đầu vào, tự điều chỉnh, vòng bù, chỉnh sửa, ôn Leitner, AI gợi ý/sinh câu).

## 1. Mục tiêu và nguyên tắc

Giáo viên tạo lộ trình riêng cho **một học sinh trong một lớp**: chọn chương/bài, số tuần, thứ học, số phút/buổi, mục tiêu.
Hệ thống dựa vào dữ liệu điểm đã có để sinh lộ trình dạng "game":
**kiểm tra đầu vào → (mỗi bài) flashcard → nối → luyện theo mức tư duy → checkpoint mở khoá → kiểm tra tổng kết**,
và **tự điều chỉnh** trong lúc học (đổi chiến lược sau bài đầu vào, chèn buổi bổ sung khi trượt checkpoint).

| Nguyên tắc | Ý nghĩa trong code |
|---|---|
| **Backend làm toán, AI làm văn** | Chiến lược, số buổi, số câu, ngưỡng, chọn câu, chấm điểm, điều chỉnh đều **tất định** (`Planning/`, `Content/`). AI chỉ viết flashcard, tiêu đề buổi, lời giải thích, gợi ý, và sinh câu thiếu (qua pipeline có kiểm chứng). |
| **Chạy được khi không có AI** | Lộ trình luôn có nội dung dự phòng từ cây chương trình + kho đề. Mọi lời gọi AI là tuỳ chọn, best-effort. |
| **Không lộ đáp án** | `ContentJson` lưu cả đáp án; API học sinh dùng `LearningPathMapping.ProjectContent` để ẩn tới khi hoạt động kết thúc. Chấm ở server. |
| **Không sửa cái HS đã làm** | Mọi thay đổi (GV sửa, AI làm giàu, điều chỉnh tự động) chỉ chạm hoạt động `AttemptCount == 0` và chưa xong (`IsUntouched`). |
| **So sánh công bằng** | Bài đầu vào và bài tổng kết dùng **cùng ma trận** → báo cáo chỉ bật `ComparableDifficulty` khi cả hai đã làm. |

## 2. Bản đồ file

```
TuteClass.Domain/
  Entities/LearningPaths/LearningPath.cs            # aggregate root (1 học sinh, 1 lớp); HasPreTest
  Entities/LearningPaths/LearningPathStage.cs       # 1 bài học, hoặc PRE_TEST / FINAL_TEST; PreTestPercent, AdjustedByPreTest, RemedialCount
  Entities/LearningPaths/LearningPathSession.cs     # 1 buổi, có ngày cụ thể
  Entities/LearningPaths/LearningPathActivity.cs    # 1 hoạt động + tiến độ của học sinh
  Entities/LearningPaths/LearningFlashcardReview.cs # trạng thái Leitner của từng thẻ
  Entities/LearningPaths/LearningKnowledgeCard.cs   # thẻ kiến thức (kho thẻ) dùng cho flashcard / nối / điền ô trống; TeacherId null = kho chung
  Entities/LearningPaths/LearningSharedQuestion.cs  # câu hỏi của kho chung (không thuộc GV nào), dùng cùng câu trong bài tập của GV
  Entities/Assignments/AssignmentQuestion.cs        # + MatchingText: đáp án ngắn cho trò nối (chỉ đặt từ lộ trình)
  Enums/LearningPathConstants.cs                    # status, goal, tier, strategy, kind, source
  Enums/NotificationEventTypes.cs                   # learning_path.published / needs_support / completed

TuteClass.Application/Services/LearningPaths/
  ILearningPathService.cs
  LearningPathService.cs              # tạo, lưu trữ, xoá, báo cáo, dựng cây, PlanningContext, quyền, thông báo
  LearningPathService.Publish.cs      # ★ công bố: thẻ → kho đề → AI, bỏ hoạt động rỗng, cảnh báo; refresh-cards
  LearningKnowledgeCardService.cs     # kho thẻ kiến thức: CRUD, duyệt, AI soạn thẻ nháp
  LearningPathService.Student.cs      # xem, nộp bài (+ móc điều chỉnh), ôn flashcard
  LearningPathService.Adaptation.cs   # điều chỉnh sau bài đầu vào, buổi bổ sung khi trượt checkpoint
  LearningPathService.Editing.cs      # GV sửa thông số / đổi câu / sửa thẻ / đáp án ngắn để nối
  LearningPathService.Ai.cs           # AI: flashcard + text buổi, gợi ý, sinh bù câu; guardrail lớp 2
  LearningPathMapping.cs              # entity → DTO, ẩn đáp án cho học sinh
  Planning/LearningPathPlanner.cs     # ★ LUẬT phân hoá yếu/khá/giỏi, mẫu buổi, PRE_TEST, buổi bổ sung (pure)
  Planning/LearningPathAdaptation.cs  # mastery từ bài làm, Renumber, câu thiếu theo mức, Leitner (pure)
  Planning/LearningMasteryBuilder.cs  # câu đã chấm → tỉ lệ theo bài × mức tư duy
  Planning/LearningProgressEngine.cs  # mở khoá / test-out / hoàn thành (pure)
  Content/LearningContentBuilder.cs   # flashcard/nối từ kho thẻ → chương trình, chọn câu từ kho (pure)
  Content/LearningActivityGrader.cs   # chấm MCQ / TRUE_FALSE / nối / flashcard (pure)
  Content/LearningContentModels.cs    # shape của ContentJson + submission
  Models/LearningPathModels.cs        # input + DTO API
  Models/LearningPathAiContracts.cs   # hợp đồng HTTP với AI-Services (content / hints / questions)
TuteClass.Application/IRepository/ILearningPathRepository.cs
TuteClass.Application/Common/Interfaces/ILearningPathAiClient.cs
TuteClass.Application/Services/Analytics/StudentAssessmentService.cs     # GetLearningSignalsAsync
TuteClass.Application/Services/Notifications/Outbox/NotificationRecipientPolicy.cs  # 3 event mới

TuteClass.Infrastructure/
  Repositories/LearningPathRepository.cs
  ExternalServices/Ai/LearningPathAiClient.cs
  Persistence/Configurations/LearningPaths/LearningPathConfigurations.cs   # key: ValueGeneratedNever (xem §10)
  Persistence/Migrations/*_AddLearningPaths, *_AddLearningPathAdaptation, *_LearningPathClientGeneratedKeys, *_AddLearningKnowledgeCards

TuteClass.API/Controllers/LearningPathsController.cs, LearningKnowledgeCardsController.cs, Contracts/LearningPaths/LearningPathRequests.cs

tests/TuteClass.Application.UnitTests/Services/LearningPaths/
  LearningPathPlannerTests.cs         # phân loại, chia buổi, khác biệt yếu/giỏi
  LearningPathAdaptationTests.cs      # PRE_TEST, buổi bổ sung, Renumber, MissingByLevel, Leitner, guardrail AI
  LearningPathContentTests.cs         # chọn câu, chấm, mở khoá, test-out
  LearningPathAiContractTests.cs      # tên trường JSON với AI-Services
  LearningPathServiceFlowTests.cs     # ★ chạy trọn luồng: service + repository + ApplicationDbContext (EF InMemory)
```

## 3. Luồng dữ liệu

```
GV  GET  /api/classes/{c}/students/{s}/learning-paths/suggestion   → tier + chiến lược đề xuất từng bài
GV  POST /api/classes/{c}/students/{s}/learning-paths              → DRAFT
     signals (StudentAssessmentService) → mastery bài × mức → planner → chọn câu từ kho → lưu
GV  (tuỳ chọn) POST .../ai-enrich | ai-hints | ai-fill-questions ; PATCH/PUT activity ; questions/replace
GV  POST /api/learning-paths/{id}/publish                         → bổ sung (thẻ → kho đề → AI) → PUBLISHED, thông báo HS
HS  GET  /api/student/learning-paths/{id} → POST .../activities/{a}/submit
     ├─ PRE_TEST xong     → đổi chiến lược các bài chưa làm, dựng lại hoạt động (giữ lịch)
     ├─ checkpoint trượt  → chèn 1 "Buổi bổ sung" + báo GV (lần 2: chỉ báo GV)
     ├─ FLASHCARD xong    → tạo hàng ôn Leitner
     └─ hết hoạt động     → COMPLETED + báo GV
HS  GET/POST /api/student/learning-paths/{id}/flashcards/due|review
GV/HS GET /api/learning-paths/{id}/report → đầu vào vs checkpoint vs tổng kết theo bài
```

## 4. Luật phân hoá (nguồn sự thật: `LearningPathPlanner.cs`)

### 4.1 Dữ liệu đầu vào
Chỉ câu **đã chấm, đã xác nhận tag**, **không bỏ trống** (giống `StudentAssessmentCalculator`). Tỉ lệ = điểm đạt / điểm tối đa.

### 4.2 Học lực chung (`LearnerTier`)
| Điểm TB /10 | Tier |
|---|---|
| chưa có bài chấm | `INSUFFICIENT_DATA` |
| < 5.0 | `WEAK` |
| 5.0 – < 8.0 | `AVERAGE` |
| ≥ 8.0 | `STRONG` |

### 4.3 Chiến lược từng bài
1. Bài < 3 câu → theo tier: WEAK→`REMEDIATE`, STRONG→`EXTEND` (an toàn vì EXTEND mở đầu bằng kiểm tra trước), còn lại→`CONSOLIDATE`.
2. Tỉ lệ bài < 50% → `REMEDIATE`.
3. Nhận biết ≥ 2 câu và < 60% → `REMEDIATE` (hổng nền).
4. Tỉ lệ ≥ 80% và (Vận dụng < 2 câu hoặc ≥ 70%) → `EXTEND`.
5. Còn lại → `CONSOLIDATE`.

Mục tiêu GV: `REINFORCE` hạ EXTEND→CONSOLIDATE; `ADVANCE` nâng CONSOLIDATE→EXTEND (không nâng REMEDIATE).

### 4.4 Bảng "công thức" theo chiến lược
| | REMEDIATE (yếu) | CONSOLIDATE (khá) | EXTEND (giỏi) |
|---|---|---|---|
| Trọng số chia buổi | 3 | 2 | 1 |
| Ngưỡng qua checkpoint | 70% | 80% | 85% |
| Số lần làm checkpoint | 3 | 2 | 2 |
| Gợi ý trong quiz | 3 | 1 | 0 |
| Flashcard / kiến thức | 2 | 1 | 1 (không có buổi lý thuyết riêng) |
| Ma trận checkpoint (NB/TH/VD/VDC) | 60/40/0/0 | 20/40/40/0 | 0/30/50/20 |
| Test-out | không | không | **có**: checkpoint đầu chặng ≥ 85% → SKIP phần luyện tập + checkpoint cuối, **giữ Thử thách** |
| Thử thách (`IsChallenge`) | không | không | mỗi buổi 1 bộ câu **Vận dụng cao** (6 phút/câu; kho thiếu thì lấy câu Vận dụng, rồi AI sinh `very_hard`): không gợi ý, không chặn, 40 XP |
| Quiz trong buổi bổ sung | Nhận biết | Nhận biết | Thông hiểu |

### 4.5 Chia buổi, mẫu buổi, kiểm tra đầu vào
- Tổng buổi = `Weeks × Weekdays.Count`. Buổi cuối = `FINAL_TEST`. Bắt buộc ≥ số bài + 1 (không đủ → 400).
- **PRE_TEST** (mặc định bật, `includePreTest`): buổi đầu, cùng ma trận bài tổng kết (30/40/30), làm 1 lần, không gợi ý.
- **Lộ trình nâng cao** (`LearningPath.AdvancedTests`): mục tiêu ADVANCE hoặc mọi bài đều EXTEND → bài đầu vào và tổng kết
  dùng ma trận 10/30/40/20 có Vận dụng cao (`AdvancedTestMixPercent`) để tránh hiệu ứng trần; quyết định lúc tạo và giữ nguyên để hai bài so sánh được.
- **Mức tư duy** có 4 giá trị (`CognitiveLevel.ApplyHigh` = Vận dụng cao). Trang Đánh giá học sinh vẫn báo 3 nhóm: Vận dụng cao
  được tính vào nhóm Vận dụng (`ToAssessmentGroup`).
  Cần ≥ số bài + 2 buổi; thiếu thì **tự bỏ** (không lỗi), `HasPreTest = false`.
- Mỗi bài ≥ 1 buổi, phần dư chia theo trọng số (largest remainder). Bài sắp theo thứ tự chương trình.
- Mẫu buổi theo (chiến lược, vị trí Single/First/Middle/Last) — xem `Template()`. Phút hoạt động = % × phút buổi.
- Số câu quiz = phút / phút-mỗi-câu (NB 1.5, TH 2.5, VD 4), kẹp [2, 30]. Checkpoint/kiểm tra chia theo ma trận, ≥ 3 câu.

## 5. Điều chỉnh tự động (`LearningPathService.Adaptation.cs`)

**Sau PRE_TEST**: tính tỉ lệ theo bài × mức từ kết quả (`LearningPathAdaptation.MasteryByLesson`), lưu `PreTestPercent`.
Bài có ≥ 3 câu trong bài đầu vào, phân loại lại khác chiến lược cũ và **chưa hoạt động nào bị làm** → đánh dấu xoá mềm
hoạt động cũ, dựng lại bằng `BuildLessonSession` với chiến lược mới **trên đúng các buổi cũ** (không đổi lịch), chọn câu mới
(không trùng câu còn dùng), `AdjustedByPreTest = true`. Kết quả trả về `planChanges` cho HS.

**Checkpoint bài học hết lượt mà chưa đạt** (không áp dụng test-out, PRE/FINAL): lần đầu chèn **một** buổi bổ sung ngay sau
buổi trượt (ngày +1): ôn thẻ → quiz dễ hơn (có gợi ý) → checkpoint mới với câu mới; `RemedialCount++`; báo GV
(`learning_path.needs_support`). Lần trượt sau chỉ báo GV.

Sau mọi thay đổi: `LearningPathAdaptation.Renumber` (đánh lại `OrderIndex` liên tục) rồi `LearningProgressEngine.Refresh`.

## 6. Nội dung hoạt động (`ContentJson`, camelCase, enum dạng chuỗi)

| Kind | Shape | Nguồn |
|---|---|---|
| `FLASHCARD` | `{ cards: [{ id, knowledgeNodeId, front, back, example?, commonMistake?, hint?, keyword?, sourceCardId? }] }` | Kho thẻ (đã duyệt) → chương trình → AI (`ai-enrich`, không đè thẻ kho) → GV (`PUT flashcards`) |
| `MATCHING` | `{ pairs: [{ leftId, rightId, knowledgeNodeId, left, right, sourceCardId? }] }` | Thuật ngữ ↔ `matchText` (hoặc định nghĩa) của thẻ, rồi tên kiến thức ↔ yêu cầu cần đạt (vế phải không trùng; < 2 cặp → rỗng) |
| `QUIZ` / `CHECKPOINT` / `PRE_TEST` / `FINAL_TEST` | `{ questions: [{ id, sourceQuestionId, knowledgeNodeId, lessonNodeId, level, type, content, options: [{ id, content, isCorrect }], hints, source, explanation, matchText? }] }` | Kho GV (`source = BANK`), AI (`AI`, có `explanation`) |

**Chọn câu từ kho**: `AssignmentQuestion` MCQ/TRUE_FALSE, `TagConfirmed`, có `CognitiveLevel`, của bài **không phải Draft** do GV tạo.
Ưu tiên: đúng mức & HS chưa làm → đúng mức → mức kề & chưa làm → mức kề. Xen kẽ giữa các kiến thức. Mỗi câu dùng **một lần
trong một lộ trình** (riêng FINAL_TEST được dùng lại nếu thiếu). Thiếu → `MissingItemCount`.
`ContentSource`: `CURRICULUM | BANK | AI | BANK_AI | TEACHER | KNOWLEDGE_CARD`.

**Kho thẻ kiến thức** (`LearningKnowledgeCard`, theo GV × nút kiến thức): một thẻ = thuật ngữ, định nghĩa, `matchText?` (vế phải
của trò nối), `blankKeyword?` (phần định nghĩa bị khoét trong trò điền ô trống, phải nằm trong định nghĩa), ví dụ, lỗi hay gặp,
gợi ý. Chỉ thẻ `IsApproved` vào lộ trình; AI chỉ soạn **nháp** (`Source = AI`). Dựng flashcard: thẻ kho xen kẽ theo kiến thức,
kiến thức chưa có thẻ dùng thẻ chương trình. `refresh-cards` / lúc công bố: dựng lại FLASHCARD/MATCHING chưa làm, trừ nội dung GV
tự soạn (`TEACHER`). Trò nối của QUIZ dùng `matchText` của câu (đặt từ lộ trình, lưu cả vào `AssignmentQuestion.MatchingText`
để lộ trình sau dùng lại) thay cho phương án đúng; chấm vẫn theo id phương án.

**Công bố** (`LearningPathService.Publish.cs`) **không bao giờ từ chối vì thiếu câu**: (1) dựng lại thẻ từ kho thẻ; (2) điền chỗ
thiếu từ kho đề theo ma trận (như "Bổ sung từ kho"); (3) gọi AI sinh bù, tối đa 3 lượt / 4 phút, mỗi lượt ≤ 20 slot × 20 câu
(giới hạn AI-Services), lượt sau chuyển sang hoạt động chưa hỏi; AI lỗi / hết điểm / lớp ngoài 1–12 → `aiNote`, vẫn công bố;
(4) xoá mềm hoạt động **không có nội dung nào** (kể cả PRE_TEST → `HasPreTest = false`), buổi/chặng rỗng theo; (5) trả
`warnings` cho mọi hoạt động có câu còn thiếu số câu dự kiến.

## 7. Tiến độ, chấm điểm, ôn tập

- Mở khoá tuần tự theo `OrderIndex`; hoạt động có ngưỡng xong khi đạt hoặc hết lượt (`Passed = false`, vẫn mở bước sau).
- Test-out đạt → phần còn lại của chặng `SKIPPED`, trừ hoạt động `IsChallenge` (mở ngay Thử thách đầu tiên). Hết hoạt động → `COMPLETED`.
- Chấm: MCQ đúng khi tập chọn = tập đúng; TRUE_FALSE từng mệnh đề; Nối từng cặp; Flashcard = tỉ lệ thẻ "đã nhớ" (không chặn).
- `LastResultJson` (`GradeResult`) dùng cho điều chỉnh và báo cáo. Đáp án trả (`revealedContent`) khi hoạt động đã xong.
- **Leitner** (`LearningFlashcardScheduler`): hộp 1–5, giãn cách 1/2/4/7/14 ngày. Thẻ "đã nhớ" lúc học → hộp 2, chưa nhớ → hộp 1.
  Ôn đúng → lên 1 hộp (tối đa 5); sai → về hộp 1. Ngày theo giờ Việt Nam. Thẻ chưa đến hạn → 400.

## 8. API

| Method | Route | Role | Ghi chú |
|---|---|---|---|
| GET | `/api/classes/{classId}/students/{studentId}/learning-paths/suggestion?nodeIds=` | Teacher | Không có nodeIds → bài có dữ liệu, yếu nhất trước |
| GET | `/api/classes/{classId}/students/{studentId}/learning-paths` | Teacher | |
| POST | `/api/classes/{classId}/students/{studentId}/learning-paths` | Teacher | Tạo DRAFT |
| GET | `/api/learning-paths?classId=&status=` | Teacher | Mọi lộ trình của GV (trang Quản lý lộ trình): tên lớp, tên HS, chặng/hoạt động hiện tại, `expectedActivities` (theo lịch tới hôm nay), `behindActivities`, `failedCheckpoints`, `averageScorePercent`, `lastActivityAt`, `needsAttention` |
| GET | `/api/learning-paths/{id}` | Teacher | Đầy đủ, kèm đáp án |
| POST | `/api/learning-paths/{id}/ai-enrich` | Teacher | Flashcard + text buổi + lời giải thích |
| POST | `/api/learning-paths/{id}/ai-hints` | Teacher | Gợi ý cho quiz có `hintsAllowed > 0` |
| POST | `/api/learning-paths/{id}/ai-fill-questions` | Teacher | Sinh bù câu thiếu (lớp 1–12), tối đa 40 câu/lần |
| PATCH | `/api/learning-paths/activities/{activityId}` | Teacher | title, instructions, passThresholdPercent (checkpoint), maxAttempts, hintsAllowed, estimatedMinutes |
| POST | `/api/learning-paths/activities/{activityId}/questions/replace` | Teacher | `{ questionIds?: [], refill?: true }` |
| PUT | `/api/learning-paths/activities/{activityId}/flashcards` | Teacher | `{ cards: [...] }` 1–30 thẻ, kiến thức phải thuộc bài |
| PUT | `/api/learning-paths/activities/{activityId}/questions/{questionId}/match-text` | Teacher | `{ matchText }` ≤ 200 ký tự, chỉ MCQ một đáp án; null = bỏ |
| POST | `/api/learning-paths/{id}/refresh-cards` | Teacher | Dựng lại flashcard/nối chưa làm từ kho thẻ → `{ activitiesUpdated, path }` |
| POST | `/api/learning-paths/{id}/publish` | Teacher | Có thể chạy vài phút (AI). Trả `{ path, cardActivitiesRefreshed, questionsFromBank, questionsFromAi, aiNote, warnings, droppedActivities }` |
| POST | `/api/learning-paths/{id}/archive` · DELETE `/api/learning-paths/{id}` | Teacher | Xoá chỉ DRAFT/ARCHIVED |
| GET | `/api/learning-paths/knowledge-cards?lessonNodeId=` | Teacher | Mọi nút kiến thức của bài + thẻ của GV |
| POST · PUT `{cardId}` · DELETE `{cardId}` | `/api/learning-paths/knowledge-cards` | Teacher | `{ knowledgeNodeId, term, definition, matchText?, blankKeyword?, example?, commonMistake?, hint?, isApproved? (mặc định true) }` |
| POST | `/api/learning-paths/knowledge-cards/approve` · `/ai-draft` | Teacher | `{ cardIds }` · `{ lessonNodeId }` (AI soạn nháp, bỏ thuật ngữ trùng) |
| GET | `/api/learning-paths/{id}/report` | Teacher/Student | |
| GET | `/api/student/learning-paths` · `/api/student/learning-paths/{id}` | Student | Ẩn đáp án; LOCKED → `content = {}` |
| POST | `/api/student/learning-paths/activities/{activityId}/check` | Student | Chỉ QUIZ/MATCHING: trả đúng/sai + đáp án của **các câu đã gửi**, không ghi lượt làm (`LearningActivityChecker`). Bài kiểm tra/flashcard → 400 |
| POST | `/api/student/learning-paths/activities/{activityId}/submit` | Student | Trả thêm `planChanges` |
| GET | `/api/student/learning-paths/{id}/flashcards/due` | Student | Hàng ôn hôm nay |
| POST | `/api/student/learning-paths/{id}/flashcards/review` | Student | `{ cardId, remembered }` |

```jsonc
// POST create
{ "nodeIds": ["<chapterOrLessonId>"], "goal": "AUTO", "startDate": "2026-11-16", "weeks": 4,
  "weekdays": [2, 4, 6], "sessionMinutes": 45, "includePreTest": true }
// POST submit
{ "answers": [ { "questionId": "...", "selectedOptionIds": ["..."] },            // MCQ
               { "questionId": "...", "statements": { "<optionId>": true } } ], // TRUE_FALSE
  "matches": [ { "leftId": "...", "rightId": "..." } ],                          // MATCHING
  "knownCardIds": ["..."] }                                                      // FLASHCARD
```

Lỗi nghiệp vụ → 400 (`BadRequestException`, thông báo tiếng Việt), không phải chủ → 403, không thấy → 404, AI lỗi → 503.

## 9. Hợp đồng với AI-Services

`POST {AiService.BaseUrl}/api/v1/learning-paths/{content|hints|questions}`, đồng bộ, timeout `AiService.TimeoutSeconds`.
C#: `Models/LearningPathAiContracts.cs` ⇄ Python: `AI-Services/app/schemas/learning_paths.py` (**sửa cả hai**, có
`LearningPathAiContractTests`). Khoá: `stageKey = StageId`, `sessionKey = SessionId`, `questionKey = "{activityId:N}:{questionId:N}"`,
`slotKey = "{activityId:N}:{Level}"`. Lớp: gửi `"10"` (không phải `"Grade10"`); câu hỏi gửi `grade` số nguyên.

Guardrail lớp 2 ở Backend (`LearningPathService.Ai.cs`):
- Flashcard: bỏ thẻ có node không thuộc bài; không ghi đè thẻ GV tự soạn (`TEACHER`).
- Gợi ý (`SafeHints`): bỏ gợi ý trích nội dung phương án đúng, trùng, rỗng; tối đa `min(3, hintsAllowed)`.
- Câu AI (`ToQuizQuestion`): node thuộc bài, 2–6 phương án, nhãn và nội dung không trùng, nhãn đúng ⊂ nhãn có; trùng đề → bỏ.

## 10. Lưu ý kỹ thuật (đọc trước khi sửa)

- **Key do code sinh** (`Guid.NewGuid()`), cấu hình `ValueGeneratedNever()`. Nếu bỏ, EF coi entity con thêm vào collection
  đang track là bản ghi cũ → `DbUpdateConcurrencyException` khi chèn buổi bổ sung / dựng lại chặng (test luồng bắt được lỗi này).
- Xoá hoạt động khi dựng lại = **xoá mềm** (`IsDeleted`); mọi truy vấn trong service lọc `!IsDeleted`.
- Migration tự chạy khi app khởi động (`DbSeeder` → `MigrateAsync`). `LearningPathClientGeneratedKeys` chỉ cập nhật snapshot.
- Thông báo dùng outbox có sẵn; event mới phải có trong `NotificationRecipientPolicy` nếu không sẽ bị bỏ khi dispatch.

## 11. Chưa làm / hướng phát triển

1. **FrontEnd đã nối (2026-11-14)** trong `FrontEnd/src/features/learning-path`:
   `api/learningPath.api.ts` (AI gọi với timeout 300 s), `types/learningPathApi.types.ts`, `hooks/useLearningPathQueries.ts`,
   `utils/learningPathPresentation.ts`; GV: `components/teacher/TeacherLearningPathTab` (tab "Lộ trình" trong
   `TeacherStudentDetailModal`, export qua `features/learning-path/index.ts`) gồm form tạo (cây chương trình + nhãn đề xuất),
   chi tiết (AI, công bố, sửa/đổi câu, báo cáo); HS: `components/student/live/*` thay màn mock ở `/student/learning-path?classId=`
   (hành trình theo chặng, chơi flashcard/nối/quiz, gợi ý, `planChanges`, ôn Leitner, kết quả). Test: `FrontEnd/tests/learning-path/`.
   **Cập nhật:** route HS nay dùng **màn game của nhóm** (bản đồ đảo, flashcard, nối công thức, quiz streak) với dữ liệu thật:
   `hooks/useLiveStudentLearningPath.ts` bọc `useStudentLearningPath({ live: true })`, `utils/liveStudentGame.ts` map
   `LearningPathDetail` → `StudentLearningPathState`; mọi nút "mở game" mở đúng màn theo `kind` (FLASHCARD → flashcard,
   MATCHING → nối, QUIZ toàn MCQ → quiz; còn lại + checkpoint/đầu vào/cuối kỳ → `StudentActivityPlayer` trong modal).
   Quiz/nối gọi `/check` để báo đúng/sai tức thì rồi `/submit` khi xong; flashcard nộp các thẻ đã lật khi thoát.
   Bingo và Điền ô trống chưa có nội dung từ API nên ẩn khi chạy dữ liệu thật (chỉ còn ở demo). `components/student/live/StudentLearningPathLiveScreen`
   không còn gắn route (giữ để tham khảo/test).
   Còn lại phía FE: trang mock `/teacher/learning-path` (`LearningPathWorkspace`, `generatePlan.ts`, `data/*`) chưa xoá; chưa có
   sửa flashcard (`PUT flashcards`) trên UI; chưa chạy thử với API thật.
2. **Kho `QuestionBankQuestion`** chưa có tag → chưa dùng; thêm `CurriculumNodeId`, `CognitiveLevel` + mở rộng repository.
3. **Mức "Vận dụng cao"** (FE 4 mức, BE 3 mức) → enum + calculator + tagging + planner.
4. Loại hoạt động mới: điền khuyết, chọn nhiều đáp án, sắp xếp bước giải, tự luận ngắn (dùng AI chấm tự luận có sẵn).
5. Queue mode cho AI khi lộ trình lớn (`ai.learning_path.generate`); hiện là HTTP đồng bộ, `ai-fill-questions` có thể chậm.
6. XP/huy hiệu/phần thưởng thật (FE `LearningPathRewards`), lộ trình cho nhóm HS, GV thêm/xoá hoạt động, kéo đổi ngày buổi.
7. Kiểm thử trên PostgreSQL thật (test hiện dùng EF InMemory; Postgres local đang lỗi collation `template1`).

## 12. Quy ước khi sửa

- Luật mới đặt trong `Planning/` hoặc `Content/` dạng **static pure** + unit test; service chỉ điều phối.
- Đổi ngưỡng/bảng ở mục 4–5 → sửa code, test và tài liệu này.
- Không gửi bài làm/điểm thô của học sinh sang AI.
- Test: `dotnet test tests/TuteClass.Application.UnitTests --filter "FullyQualifiedName~LearningPaths"` (48 test).
- Migration: `dotnet ef migrations add <Name> --project src/TuteClass.Infrastructure --startup-project src/TuteClass.API --output-dir Persistence/Migrations`.
