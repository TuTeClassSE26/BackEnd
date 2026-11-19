using System.Security.Cryptography;
using System.Text;

namespace TuteClass.Infrastructure.Persistence.Seeders;

public static class SeedConstants
{
    public const string CurrentVersion = "2026.11.10.1";

    /// <summary>All Toán 9A demo students join before the first seeded session (Aug 2026).</summary>
    public static readonly DateTime ClassToan9DemoJoinedAtUtc =
        new(2026, 8, 1, 0, 0, 0, DateTimeKind.Utc);

    public const string DemoPassword = "Password123!";

    public const string AdminEmail = "admin@tuteclass.local";
    public const string TeacherEmail = "teacher@tuteclass.local";
    public const string Student1Email = "student1@tuteclass.local";
    public const string Student2Email = "student2@tuteclass.local";
    public const string Student3Email = "student3@tuteclass.local";

    public static readonly Guid AdminUserId = Guid.Parse("11111111-1111-1111-1111-111111111101");
    public static readonly Guid TeacherUserId = Guid.Parse("11111111-1111-1111-1111-111111111102");
    public static readonly Guid Student1UserId = Guid.Parse("11111111-1111-1111-1111-111111111103");
    public static readonly Guid Student2UserId = Guid.Parse("11111111-1111-1111-1111-111111111104");
    public static readonly Guid Student3UserId = Guid.Parse("11111111-1111-1111-1111-111111111105");

    public static readonly Guid TeacherProfileId = Guid.Parse("22222222-2222-2222-2222-222222222201");

    // Paid Monthly grant for the demo teacher so AI exam import works without PayOS.
    public static readonly Guid SeedTeacherMonthlyOrderId = Guid.Parse("99999999-0000-0000-0000-000000000101");
    public static readonly Guid SeedTeacherMonthlySubscriptionId = Guid.Parse("99999999-0000-0000-0000-000000000102");
    public static readonly Guid SeedTeacherMonthlyRequestId = Guid.Parse("99999999-0000-0000-0000-000000000103");
    public const long SeedTeacherMonthlyOrderCode = 1;
    public const int SeedTeacherMonthlyAmountVnd = 1;
    public static readonly Guid Student1ProfileId = Guid.Parse("22222222-2222-2222-2222-222222222202");
    public static readonly Guid Student2ProfileId = Guid.Parse("22222222-2222-2222-2222-222222222203");
    public static readonly Guid Student3ProfileId = Guid.Parse("22222222-2222-2222-2222-222222222204");

    /// <summary>
    /// Học viên 4–10: vào Toán 9A và Anh giao tiếp ĐH (cùng Minh Anh, Bảo Khang, Thảo Vy → mỗi lớp 10).
    /// </summary>
    public static readonly DemoStudentSeed[] SharedClassStudents =
    [
        new(Guid.Parse("11111111-1111-1111-1111-111111111106"), Guid.Parse("22222222-2222-2222-2222-222222222205"), "Hoàng Phúc", "student4@tuteclass.local", "THCS Demo"),
        new(Guid.Parse("11111111-1111-1111-1111-111111111107"), Guid.Parse("22222222-2222-2222-2222-222222222206"), "Ngọc Lan", "student5@tuteclass.local", "THCS Demo"),
        new(Guid.Parse("11111111-1111-1111-1111-111111111108"), Guid.Parse("22222222-2222-2222-2222-222222222207"), "Quang Huy", "student6@tuteclass.local", "THCS Demo"),
        new(Guid.Parse("11111111-1111-1111-1111-111111111109"), Guid.Parse("22222222-2222-2222-2222-222222222208"), "Mai Chi", "student7@tuteclass.local", "THCS Demo"),
        new(Guid.Parse("11111111-1111-1111-1111-11111111110a"), Guid.Parse("22222222-2222-2222-2222-222222222209"), "Đức Anh", "student8@tuteclass.local", "THCS Demo"),
        new(Guid.Parse("11111111-1111-1111-1111-11111111110b"), Guid.Parse("22222222-2222-2222-2222-22222222220a"), "Phương Linh", "student9@tuteclass.local", "THCS Demo"),
        new(Guid.Parse("11111111-1111-1111-1111-11111111110c"), Guid.Parse("22222222-2222-2222-2222-22222222220b"), "Gia Hân", "student10@tuteclass.local", "THCS Demo")
    ];

    /// <summary>
    /// Học viên 11–20: chỉ thuộc Toán 9B. Không trùng sĩ số Toán 9A nên vẫn đổi lớp 9A → 9B được.
    /// </summary>
    public static readonly DemoStudentSeed[] ClassToan9BStudents =
    [
        new(Guid.Parse("11111111-1111-1111-1111-11111111110d"), Guid.Parse("22222222-2222-2222-2222-22222222220c"), "Khánh Vy", "student11@tuteclass.local", "THCS Demo"),
        new(Guid.Parse("11111111-1111-1111-1111-11111111110e"), Guid.Parse("22222222-2222-2222-2222-22222222220d"), "Minh Khoa", "student12@tuteclass.local", "THCS Demo"),
        new(Guid.Parse("11111111-1111-1111-1111-11111111110f"), Guid.Parse("22222222-2222-2222-2222-22222222220e"), "Hà My", "student13@tuteclass.local", "THCS Demo"),
        new(Guid.Parse("11111111-1111-1111-1111-111111111110"), Guid.Parse("22222222-2222-2222-2222-22222222220f"), "Tuấn Kiệt", "student14@tuteclass.local", "THCS Demo"),
        new(Guid.Parse("11111111-1111-1111-1111-111111111111"), Guid.Parse("22222222-2222-2222-2222-222222222210"), "Thanh Hà", "student15@tuteclass.local", "THCS Demo"),
        new(Guid.Parse("11111111-1111-1111-1111-111111111112"), Guid.Parse("22222222-2222-2222-2222-222222222211"), "Quốc Bảo", "student16@tuteclass.local", "THCS Demo"),
        new(Guid.Parse("11111111-1111-1111-1111-111111111113"), Guid.Parse("22222222-2222-2222-2222-222222222212"), "Lan Anh", "student17@tuteclass.local", "THCS Demo"),
        new(Guid.Parse("11111111-1111-1111-1111-111111111114"), Guid.Parse("22222222-2222-2222-2222-222222222213"), "Nhật Minh", "student18@tuteclass.local", "THCS Demo"),
        new(Guid.Parse("11111111-1111-1111-1111-111111111115"), Guid.Parse("22222222-2222-2222-2222-222222222214"), "Bảo Trâm", "student19@tuteclass.local", "THCS Demo"),
        new(Guid.Parse("11111111-1111-1111-1111-111111111116"), Guid.Parse("22222222-2222-2222-2222-222222222215"), "Hoàng Nam", "student20@tuteclass.local", "THCS Demo")
    ];

    public static IEnumerable<DemoStudentSeed> AdditionalDemoStudents =>
        SharedClassStudents.Concat(ClassToan9BStudents);

    public static readonly Guid SubjectToanId = Guid.Parse("33333333-3333-3333-3333-333333333301");
    public static readonly Guid SubjectLyId = Guid.Parse("33333333-3333-3333-3333-333333333302");
    public static readonly Guid SubjectHoaId = Guid.Parse("33333333-3333-3333-3333-333333333303");
    public static readonly Guid SubjectAnhId = Guid.Parse("33333333-3333-3333-3333-333333333304");
    public static readonly Guid SubjectVanId = Guid.Parse("33333333-3333-3333-3333-333333333305");
    public static readonly Guid SubjectSoHocId = Guid.Parse("33333333-3333-3333-3333-333333333306");
    public static readonly Guid SubjectDaiSoId = Guid.Parse("33333333-3333-3333-3333-333333333307");
    public static readonly Guid SubjectDaiSoVaGiaiTichId = Guid.Parse("33333333-3333-3333-3333-333333333308");
    public static readonly Guid SubjectGiaiTichId = Guid.Parse("33333333-3333-3333-3333-333333333309");
    public static readonly Guid SubjectHinhHocId = Guid.Parse("33333333-3333-3333-3333-333333333310");
    public static readonly Guid SubjectSinhHocId = Guid.Parse("33333333-3333-3333-3333-333333333311");
    public static readonly Guid SubjectLichSuId = Guid.Parse("33333333-3333-3333-3333-333333333312");
    public static readonly Guid SubjectDiaLyId = Guid.Parse("33333333-3333-3333-3333-333333333313");
    public static readonly Guid SubjectTinHocId = Guid.Parse("33333333-3333-3333-3333-333333333314");
    public static readonly Guid SubjectGdcdId = Guid.Parse("33333333-3333-3333-3333-333333333315");
    public static readonly Guid SubjectCongNgheId = Guid.Parse("33333333-3333-3333-3333-333333333316");
    public static readonly Guid SubjectKhacId = Guid.Parse("33333333-3333-3333-3333-333333333317");

    public static readonly Guid TextbookSeriesKnttId = Guid.Parse("c1c1c1c1-c1c1-c1c1-c1c1-c1c1c1c1c101");
    public static readonly Guid TextbookSeriesCanhDieuId = Guid.Parse("c1c1c1c1-c1c1-c1c1-c1c1-c1c1c1c1c102");
    public static readonly Guid TextbookSeriesChanTroiId = Guid.Parse("c1c1c1c1-c1c1-c1c1-c1c1-c1c1c1c1c103");

    public static readonly Guid TeacherSubjectToanId = Guid.Parse("44444444-4444-4444-4444-444444444401");
    public static readonly Guid TeacherSubjectAnhId = Guid.Parse("44444444-4444-4444-4444-444444444402");

    public static readonly Guid ClassToan9Id = Guid.Parse("55555555-5555-5555-5555-555555555501");
    public static readonly Guid ClassAnhUniversityId = Guid.Parse("55555555-5555-5555-5555-555555555502");
    public static readonly Guid ClassToan9BId = Guid.Parse("55555555-5555-5555-5555-555555555503");

    public static readonly Guid ClassStudentToanS1Id = Guid.Parse("66666666-6666-6666-6666-666666666601");
    public static readonly Guid ClassStudentToanS2Id = Guid.Parse("66666666-6666-6666-6666-666666666602");
    public static readonly Guid ClassStudentToanS3Id = Guid.Parse("66666666-6666-6666-6666-666666666605");
    public static readonly Guid ClassStudentAnhS1Id = Guid.Parse("66666666-6666-6666-6666-666666666603");
    public static readonly Guid ClassStudentAnhS3Id = Guid.Parse("66666666-6666-6666-6666-666666666604");

    public static readonly Guid ClassNoteToan1Id = Guid.Parse("77777777-7777-7777-7777-777777777701");
    public static readonly Guid ClassNoteToan2Id = Guid.Parse("77777777-7777-7777-7777-777777777702");
    public static readonly Guid ClassNoteToan3Id = Guid.Parse("77777777-7777-7777-7777-777777777703");

    public static readonly Guid ClassTodoTeacherToan1Id = Guid.Parse("88888888-8888-8888-8888-888888888801");
    public static readonly Guid ClassTodoTeacherToan2Id = Guid.Parse("88888888-8888-8888-8888-888888888802");
    public static readonly Guid ClassTodoStudent1Toan1Id = Guid.Parse("88888888-8888-8888-8888-888888888803");
    public static readonly Guid ClassTodoStudent1Toan2Id = Guid.Parse("88888888-8888-8888-8888-888888888804");

    public static readonly Guid PatternToan9AWeeknightsId = Guid.Parse("99999999-9999-9999-9999-999999999901");
    public static readonly Guid PatternToan9ASaturdayId = Guid.Parse("99999999-9999-9999-9999-999999999902");
    public static readonly Guid PatternAnhUniversityId = Guid.Parse("99999999-9999-9999-9999-999999999903");
    public static readonly Guid PatternRecurringEditId = Guid.Parse("99999999-9999-9999-9999-999999999904");

    public static readonly Guid ScheduleTestRecurringMonScheduledId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccc01");
    public static readonly Guid ScheduleTestRecurringWedScheduledId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccc02");
    public static readonly Guid ScheduleTestRecurringMonCompletedId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccc03");
    public static readonly Guid ScheduleTestRecurringWedProtectedLessonId = Guid.Parse("cccccccc-cccc-cccc-cccc-cccccccccc04");
    public static readonly Guid ScheduleTestRecurringProtectedLessonId = Guid.Parse("dddddddd-dddd-dddd-dddd-dddddddddd01");

    // Stable non-recurring sessions for Schedule Detail/Edit API verification.
    public static readonly Guid ScheduleTestEditableSessionId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa01");
    public static readonly Guid ScheduleTestNoLessonSessionId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa02");
    public static readonly Guid ScheduleTestCompletedSessionId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa03");
    public static readonly Guid ScheduleTestDeletedSessionId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa04");
    public static readonly Guid ScheduleTestOverlapBlockerSessionId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa05");
    public static readonly Guid ScheduleTestConvertToRecurringSessionId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa06");
    public static readonly Guid ScheduleTestCancelledSessionId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa07");
    public static readonly Guid ScheduleTestEditableLessonId = Guid.Parse("bbbbbbbb-bbbb-bbbb-bbbb-bbbbbbbbbb01");

    // Published exam for Student Exam API (Toán 9A — Minh Anh + Bảo Khang enrolled).
    public static readonly Guid SeedPublishedExamId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee01");
    public static readonly Guid SeedPublishedExamQuestion1Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee11");
    public static readonly Guid SeedPublishedExamQuestion2Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee12");
    public static readonly Guid SeedPublishedExamQuestion3Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee13");
    public static readonly Guid SeedPublishedExamQ1OptionAId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee21");
    public static readonly Guid SeedPublishedExamQ1OptionBId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee22");
    public static readonly Guid SeedPublishedExamQ1OptionCId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee23");
    public static readonly Guid SeedPublishedExamQ1OptionDId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee24");
    public static readonly Guid SeedPublishedExamQ2OptionAId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee31");
    public static readonly Guid SeedPublishedExamQ2OptionBId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee32");
    public static readonly Guid SeedPublishedExamQ2OptionCId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee33");
    public static readonly Guid SeedPublishedExamQ2OptionDId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee34");
    public static readonly Guid SeedPublishedExamQ3OptionAId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee41");
    public static readonly Guid SeedPublishedExamQ3OptionBId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee42");
    public static readonly Guid SeedPublishedExamQ3OptionCId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee43");
    public static readonly Guid SeedPublishedExamQ3OptionDId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee44");

    // Graded demo attempts for published 15' MCQ (progress tab + assessment).
    public static readonly Guid SeedPublishedExamAttemptStudent1Id =
        AssessmentDemoId("published-exam.attempt.minh-anh");
    public static readonly Guid SeedPublishedExamAttemptStudent2Id =
        AssessmentDemoId("published-exam.attempt.bao-khang");
    public static readonly Guid SeedPublishedExamAttemptStudent3Id =
        AssessmentDemoId("published-exam.attempt.thao-vy");

    // Legacy draft Assignment ID — no longer seeded; kept for repair/soft-delete only.
    public static readonly Guid SeedDraftAssignmentId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee02");
    public static readonly Guid SeedDraftAssignmentQuestion1Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee51");
    public static readonly Guid SeedDraftAssignmentQuestion2Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee52");
    public static readonly Guid SeedDraftAssignmentQuestion3Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee53");
    public static readonly Guid SeedDraftAssignmentQ1OptionAId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee61");
    public static readonly Guid SeedDraftAssignmentQ1OptionBId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee62");
    public static readonly Guid SeedDraftAssignmentQ1OptionCId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee63");
    public static readonly Guid SeedDraftAssignmentQ1OptionDId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee64");
    public static readonly Guid SeedDraftAssignmentQ2OptionAId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee71");
    public static readonly Guid SeedDraftAssignmentQ2OptionBId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee72");
    public static readonly Guid SeedDraftAssignmentQ2OptionCId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee73");
    public static readonly Guid SeedDraftAssignmentQ2OptionDId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee74");
    public static readonly Guid SeedDraftAssignmentQ3OptionAId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee81");
    public static readonly Guid SeedDraftAssignmentQ3OptionBId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee82");
    public static readonly Guid SeedDraftAssignmentQ3OptionCId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee83");
    public static readonly Guid SeedDraftAssignmentQ3OptionDId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee84");

    public static readonly Guid SeedReviewJobId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffff01");
    public static readonly Guid SeedReviewDocumentId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffff02");
    public static readonly Guid SeedReviewQuestion1Id = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffff11");
    public static readonly Guid SeedReviewQuestion2Id = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffff12");
    public static readonly Guid SeedReviewQuestion3Id = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffff13");
    public static readonly Guid SeedReviewQ1OptionAId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffff21");
    public static readonly Guid SeedReviewQ1OptionBId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffff22");
    public static readonly Guid SeedReviewQ1OptionCId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffff23");
    public static readonly Guid SeedReviewQ1OptionDId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffff24");
    public static readonly Guid SeedReviewQ2OptionAId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffff31");
    public static readonly Guid SeedReviewQ2OptionBId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffff32");
    public static readonly Guid SeedReviewQ2OptionCId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffff33");
    public static readonly Guid SeedReviewQ2OptionDId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffff34");
    public static readonly Guid SeedReviewQ3OptionAId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffff41");
    public static readonly Guid SeedReviewQ3OptionBId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffff42");
    public static readonly Guid SeedReviewQ3OptionCId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffff43");
    public static readonly Guid SeedReviewQ3OptionDId = Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffff44");

    // Essay Demo Exam (STEM Math 12 - On-Demand AI Grading)
    public static readonly Guid SeedEssayExamId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee03");
    public static readonly Guid SeedEssayExamQuestion1Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee91");
    public static readonly Guid SeedEssayExamQuestion2Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee92");
    public static readonly Guid SeedEssayExamQuestion3Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee93");
    public static readonly Guid SeedEssayExamQuestion4Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee94");
    public static readonly Guid SeedEssayExamQuestion5Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee95");

    // Student 1 (Minh Anh) - Attempt & Answers (Tests: Correct + Consequential Error)
    public static readonly Guid SeedEssayExamAttemptId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeea1");
    public static readonly Guid SeedEssayExamAnswer1Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeea2");
    public static readonly Guid SeedEssayExamAnswer2Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeea3");
    public static readonly Guid SeedEssayExamAnswer3Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeea4");
    public static readonly Guid SeedEssayExamAnswer4Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeea5");
    public static readonly Guid SeedEssayExamAnswer5Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeea6");

    // Student 2 (Bảo Khang) - Attempt & Answers (Tests: Calculation Error + Skipped Step)
    public static readonly Guid SeedEssayExamAttempt2Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee04");
    public static readonly Guid SeedEssayExamS2Answer1Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee05");
    public static readonly Guid SeedEssayExamS2Answer2Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee06");
    public static readonly Guid SeedEssayExamS2Answer3Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee07");
    public static readonly Guid SeedEssayExamS2Answer4Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee08");
    public static readonly Guid SeedEssayExamS2Answer5Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee09");

    // Student 3 (Thảo Vy) - Attempt & Answers (Tests: Logic Error / Common Pitfalls)
    public static readonly Guid SeedEssayExamAttempt3Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeb1");
    public static readonly Guid SeedEssayExamS3Answer1Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeb2");
    public static readonly Guid SeedEssayExamS3Answer2Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeb3");
    public static readonly Guid SeedEssayExamS3Answer3Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeb4");
    public static readonly Guid SeedEssayExamS3Answer4Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeb5");
    public static readonly Guid SeedEssayExamS3Answer5Id = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeeeb6");

    /// <summary>
    /// Deterministic GUID for student-assessment demo rows (assignments, questions, attempts, notes).
    /// Prefix keeps them distinct from curriculum <c>IdFromCode</c> hashes.
    /// </summary>
    public static Guid AssessmentDemoId(string key)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes("tuteclass-assessment-demo:" + key));
        var bytes = hash[..16];
        bytes[6] = (byte)((bytes[6] & 0x0F) | 0x40);
        bytes[8] = (byte)((bytes[8] & 0x3F) | 0x80);
        return new Guid(bytes);
    }

    public static readonly Guid[] SeedAssessmentDemoAssignmentIds =
    [
        AssessmentDemoId("a1"),
        AssessmentDemoId("a2"),
        AssessmentDemoId("a3"),
        AssessmentDemoId("a4"),
        AssessmentDemoId("a5"),
        AssessmentDemoId("a6"),
        AssessmentDemoId("a7"),
        AssessmentDemoId("a8"),
        AssessmentDemoId("a9"),
        AssessmentDemoId("a10")
    ];

    /// <summary>Tagged Toán 9 essay exam for taxonomy error analytics demos.</summary>
    public static readonly Guid SeedTaxonomyEssayAssignmentId = AssessmentDemoId("essay-ch01");

    public static readonly Guid[] SeedStudentClassNoteIds =
    [
        AssessmentDemoId("note.minh-anh"),
        AssessmentDemoId("note.thao-vy"),
        AssessmentDemoId("note.phuong-linh")
    ];

    public static readonly Guid[] SeedAssignmentIds =
    [
        SeedPublishedExamId,
        SeedEssayExamId,
        ..SeedAssessmentDemoAssignmentIds,
        SeedTaxonomyEssayAssignmentId
    ];

    public static readonly Guid[] SeedAssignmentQuestionIds =
    [
        SeedPublishedExamQuestion1Id,
        SeedPublishedExamQuestion2Id,
        SeedPublishedExamQuestion3Id,
        SeedEssayExamQuestion1Id,
        SeedEssayExamQuestion2Id,
        SeedEssayExamQuestion3Id,
        SeedEssayExamQuestion4Id,
        SeedEssayExamQuestion5Id
    ];

    public static readonly Guid[] SeedExamImportJobIds =
    [
        SeedReviewJobId
    ];

    public static readonly Guid[] SeedScheduleTestSessionIds =
    [
        ScheduleTestEditableSessionId,
        ScheduleTestNoLessonSessionId,
        ScheduleTestCompletedSessionId,
        ScheduleTestDeletedSessionId,
        ScheduleTestOverlapBlockerSessionId,
        ScheduleTestConvertToRecurringSessionId,
        ScheduleTestCancelledSessionId
    ];

    public static readonly Guid[] SeedPatternIds =
    [
        PatternToan9AWeeknightsId,
        PatternToan9ASaturdayId,
        PatternAnhUniversityId,
        PatternRecurringEditId
    ];

    public static readonly Guid[] SeedClassNoteIds =
    [
        ClassNoteToan1Id,
        ClassNoteToan2Id,
        ClassNoteToan3Id
    ];

    public static readonly Guid[] SeedClassTodoIds =
    [
        ClassTodoTeacherToan1Id,
        ClassTodoTeacherToan2Id,
        ClassTodoStudent1Toan1Id,
        ClassTodoStudent1Toan2Id
    ];

    public static readonly Guid[] SeedUserIds =
    [
        AdminUserId,
        TeacherUserId,
        Student1UserId,
        Student2UserId,
        Student3UserId,
        ..AdditionalDemoStudents.Select(s => s.UserId)
    ];

    public static readonly Guid[] SeedSubjectIds =
    [
        SubjectToanId,
        SubjectLyId,
        SubjectHoaId,
        SubjectAnhId,
        SubjectVanId,
        SubjectSoHocId,
        SubjectDaiSoId,
        SubjectDaiSoVaGiaiTichId,
        SubjectGiaiTichId,
        SubjectHinhHocId,
        SubjectSinhHocId,
        SubjectLichSuId,
        SubjectDiaLyId,
        SubjectTinHocId,
        SubjectGdcdId,
        SubjectCongNgheId,
        SubjectKhacId
    ];

    public static readonly Guid[] SeedClassIds =
    [
        ClassToan9Id,
        ClassAnhUniversityId,
        ClassToan9BId
    ];

    public static readonly string[] SeedEmails =
    [
        AdminEmail,
        TeacherEmail,
        Student1Email,
        Student2Email,
        Student3Email,
        ..AdditionalDemoStudents.Select(s => s.Email)
    ];
}

public readonly record struct DemoStudentSeed(
    Guid UserId,
    Guid ProfileId,
    string FullName,
    string Email,
    string School);
