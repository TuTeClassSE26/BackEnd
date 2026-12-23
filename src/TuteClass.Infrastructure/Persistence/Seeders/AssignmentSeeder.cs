using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TuteClass.Domain.Enums;

namespace TuteClass.Infrastructure.Persistence.Seeders;

/// <summary>
/// Seeds a published MCQ exam on Toán 9A for student attempt demos.
/// Exam-import drafts are represented only by ExamImportReviewSeeder (no draft Assignment).
/// Idempotent: safe to re-run for targeted repairs without wiping user data.
/// </summary>
public sealed class AssignmentSeeder(ILogger<AssignmentSeeder> logger) : IDataSeeder
{
    public int Order => 60;

    public async Task SeedAsync(ApplicationDbContext db, CancellationToken cancellationToken)
    {
        var now = DateTime.UtcNow;
        await EnsurePublishedExamAsync(db, now, cancellationToken);
        await EnsurePublishedExamGradedAttemptsAsync(db, now, cancellationToken);
        await EnsureEssayExamWithStudentAnswerAsync(db, now, cancellationToken);
        await RepairEssayExamGradedAttemptsAsync(db, now, cancellationToken);
        await RepairEssayExamTagsAndFeedbackAsync(db, now, cancellationToken);
        await SyncSessionExamAttemptTimestampsAsync(db, cancellationToken);
        await RepairLegacySeedDraftAsync(db, cancellationToken);
    }

    /// <summary>
    /// Keep published/essay attempt times near their session so overview chart matches progress.
    /// </summary>
    private async Task SyncSessionExamAttemptTimestampsAsync(
        ApplicationDbContext db,
        CancellationToken cancellationToken)
    {
        var examIds = new[]
        {
            SeedConstants.SeedPublishedExamId,
            SeedConstants.SeedEssayExamId
        };
        var assignments = await db.Assignments
            .IgnoreQueryFilters()
            .Where(a => examIds.Contains(a.AssignmentId) && a.SessionId != null && !a.IsDeleted)
            .Select(a => new { a.AssignmentId, a.SessionId })
            .ToListAsync(cancellationToken);
        if (assignments.Count == 0)
        {
            return;
        }

        var sessionIds = assignments.Select(a => a.SessionId!.Value).Distinct().ToList();
        var sessionStarts = await db.ClassSessions
            .IgnoreQueryFilters()
            .Where(s => sessionIds.Contains(s.SessionId))
            .ToDictionaryAsync(s => s.SessionId, s => s.StartDateTime, cancellationToken);

        var changed = 0;
        foreach (var assignment in assignments)
        {
            if (!sessionStarts.TryGetValue(assignment.SessionId!.Value, out var start))
            {
                continue;
            }

            var submittedAt = DateTime.SpecifyKind(start.AddHours(2), DateTimeKind.Utc);
            var attempts = await db.AssignmentAttempts
                .IgnoreQueryFilters()
                .Where(a => a.AssignmentId == assignment.AssignmentId && !a.IsDeleted)
                .ToListAsync(cancellationToken);
            foreach (var attempt in attempts)
            {
                if (attempt.SubmittedAt == submittedAt
                    && attempt.GradesPublishedAt == submittedAt.AddMinutes(30))
                {
                    continue;
                }

                attempt.StartedAt = submittedAt.AddMinutes(-40);
                attempt.SubmittedAt = submittedAt;
                attempt.ExpiresAt = submittedAt.AddMinutes(15);
                attempt.GradesPublishedAt = submittedAt.AddMinutes(30);
                changed++;
            }
        }

        if (changed > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation(
                "AssignmentSeeder: synced {Count} published/essay attempt timestamps to sessions.",
                changed);
        }
    }

    private async Task EnsurePublishedExamAsync(
        ApplicationDbContext db,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var existing = await db.Assignments
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(
                a => a.AssignmentId == SeedConstants.SeedPublishedExamId,
                cancellationToken);

        if (existing is not null)
        {
            await RepairPublishedExamSessionLinkAsync(db, existing, cancellationToken);
            await RepairPublishedExamTagsAsync(db, cancellationToken);
            return;
        }

        var assignment = new Assignment
        {
            AssignmentId = SeedConstants.SeedPublishedExamId,
            ClassId = SeedConstants.ClassToan9Id,
            SessionId = SeedConstants.ScheduleTestEditableSessionId,
            LessonId = SeedConstants.ScheduleTestEditableLessonId,
            Title = "Kiểm tra 15 phút — Đại số lớp 9",
            Description = "Đề thi demo (3 câu MCQ). Học sinh Toán 9A dùng để test start / autosave / submit.",
            IsExam = true,
            AssignmentType = "Exam",
            AllowLateSubmission = false,
            AIGenerated = false,
            Deadline = now.AddDays(30),
            DurationMinutes = 45,
            TotalScore = 10.0m,
            CreatedByTeacherId = SeedConstants.TeacherProfileId,
            Status = AssignmentStatuses.Published,
            CreatedAt = now,
            CreatedByUserId = SeedConstants.TeacherUserId
        };

        AddMcq(
            assignment,
            SeedConstants.SeedPublishedExamQuestion1Id,
            orderIndex: 1,
            content: "Giá trị của biểu thức 2x + 3 khi x = 4 là:",
            score: 4.0m,
            options:
            [
                (SeedConstants.SeedPublishedExamQ1OptionAId, "11", true, 1),
                (SeedConstants.SeedPublishedExamQ1OptionBId, "8", false, 2),
                (SeedConstants.SeedPublishedExamQ1OptionCId, "7", false, 3),
                (SeedConstants.SeedPublishedExamQ1OptionDId, "14", false, 4)
            ],
            now,
            CurriculumSeeder.IdFromCode(DemoCurriculumMap.ToKntt("cd.toan.9.ch01.b01.k03")),
            CognitiveLevel.Apply);

        AddMcq(
            assignment,
            SeedConstants.SeedPublishedExamQuestion2Id,
            orderIndex: 2,
            content: "Nghiệm của phương trình 3x − 6 = 0 là:",
            score: 3.0m,
            options:
            [
                (SeedConstants.SeedPublishedExamQ2OptionAId, "x = 1", false, 1),
                (SeedConstants.SeedPublishedExamQ2OptionBId, "x = 2", true, 2),
                (SeedConstants.SeedPublishedExamQ2OptionCId, "x = 3", false, 3),
                (SeedConstants.SeedPublishedExamQ2OptionDId, "x = 6", false, 4)
            ],
            now,
            CurriculumSeeder.IdFromCode(DemoCurriculumMap.ToKntt("cd.toan.9.ch01.b01.k03")),
            CognitiveLevel.Apply);

        AddMcq(
            assignment,
            SeedConstants.SeedPublishedExamQuestion3Id,
            orderIndex: 3,
            content: "Trong các số sau, số nào là số chính phương?",
            score: 3.0m,
            options:
            [
                (SeedConstants.SeedPublishedExamQ3OptionAId, "12", false, 1),
                (SeedConstants.SeedPublishedExamQ3OptionBId, "18", false, 2),
                (SeedConstants.SeedPublishedExamQ3OptionCId, "16", true, 3),
                (SeedConstants.SeedPublishedExamQ3OptionDId, "20", false, 4)
            ],
            now,
            CurriculumSeeder.IdFromCode(DemoCurriculumMap.ToKntt("cd.toan.9.ch05.b01.k01")),
            CognitiveLevel.Recognize);

        db.Assignments.Add(assignment);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "AssignmentSeeder: published exam {AssignmentId} linked to session {SessionId}.",
            SeedConstants.SeedPublishedExamId,
            SeedConstants.ScheduleTestEditableSessionId);
    }

    private async Task EnsureEssayExamWithStudentAnswerAsync(
        ApplicationDbContext db,
        DateTime now,
        CancellationToken cancellationToken)
    {
        const string rawProblem1 = """
        Bài 1: Giả sử số ca cấp cứu ở một bệnh viện vào tối thứ Bảy là một biến ngẫu nhiên rời rạc $X$ có bảng phân bố xác suất như sau: $P(X=0)=0,12$, $P(X=1)=0,28$, $P(X=2)=0,31$, $P(X=3)=0,19$, $P(X=4)=0,08$, $P(X=5)=0,02$.
        a) Tính xác suất để xảy ra ít nhất một ca cấp cứu ở bệnh viện đó vào tối thứ Bảy.
        b) Biết rằng nếu có hơn 3 ca cấp cứu thì bệnh viện phải tăng cường thêm bác sĩ trực. Tính xác suất phải tăng cường bác sĩ trực vào tối thứ Bảy ở bệnh viện đó.
        c) Tính $E(X)$, $V(X)$ và $\sigma(X)$.
        """;

        const string rawProblem2 = """
        Bài 2: Số cuộc điện thoại gọi đến một trung tâm cứu hộ trong khoảng thời gian từ 12 giờ đến 13 giờ là một biến ngẫu nhiên rời rạc $X$ có bảng phân bố xác suất như sau: $P(X=0)=0,25$, $P(X=1)=0,2$, $P(X=2)=0,15$, $P(X=3)=0,15$, $P(X=4)=0,13$, $P(X=5)=0,12$.
        a) Tính xác suất để xảy ra ít nhất 2 cuộc gọi đến trung tâm cứu hộ đó.
        b) Tính xác suất để xảy ra nhiều nhất 3 cuộc gọi đến trung tâm cứu hộ đó.
        c) Tính $E(X)$, $V(X)$ và $\sigma(X)$.
        """;

        const string rawProblem3 = """
        Bài 3: Một túi gồm các tấm thẻ giống hệt nhau chỉ khác màu, trong đó có 10 tấm thẻ màu đỏ và 6 tấm thẻ màu xanh. Rút ngẫu nhiên đồng thời ra 3 tấm thẻ từ trong túi.
        a) Gọi $X$ là số thẻ đỏ trong ba thẻ rút ra. Lập bảng phân bố xác suất của $X$. Tính $E(X)$.
        b) Giả sử rút mỗi tấm thẻ màu đỏ được 5 điểm và rút mỗi tấm thẻ màu xanh được 8 điểm. Gọi $Y$ là số điểm thu được sau khi rút 3 tấm thẻ từ trong túi. Lập bảng phân bố xác suất của $Y$.
        """;

        const string rawProblem4 = """
        Bài 4: Hai xạ thủ An và Bình tập bắn một cách độc lập với nhau. Mỗi người thực hiện hai phát bắn một cách độc lập. Xác suất bắn trúng bia của An và của Bình trong mỗi phát bắn tương ứng là $0,4$ và $0,5$. Gọi $X$ là số phát bắn trúng bia của An, $Y$ là số phát bắn trúng bia của Bình.
        a) Lập bảng phân bố xác suất của $X$, $Y$.
        b) Tính $E(X)$, $E(Y)$, $V(X)$, $V(Y)$.
        """;

        const string rawProblem5 = """
        Bài 5: Trong một chiếc hộp có 10 quả cầu có kích thước và khối lượng giống nhau, trong đó có 4 quả ghi số 1; 3 quả ghi số 2; 2 quả ghi số 3 và 1 quả ghi số 4. Lấy ngẫu nhiên đồng thời hai quả cầu rồi cộng hai số trên hai quả cầu với nhau. Gọi $X$ là kết quả thu được. Lập bảng phân bố xác suất của $X$.
        """;

        // Student 1 (Minh Anh) Answers:
        // Q1: Consequential Error (Lỗi sai dây chuyền ở E(X)=2.0 -> V(X)=1.01 -> sigma(X)=1.005)
        const string s1AnswerQ1 = """
        a) Gọi E là biến cố: "Ít nhất một ca cấp cứu vào tối thứ Bảy".
        Biến cố đối: P(X=0) = 0,12.
        Xác suất để xảy ra ít nhất một ca:
        P(E) = 1 - P(X=0) = 1 - 0,12 = 0,88.

        b) B là biến cố: "Có hơn 3 ca cấp cứu" (ứng với X=4 hoặc X=5):
        P(B) = P(X=4) + P(X=5) = 0,08 + 0,02 = 0,1.

        c) Kì vọng của X:
        E(X) = 0*0,12 + 1*0,28 + 2*0,31 + 3*0,19 + 4*0,08 + 5*0,02 = 2,0.

        Phương sai của X:
        V(X) = (0^2*0,12 + 1^2*0,28 + 2^2*0,31 + 3^2*0,19 + 4^2*0,08 + 5^2*0,02) - [E(X)]^2
             = 5,01 - (2,0)^2 = 5,01 - 4,0 = 1,01.

        Độ lệch chuẩn:
        sigma(X) = sqrt(V(X)) = sqrt(1,01) ≈ 1,0050.
        """;

        // Q2 - Q5 for S1: Correct
        const string s1AnswerQ2 = """
        a) Biến cố E: "Ít nhất 2 cuộc gọi", biến cố đối là "Nhiều nhất 1 cuộc gọi":
        P(đối) = P(X=0) + P(X=1) = 0,25 + 0,2 = 0,45.
        => P(E) = 1 - 0,45 = 0,55.

        b) P(X <= 3) = P(X=0) + P(X=1) + P(X=2) + P(X=3) = 0,25 + 0,2 + 0,15 + 0,15 = 0,75.

        c) E(X) = 0*0,25 + 1*0,2 + 2*0,15 + 3*0,15 + 4*0,13 + 5*0,12 = 2,07.
        V(X) = 0^2*0,25 + 1^2*0,2 + 2^2*0,15 + 3^2*0,15 + 4^2*0,13 + 5^2*0,12 - (2,07)^2 = 7,23 - 4,2849 = 2,9451.
        sigma(X) = sqrt(2,9451) ≈ 1,7161.
        """;

        const string s1AnswerQ3 = """
        a) Không gian mẫu n(Omega) = C(16,3) = 560.
        X thuộc {0, 1, 2, 3}.
        P(X=0) = C(6,3)/560 = 20/560 = 1/28.
        P(X=1) = (C(10,1)*C(6,2))/560 = 150/560 = 15/56.
        P(X=2) = (C(10,2)*C(6,1))/560 = 270/560 = 27/56.
        P(X=3) = C(10,3)/560 = 120/560 = 3/14.
        E(X) = 0*(1/28) + 1*(15/56) + 2*(27/56) + 3*(3/14) = 105/56 = 1,875.

        b) Số điểm Y = 5*X + 8*(3-X) = 24 - 3X.
        Y thuộc {24, 21, 18, 15}.
        P(Y=24) = P(X=0) = 1/28.
        P(Y=21) = P(X=1) = 15/56.
        P(Y=18) = P(X=2) = 27/56.
        P(Y=15) = P(X=3) = 3/14.
        """;

        const string s1AnswerQ4 = """
        a) An: X thuộc {0, 1, 2}.
        P(X=0) = (1-0,4)^2 = 0,36.
        P(X=1) = 2*0,4*0,6 = 0,48.
        P(X=2) = 0,4^2 = 0,16.

        Bình: Y thuộc {0, 1, 2}.
        P(Y=0) = (1-0,5)^2 = 0,25.
        P(Y=1) = 2*0,5*0,5 = 0,50.
        P(Y=2) = 0,5^2 = 0,25.

        b) E(X) = 0*0,36 + 1*0,48 + 2*0,16 = 0,8.
        V(X) = 0^2*0,36 + 1^2*0,48 + 2^2*0,16 - 0,8^2 = 1,12 - 0,64 = 0,48.
        E(Y) = 0*0,25 + 1*0,5 + 2*0,25 = 1,0.
        V(Y) = 0^2*0,25 + 1^2*0,5 + 2^2*0,25 - 1,0^2 = 1,5 - 1,0 = 0,5.
        """;

        const string s1AnswerQ5 = """
        Tổng số cách chọn 2 quả: n(Omega) = C(10,2) = 45.
        X là tổng hai số, X thuộc {2, 3, 4, 5, 6, 7}.
        P(X=2) = C(4,2)/45 = 6/45 = 2/15.
        P(X=3) = (4*3)/45 = 12/45 = 4/15.
        P(X=4) = (4*2 + C(3,2))/45 = (8+3)/45 = 11/45.
        P(X=5) = (4*1 + 3*2)/45 = (4+6)/45 = 10/45 = 2/9.
        P(X=6) = (3*1 + C(2,2))/45 = (3+1)/45 = 4/45.
        P(X=7) = (2*1)/45 = 2/45.
        """;

        // Student 2 (Bảo Khang) Answers:
        // Q1: Calculation Error (Tính nhầm 5.01 - 3.5721 ra 1.5379)
        const string s2AnswerQ1 = """
        a) P(ít nhất 1 ca) = 1 - P(X=0) = 1 - 0,12 = 0,88.
        b) P(tăng cường BS) = P(X > 3) = P(X=4) + P(X=5) = 0,08 + 0,02 = 0,1.
        c) Ta có:
        E(X) = 0*0,12 + 1*0,28 + 2*0,31 + 3*0,19 + 4*0,08 + 5*0,02 = 1,89.
        V(X) = 0^2*0,12 + 1^2*0,28 + 2^2*0,31 + 3^2*0,19 + 4^2*0,08 + 5^2*0,02 - (1,89)^2
        V(X) = 5,01 - 3,5721 = 1,5379. (Tính nhầm phép trừ)
        sigma(X) = sqrt(1,5379) ≈ 1,2401.
        """;

        // Q2: Skipped Step (Bỏ sót bước tính độ lệch chuẩn sigma(X))
        const string s2AnswerQ2 = """
        a) P(X >= 2) = 1 - (P(X=0) + P(X=1)) = 1 - 0,45 = 0,55.
        b) P(X <= 3) = 0,25 + 0,2 + 0,15 + 0,15 = 0,75.
        c) E(X) = 2,07.
        V(X) = 7,23 - 2,07^2 = 2,9451.
        """;

        // Q3: Correct
        const string s2AnswerQ3 = s1AnswerQ3;

        // Q4: Calculation Error (E(X) đúng 0.8 nhưng bấm nhầm V(X)=0.58 thay vì 0.48)
        const string s2AnswerQ4 = """
        a) Bảng phân bố X: P(X=0)=0,36; P(X=1)=0,48; P(X=2)=0,16.
        Bảng phân bố Y: P(Y=0)=0,25; P(Y=1)=0,50; P(Y=2)=0,25.
        b) E(X) = 0,8.
        V(X) = 1,12 - 0,64 = 0,58.
        E(Y) = 1,0.
        V(Y) = 0,5.
        """;

        // Q5: Correct
        const string s2AnswerQ5 = s1AnswerQ5;

        // Student 3 (Thảo Vy) Answers:
        // Q1: Logic Error / Common Pitfall (Nhầm "ít nhất 1" là P(X=1), nhầm "hơn 3" là X>=3)
        const string s3AnswerQ1 = """
        a) Xác suất để xảy ra ít nhất một ca cấp cứu là:
        P(X = 1) = 0,28.

        b) Hơn 3 ca cấp cứu nghĩa là X >= 3:
        P(X >= 3) = P(X=3) + P(X=4) + P(X=5) = 0,19 + 0,08 + 0,02 = 0,29.

        c) E(X) = 0*0,12 + 1*0,28 + 2*0,31 + 3*0,19 + 4*0,08 + 5*0,02 = 1,89.
        V(X) = 5,01 - 1,89^2 = 1,4379.
        sigma(X) = sqrt(1,4379) ≈ 1,1991.
        """;

        // Q2: Logic Error / Pitfall (Nhầm "ít nhất 2" là X > 2 thay vì X >= 2)
        const string s3AnswerQ2 = """
        a) Xác suất ít nhất 2 cuộc gọi là X > 2:
        P(X > 2) = P(X=3) + P(X=4) + P(X=5) = 0,15 + 0,13 + 0,12 = 0,40.

        b) Xác suất nhiều nhất 3 cuộc gọi là X <= 3:
        P(X <= 3) = 0,25 + 0,2 + 0,15 + 0,15 = 0,75.

        c) E(X) = 2,07.
        V(X) = 2,9451.
        sigma(X) = 1,7161.
        """;

        // Q3: Common Pitfall (Quên tổ hợp khi tính Y, tính sai đổi biến)
        const string s3AnswerQ3 = """
        a) Không gian mẫu n(Omega) = C(16,3) = 560.
        P(X=0) = 20/560 = 1/28.
        P(X=1) = 150/560 = 15/56.
        P(X=2) = 270/560 = 27/56.
        P(X=3) = 120/560 = 3/14.
        E(X) = 1,875.

        b) Mỗi thẻ đỏ 5 điểm, thẻ xanh 8 điểm. Do đó Y = 5X + 8X = 13X.
        Y nhận các giá trị {0, 13, 26, 39}.
        """;

        // Q4: Common Pitfall (Quên hệ số 2 trong phép thử nhị thức phát bắn 1 trúng 1 trượt)
        const string s3AnswerQ4 = """
        a) An: Xác suất 1 trúng là P(X=1) = 0,4 * 0,6 = 0,24 (quên tính trường hợp trượt trước trúng sau).
        P(X=0) = 0,36; P(X=2) = 0,16.
        Bình: P(Y=1) = 0,5 * 0,5 = 0,25; P(Y=0) = 0,25; P(Y=2) = 0,25.
        b) E(X) = 1*0,24 + 2*0,16 = 0,56.
        E(Y) = 1*0,25 + 2*0,25 = 0,75.
        """;

        // Q5: Common Pitfall (Dùng 10^2 = 100 thay vì C(10,2) = 45 do nhầm lấy có hoàn lại)
        const string s3AnswerQ5 = """
        Số kết quả có thể khi lấy hai quả là 10 * 10 = 100.
        P(X=2) = 4*4 / 100 = 16/100 = 0,16.
        P(X=3) = (4*3 + 3*4)/100 = 24/100 = 0,24.
        P(X=4) = (4*2 + 2*4 + 3*3)/100 = 25/100 = 0,25.
        """;

        // Idempotent: do not wipe graded/demo progress on targeted repairs.
        var essayExists = await db.Assignments
            .IgnoreQueryFilters()
            .AnyAsync(a => a.AssignmentId == SeedConstants.SeedEssayExamId, cancellationToken);
        if (essayExists)
        {
            logger.LogInformation(
                "AssignmentSeeder: essay exam {AssignmentId} already present.",
                SeedConstants.SeedEssayExamId);
            return;
        }

        var assignment = new Assignment
        {
            AssignmentId = SeedConstants.SeedEssayExamId,
            ClassId = SeedConstants.ClassToan9Id,
            SessionId = SeedConstants.ScheduleTestEditableSessionId,
            LessonId = SeedConstants.ScheduleTestEditableLessonId,
            Title = "Kiểm tra Tự luận Toán 12 — Biến ngẫu nhiên rời rạc & Xác suất",
            Description = "Bài kiểm tra tự luận demo 5 câu để kiểm thử toàn diện AI RAG & Essay Grading.",
            IsExam = true,
            AssignmentType = "Exam",
            AllowLateSubmission = false,
            AIGenerated = false,
            Deadline = now.AddDays(30),
            DurationMinutes = 45,
            TotalScore = 10.0m,
            CreatedByTeacherId = SeedConstants.TeacherProfileId,
            Status = AssignmentStatuses.Published,
            CreatedAt = now,
            CreatedByUserId = SeedConstants.TeacherUserId
        };

        void AddQuestion(Guid qId, int order, string content, decimal score)
        {
            assignment.Questions.Add(new AssignmentQuestion
            {
                QuestionId = qId,
                AssignmentId = assignment.AssignmentId,
                QuestionType = "ESSAY",
                Content = content,
                Score = score,
                OrderIndex = order,
                CreatedAt = now
            });
        }

        AddQuestion(SeedConstants.SeedEssayExamQuestion1Id, 1, rawProblem1, 2.0m);
        AddQuestion(SeedConstants.SeedEssayExamQuestion2Id, 2, rawProblem2, 2.0m);
        AddQuestion(SeedConstants.SeedEssayExamQuestion3Id, 3, rawProblem3, 2.0m);
        AddQuestion(SeedConstants.SeedEssayExamQuestion4Id, 4, rawProblem4, 2.0m);
        AddQuestion(SeedConstants.SeedEssayExamQuestion5Id, 5, rawProblem5, 2.0m);

        void AddGradedAttempt(
            Guid attemptId,
            Guid studentProfileId,
            decimal totalScore,
            (Guid qId, Guid ansId, string text, decimal score)[] answers)
        {
            var att = new AssignmentAttempt
            {
                AttemptId = attemptId,
                AssignmentId = assignment.AssignmentId,
                StudentId = studentProfileId,
                StartedAt = now.AddMinutes(-40),
                SubmittedAt = now.AddMinutes(-5),
                ExpiresAt = now.AddMinutes(15),
                Score = totalScore,
                Status = AttemptStatuses.Graded,
                GradesPublishedAt = now.AddMinutes(-2),
                ConcurrencyToken = Guid.NewGuid(),
                CreatedAt = now.AddMinutes(-40)
            };

            foreach (var (qId, ansId, text, score) in answers)
            {
                att.StudentAnswers.Add(new StudentAnswer
                {
                    AnswerId = ansId,
                    AttemptId = att.AttemptId,
                    QuestionId = qId,
                    AnswerText = text,
                    Score = score,
                    Feedback = null,
                    AiSuggestedScore = null,
                    AiFeedbackJson = null,
                    GradingStatus = GradingStatuses.TeacherConfirmed,
                    GradedBy = GradedByTypes.TeacherManual,
                    CreatedAt = now.AddMinutes(-40)
                });
            }

            assignment.Attempts.Add(att);
        }

        AddGradedAttempt(SeedConstants.SeedEssayExamAttemptId, SeedConstants.Student1ProfileId, 8.5m,
        [
            (SeedConstants.SeedEssayExamQuestion1Id, SeedConstants.SeedEssayExamAnswer1Id, s1AnswerQ1, 2.0m),
            (SeedConstants.SeedEssayExamQuestion2Id, SeedConstants.SeedEssayExamAnswer2Id, s1AnswerQ2, 2.0m),
            (SeedConstants.SeedEssayExamQuestion3Id, SeedConstants.SeedEssayExamAnswer3Id, s1AnswerQ3, 1.5m),
            (SeedConstants.SeedEssayExamQuestion4Id, SeedConstants.SeedEssayExamAnswer4Id, s1AnswerQ4, 1.5m),
            (SeedConstants.SeedEssayExamQuestion5Id, SeedConstants.SeedEssayExamAnswer5Id, s1AnswerQ5, 1.5m)
        ]);

        AddGradedAttempt(SeedConstants.SeedEssayExamAttempt2Id, SeedConstants.Student2ProfileId, 6.5m,
        [
            (SeedConstants.SeedEssayExamQuestion1Id, SeedConstants.SeedEssayExamS2Answer1Id, s2AnswerQ1, 1.5m),
            (SeedConstants.SeedEssayExamQuestion2Id, SeedConstants.SeedEssayExamS2Answer2Id, s2AnswerQ2, 1.5m),
            (SeedConstants.SeedEssayExamQuestion3Id, SeedConstants.SeedEssayExamS2Answer3Id, s2AnswerQ3, 1.0m),
            (SeedConstants.SeedEssayExamQuestion4Id, SeedConstants.SeedEssayExamS2Answer4Id, s2AnswerQ4, 1.5m),
            (SeedConstants.SeedEssayExamQuestion5Id, SeedConstants.SeedEssayExamS2Answer5Id, s2AnswerQ5, 1.0m)
        ]);

        AddGradedAttempt(SeedConstants.SeedEssayExamAttempt3Id, SeedConstants.Student3ProfileId, 7.0m,
        [
            (SeedConstants.SeedEssayExamQuestion1Id, SeedConstants.SeedEssayExamS3Answer1Id, s3AnswerQ1, 1.5m),
            (SeedConstants.SeedEssayExamQuestion2Id, SeedConstants.SeedEssayExamS3Answer2Id, s3AnswerQ2, 1.5m),
            (SeedConstants.SeedEssayExamQuestion3Id, SeedConstants.SeedEssayExamS3Answer3Id, s3AnswerQ3, 1.5m),
            (SeedConstants.SeedEssayExamQuestion4Id, SeedConstants.SeedEssayExamS3Answer4Id, s3AnswerQ4, 1.0m),
            (SeedConstants.SeedEssayExamQuestion5Id, SeedConstants.SeedEssayExamS3Answer5Id, s3AnswerQ5, 1.5m)
        ]);

        db.Assignments.Add(assignment);
        await db.SaveChangesAsync(cancellationToken);
        logger.LogInformation(
            "AssignmentSeeder: seeded essay exam {AssignmentId} with 5 questions and 3 student attempts (15 answers).",
            assignment.AssignmentId);
    }

    private async Task RepairPublishedExamSessionLinkAsync(
        ApplicationDbContext db,
        Assignment existing,
        CancellationToken cancellationToken)
    {
        var changed = false;

        if (existing.SessionId != SeedConstants.ScheduleTestEditableSessionId)
        {
            existing.SessionId = SeedConstants.ScheduleTestEditableSessionId;
            changed = true;
            logger.LogInformation(
                "AssignmentSeeder: repaired SessionId on seed published exam {AssignmentId} → {SessionId}.",
                existing.AssignmentId,
                SeedConstants.ScheduleTestEditableSessionId);
        }

        if (existing.LessonId is null)
        {
            existing.LessonId = SeedConstants.ScheduleTestEditableLessonId;
            changed = true;
        }

        if (changed)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        else
        {
            logger.LogInformation("AssignmentSeeder: published exam already present with correct SessionId.");
        }
    }

    private async Task RepairPublishedExamTagsAsync(
        ApplicationDbContext db,
        CancellationToken cancellationToken)
    {
        var questions = await db.AssignmentQuestions
            .IgnoreQueryFilters()
            .Where(q => q.AssignmentId == SeedConstants.SeedPublishedExamId)
            .ToListAsync(cancellationToken);
        if (questions.Count == 0)
        {
            return;
        }

        var specs = new Dictionary<Guid, (Guid NodeId, CognitiveLevel Level)>
        {
            [SeedConstants.SeedPublishedExamQuestion1Id] =
                (CurriculumSeeder.IdFromCode(DemoCurriculumMap.ToKntt("cd.toan.9.ch01.b01.k03")), CognitiveLevel.Apply),
            [SeedConstants.SeedPublishedExamQuestion2Id] =
                (CurriculumSeeder.IdFromCode(DemoCurriculumMap.ToKntt("cd.toan.9.ch01.b01.k03")), CognitiveLevel.Apply),
            [SeedConstants.SeedPublishedExamQuestion3Id] =
                (CurriculumSeeder.IdFromCode(DemoCurriculumMap.ToKntt("cd.toan.9.ch05.b01.k01")), CognitiveLevel.Recognize)
        };

        var changed = false;
        foreach (var question in questions)
        {
            if (!specs.TryGetValue(question.QuestionId, out var spec))
            {
                continue;
            }

            if (question.TagConfirmed
                && question.CurriculumNodeId == spec.NodeId
                && question.CognitiveLevel == spec.Level)
            {
                continue;
            }

            question.CurriculumNodeId = spec.NodeId;
            question.CognitiveLevel = spec.Level;
            question.TagSource = QuestionTagSource.Teacher;
            question.TagConfirmed = true;
            question.TagConfidence = 1.0m;
            changed = true;
        }

        if (changed)
        {
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation(
                "AssignmentSeeder: repaired curriculum tags on published exam {AssignmentId}.",
                SeedConstants.SeedPublishedExamId);
        }
    }

    private async Task EnsurePublishedExamGradedAttemptsAsync(
        ApplicationDbContext db,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var questions = await db.AssignmentQuestions
            .IgnoreQueryFilters()
            .Include(q => q.Options)
            .Where(q => q.AssignmentId == SeedConstants.SeedPublishedExamId && !q.IsDeleted)
            .OrderBy(q => q.OrderIndex)
            .ToListAsync(cancellationToken);
        if (questions.Count == 0)
        {
            return;
        }

        // Drop leftover Expired/InProgress demo attempts so progress tab shows graded only.
        var stale = await db.AssignmentAttempts
            .IgnoreQueryFilters()
            .Include(a => a.StudentAnswers)
            .Where(a =>
                a.AssignmentId == SeedConstants.SeedPublishedExamId
                && !a.IsDeleted
                && a.Status != AttemptStatuses.Graded
                && (a.StudentId == SeedConstants.Student1ProfileId
                    || a.StudentId == SeedConstants.Student2ProfileId
                    || a.StudentId == SeedConstants.Student3ProfileId))
            .ToListAsync(cancellationToken);
        foreach (var attempt in stale)
        {
            attempt.IsDeleted = true;
            attempt.DeletedAt = now;
            foreach (var answer in attempt.StudentAnswers)
            {
                answer.IsDeleted = true;
                answer.DeletedAt = now;
            }
        }

        if (stale.Count > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
        }

        var specs = new (Guid AttemptId, Guid StudentId, Guid[] CorrectOptionIds)[]
        {
            // Minh Anh: full marks
            (
                SeedConstants.SeedPublishedExamAttemptStudent1Id,
                SeedConstants.Student1ProfileId,
                [
                    SeedConstants.SeedPublishedExamQ1OptionAId,
                    SeedConstants.SeedPublishedExamQ2OptionBId,
                    SeedConstants.SeedPublishedExamQ3OptionCId
                ]),
            // Bảo Khang: miss apply Q1
            (
                SeedConstants.SeedPublishedExamAttemptStudent2Id,
                SeedConstants.Student2ProfileId,
                [
                    SeedConstants.SeedPublishedExamQ1OptionBId,
                    SeedConstants.SeedPublishedExamQ2OptionBId,
                    SeedConstants.SeedPublishedExamQ3OptionCId
                ]),
            // Thảo Vy: miss recognize Q3
            (
                SeedConstants.SeedPublishedExamAttemptStudent3Id,
                SeedConstants.Student3ProfileId,
                [
                    SeedConstants.SeedPublishedExamQ1OptionAId,
                    SeedConstants.SeedPublishedExamQ2OptionBId,
                    SeedConstants.SeedPublishedExamQ3OptionAId
                ])
        };

        var created = 0;
        foreach (var (attemptId, studentId, selectedOptions) in specs)
        {
            var exists = await db.AssignmentAttempts
                .IgnoreQueryFilters()
                .AnyAsync(a => a.AttemptId == attemptId && !a.IsDeleted, cancellationToken);
            if (exists)
            {
                continue;
            }

            var submittedAt = now.AddDays(-20).AddHours(10);
            var attempt = new AssignmentAttempt
            {
                AttemptId = attemptId,
                AssignmentId = SeedConstants.SeedPublishedExamId,
                StudentId = studentId,
                StartedAt = submittedAt.AddMinutes(-20),
                SubmittedAt = submittedAt,
                ExpiresAt = submittedAt.AddMinutes(25),
                Status = AttemptStatuses.Graded,
                GradesPublishedAt = submittedAt.AddMinutes(5),
                ConcurrencyToken = Guid.NewGuid(),
                CreatedAt = submittedAt.AddMinutes(-20)
            };

            decimal earned = 0;
            for (var i = 0; i < questions.Count; i++)
            {
                var question = questions[i];
                var selected = selectedOptions[i];
                var correct = question.Options.First(o => o.IsCorrect).OptionId;
                var score = selected == correct ? question.Score : 0m;
                earned += score;
                attempt.StudentAnswers.Add(new StudentAnswer
                {
                    AnswerId = AssessmentDemoAnswerId(attemptId, question.QuestionId),
                    AttemptId = attemptId,
                    QuestionId = question.QuestionId,
                    SelectedOptionId = selected,
                    Score = score,
                    GradingStatus = GradingStatuses.TeacherConfirmed,
                    GradedBy = GradedByTypes.TeacherManual,
                    CreatedAt = submittedAt.AddMinutes(-20)
                });
            }

            attempt.Score = earned;
            db.AssignmentAttempts.Add(attempt);
            created++;
        }

        if (created > 0)
        {
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation(
                "AssignmentSeeder: created {Count} graded attempts for published exam {AssignmentId}.",
                created,
                SeedConstants.SeedPublishedExamId);
        }
    }

    private async Task RepairEssayExamGradedAttemptsAsync(
        ApplicationDbContext db,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var attempts = await db.AssignmentAttempts
            .IgnoreQueryFilters()
            .Include(a => a.StudentAnswers)
            .Where(a =>
                a.AssignmentId == SeedConstants.SeedEssayExamId
                && !a.IsDeleted
                && (a.AttemptId == SeedConstants.SeedEssayExamAttemptId
                    || a.AttemptId == SeedConstants.SeedEssayExamAttempt2Id
                    || a.AttemptId == SeedConstants.SeedEssayExamAttempt3Id))
            .ToListAsync(cancellationToken);
        if (attempts.Count == 0)
        {
            return;
        }

        var scoreByAnswer = new Dictionary<Guid, (Guid AttemptId, decimal Score)>
        {
            [SeedConstants.SeedEssayExamAnswer1Id] = (SeedConstants.SeedEssayExamAttemptId, 2.0m),
            [SeedConstants.SeedEssayExamAnswer2Id] = (SeedConstants.SeedEssayExamAttemptId, 2.0m),
            [SeedConstants.SeedEssayExamAnswer3Id] = (SeedConstants.SeedEssayExamAttemptId, 1.5m),
            [SeedConstants.SeedEssayExamAnswer4Id] = (SeedConstants.SeedEssayExamAttemptId, 1.5m),
            [SeedConstants.SeedEssayExamAnswer5Id] = (SeedConstants.SeedEssayExamAttemptId, 1.5m),
            [SeedConstants.SeedEssayExamS2Answer1Id] = (SeedConstants.SeedEssayExamAttempt2Id, 1.5m),
            [SeedConstants.SeedEssayExamS2Answer2Id] = (SeedConstants.SeedEssayExamAttempt2Id, 1.5m),
            [SeedConstants.SeedEssayExamS2Answer3Id] = (SeedConstants.SeedEssayExamAttempt2Id, 1.0m),
            [SeedConstants.SeedEssayExamS2Answer4Id] = (SeedConstants.SeedEssayExamAttempt2Id, 1.5m),
            [SeedConstants.SeedEssayExamS2Answer5Id] = (SeedConstants.SeedEssayExamAttempt2Id, 1.0m),
            [SeedConstants.SeedEssayExamS3Answer1Id] = (SeedConstants.SeedEssayExamAttempt3Id, 1.5m),
            [SeedConstants.SeedEssayExamS3Answer2Id] = (SeedConstants.SeedEssayExamAttempt3Id, 1.5m),
            [SeedConstants.SeedEssayExamS3Answer3Id] = (SeedConstants.SeedEssayExamAttempt3Id, 1.5m),
            [SeedConstants.SeedEssayExamS3Answer4Id] = (SeedConstants.SeedEssayExamAttempt3Id, 1.0m),
            [SeedConstants.SeedEssayExamS3Answer5Id] = (SeedConstants.SeedEssayExamAttempt3Id, 1.5m)
        };
        var totalByAttempt = new Dictionary<Guid, decimal>
        {
            [SeedConstants.SeedEssayExamAttemptId] = 8.5m,
            [SeedConstants.SeedEssayExamAttempt2Id] = 6.5m,
            [SeedConstants.SeedEssayExamAttempt3Id] = 7.0m
        };

        var changed = false;
        foreach (var attempt in attempts)
        {
            if (!totalByAttempt.TryGetValue(attempt.AttemptId, out var total))
            {
                continue;
            }

            if (attempt.Status != AttemptStatuses.Graded
                || attempt.Score != total
                || attempt.GradesPublishedAt is null)
            {
                attempt.Status = AttemptStatuses.Graded;
                attempt.Score = total;
                attempt.GradesPublishedAt ??= now.AddMinutes(-2);
                attempt.SubmittedAt ??= now.AddMinutes(-5);
                changed = true;
            }

            foreach (var answer in attempt.StudentAnswers.Where(a => !a.IsDeleted))
            {
                if (!scoreByAnswer.TryGetValue(answer.AnswerId, out var scored)
                    || scored.AttemptId != attempt.AttemptId)
                {
                    continue;
                }

                if (answer.Score == scored.Score
                    && answer.GradingStatus == GradingStatuses.TeacherConfirmed
                    && answer.GradedBy == GradedByTypes.TeacherManual)
                {
                    continue;
                }

                answer.Score = scored.Score;
                answer.GradingStatus = GradingStatuses.TeacherConfirmed;
                answer.GradedBy = GradedByTypes.TeacherManual;
                changed = true;
            }
        }

        if (changed)
        {
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation(
                "AssignmentSeeder: repaired graded status on essay exam {AssignmentId}.",
                SeedConstants.SeedEssayExamId);
        }
    }

    private static Guid AssessmentDemoAnswerId(Guid attemptId, Guid questionId) =>
        SeedConstants.AssessmentDemoId($"published-exam.answer.{attemptId:N}.{questionId:N}");

    /// <summary>
    /// Essay demo is Toán 12 probability — must not carry Toán 9 ch01/ch02 tags into
    /// Class Toán 9A mastery analytics (GPT seed review 2026-11-05). Keep teacher feedback only.
    /// </summary>
    private async Task RepairEssayExamTagsAndFeedbackAsync(
        ApplicationDbContext db,
        DateTime now,
        CancellationToken cancellationToken)
    {
        var questions = await db.AssignmentQuestions
            .IgnoreQueryFilters()
            .Where(q => q.AssignmentId == SeedConstants.SeedEssayExamId && !q.IsDeleted)
            .ToListAsync(cancellationToken);

        var changed = false;
        foreach (var question in questions)
        {
            if (!question.TagConfirmed
                && question.CurriculumNodeId is null
                && question.CognitiveLevel is null)
            {
                continue;
            }

            question.CurriculumNodeId = null;
            question.CognitiveLevel = null;
            question.TagSource = null;
            question.TagConfirmed = false;
            question.TagConfidence = null;
            changed = true;
        }

        var feedbackByAttempt = new Dictionary<Guid, string>
        {
            [SeedConstants.SeedEssayExamAttemptId] =
                "Bài làm khá vững; cần trình bày rõ hơn bước suy luận ở câu vận dụng.",
            [SeedConstants.SeedEssayExamAttempt2Id] =
                "Còn lệch ở bước tính xác suất; nên ôn lại công thức và kiểm tra kết quả.",
            [SeedConstants.SeedEssayExamAttempt3Id] =
                "Hay mắc lỗi tổ hợp/nhị thức; luyện thêm dạng đổi biến và không gian mẫu."
        };

        var attempts = await db.AssignmentAttempts
            .IgnoreQueryFilters()
            .Where(a =>
                a.AssignmentId == SeedConstants.SeedEssayExamId
                && !a.IsDeleted
                && feedbackByAttempt.Keys.Contains(a.AttemptId))
            .ToListAsync(cancellationToken);

        foreach (var attempt in attempts)
        {
            var feedback = feedbackByAttempt[attempt.AttemptId];
            if (string.Equals(attempt.TeacherFeedback, feedback, StringComparison.Ordinal))
            {
                continue;
            }

            attempt.TeacherFeedback = feedback;
            attempt.UpdatedAt = now;
            changed = true;
        }

        if (changed)
        {
            await db.SaveChangesAsync(cancellationToken);
            logger.LogInformation(
                "AssignmentSeeder: cleared Toán 9 tags on essay exam {AssignmentId} and synced teacher feedback.",
                SeedConstants.SeedEssayExamId);
        }
    }

    private async Task RepairLegacySeedDraftAsync(
        ApplicationDbContext db,
        CancellationToken cancellationToken)
    {
        var draft = await db.Assignments
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(
                a => a.AssignmentId == SeedConstants.SeedDraftAssignmentId,
                cancellationToken);

        var job = await db.ExamImportJobs
            .IgnoreQueryFilters()
            .SingleOrDefaultAsync(j => j.JobId == SeedConstants.SeedReviewJobId, cancellationToken);

        var changed = false;

        // Verified (or any non-Published) seed job still linked to the legacy Draft assignment.
        if (job is not null &&
            job.Status != ExamImportStatus.Published &&
            job.AssignmentId == SeedConstants.SeedDraftAssignmentId)
        {
            job.AssignmentId = null;
            changed = true;
            logger.LogInformation(
                "AssignmentSeeder: cleared legacy draft link from review job {JobId} (was status {Status}).",
                SeedConstants.SeedReviewJobId,
                job.Status);
        }

        if (draft is not null && !draft.IsDeleted)
        {
            draft.IsDeleted = true;
            draft.DeletedAt = DateTime.UtcNow;
            draft.DeletedByUserId = SeedConstants.TeacherUserId;
            changed = true;
            logger.LogInformation(
                "AssignmentSeeder: soft-deleted legacy seed draft assignment {AssignmentId}.",
                SeedConstants.SeedDraftAssignmentId);
        }

        if (changed)
        {
            await db.SaveChangesAsync(cancellationToken);
        }
    }

    private static void AddMcq(
        Assignment assignment,
        Guid questionId,
        int orderIndex,
        string content,
        decimal score,
        (Guid OptionId, string Content, bool IsCorrect, int OrderIndex)[] options,
        DateTime now,
        Guid? curriculumNodeId = null,
        CognitiveLevel? cognitiveLevel = null)
    {
        var question = new AssignmentQuestion
        {
            QuestionId = questionId,
            AssignmentId = assignment.AssignmentId,
            QuestionType = "MCQ",
            Content = content,
            Score = score,
            OrderIndex = orderIndex,
            CurriculumNodeId = curriculumNodeId,
            CognitiveLevel = cognitiveLevel,
            TagSource = curriculumNodeId is null ? null : QuestionTagSource.Teacher,
            TagConfirmed = curriculumNodeId is not null,
            TagConfidence = curriculumNodeId is null ? null : 1.0m,
            CreatedAt = now
        };

        foreach (var option in options)
        {
            question.Options.Add(new AssignmentQuestionOption
            {
                OptionId = option.OptionId,
                QuestionId = questionId,
                Content = option.Content,
                IsCorrect = option.IsCorrect,
                OrderIndex = option.OrderIndex,
                CreatedAt = now
            });
        }

        assignment.Questions.Add(question);
    }
}
