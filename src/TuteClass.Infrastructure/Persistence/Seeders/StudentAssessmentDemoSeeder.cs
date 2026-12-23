using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Seeders;

/// <summary>
/// Seeds tagged MCQ exams + graded attempts for Toán 9A student-assessment demos.
/// Specs keep Cánh Diều codes (persona rules read them); questions are tagged with KNTT via <see cref="DemoCurriculumMap"/>.
/// Idempotent on fixed AssessmentDemoId keys. Safe for targeted repairs.
/// </summary>
public sealed class StudentAssessmentDemoSeeder(ILogger<StudentAssessmentDemoSeeder> logger) : IDataSeeder
{
    public int Order => 65;

    private enum Persona
    {
        Excellent,
        GoodWeakApply,
        Improving,
        AverageWeakChapters,
        Weak,
        FairAbsent,
        PartialOnly,
        StrongCh3WeakCh1,
        StableFair,
        None
    }

    private sealed record QuestionSpec(
        int Index,
        string Content,
        string KnowledgeCode,
        CognitiveLevel Cognitive,
        string Correct,
        string WrongB,
        string WrongC,
        string WrongD);

    private sealed record ExamSpec(
        string Key,
        string Title,
        string Description,
        int WeekOffset,
        QuestionSpec[] Questions);

    private sealed record StudentPersona(Guid ProfileId, string Name, Persona Kind);

    public async Task SeedAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        var exams = BuildExams();
        foreach (var exam in exams)
        {
            await EnsureExamAsync(db, exam, now, cancellationToken);
        }

        await EnsureGradedAttemptsAsync(db, exams, now, cancellationToken);
        await ApplyRevisedAnswerOverridesAsync(db, exams, cancellationToken);
        await LinkDemoExamsToSessionsAsync(db, exams, now, cancellationToken);
        await EnsureAttendanceForAssessmentAsync(db, now, cancellationToken);
        await EnsureStudentClassNotesAsync(db, now, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "StudentAssessmentDemoSeeder: {ExamCount} tagged exams linked to sessions, graded attempts, attendance, notes ready.",
            exams.Length);
    }

    private static ExamSpec[] BuildExams() =>
    [
        new(
            "a1",
            "KT 15' — Phương trình quy về bậc nhất",
            "Chương 2 Bài 4 (Kết nối tri thức Toán 9).",
            WeekOffset: 0,
            Questions:
            [
                Q(1, "Dạng tổng quát của phương trình tích là:", "cd.toan.9.ch01.b01.k01", CognitiveLevel.Recognize,
                    "A·B = 0", "A + B = 0", "A/B = 0", "A² = B"),
                Q(2, "Phương trình chứa ẩn ở mẫu cần điều kiện:", "cd.toan.9.ch01.b01.k02", CognitiveLevel.Recognize,
                    "Mẫu khác 0", "Mẫu bằng 0", "Tử bằng 0", "Không cần điều kiện"),
                Q(3, "Nghiệm của (x−2)(x+3)=0 là:", "cd.toan.9.ch01.b01.k03", CognitiveLevel.Understand,
                    "x=2 hoặc x=−3", "x=2", "x=−3", "x=0"),
                Q(4, "Điều kiện xác định của 1/(x−1)=2 là:", "cd.toan.9.ch01.b01.k02", CognitiveLevel.Understand,
                    "x ≠ 1", "x = 1", "x > 1", "x < 1"),
                Q(5, "Giải (2x−4)(x+1)=0 được:", "cd.toan.9.ch01.b01.k03", CognitiveLevel.Apply,
                    "x=2 hoặc x=−1", "x=2", "x=−1", "x=4"),
                Q(6, "Bài toán thực tế đưa về PT tích: chọn bước đúng:", "cd.toan.9.ch01.b01.k04", CognitiveLevel.Apply,
                    "Đặt điều kiện rồi giải", "Bỏ điều kiện", "Chỉ thử số", "Nhân mẫu tùy ý")
            ]),
        new(
            "a2",
            "KT — Phương trình & hệ bậc nhất hai ẩn",
            "Chương 1 Bài 1 (Kết nối tri thức Toán 9).",
            WeekOffset: 1,
            Questions:
            [
                Q(1, "Phương trình bậc nhất hai ẩn có dạng:", "cd.toan.9.ch01.b02.k01", CognitiveLevel.Recognize,
                    "ax + by = c", "ax² + by = c", "a/x + b/y = c", "xy = c"),
                Q(2, "Một nghiệm của hệ hai PT bậc nhất hai ẩn là:", "cd.toan.9.ch01.b02.k02", CognitiveLevel.Recognize,
                    "Cặp số (x;y) thỏa cả hai PT", "Chỉ số x", "Chỉ số y", "Tập rỗng luôn"),
                Q(3, "Biểu diễn hình học nghiệm của ax+by=c là:", "cd.toan.9.ch01.b02.k03", CognitiveLevel.Understand,
                    "Một đường thẳng", "Một điểm", "Một đường tròn", "Một đoạn thẳng"),
                Q(4, "Hệ {x+y=5; x−y=1} có nghiệm:", "cd.toan.9.ch01.b02.k02", CognitiveLevel.Understand,
                    "(3;2)", "(2;3)", "(5;0)", "(0;5)"),
                Q(5, "Viết nghiệm tổng quát của x+2y=4:", "cd.toan.9.ch01.b02.k03", CognitiveLevel.Apply,
                    "x=4−2y (y∈R)", "x=2y", "x=y=2", "Không có nghiệm"),
                Q(6, "Điểm nào thuộc đường thẳng x−y=0?", "cd.toan.9.ch01.b02.k03", CognitiveLevel.Apply,
                    "(2;2)", "(1;0)", "(0;1)", "(3;1)")
            ]),
        new(
            "a3",
            "KT — Giải hệ bậc nhất hai ẩn",
            "Chương 1 Bài 2, Bài 3 (Kết nối tri thức Toán 9).",
            WeekOffset: 2,
            Questions:
            [
                Q(1, "Phương pháp thế dùng để:", "cd.toan.9.ch01.b03.k01", CognitiveLevel.Recognize,
                    "Thay một ẩn từ PT này sang PT kia", "Cộng hai PT", "Vẽ đồ thị", "Đổi dấu tùy ý"),
                Q(2, "Phương pháp cộng đại số dựa trên:", "cd.toan.9.ch01.b03.k01", CognitiveLevel.Understand,
                    "Cộng/trừ hai PT sau khi cân hệ số", "Chỉ nhân một PT", "Chia hai vế cho 0", "Thử nghiệm"),
                Q(3, "Giải {x+y=7; x−y=1} bằng thế được:", "cd.toan.9.ch01.b03.k01", CognitiveLevel.Apply,
                    "(4;3)", "(3;4)", "(7;0)", "(0;7)"),
                Q(4, "Giải {2x+y=5; x−y=1} bằng cộng đại số:", "cd.toan.9.ch01.b03.k01", CognitiveLevel.Apply,
                    "(2;1)", "(1;2)", "(5;0)", "(0;5)"),
                Q(5, "Máy tính cầm tay hỗ trợ tìm nghiệm hệ khi:", "cd.toan.9.ch01.b03.k02", CognitiveLevel.Understand,
                    "Nhập đúng hệ số a,b,c", "Bỏ hệ số", "Chỉ nhập một PT", "Không cần hệ số"),
                Q(6, "Bài toán thực tế (tuổi/tiền) thường đưa về:", "cd.toan.9.ch01.b03.k03", CognitiveLevel.Apply,
                    "Hệ bậc nhất hai ẩn", "Phương trình bậc hai", "Bất đẳng thức", "Hình học không gian")
            ]),
        new(
            "a4",
            "KT — Bất đẳng thức",
            "Chương 2 Bài 5 (Kết nối tri thức Toán 9).",
            WeekOffset: 3,
            Questions:
            [
                Q(1, "Trên tập số thực, thứ tự thỏa:", "cd.toan.9.ch02.b01.k01", CognitiveLevel.Recognize,
                    "Tính chất bắc cầu", "Không so sánh được", "Chỉ với số nguyên", "Chỉ với số dương"),
                Q(2, "Bất đẳng thức là quan hệ:", "cd.toan.9.ch02.b01.k02", CognitiveLevel.Recognize,
                    ">, <, ≥, ≤ giữa hai biểu thức", "Chỉ dấu =", "Chỉ phép cộng", "Chỉ phép nhân"),
                Q(3, "Nếu a < b và b < c thì:", "cd.toan.9.ch02.b01.k02", CognitiveLevel.Understand,
                    "a < c", "a > c", "a = c", "Không kết luận"),
                Q(4, "Nếu a < b thì a+c ? b+c:", "cd.toan.9.ch02.b01.k02", CognitiveLevel.Understand,
                    "a+c < b+c", "a+c > b+c", "a+c = b+c", "Đổi chiều luôn"),
                Q(5, "Nếu a < b và c > 0 thì:", "cd.toan.9.ch02.b01.k02", CognitiveLevel.Understand,
                    "ac < bc", "ac > bc", "ac = bc", "Không nhân được"),
                Q(6, "Với a=2, b=5: bất đẳng thức đúng là:", "cd.toan.9.ch02.b01.k01", CognitiveLevel.Apply,
                    "2 < 5", "2 > 5", "2 = 5", "2 ≥ 5")
            ]),
        new(
            "a5",
            "KT — Bất phương trình bậc nhất một ẩn",
            "Chương 2 Bài 6 (Kết nối tri thức Toán 9).",
            WeekOffset: 4,
            Questions:
            [
                Q(1, "Bất phương trình bậc nhất một ẩn có dạng:", "cd.toan.9.ch02.b02.k01", CognitiveLevel.Recognize,
                    "ax + b > 0 (a≠0) hoặc tương tự", "ax² + b = 0", "a/x = b", "xy > 0"),
                Q(2, "Nghiệm của bất phương trình là:", "cd.toan.9.ch02.b02.k01", CognitiveLevel.Recognize,
                    "Giá trị làm bất phương trình đúng", "Chỉ một số", "Tập rỗng luôn", "Mọi số phức"),
                Q(3, "Giải 2x − 4 > 0 được:", "cd.toan.9.ch02.b02.k02", CognitiveLevel.Understand,
                    "x > 2", "x < 2", "x = 2", "x ≥ 0"),
                Q(4, "Giải −3x + 6 ≤ 0 được:", "cd.toan.9.ch02.b02.k02", CognitiveLevel.Understand,
                    "x ≥ 2", "x ≤ 2", "x > 2", "x < 0"),
                Q(5, "Khi nhân hai vế với số âm, chiều bất phương trình:", "cd.toan.9.ch02.b02.k02", CognitiveLevel.Apply,
                    "Đổi chiều", "Giữ nguyên", "Thành đẳng thức", "Vô nghiệm"),
                Q(6, "Tập nghiệm x < −1 trên trục số là:", "cd.toan.9.ch02.b02.k02", CognitiveLevel.Apply,
                    "Nửa đường thẳng mở về −∞", "Đoạn [−1;1]", "Chỉ điểm −1", "Toàn trục")
            ]),
        new(
            "a6",
            "Ôn tập Chương 1–2",
            "Trộn kiến thức phương trình và bất phương trình.",
            WeekOffset: 5,
            Questions:
            [
                Q(1, "Nghiệm của x(x−5)=0:", "cd.toan.9.ch01.b01.k03", CognitiveLevel.Apply,
                    "0 hoặc 5", "5", "0", "−5"),
                Q(2, "Hệ {x+y=4; x−y=0} có nghiệm:", "cd.toan.9.ch01.b03.k01", CognitiveLevel.Apply,
                    "(2;2)", "(4;0)", "(0;4)", "(1;3)"),
                Q(3, "ax+by=c biểu diễn:", "cd.toan.9.ch01.b02.k03", CognitiveLevel.Recognize,
                    "Đường thẳng", "Parabol", "Elip", "Hyperbol"),
                Q(4, "Nếu a < b và c < 0 thì ac ? bc:", "cd.toan.9.ch02.b01.k02", CognitiveLevel.Understand,
                    "ac > bc", "ac < bc", "ac = bc", "Không so được"),
                Q(5, "Giải 5 − x ≥ 2:", "cd.toan.9.ch02.b02.k02", CognitiveLevel.Apply,
                    "x ≤ 3", "x ≥ 3", "x < 2", "x > 5"),
                Q(6, "Phương trình chứa ẩn ở mẫu 2/(x+1)=1 cần:", "cd.toan.9.ch01.b01.k02", CognitiveLevel.Recognize,
                    "x ≠ −1", "x = −1", "x > 0", "x < 0"),
                Q(7, "Bài toán tuổi thường dùng:", "cd.toan.9.ch01.b03.k03", CognitiveLevel.Understand,
                    "Hệ bậc nhất", "Căn thức", "Đường tròn", "Xác suất"),
                Q(8, "a < b và b < c ⇒:", "cd.toan.9.ch02.b01.k02", CognitiveLevel.Recognize,
                    "a < c", "a > c", "a = c", "Không suy ra")
            ]),
        // Note: in seeded Cánh Diều Toán 9, "Chương 3: Căn thức" is catalog code ch05
        // (ch03/ch04 are hoạt động trải nghiệm / chủ đề xen kẽ trong JSON).
        new(
            "a7",
            "KT — Căn thức cơ bản",
            "Chương 3 Bài 7, Bài 10 (Kết nối tri thức Toán 9).",
            WeekOffset: 6,
            Questions:
            [
                Q(1, "Căn bậc hai của số không âm là số:", "cd.toan.9.ch05.b01.k01", CognitiveLevel.Recognize,
                    "Không âm có bình phương bằng số đó", "Luôn âm", "Luôn nguyên", "Luôn hữu tỉ"),
                Q(2, "√9 bằng:", "cd.toan.9.ch05.b01.k01", CognitiveLevel.Recognize,
                    "3", "−3", "9", "1"),
                Q(3, "Căn bậc ba của −8 bằng:", "cd.toan.9.ch05.b01.k01", CognitiveLevel.Understand,
                    "−2", "2", "8", "−8"),
                Q(4, "√16 gần đúng bằng:", "cd.toan.9.ch05.b01.k02", CognitiveLevel.Apply,
                    "4", "8", "2", "16"),
                Q(5, "Máy tính cầm tay dùng để:", "cd.toan.9.ch05.b01.k02", CognitiveLevel.Understand,
                    "Tính gần đúng căn bậc hai/ba", "Chỉ cộng trừ", "Vẽ hình", "Giải hệ"),
                Q(6, "√0,25 bằng:", "cd.toan.9.ch05.b01.k02", CognitiveLevel.Apply,
                    "0,5", "0,25", "2,5", "5")
            ]),
        new(
            "a8",
            "KT — Phép tính căn bậc hai",
            "Chương 3 Bài 8, Bài 9 (Kết nối tri thức Toán 9).",
            WeekOffset: 7,
            Questions:
            [
                Q(1, "√(a²) với a ≥ 0 bằng:", "cd.toan.9.ch05.b02.k01", CognitiveLevel.Recognize,
                    "a", "−a", "a²", "1/a"),
                Q(2, "√(a·b) (a,b ≥ 0) bằng:", "cd.toan.9.ch05.b02.k01", CognitiveLevel.Understand,
                    "√a · √b", "√a + √b", "a·b", "√(a+b)"),
                Q(3, "√(a/b) (a ≥ 0, b > 0) bằng:", "cd.toan.9.ch05.b02.k01", CognitiveLevel.Understand,
                    "√a / √b", "√a − √b", "a/b", "√(a−b)"),
                Q(4, "Đưa thừa số ra ngoài: √18 =", "cd.toan.9.ch05.b02.k01", CognitiveLevel.Apply,
                    "3√2", "2√3", "9√2", "√9"),
                Q(5, "Đưa thừa số vào trong: 2√3 =", "cd.toan.9.ch05.b02.k01", CognitiveLevel.Apply,
                    "√12", "√6", "√5", "√3"),
                Q(6, "Rút gọn √50 =", "cd.toan.9.ch05.b02.k01", CognitiveLevel.Apply,
                    "5√2", "2√5", "25√2", "√25")
            ]),
        // Hệ thức lượng = ch06; Đường tròn = ch07 trên catalog CD (sau các chủ đề xen).
        new(
            "a9",
            "KT — Hệ thức lượng tam giác vuông",
            "Chương 4 Bài 11 (Kết nối tri thức Toán 9).",
            WeekOffset: 8,
            Questions:
            [
                Q(1, "Trong tam giác vuông, sin góc nhọn A là:", "cd.toan.9.ch06.b01.k01", CognitiveLevel.Recognize,
                    "Đối / Huyền", "Kề / Huyền", "Đối / Kề", "Kề / Đối"),
                Q(2, "cos A bằng:", "cd.toan.9.ch06.b01.k01", CognitiveLevel.Recognize,
                    "Kề / Huyền", "Đối / Huyền", "Đối / Kề", "Huyền / Kề"),
                Q(3, "tan A bằng:", "cd.toan.9.ch06.b01.k01", CognitiveLevel.Understand,
                    "Đối / Kề", "Kề / Đối", "Đối / Huyền", "Kề / Huyền"),
                Q(4, "sin 30° bằng:", "cd.toan.9.ch06.b01.k02", CognitiveLevel.Understand,
                    "1/2", "√2/2", "√3/2", "1"),
                Q(5, "cos 60° bằng:", "cd.toan.9.ch06.b01.k02", CognitiveLevel.Recognize,
                    "1/2", "√3/2", "√2/2", "0"),
                Q(6, "Máy tính cầm tay dùng để:", "cd.toan.9.ch06.b01.k03", CognitiveLevel.Understand,
                    "Tính gần đúng sin/cos/tan góc nhọn", "Chỉ cộng trừ", "Vẽ đường tròn", "Giải hệ PT")
            ]),
        new(
            "a10",
            "KT — Đường tròn cơ bản",
            "Chương 5 Bài 13, 14, 17 (Kết nối tri thức Toán 9).",
            WeekOffset: 9,
            Questions:
            [
                Q(1, "Tâm đối xứng của đường tròn là:", "cd.toan.9.ch07.b01.k01", CognitiveLevel.Recognize,
                    "Tâm đường tròn", "Một điểm trên đường tròn", "Trung điểm một dây", "Giao hai dây"),
                Q(2, "Trục đối xứng của đường tròn là:", "cd.toan.9.ch07.b01.k01", CognitiveLevel.Recognize,
                    "Mọi đường kính", "Một tiếp tuyến", "Một dây bất kỳ", "Không có"),
                Q(3, "So sánh đường kính d và dây AB không qua tâm:", "cd.toan.9.ch07.b01.k02", CognitiveLevel.Understand,
                    "d > AB", "d < AB", "d = AB", "Không so được"),
                Q(4, "Hai đường tròn cắt nhau khi:", "cd.toan.9.ch07.b01.k03", CognitiveLevel.Understand,
                    "Có đúng hai điểm chung", "Có một điểm chung", "Không có điểm chung", "Trùng nhau"),
                Q(5, "Hai đường tròn tiếp xúc khi:", "cd.toan.9.ch07.b01.k03", CognitiveLevel.Apply,
                    "Có đúng một điểm chung", "Có hai điểm chung", "Không giao", "Đồng tâm"),
                Q(6, "Hai đường tròn không giao nhau khi:", "cd.toan.9.ch07.b01.k03", CognitiveLevel.Apply,
                    "Không có điểm chung", "Có một điểm chung", "Có hai điểm chung", "Trùng khít")
            ])
    ];

    private static QuestionSpec Q(
        int index,
        string content,
        string knowledgeCode,
        CognitiveLevel cognitive,
        string correct,
        string wrongB,
        string wrongC,
        string wrongD) =>
        new(index, content, knowledgeCode, cognitive, correct, wrongB, wrongC, wrongD);

    private static StudentPersona[] Personas() =>
    [
        new(SeedConstants.Student1ProfileId, "Minh Anh", Persona.Excellent),
        new(SeedConstants.Student2ProfileId, "Bảo Khang", Persona.GoodWeakApply),
        new(SeedConstants.Student3ProfileId, "Thảo Vy", Persona.Improving),
        new(SeedConstants.SharedClassStudents[0].ProfileId, "Hoàng Phúc", Persona.AverageWeakChapters),
        new(SeedConstants.SharedClassStudents[1].ProfileId, "Ngọc Lan", Persona.Weak),
        new(SeedConstants.SharedClassStudents[2].ProfileId, "Quang Huy", Persona.FairAbsent),
        new(SeedConstants.SharedClassStudents[3].ProfileId, "Mai Chi", Persona.PartialOnly),
        new(SeedConstants.SharedClassStudents[4].ProfileId, "Đức Anh", Persona.StrongCh3WeakCh1),
        new(SeedConstants.SharedClassStudents[5].ProfileId, "Phương Linh", Persona.StableFair),
        new(SeedConstants.SharedClassStudents[6].ProfileId, "Gia Hân", Persona.None)
    ];

    private async Task EnsureExamAsync(
        ApplicationDbContext db,
        ExamSpec exam,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var assignmentId = SeedConstants.AssessmentDemoId(exam.Key);
        var existing = await db.Assignments
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(a => a.AssignmentId == assignmentId, cancellationToken);
        if (existing is not null)
        {
            existing.Description = exam.Description;
            await EnsureQuestionTagsAsync(db, exam, cancellationToken);
            return;
        }

        var submittedAnchor = now.Date.AddDays(-70 + exam.WeekOffset * 7);
        var assignment = new Assignment
        {
            AssignmentId = assignmentId,
            ClassId = SeedConstants.ClassToan9Id,
            // SessionId/LessonId filled by LinkDemoExamsToSessionsAsync.
            Title = exam.Title,
            Description = exam.Description,
            IsExam = true,
            AssignmentType = "Exam",
            AllowLateSubmission = false,
            AIGenerated = false,
            Deadline = submittedAnchor.AddDays(3),
            DurationMinutes = 30,
            TotalScore = exam.Questions.Length,
            CreatedByTeacherId = SeedConstants.TeacherProfileId,
            Status = AssignmentStatuses.Published,
            CreatedAt = submittedAnchor.AddDays(-2),
            CreatedByUserId = SeedConstants.TeacherUserId
        };

        foreach (var q in exam.Questions)
        {
            var questionId = SeedConstants.AssessmentDemoId($"{exam.Key}.q{q.Index}");
            var question = new AssignmentQuestion
            {
                QuestionId = questionId,
                AssignmentId = assignmentId,
                QuestionType = "MCQ",
                Content = q.Content,
                Score = 1m,
                OrderIndex = q.Index,
                CurriculumNodeId = CurriculumSeeder.IdFromCode(DemoCurriculumMap.ForDemoQuestion(exam.Key, q.Index, q.KnowledgeCode)),
                CognitiveLevel = q.Cognitive,
                TagSource = QuestionTagSource.Teacher,
                TagConfirmed = true,
                TagConfidence = 1.0m,
                CreatedAt = assignment.CreatedAt
            };

            question.Options.Add(Opt(exam.Key, q.Index, 'A', q.Correct, true, 1, assignment.CreatedAt));
            question.Options.Add(Opt(exam.Key, q.Index, 'B', q.WrongB, false, 2, assignment.CreatedAt));
            question.Options.Add(Opt(exam.Key, q.Index, 'C', q.WrongC, false, 3, assignment.CreatedAt));
            question.Options.Add(Opt(exam.Key, q.Index, 'D', q.WrongD, false, 4, assignment.CreatedAt));
            assignment.Questions.Add(question);
        }

        db.Assignments.Add(assignment);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "StudentAssessmentDemoSeeder: created exam {Key} ({AssignmentId}) with {Count} tagged MCQs.",
            exam.Key,
            assignmentId,
            exam.Questions.Length);
    }

    private static AssignmentQuestionOption Opt(
        string examKey,
        int qIndex,
        char letter,
        string content,
        bool isCorrect,
        int order,
        DateTime createdAt) =>
        new()
        {
            OptionId = SeedConstants.AssessmentDemoId($"{examKey}.q{qIndex}.opt{letter}"),
            QuestionId = SeedConstants.AssessmentDemoId($"{examKey}.q{qIndex}"),
            Content = content,
            IsCorrect = isCorrect,
            OrderIndex = order,
            CreatedAt = createdAt
        };

    private async Task EnsureQuestionTagsAsync(
        ApplicationDbContext db,
        ExamSpec exam,
        CancellationToken cancellationToken)
    {
        var assignmentId = SeedConstants.AssessmentDemoId(exam.Key);
        var questions = await db.AssignmentQuestions
            .IgnoreQueryFilters()
            .Where(q => q.AssignmentId == assignmentId)
            .ToListAsync(cancellationToken);
        var changed = false;
        foreach (var qSpec in exam.Questions)
        {
            var questionId = SeedConstants.AssessmentDemoId($"{exam.Key}.q{qSpec.Index}");
            var question = questions.FirstOrDefault(q => q.QuestionId == questionId);
            if (question is null)
            {
                continue;
            }

            var nodeId = CurriculumSeeder.IdFromCode(DemoCurriculumMap.ForDemoQuestion(exam.Key, qSpec.Index, qSpec.KnowledgeCode));
            if (question.TagConfirmed
                && question.CurriculumNodeId == nodeId
                && question.CognitiveLevel == qSpec.Cognitive)
            {
                continue;
            }

            question.CurriculumNodeId = nodeId;
            question.CognitiveLevel = qSpec.Cognitive;
            question.TagSource = QuestionTagSource.Teacher;
            question.TagConfirmed = true;
            question.TagConfidence = 1.0m;
            changed = true;
        }

        if (changed)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private async Task EnsureGradedAttemptsAsync(
        ApplicationDbContext db,
        ExamSpec[] exams,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var personas = Personas();
        foreach (var exam in exams)
        {
            var assignmentId = SeedConstants.AssessmentDemoId(exam.Key);
            var questions = await db.AssignmentQuestions
                .IgnoreQueryFilters()
                .Include(q => q.Options)
                .Where(q => q.AssignmentId == assignmentId && !q.IsDeleted)
                .OrderBy(q => q.OrderIndex)
                .ToListAsync(cancellationToken);
            if (questions.Count == 0)
            {
                continue;
            }

            var submittedAt = DateTime.SpecifyKind(
                now.Date.AddDays(-70 + exam.WeekOffset * 7).AddHours(10),
                DateTimeKind.Utc);
            var startedAt = submittedAt.AddMinutes(-22);
            var examIndex = exam.WeekOffset + 1;

            foreach (var student in personas)
            {
                if (student.Kind == Persona.None)
                {
                    continue;
                }

                if (student.Kind == Persona.PartialOnly && examIndex > 2)
                {
                    continue;
                }

                var attemptId = SeedConstants.AssessmentDemoId($"{exam.Key}.attempt.{student.ProfileId:N}");
                var exists = await db.AssignmentAttempts
                    .IgnoreQueryFilters()
                    .AnyAsync(a => a.AttemptId == attemptId, cancellationToken);
                if (exists)
                {
                    continue;
                }

                var attempt = new AssignmentAttempt
                {
                    AttemptId = attemptId,
                    AssignmentId = assignmentId,
                    StudentId = student.ProfileId,
                    StartedAt = startedAt,
                    SubmittedAt = submittedAt,
                    ExpiresAt = startedAt.AddMinutes(30),
                    Status = AttemptStatuses.Graded,
                    GradesPublishedAt = submittedAt.AddMinutes(5),
                    ConcurrencyToken = Guid.NewGuid(),
                    CreatedAt = startedAt
                };

                decimal earnedTotal = 0;
                foreach (var question in questions)
                {
                    var correctOption = question.Options.First(o => o.IsCorrect);
                    var wrongOption = question.Options.First(o => !o.IsCorrect);
                    var chapterCode = ChapterCodeFromKnowledge(
                        exam.Questions.First(q =>
                            SeedConstants.AssessmentDemoId($"{exam.Key}.q{q.Index}") == question.QuestionId)
                        .KnowledgeCode);
                    var cognitive = question.CognitiveLevel ?? CognitiveLevel.Recognize;
                    var correct = TryGetRevisedAnswerOverride(
                            student.ProfileId, exam.Key, question.OrderIndex, out var forced)
                        ? forced
                        : ShouldAnswerCorrect(
                            student.Kind,
                            examIndex,
                            cognitive,
                            chapterCode,
                            student.ProfileId,
                            question.QuestionId);
                    var selected = correct ? correctOption.OptionId : wrongOption.OptionId;
                    var score = correct ? question.Score : 0m;
                    earnedTotal += score;

                    attempt.StudentAnswers.Add(new StudentAnswer
                    {
                        AnswerId = SeedConstants.AssessmentDemoId(
                            $"{exam.Key}.answer.{student.ProfileId:N}.q{question.OrderIndex}"),
                        AttemptId = attemptId,
                        QuestionId = question.QuestionId,
                        SelectedOptionId = selected,
                        Score = score,
                        GradingStatus = GradingStatuses.TeacherConfirmed,
                        GradedBy = GradedByTypes.TeacherManual,
                        CreatedAt = startedAt
                    });
                }

                attempt.Score = earnedTotal;
                attempt.TeacherFeedback = PersonaFeedback(student.Kind, exam.Title) ?? exam.Title;
                db.AssignmentAttempts.Add(attempt);
            }

            await db.SaveChangesAsync(cancellationToken);
        }

        // Backfill feedback on older graded demo attempts.
        var demoAssignmentIds = exams.Select(e => SeedConstants.AssessmentDemoId(e.Key)).ToArray();
        var attemptsNeedingFeedback = await db.AssignmentAttempts
            .IgnoreQueryFilters()
            .Where(a =>
                demoAssignmentIds.Contains(a.AssignmentId)
                && !a.IsDeleted
                && a.Status == AttemptStatuses.Graded
                && (a.TeacherFeedback == null || a.TeacherFeedback == ""))
            .ToListAsync(cancellationToken);
        if (attemptsNeedingFeedback.Count > 0)
        {
            var personaByStudent = Personas().ToDictionary(p => p.ProfileId, p => p.Kind);
            var titleByAssignment = exams.ToDictionary(
                e => SeedConstants.AssessmentDemoId(e.Key),
                e => e.Title);
            foreach (var attempt in attemptsNeedingFeedback)
            {
                personaByStudent.TryGetValue(attempt.StudentId, out var persona);
                titleByAssignment.TryGetValue(attempt.AssignmentId, out var title);
                attempt.TeacherFeedback =
                    PersonaFeedback(persona, title ?? "bài kiểm tra")
                    ?? $"Đã chấm {title ?? "bài kiểm tra"}.";
            }

            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static string? PersonaFeedback(Persona persona, string examTitle) =>
        persona switch
        {
            Persona.Excellent => $"Làm tốt {examTitle}; giữ vững phong độ và thử thêm bài vận dụng.",
            Persona.GoodWeakApply => $"Nắm lý thuyết ổn ở {examTitle}; cần luyện thêm câu vận dụng.",
            Persona.Improving => $"Có tiến bộ ở {examTitle}; tiếp tục ôn đều các dạng đã học.",
            Persona.Weak => $"{examTitle}: còn nhiều lỗ hổng; ưu tiên ôn lại kiến thức nền.",
            Persona.None => null,
            _ => $"Đã chấm {examTitle}; theo dõi thêm các chủ đề còn yếu."
        };

    private static string ChapterCodeFromKnowledge(string knowledgeCode)
    {
        // cd.toan.9.ch01.b01.k01 → cd.toan.9.ch01
        var parts = knowledgeCode.Split('.');
        return parts.Length >= 4 ? string.Join('.', parts.Take(4)) : knowledgeCode;
    }

    /// <summary>
    /// Overrides from <c>Tham khảo/seed-assessment-detail-revised.csv</c> (GPT review 2026-11-05):
    /// softens Minh Anh perfect streak; gives Ngọc Lan a few Recognize wins.
    /// </summary>
    private static bool TryGetRevisedAnswerOverride(
        Guid studentId,
        string examKey,
        int questionIndex,
        out bool isCorrect)
    {
        // Minh Anh: avoid near-perfect Apply streak on later topics.
        if (studentId == SeedConstants.Student1ProfileId)
        {
            if (examKey == "a2" && questionIndex == 6) { isCorrect = false; return true; }
            if (examKey == "a10" && questionIndex == 6) { isCorrect = false; return true; }
        }

        // Ngọc Lan: keep Weak overall but allow some foundation Recognize items.
        if (studentId == SeedConstants.SharedClassStudents[1].ProfileId)
        {
            if (examKey == "a1" && questionIndex == 2) { isCorrect = true; return true; }
            if (examKey == "a2" && questionIndex == 1) { isCorrect = true; return true; }
            if (examKey == "a3" && questionIndex == 1) { isCorrect = true; return true; }
            if (examKey == "a5" && questionIndex == 1) { isCorrect = true; return true; }
            if (examKey == "a7" && questionIndex == 1) { isCorrect = true; return true; }
            if (examKey == "a10" && questionIndex == 1) { isCorrect = true; return true; }
        }

        isCorrect = false;
        return false;
    }

    private async Task ApplyRevisedAnswerOverridesAsync(
        ApplicationDbContext db,
        ExamSpec[] exams,
        CancellationToken cancellationToken)
    {
        var changed = 0;
        foreach (var exam in exams)
        {
            var assignmentId = SeedConstants.AssessmentDemoId(exam.Key);
            var questions = await db.AssignmentQuestions
                .IgnoreQueryFilters()
                .Include(q => q.Options)
                .Where(q => q.AssignmentId == assignmentId && !q.IsDeleted)
                .ToListAsync(cancellationToken);
            if (questions.Count == 0) continue;

            var attempts = await db.AssignmentAttempts
                .IgnoreQueryFilters()
                .Include(a => a.StudentAnswers)
                .Where(a => a.AssignmentId == assignmentId && !a.IsDeleted && a.Status == AttemptStatuses.Graded)
                .ToListAsync(cancellationToken);

            foreach (var attempt in attempts)
            {
                var attemptChanged = false;
                decimal earned = 0;
                foreach (var question in questions.OrderBy(q => q.OrderIndex))
                {
                    var answer = attempt.StudentAnswers.FirstOrDefault(a =>
                        a.QuestionId == question.QuestionId && !a.IsDeleted);
                    if (answer is null) continue;

                    if (!TryGetRevisedAnswerOverride(
                            attempt.StudentId, exam.Key, question.OrderIndex, out var wantCorrect))
                    {
                        earned += answer.Score ?? 0m;
                        continue;
                    }

                    var correctOption = question.Options.First(o => o.IsCorrect);
                    var wrongOption = question.Options.First(o => !o.IsCorrect);
                    var selected = wantCorrect ? correctOption.OptionId : wrongOption.OptionId;
                    var score = wantCorrect ? question.Score : 0m;
                    if (answer.SelectedOptionId != selected || answer.Score != score)
                    {
                        answer.SelectedOptionId = selected;
                        answer.Score = score;
                        attemptChanged = true;
                        changed++;
                    }

                    earned += score;
                }

                if (attemptChanged || attempt.Score != earned)
                {
                    attempt.Score = earned;
                }
            }
        }

        if (changed > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation(
                "StudentAssessmentDemoSeeder: applied {Count} revised answer overrides from GPT seed review.",
                changed);
        }
    }

    private static bool ShouldAnswerCorrect(
        Persona persona,
        int examIndex,
        CognitiveLevel cognitive,
        string chapterCode,
        Guid studentId,
        Guid questionId)
    {
        var p = persona switch
        {
            Persona.Excellent => Math.Min(0.97, 0.86 + examIndex * 0.012),
            Persona.GoodWeakApply => cognitive == CognitiveLevel.Apply
                ? (chapterCode.Contains("ch02", StringComparison.Ordinal) ? 0.45 : 0.58)
                : 0.90,
            Persona.Improving => examIndex <= 2 ? 0.52 : 0.82,
            Persona.AverageWeakChapters =>
                chapterCode.Contains("ch01", StringComparison.Ordinal) && examIndex == 3
                    ? 0.38
                    : chapterCode.Contains("ch02", StringComparison.Ordinal)
                        ? 0.42
                        : examIndex >= 5 ? 0.40 : 0.68,
            Persona.Weak => 0.32,
            Persona.FairAbsent => 0.70,
            Persona.PartialOnly => 0.85,
            Persona.StrongCh3WeakCh1 => chapterCode.Contains("ch05", StringComparison.Ordinal)
                ? 0.92
                : chapterCode.Contains("ch01", StringComparison.Ordinal) ? 0.40 : 0.72,
            Persona.StableFair => 0.72,
            _ => 0
        };

        p = Math.Clamp(p, 0.05, 0.97);
        return UnitRandom(studentId, questionId) < p;
    }

    private static double UnitRandom(Guid a, Guid b)
    {
        var bytes = a.ToByteArray().Concat(b.ToByteArray()).ToArray();
        var hash = SHA256.HashData(bytes);
        var value = BitConverter.ToUInt16(hash, 0);
        return value / (double)ushort.MaxValue;
    }

    /// <summary>
    /// Progress tab only lists assignments with SessionId. Attach a1–a10 to started Toán 9A sessions
    /// (one demo exam per session, in exam order).
    /// </summary>
    private async Task LinkDemoExamsToSessionsAsync(
        ApplicationDbContext db,
        ExamSpec[] exams,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var sessions = await db.ClassSessions
            .IgnoreQueryFilters()
            .Include(s => s.Lesson)
            .Where(s =>
                s.ClassId == SeedConstants.ClassToan9Id
                && !s.IsDeleted
                && s.Status != SessionStatus.Cancelled.ToString()
                && s.StartDateTime <= now)
            .OrderBy(s => s.StartDateTime)
            .Select(s => new
            {
                s.SessionId,
                s.StartDateTime,
                LessonId = s.Lesson != null ? (Guid?)s.Lesson.LessonId : null
            })
            .ToListAsync(cancellationToken);

        if (sessions.Count == 0)
        {
            logger.LogWarning("StudentAssessmentDemoSeeder: no started sessions to link demo exams.");
            return;
        }

        var linked = 0;
        var syncedAttempts = 0;
        for (var i = 0; i < exams.Length; i++)
        {
            var assignmentId = SeedConstants.AssessmentDemoId(exams[i].Key);
            var assignment = await db.Assignments
                .IgnoreQueryFilters()
                .SingleOrDefaultAsync(a => a.AssignmentId == assignmentId, cancellationToken);
            if (assignment is null)
            {
                continue;
            }

            var session = sessions[i % sessions.Count];
            if (assignment.SessionId != session.SessionId
                || assignment.LessonId != session.LessonId)
            {
                assignment.SessionId = session.SessionId;
                assignment.LessonId = session.LessonId;
                linked++;
            }

            // Align attempt timestamps with the session so overview chart matches progress tab.
            var submittedAt = DateTime.SpecifyKind(session.StartDateTime.AddHours(2), DateTimeKind.Utc);
            var attempts = await db.AssignmentAttempts
                .IgnoreQueryFilters()
                .Where(a => a.AssignmentId == assignmentId && !a.IsDeleted)
                .ToListAsync(cancellationToken);
            foreach (var attempt in attempts)
            {
                if (attempt.SubmittedAt == submittedAt
                    && attempt.GradesPublishedAt == submittedAt.AddMinutes(30))
                {
                    continue;
                }

                attempt.StartedAt = submittedAt.AddMinutes(-30);
                attempt.SubmittedAt = submittedAt;
                attempt.ExpiresAt = submittedAt.AddMinutes(5);
                attempt.GradesPublishedAt = submittedAt.AddMinutes(30);
                syncedAttempts++;
            }
        }

        if (linked > 0 || syncedAttempts > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation(
                "StudentAssessmentDemoSeeder: linked {Linked} demo exams; synced {Attempts} attempt timestamps to sessions.",
                linked,
                syncedAttempts);
        }
    }

    private async Task EnsureAttendanceForAssessmentAsync(
        ApplicationDbContext db,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var sessions = await db.ClassSessions
            .IgnoreQueryFilters()
            .Include(s => s.Lesson)
            .Where(s =>
                s.ClassId == SeedConstants.ClassToan9Id
                && !s.IsDeleted
                && s.Status != SessionStatus.Cancelled.ToString()
                && s.EndDateTime <= now
                && s.Lesson != null)
            .OrderBy(s => s.StartDateTime)
            .Select(s => new { s.SessionId, LessonId = s.Lesson!.LessonId })
            .ToListAsync(cancellationToken);

        if (sessions.Count == 0)
        {
            return;
        }

        var students = Personas().Select(p => p.ProfileId).ToArray();
        var quangHuy = SeedConstants.SharedClassStudents[2].ProfileId;
        var absentQuota = Math.Max(1, (int)Math.Ceiling(sessions.Count * 0.30));

        for (var i = 0; i < sessions.Count; i++)
        {
            var session = sessions[i];
            foreach (var studentId in students)
            {
                var desired = studentId == quangHuy && i < absentQuota
                    ? AttendanceStatus.Absent
                    : AttendanceStatus.Present;

                var existing = await db.Attendances
                    .IgnoreQueryFilters()
                    .FirstOrDefaultAsync(
                        a => a.LessonId == session.LessonId && a.StudentId == studentId,
                        cancellationToken)
                    ?? db.Attendances.Local.FirstOrDefault(a =>
                        a.LessonId == session.LessonId && a.StudentId == studentId);

                if (existing is not null)
                {
                    if (studentId == quangHuy
                        && existing.Status != desired.ToString())
                    {
                        existing.Status = desired.ToString();
                        existing.Reason = desired == AttendanceStatus.Absent
                            ? "Xin phép (seed demo)"
                            : null;
                        existing.IsDeleted = false;
                    }

                    continue;
                }

                db.Attendances.Add(new Attendance
                {
                    AttendanceId = AttendanceId(session.LessonId, studentId),
                    LessonId = session.LessonId,
                    StudentId = studentId,
                    Status = desired.ToString(),
                    Reason = desired == AttendanceStatus.Absent ? "Xin phép (seed demo)" : null,
                    CheckedAt = now,
                    CreatedAt = now,
                    IsDeleted = false
                });
            }
        }

        await db.SaveChangesAsync(cancellationToken);
    }

    private async Task EnsureStudentClassNotesAsync(
        ApplicationDbContext db,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var notes = new (Guid NoteId, Guid StudentId, string Title, string Content)[]
        {
            (
                SeedConstants.AssessmentDemoId("note.minh-anh"),
                SeedConstants.Student1ProfileId,
                "Học sinh xuất sắc",
                "Minh Anh nắm vững đại số, nên giao thêm bài vận dụng thực tế."
            ),
            (
                SeedConstants.AssessmentDemoId("note.thao-vy"),
                SeedConstants.Student3ProfileId,
                "Đang tiến bộ",
                "Thảo Vy cải thiện rõ sau khi ôn hệ phương trình; tiếp tục theo dõi."
            ),
            (
                SeedConstants.AssessmentDemoId("note.phuong-linh"),
                SeedConstants.SharedClassStudents[5].ProfileId,
                "Ổn định khá",
                "Phương Linh làm bài đều; khuyến khích luyện thêm bất phương trình."
            )
        };

        foreach (var note in notes)
        {
            var exists = await db.StudentClassNotes
                .IgnoreQueryFilters()
                .AnyAsync(n => n.NoteId == note.NoteId, cancellationToken);
            if (exists)
            {
                continue;
            }

            db.StudentClassNotes.Add(new StudentClassNote
            {
                NoteId = note.NoteId,
                ClassId = SeedConstants.ClassToan9Id,
                StudentId = note.StudentId,
                Title = note.Title,
                Content = note.Content,
                CreatedAt = now.AddDays(-3),
                IsDeleted = false
            });
        }
    }

    private static Guid AttendanceId(Guid lessonId, Guid studentId)
    {
        var left = lessonId.ToByteArray();
        var right = studentId.ToByteArray();
        for (var i = 0; i < 8; i++)
        {
            left[i] ^= right[i + 8];
        }

        left[6] = (byte)((left[6] & 0x0F) | 0x40);
        left[8] = (byte)((left[8] & 0x3F) | 0x80);
        return new Guid(left);
    }
}
