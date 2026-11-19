using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class StudentAssessmentCalculatorTests
{
    [Fact]
    public void KnowledgeMastery_ExcludesBlank_AndLabelsNeedImprove_At37_5()
    {
        var knowledgeId = Guid.NewGuid();
        var questions = new[]
        {
            Q(knowledgeId, earned: 2, max: 2, attempted: true),
            Q(knowledgeId, earned: 1, max: 2, attempted: true),
            Q(knowledgeId, earned: 0, max: 4, attempted: true),
            Q(knowledgeId, earned: null, max: 4, attempted: false),
        };
        var profile = StudentAssessmentCalculator.Compute(
            "Toán",
            [Assignment("A1", DateTime.UtcNow, questions)]);

        var knowledge = Assert.Single(profile.Knowledge);
        Assert.Equal(37.5m, knowledge.GradedRatioPercent);
        Assert.Equal(3, knowledge.GradedCount);
        Assert.Equal(StudentAssessmentLabels.CanCaiThien, knowledge.Label);
        Assert.True(knowledge.SufficientData);
    }

    [Fact]
    public void KnowledgeMastery_UnderThreeGraded_IsInsufficient()
    {
        var knowledgeId = Guid.NewGuid();
        var questions = new[]
        {
            Q(knowledgeId, earned: 2, max: 2, attempted: true),
            Q(knowledgeId, earned: 2, max: 2, attempted: true),
        };
        var profile = StudentAssessmentCalculator.Compute(
            "Toán",
            [Assignment("A1", DateTime.UtcNow, questions)]);

        var knowledge = Assert.Single(profile.Knowledge);
        Assert.Equal(100m, knowledge.GradedRatioPercent);
        Assert.Equal(StudentAssessmentLabels.ChuaDuDuLieu, knowledge.Label);
        Assert.False(knowledge.SufficientData);
    }

    [Fact]
    public void SubjectTrend_SixAssignments_DeltaPlus20_IsTang()
    {
        var day = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var chapterId = Guid.NewGuid();
        var lessonId = Guid.NewGuid();
        var knowledgeId = Guid.NewGuid();
        var assignments = new[]
        {
            PctAssignment("1", day.AddDays(1), 50, knowledgeId, lessonId, chapterId),
            PctAssignment("2", day.AddDays(2), 55, knowledgeId, lessonId, chapterId),
            PctAssignment("3", day.AddDays(3), 60, knowledgeId, lessonId, chapterId),
            PctAssignment("4", day.AddDays(4), 70, knowledgeId, lessonId, chapterId),
            PctAssignment("5", day.AddDays(5), 75, knowledgeId, lessonId, chapterId),
            PctAssignment("6", day.AddDays(6), 80, knowledgeId, lessonId, chapterId),
        };

        var profile = StudentAssessmentCalculator.Compute("Toán", assignments);
        Assert.NotNull(profile.SubjectTrend);
        Assert.True(profile.SubjectTrend!.SufficientData);
        Assert.Equal(55m, profile.SubjectTrend.PreviousPercent);
        Assert.Equal(75m, profile.SubjectTrend.RecentPercent);
        Assert.Equal(20m, profile.SubjectTrend.Delta);
        Assert.Equal(StudentAssessmentLabels.Tang, profile.SubjectTrend.ScoreLabel);
        Assert.True(profile.SubjectTrend.ComparableDifficulty);
        Assert.Equal(StudentAssessmentLabels.TienBo, profile.SubjectTrend.AbilityLabel);
    }

    [Fact]
    public void SubjectTrend_UnderSix_IsInsufficient()
    {
        var day = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var assignments = new[]
        {
            PctAssignment("1", day.AddDays(1), 50),
            PctAssignment("2", day.AddDays(2), 60),
            PctAssignment("3", day.AddDays(3), 70),
        };
        var profile = StudentAssessmentCalculator.Compute("Toán", assignments);
        Assert.NotNull(profile.SubjectTrend);
        Assert.False(profile.SubjectTrend!.SufficientData);
        Assert.Equal(StudentAssessmentLabels.ChuaDuDuLieu, profile.SubjectTrend.ScoreLabel);
    }

    [Fact]
    public void Pace_FastHighScore_MapsNhanhDiemCao()
    {
        var start = new DateTime(2026, 1, 1, 8, 0, 0, DateTimeKind.Utc);
        var assignment = new AssessmentAssignmentInput(
            Guid.NewGuid(),
            "Bài nhanh",
            start.AddMinutes(25),
            60,
            start,
            start.AddMinutes(25),
            [Q(Guid.NewGuid(), earned: 8, max: 10, attempted: true)]);

        var pace = Assert.Single(StudentAssessmentCalculator.Compute("Toán", [assignment]).RecentPace);
        Assert.Equal(0.42m, pace.TimeRatio);
        Assert.Equal(StudentAssessmentLabels.NhanhDiemCao, pace.Style);
    }

    [Fact]
    public void GradeBand_MapsExpectedThresholds()
    {
        Assert.Equal(StudentAssessmentLabels.XuatSac, StudentAssessmentCalculator.MapGradeBand(9.0m));
        Assert.Equal(StudentAssessmentLabels.Gioi, StudentAssessmentCalculator.MapGradeBand(8.5m));
        Assert.Equal(StudentAssessmentLabels.Kha, StudentAssessmentCalculator.MapGradeBand(7.0m));
        Assert.Equal(StudentAssessmentLabels.TrungBinh, StudentAssessmentCalculator.MapGradeBand(5.5m));
        Assert.Equal(StudentAssessmentLabels.Kem, StudentAssessmentCalculator.MapGradeBand(4.0m));
    }

    [Fact]
    public void InputHash_IsStable_ForSamePayload()
    {
        var knowledgeId = Guid.NewGuid();
        var profile = StudentAssessmentCalculator.Compute(
            "Toán",
            [Assignment("A1", DateTime.UtcNow, [
                Q(knowledgeId, earned: 2, max: 2, attempted: true),
                Q(knowledgeId, earned: 1, max: 2, attempted: true),
                Q(knowledgeId, earned: 0, max: 2, attempted: true),
            ])]);

        var h1 = StudentAssessmentCalculator.ComputeInputHash(profile.AiInput);
        var h2 = StudentAssessmentCalculator.ComputeInputHash(profile.AiInput);
        Assert.Equal(h1, h2);
        Assert.Equal(64, h1.Length);
    }

    [Fact]
    public void AiInput_UsesMonKey_AndStructuredNenOn()
    {
        var day = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var chapterId = Guid.NewGuid();
        var lessonId = Guid.NewGuid();
        var knowledgeId = Guid.NewGuid();
        var assignments = new[]
        {
            PctAssignment("1", day.AddDays(1), 40, knowledgeId, lessonId, chapterId),
            PctAssignment("2", day.AddDays(2), 45, knowledgeId, lessonId, chapterId),
            PctAssignment("3", day.AddDays(3), 50, knowledgeId, lessonId, chapterId),
            PctAssignment("4", day.AddDays(4), 55, knowledgeId, lessonId, chapterId),
            PctAssignment("5", day.AddDays(5), 60, knowledgeId, lessonId, chapterId),
            PctAssignment("6", day.AddDays(6), 70, knowledgeId, lessonId, chapterId),
        };

        var profile = StudentAssessmentCalculator.Compute("Toán", assignments);
        var json = System.Text.Json.JsonSerializer.Serialize(profile.AiInput);
        using var doc = System.Text.Json.JsonDocument.Parse(json);
        var root = doc.RootElement;

        Assert.True(root.TryGetProperty("xuHuong", out var xuHuong));
        Assert.True(xuHuong.TryGetProperty("mon", out _));
        Assert.False(xuHuong.TryGetProperty("caMon", out _));

        Assert.True(root.TryGetProperty("nenOn", out var nenOn));
        Assert.Equal(System.Text.Json.JsonValueKind.Array, nenOn.ValueKind);
        if (nenOn.GetArrayLength() > 0)
        {
            var first = nenOn[0];
            Assert.True(first.TryGetProperty("uuTien", out _));
            Assert.True(first.TryGetProperty("noiDung", out _));
        }
    }

    [Fact]
    public void MapFirstErrorKind_IgnoresConsequential()
    {
        Assert.Null(StudentAssessmentCalculator.MapFirstErrorKind("CONSEQUENTIAL_ERROR"));
        Assert.Equal(StudentAssessmentLabels.SaiTinhToan,
            StudentAssessmentCalculator.MapFirstErrorKind("CALCULATION_ERROR"));
        Assert.Equal(StudentAssessmentLabels.SaiLapLuan,
            StudentAssessmentCalculator.MapFirstErrorKind("LOGIC_ERROR"));
        Assert.Equal(StudentAssessmentLabels.ThieuBuoc,
            StudentAssessmentCalculator.MapFirstErrorKind("SKIPPED"));
    }

    [Fact]
    public void Strengths_PreferChapter_NeverKnowledgeOutcome()
    {
        var chapterId = Guid.NewGuid();
        var lessonId = Guid.NewGuid();
        var knowledgeGood = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var questions = new[]
        {
            Q(knowledgeGood, 1, 1, true, lessonId, chapterId, "YC tốt", "Bài 1", "Chương Đường tròn"),
            Q(knowledgeGood, 1, 1, true, lessonId, chapterId, "YC tốt", "Bài 1", "Chương Đường tròn"),
            Q(knowledgeGood, 1, 1, true, lessonId, chapterId, "YC tốt", "Bài 1", "Chương Đường tròn"),
        };

        var profile = StudentAssessmentCalculator.Compute("Toán", [Assignment("A1", now, questions)]);

        Assert.Contains(profile.Strengths, s => s.Text == "Chương Đường tròn" && s.Kind == "chapter");
        Assert.DoesNotContain(profile.Strengths, s => s.Text == "YC tốt");
        Assert.DoesNotContain(profile.Strengths, s => s.Kind == "knowledge");
    }

    [Fact]
    public void Strengths_Empty_WhenOnlyKnowledgeIsStrong_ButChapterNot()
    {
        var chapterId = Guid.NewGuid();
        var lessonId = Guid.NewGuid();
        var kGood = Guid.NewGuid();
        var kBad = Guid.NewGuid();
        var now = DateTime.UtcNow;
        // Chapter aggregate = 50% → Cần cải thiện (<60%); one knowledge 100% must not become a strength.
        var questions = new[]
        {
            Q(kGood, 1, 1, true, lessonId, chapterId, "YC mạnh", "Bài 1", "Chương hỗn hợp"),
            Q(kGood, 1, 1, true, lessonId, chapterId, "YC mạnh", "Bài 1", "Chương hỗn hợp"),
            Q(kGood, 1, 1, true, lessonId, chapterId, "YC mạnh", "Bài 1", "Chương hỗn hợp"),
            Q(kBad, 0, 1, true, lessonId, chapterId, "YC yếu", "Bài 1", "Chương hỗn hợp"),
            Q(kBad, 0, 1, true, lessonId, chapterId, "YC yếu", "Bài 1", "Chương hỗn hợp"),
            Q(kBad, 0, 1, true, lessonId, chapterId, "YC yếu", "Bài 1", "Chương hỗn hợp"),
        };

        var profile = StudentAssessmentCalculator.Compute("Toán", [Assignment("A1", now, questions)]);

        Assert.Empty(profile.Strengths);
        Assert.DoesNotContain(profile.Strengths, s => s.Text == "YC mạnh");
    }

    [Fact]
    public void Weaknesses_CanIncludeChapterAndKnowledge_WithoutParentChildDup()
    {
        var chWeak = Guid.NewGuid();
        var lessonWeak = Guid.NewGuid();
        var kUnderWeak = Guid.NewGuid();

        var chOk = Guid.NewGuid();
        var lessonOk = Guid.NewGuid();
        var kSpecificWeak = Guid.NewGuid();
        var kSpecificOk = Guid.NewGuid();

        var now = DateTime.UtcNow;
        var questions = new List<AssessmentQuestionInput>();
        // Weak chapter (~0%)
        for (var i = 0; i < 3; i++)
        {
            questions.Add(Q(kUnderWeak, 0, 1, true, lessonWeak, chWeak, "YC trong ch yếu", "Bài yếu", "Chương yếu"));
        }

        // OK chapter (~66%) with one very weak knowledge (0%) and stronger ones
        for (var i = 0; i < 3; i++)
        {
            questions.Add(Q(kSpecificWeak, 0, 1, true, lessonOk, chOk, "YC cần ôn", "Bài ổn", "Chương ổn"));
        }

        for (var i = 0; i < 6; i++)
        {
            questions.Add(Q(kSpecificOk, 1, 1, true, lessonOk, chOk, "YC ổn", "Bài ổn", "Chương ổn"));
        }

        var profile = StudentAssessmentCalculator.Compute("Toán", [Assignment("A1", now, questions)]);

        Assert.Contains(profile.Weaknesses, w => w.Text == "Chương yếu" && w.Kind == "chapter");
        Assert.DoesNotContain(profile.Weaknesses, w => w.Text == "YC trong ch yếu");
        Assert.Contains(profile.Weaknesses, w => w.Text == "YC cần ôn" && w.Kind == "knowledge");
    }

    [Fact]
    public void Cognitive_StrongRecognizeUnderstand_WeakApply_SplitAcrossCards()
    {
        var chapterId = Guid.NewGuid();
        var lessonId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        var questions = new List<AssessmentQuestionInput>();

        // Recognize 100% (3+)
        for (var i = 0; i < 3; i++)
        {
            questions.Add(Q(Guid.NewGuid(), 1, 1, true, lessonId, chapterId,
                cognitive: CognitiveLevel.Recognize));
        }

        // Understand ~83% → still Tot (>=80) with 5/6
        for (var i = 0; i < 5; i++)
        {
            questions.Add(Q(Guid.NewGuid(), 1, 1, true, lessonId, chapterId,
                cognitive: CognitiveLevel.Understand));
        }

        questions.Add(Q(Guid.NewGuid(), 0, 1, true, lessonId, chapterId,
            cognitive: CognitiveLevel.Understand));

        // Apply 25% (1/4)
        questions.Add(Q(Guid.NewGuid(), 1, 1, true, lessonId, chapterId,
            cognitive: CognitiveLevel.Apply));
        for (var i = 0; i < 3; i++)
        {
            questions.Add(Q(Guid.NewGuid(), 0, 1, true, lessonId, chapterId,
                cognitive: CognitiveLevel.Apply));
        }

        var profile = StudentAssessmentCalculator.Compute("Toán", [Assignment("A1", now, questions)]);

        Assert.Contains(profile.Strengths, s => s.Text == "Nắm được kiến thức cơ bản" && s.Kind == "cognitive");
        Assert.Contains(profile.Strengths, s => s.Text == "Hiểu bản chất, giải thích và phân tích được vấn đề" && s.Kind == "cognitive");
        Assert.DoesNotContain(profile.Strengths, s => s.Text == "Biết áp dụng kiến thức để giải quyết bài tập");

        Assert.Contains(profile.Weaknesses, w => w.Text == "Còn khó khăn khi vận dụng kiến thức để giải quyết bài tập" && w.Kind == "cognitive");
        Assert.DoesNotContain(profile.Weaknesses, w => w.Text == "Nắm được kiến thức cơ bản");
        Assert.DoesNotContain(profile.Weaknesses, w => w.Text == "Hiểu bản chất, giải thích và phân tích được vấn đề");
    }

    [Fact]
    public void Cognitive_PartialOnly_DoesNotAppearOnEitherCard()
    {
        var chapterId = Guid.NewGuid();
        var lessonId = Guid.NewGuid();
        var now = DateTime.UtcNow;
        // All cognitive exactly 60% → Đạt một phần (biên PartialThreshold)
        var questions = new List<AssessmentQuestionInput>();
        foreach (var level in new[]
                 {
                     CognitiveLevel.Recognize, CognitiveLevel.Understand, CognitiveLevel.Apply
                 })
        {
            questions.Add(Q(Guid.NewGuid(), 1, 1, true, lessonId, chapterId, cognitive: level));
            questions.Add(Q(Guid.NewGuid(), 1, 1, true, lessonId, chapterId, cognitive: level));
            questions.Add(Q(Guid.NewGuid(), 0, 1, true, lessonId, chapterId, cognitive: level));
            questions.Add(Q(Guid.NewGuid(), 0, 1, true, lessonId, chapterId, cognitive: level));
            questions.Add(Q(Guid.NewGuid(), 1, 1, true, lessonId, chapterId, cognitive: level));
        }

        var profile = StudentAssessmentCalculator.Compute("Toán", [Assignment("A1", now, questions)]);
        Assert.DoesNotContain(profile.Strengths, s => s.Kind == "cognitive");
        Assert.DoesNotContain(profile.Weaknesses, w => w.Kind == "cognitive");
    }

    private static AssessmentAssignmentInput Assignment(
        string title,
        DateTime submittedAt,
        IReadOnlyList<AssessmentQuestionInput> questions) =>
        new(Guid.NewGuid(), title, submittedAt, null, submittedAt.AddHours(-1), submittedAt, questions);

    private static AssessmentAssignmentInput PctAssignment(
        string title,
        DateTime submittedAt,
        decimal percent,
        Guid? knowledgeId = null,
        Guid? lessonId = null,
        Guid? chapterId = null)
    {
        // One attempted question: earned/max = percent/100.
        return Assignment(title, submittedAt, [
            Q(
                knowledgeId ?? Guid.NewGuid(),
                earned: percent,
                max: 100,
                attempted: true,
                lessonId: lessonId,
                chapterId: chapterId)
        ]);
    }

    private static AssessmentQuestionInput Q(
        Guid knowledgeId,
        decimal? earned,
        decimal max,
        bool attempted,
        Guid? lessonId = null,
        Guid? chapterId = null,
        string? knowledgeName = null,
        string? lessonName = null,
        string? chapterName = null,
        CognitiveLevel cognitive = CognitiveLevel.Recognize) =>
        new(
            Guid.NewGuid(),
            Guid.NewGuid(),
            max,
            earned,
            attempted,
            IncludeInMastery: true,
            knowledgeId,
            knowledgeName ?? "Hàm số",
            lessonId ?? Guid.NewGuid(),
            lessonName ?? "Bài 1",
            chapterId ?? Guid.NewGuid(),
            chapterName ?? "Đại số",
            cognitive,
            null,
            null,
            false,
            false);
}
