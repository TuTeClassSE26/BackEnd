using System.Net;
using TuteClass.IntegrationTests.Infrastructure;

namespace TuteClass.IntegrationTests.Tests;

/// <summary>
/// Module 5 - Assignment Management (phần không dùng AI) + Learning Progress (xem điểm).
/// Dùng bài kiểm tra MCQ đã seed: SeedPublishedExamId trên lớp Toán 9A (docs/DATABASE_SEEDING.md §6.11).
/// Tạo đề mới đi qua Exam Import (AI/OCR) nên được test riêng trên bản deploy.
/// Lưu ý: mỗi học sinh chỉ làm 1 lần; test chọn học sinh Toán 9A còn "NotStarted".
/// Chạy lại trên cùng DB có thể hết học sinh → reset stack bằng `down -v`.
/// </summary>
[Trait("Module", "Assignment Management")]
public sealed class AssignmentManagementTests
{
    private static readonly Guid ExamId = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee01");
    private static readonly Guid Q1 = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee11"); // đúng: ...21 (4 điểm)
    private static readonly Guid Q2 = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee12"); // đúng: ...32 (3 điểm)
    private static readonly Guid Q3 = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee13"); // đúng: ...43 (3 điểm)
    private static readonly Guid Q1Correct = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee21");
    private static readonly Guid Q2Correct = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee32");
    private static readonly Guid Q3Wrong = Guid.Parse("eeeeeeee-eeee-eeee-eeee-eeeeeeeeee41");
    private static readonly Guid ClassToan9A = Guid.Parse("55555555-5555-5555-5555-555555555501");

    // student4..9 dành cho integration test; student6 để lại cho system test.
    private static readonly string[] Candidates = ["student4", "student5", "student7", "student8", "student9"];

    private static async Task<ApiClient> NextFreshStudentAsync()
    {
        foreach (var s in Candidates)
        {
            var c = await ApiClient.LoginAsync($"{s}@tuteclass.local");
            var exam = (await c.GetAsync($"/api/student/exams/{ExamId}")).ShouldBe(HttpStatusCode.OK);
            if (exam["attemptStatus"]?.GetValue<string>() == "NotStarted") return c;
            c.Dispose();
        }
        throw new InvalidOperationException("Hết học sinh chưa làm bài seed. Reset stack test: docker compose -f docker-compose.test.yml -p tuteclass-test down -v");
    }

    [Fact, Trait("TC", "TCMS-ASSIGN-01")]
    public async Task Student_Sees_Published_Exam_In_List()
    {
        using var student = await ApiClient.LoginAsync(TestEnv.Student1Email);
        var list = (await student.GetAsync("/api/student/exams")).ShouldBe(HttpStatusCode.OK).AsArray();
        list.Select(x => x!["examId"]!.GetValue<string>()).Should().Contain(ExamId.ToString());
    }

    [Fact, Trait("TC", "TCMS-ASSIGN-01")]
    public async Task Teacher_Lists_Assignments_Of_Class()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var list = (await teacher.GetAsync($"/api/assignments?classId={ClassToan9A}")).ShouldBe(HttpStatusCode.OK).AsArray();
        list.Select(x => x!["assignmentId"]!.GetValue<string>()).Should().Contain(ExamId.ToString());
    }

    [Fact, Trait("TC", "TCMS-ASSIGN-02")]
    public async Task Student_Views_Exam_Detail()
    {
        using var student = await ApiClient.LoginAsync(TestEnv.Student1Email);
        var exam = (await student.GetAsync($"/api/student/exams/{ExamId}")).ShouldBe(HttpStatusCode.OK);
        exam["questionCount"]!.GetValue<int>().Should().Be(3);
        exam["totalScore"]!.GetValue<decimal>().Should().Be(10m);
    }

    [Fact, Trait("TC", "TCMS-ASSIGN-02")]
    public async Task Student_Not_In_Class_Cannot_View_Exam()
    {
        using var outsider = await ApiClient.LoginAsync("student15@tuteclass.local"); // lớp Toán 9B
        var res = await outsider.GetAsync($"/api/student/exams/{ExamId}");
        ((int)res.Status).Should().BeOneOf(403, 404);
    }

    [Fact, Trait("TC", "TCMS-ASSIGN-02")]
    public async Task Teacher_Cannot_Call_Student_Exam_Api()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        (await teacher.GetAsync("/api/student/exams")).ShouldBe(HttpStatusCode.Forbidden);
    }

    /// <summary>
    /// Luồng đầy đủ: bắt đầu làm bài → lưu đáp án → nộp → MCQ tự chấm → giáo viên xem danh sách bài nộp
    /// → chấm lại điểm/nhận xét → dữ liệu lưu đúng trong DB.
    /// </summary>
    [Fact, Trait("TC", "TCMS-ASSIGN-03")]
    public async Task Start_Answer_Submit_Then_Auto_Grade_Mcq()
    {
        using var student = await NextFreshStudentAsync();
        var attemptId = (await student.PostAsync($"/api/student/exams/{ExamId}/attempts")).ShouldBe(HttpStatusCode.OK)["attemptId"]!.GetValue<string>();

        // Bắt đầu lần 2 khi đang làm: phải trả lại cùng attempt (không tạo bản mới)
        var again = (await student.PostAsync($"/api/student/exams/{ExamId}/attempts")).ShouldBeSuccess();
        again.Body!["attemptId"]!.GetValue<string>().Should().Be(attemptId);

        (await student.PutAsync($"/api/student/attempts/{attemptId}/answers/{Q1}", new { selectedOptionId = Q1Correct })).ShouldBe(HttpStatusCode.OK);
        (await student.PutAsync($"/api/student/attempts/{attemptId}/answers/{Q2}", new { selectedOptionId = Q2Correct })).ShouldBe(HttpStatusCode.OK);
        (await student.PutAsync($"/api/student/attempts/{attemptId}/answers/{Q3}", new { selectedOptionId = Q3Wrong })).ShouldBe(HttpStatusCode.OK);

        var saved = (await student.GetAsync($"/api/student/attempts/{attemptId}")).ShouldBe(HttpStatusCode.OK);
        saved["savedAnswers"]!.AsArray().Should().HaveCount(3, "đáp án phải được autosave");

        (await student.PostAsync($"/api/student/attempts/{attemptId}/submit")).ShouldBe(HttpStatusCode.OK);

        (await TestDb.ScalarAsync<decimal>("""SELECT "Score" FROM "AssignmentAttempts" WHERE "AttemptId" = @a""", ("a", Guid.Parse(attemptId))))
            .Should().Be(7m, "4 + 3 điểm cho 2 câu đúng");

        // Sau khi nộp không được sửa đáp án
        var late = await student.PutAsync($"/api/student/attempts/{attemptId}/answers/{Q3}", new { selectedOptionId = Q3Wrong });
        ((int)late.Status).Should().BeOneOf(400, 409);
    }

    [Fact, Trait("TC", "TCMS-ASSIGN-04")]
    public async Task Teacher_Sees_Submission_And_Mcq_Score_Is_Not_Overridable()
    {
        using var student = await NextFreshStudentAsync();
        var attemptId = Guid.Parse((await student.PostAsync($"/api/student/exams/{ExamId}/attempts")).ShouldBe(HttpStatusCode.OK)["attemptId"]!.GetValue<string>());
        (await student.PutAsync($"/api/student/attempts/{attemptId}/answers/{Q1}", new { selectedOptionId = Q1Correct })).ShouldBe(HttpStatusCode.OK);
        (await student.PostAsync($"/api/student/attempts/{attemptId}/submit")).ShouldBe(HttpStatusCode.OK);

        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var grading = (await teacher.GetAsync($"/api/assignments/{ExamId}/grading")).ShouldBe(HttpStatusCode.OK);
        var row = grading["students"]!.AsArray().Single(s => s!["attemptId"]?.GetValue<string>() == attemptId.ToString())!;
        row["finalScore"]!.GetValue<decimal>().Should().Be(4m);

        // Điểm câu trắc nghiệm do hệ thống chấm: giáo viên gửi điểm khác thì bị bỏ qua, chỉ lưu nhận xét chung.
        (await teacher.PutAsync($"/api/assignments/{ExamId}/attempts/{attemptId}/grades", new
        {
            generalComment = "Cần ôn lại chương 1",
            questionGrades = new[] { new { questionId = Q2, score = (decimal?)3m, comment = "x" } },
            expectedVersion = Guid.Parse(row["version"]!.GetValue<string>()),
        })).ShouldBe(HttpStatusCode.OK);
        (await TestDb.ScalarAsync<decimal>("""SELECT "Score" FROM "AssignmentAttempts" WHERE "AttemptId" = @a""", ("a", attemptId))).Should().Be(4m);
    }

    private static readonly Guid EssayExamId = Guid.Parse("92fb5ca8-65da-8743-a329-efb6876736ef");

    [Fact, Trait("TC", "TCMS-ASSIGN-05")]
    public async Task Teacher_Regrades_Essay_Question_Manually_With_Concurrency_Check()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var grading = (await teacher.GetAsync($"/api/assignments/{EssayExamId}/grading")).ShouldBe(HttpStatusCode.OK);
        var questionId = Guid.Parse(grading["questions"]![0]!["questionId"]!.GetValue<string>());
        var row = grading["students"]!.AsArray().First(s => s!["status"]?.GetValue<string>() == "Graded")!;
        var attemptId = Guid.Parse(row["attemptId"]!.GetValue<string>());
        var version = Guid.Parse(row["version"]!.GetValue<string>());
        var other = row["answers"]!.AsArray().Where(a => a!["questionId"]!.GetValue<string>() != questionId.ToString())
            .Sum(a => a!["score"]?.GetValue<decimal>() ?? 0);
        var newScore = 1.25m;

        var result = await teacher.PutAsync($"/api/assignments/{EssayExamId}/attempts/{attemptId}/grades", new
        {
            generalComment = "Chấm lại thủ công (integration test)",
            questionGrades = new[] { new { questionId, score = (decimal?)newScore, comment = "Lập luận còn thiếu" } },
            expectedVersion = version,
        });
        result.ShouldBe(HttpStatusCode.OK);
        (await TestDb.ScalarAsync<decimal>("""SELECT "Score" FROM "AssignmentAttempts" WHERE "AttemptId" = @a""", ("a", attemptId)))
            .Should().Be(other + newScore);

        // Version cũ → 409 GRADE_CONFLICT (hai giáo viên/hai tab chấm cùng lúc)
        var stale = await teacher.PutAsync($"/api/assignments/{EssayExamId}/attempts/{attemptId}/grades", new
        {
            generalComment = "x", questionGrades = Array.Empty<object>(), expectedVersion = version,
        });
        stale.Status.Should().Be(HttpStatusCode.Conflict);
        stale.ErrorCode.Should().Be("GRADE_CONFLICT");

        // Điểm vượt điểm tối đa của câu → 400
        var fresh = (await teacher.GetAsync($"/api/assignments/{EssayExamId}/grading")).ShouldBe(HttpStatusCode.OK)["students"]!.AsArray()
            .Single(s => s!["attemptId"]!.GetValue<string>() == attemptId.ToString())!;
        var tooHigh = await teacher.PutAsync($"/api/assignments/{EssayExamId}/attempts/{attemptId}/grades", new
        {
            generalComment = "x",
            questionGrades = new[] { new { questionId, score = (decimal?)99m, comment = "x" } },
            expectedVersion = Guid.Parse(fresh["version"]!.GetValue<string>()),
        });
        tooHigh.Status.Should().Be(HttpStatusCode.BadRequest);
        tooHigh.ErrorCode.Should().Be("INVALID_QUESTION_SCORE");
    }

    [Fact, Trait("TC", "TCMS-ASSIGN-05")]
    public async Task Student_Cannot_Access_Teacher_Grading()
    {
        using var student = await ApiClient.LoginAsync(TestEnv.Student1Email);
        (await student.GetAsync($"/api/assignments/{ExamId}/grading")).ShouldBe(HttpStatusCode.Forbidden);
    }

    [Fact, Trait("TC", "TCMS-PROGRESS-01")]
    public async Task Class_Grades_Are_Visible_To_Teacher()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        (await teacher.GetAsync($"/api/classes/{ClassToan9A}/grades")).ShouldBe(HttpStatusCode.OK);
    }

    [Fact, Trait("TC", "TCMS-ASSIGN-06")]
    public async Task Student_Views_Own_Result_After_Submit()
    {
        using var student = await ApiClient.LoginAsync(TestEnv.Student1Email); // đã có bài Graded từ seed
        var exam = (await student.GetAsync($"/api/student/exams/{ExamId}")).ShouldBe(HttpStatusCode.OK);
        var attemptId = exam["currentAttemptId"]!.GetValue<string>();
        var result = (await student.GetAsync($"/api/student/attempts/{attemptId}/result")).ShouldBe(HttpStatusCode.OK);
        result["status"]!.GetValue<string>().Should().Be("Graded");
    }
}
