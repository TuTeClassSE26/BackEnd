using FluentAssertions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Domain.Entities.Assignments;
using Xunit;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class ImportRubricSyncTests
{
    private static readonly DateTime T0 = new(2026, 11, 20, 10, 0, 0, DateTimeKind.Utc);

    private static AssignmentQuestion Question(string? rubric, DateTime updatedAt) =>
        new() { Rubric = rubric, CreatedAt = T0.AddDays(-1), UpdatedAt = updatedAt };

    private static ExamImportQuestionCorrection Correction(string? rubric, DateTime updatedAt) =>
        new() { Rubric = rubric, CreatedAt = T0.AddDays(-1), UpdatedAt = updatedAt };

    [Fact]
    public void EmptyIncomingRubric_NeverReplaces()
        => ImportRubricSync.ShouldReplaceRubric(Question("{\"a\":1}", T0), Correction(null, T0.AddHours(1)), null).Should().BeFalse();

    [Fact]
    public void ExistingRubricMissing_TakesIncoming()
        => ImportRubricSync.ShouldReplaceRubric(Question(null, T0), null, "{\"a\":1}").Should().BeTrue();

    [Fact]
    public void SameRubric_IsNotRewritten()
        => ImportRubricSync.ShouldReplaceRubric(Question("{\"a\":1}", T0), Correction("{\"a\":1}", T0.AddHours(1)), "{\"a\":1}").Should().BeFalse();

    [Fact]
    public void CorrectionEditedAfterTheLastQuestionSave_ReplacesStaleRubric()
        => ImportRubricSync.ShouldReplaceRubric(Question("{\"old\":1}", T0), Correction("{\"new\":1}", T0.AddMinutes(5)), "{\"new\":1}").Should().BeTrue();

    [Fact]
    public void QuestionSavedDirectlyAfterTheCorrection_KeepsTheNewerRubric()
        => ImportRubricSync.ShouldReplaceRubric(Question("{\"direct\":1}", T0.AddMinutes(5)), Correction("{\"stale\":1}", T0), "{\"stale\":1}").Should().BeFalse();

    [Fact]
    public void WithoutCorrection_IncomingIsTheGeneratedOriginalAndDoesNotOverwrite()
        => ImportRubricSync.ShouldReplaceRubric(Question("{\"teacher\":1}", T0), null, "{\"generated\":1}").Should().BeFalse();

    [Fact]
    public void StaleCorrectionRowTouchedByAnUnrelatedAutosave_DoesNotOverwriteANewerSavedBarem()
    {
        const string saved = """{"updatedAt":"2026-11-20T10:05:00Z","steps":[{"description":"a","maxScore":1}]}""";
        const string stale = """{"updatedAt":"2026-11-20T10:00:00Z","steps":[]}""";
        ImportRubricSync.ShouldReplaceRubric(Question(saved, T0.AddMinutes(5)), Correction(stale, T0.AddMinutes(30)), stale)
            .Should().BeFalse();
    }

    [Fact]
    public void CorrectionRubricEditedLater_WinsByItsOwnTimestamp()
    {
        const string older = """{"updatedAt":"2026-11-20T10:00:00Z","steps":[{"description":"a","maxScore":1}]}""";
        const string newer = """{"updatedAt":"2026-11-20T10:05:00Z","steps":[{"description":"b","maxScore":1}]}""";
        ImportRubricSync.ShouldReplaceRubric(Question(older, T0.AddHours(1)), Correction(newer, T0), newer)
            .Should().BeTrue();
    }

    [Fact]
    public void SameEditStamp_FallsBackToRowTimestamps()
    {
        const string direct = """{"updatedAt":"2026-11-20T10:00:00Z","steps":[{"description":"a","maxScore":1}]}""";
        const string rescaled = """{"updatedAt":"2026-11-20T10:00:00Z","steps":[{"description":"a","maxScore":2}]}""";
        ImportRubricSync.ShouldReplaceRubric(Question(direct, T0), Correction(rescaled, T0.AddMinutes(5)), rescaled)
            .Should().BeTrue();
    }

    [Fact]
    public void RescaledBaremTouched_WinsOverTheOldScoreCopy()
    {
        const string direct = """{"updatedAt":"2026-11-20T10:00:00Z","steps":[{"description":"a","maxScore":1}]}""";
        var rescaled = ImportRubricSync.Touch("""{"UpdatedAt":"2026-11-20T10:00:00Z","steps":[{"description":"a","maxScore":2}]}""", T0.AddMinutes(5))!;
        rescaled.Should().NotContain("UpdatedAt\"");
        ImportRubricSync.ShouldReplaceRubric(Question(direct, T0.AddHours(1)), Correction(rescaled, T0), rescaled)
            .Should().BeTrue();
    }

    [Fact]
    public void ClearedBarem_IsAnEditToo()
        => ImportRubricSync.ShouldReplaceRubric(Question("{\"steps\":[1]}", T0), Correction("{\"steps\":[]}", T0.AddMinutes(1)), "{\"steps\":[]}").Should().BeTrue();
}
