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
    public void ClearedBarem_IsAnEditToo()
        => ImportRubricSync.ShouldReplaceRubric(Question("{\"steps\":[1]}", T0), Correction("{\"steps\":[]}", T0.AddMinutes(1)), "{\"steps\":[]}").Should().BeTrue();
}
