using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Assignments.Helpers;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class AssignmentMatrixPlannerTests
{
    [Fact]
    public void Build_PairsTypesWithLevelsInsideEachTopic()
    {
        var hamSo = Guid.NewGuid();
        var vecto = Guid.NewGuid();
        var rows = AssignmentMatrixPlanner.ActiveRows(
        [
            new AssignmentMatrixRow(hamSo, Recognize: 1, Understand: 2, Apply: 0, Mcq: 2, TrueFalse: 0, Essay: 1),
            new AssignmentMatrixRow(Guid.NewGuid(), 0, 0, 0, 0, 0, 0),
            new AssignmentMatrixRow(vecto, Recognize: 0, Understand: 0, Apply: 1, Mcq: 0, TrueFalse: 1, Essay: 0),
        ]);

        var plan = AssignmentMatrixPlanner.Build(
            rows,
            new Dictionary<Guid, string>
            {
                [hamSo] = "Hàm số. Nhận biết chiều biến thiên.",
                [vecto] = "Vectơ trong không gian",
            });

        Assert.Equal(4, plan.QuestionCount);
        Assert.Equal(2, plan.McqCount);
        Assert.Equal(1, plan.TrueFalseCount);
        Assert.Equal(1, plan.EssayCount);
        Assert.Equal(
            [
                ("Hàm số. Nhận biết chiều biến thiên.", "mcq", "easy"),
                ("Hàm số. Nhận biết chiều biến thiên.", "mcq", "medium"),
                ("Hàm số. Nhận biết chiều biến thiên.", "essay", "medium"),
                ("Vectơ trong không gian", "true_false", "hard"),
            ],
            plan.QuestionPlan.Select(slot => (slot.Topic, slot.QuestionType, slot.Difficulty)).ToArray());
        Assert.Equal(1d, plan.Easy + plan.Medium + plan.Hard, precision: 6);
    }

    [Fact]
    public void Build_UsesTheTeacherRequirementAsTheSlotTopic()
    {
        var nodeId = Guid.NewGuid();
        var rows = AssignmentMatrixPlanner.ActiveRows(
        [
            new AssignmentMatrixRow(
                nodeId,
                Recognize: 1,
                Understand: 0,
                Apply: 0,
                Mcq: 1,
                TrueFalse: 0,
                Essay: 0,
                RequirementText: "  Giáo viên thêm: so sánh hai biểu thức.  "),
        ]);

        var plan = AssignmentMatrixPlanner.Build(rows, new Dictionary<Guid, string>
        {
            [nodeId] = "Bài 6. Nhận biết hằng đẳng thức.",
        });

        Assert.Equal("Giáo viên thêm: so sánh hai biểu thức.", plan.QuestionPlan[0].Topic);
    }

    [Fact]
    public void Build_CarriesTheChapterAndLessonOfEachSlot()
    {
        var triangle = Guid.NewGuid();
        var vecto = Guid.NewGuid();
        var rows = AssignmentMatrixPlanner.ActiveRows(
        [
            new AssignmentMatrixRow(triangle, Recognize: 0, Understand: 0, Apply: 1, Mcq: 1, TrueFalse: 0, Essay: 0),
            new AssignmentMatrixRow(vecto, Recognize: 1, Understand: 0, Apply: 0, Mcq: 1, TrueFalse: 0, Essay: 0),
        ]);

        var plan = AssignmentMatrixPlanner.Build(
            rows,
            new Dictionary<Guid, string>
            {
                [triangle] = "Định lí côsin",
                [vecto] = "Tổng của hai vectơ",
            },
            new Dictionary<Guid, AssignmentKnowledgePlace>
            {
                [triangle] = new("Chương III. Hệ thức lượng trong tam giác", "Bài 6. Hệ thức lượng trong tam giác"),
            });

        Assert.Equal("Chương III. Hệ thức lượng trong tam giác", plan.QuestionPlan[0].Chapter);
        Assert.Equal("Bài 6. Hệ thức lượng trong tam giác", plan.QuestionPlan[0].Lesson);
        // A node without a known place keeps the request-wide chapter on the AI side.
        Assert.Null(plan.QuestionPlan[1].Chapter);
        Assert.Null(plan.QuestionPlan[1].Lesson);
    }

    [Fact]
    public void Build_AsksForVeryHardQuestionsOnTheVanDungCaoColumn()
    {
        var nodeId = Guid.NewGuid();
        var rows = AssignmentMatrixPlanner.ActiveRows(
        [
            new AssignmentMatrixRow(nodeId, Recognize: 1, Understand: 0, Apply: 1, Mcq: 2, TrueFalse: 0, Essay: 1, ApplyHigh: 1),
        ]);

        var plan = AssignmentMatrixPlanner.Build(rows, new Dictionary<Guid, string> { [nodeId] = "Phương trình bậc hai" });

        Assert.Equal(3, plan.QuestionCount);
        Assert.Equal(
            [("mcq", "easy"), ("mcq", "hard"), ("essay", "very_hard")],
            plan.QuestionPlan.Select(slot => (slot.QuestionType, slot.Difficulty)).ToArray());
        Assert.Equal(CognitiveLevel.ApplyHigh, plan.QuestionPlan[2].CognitiveLevel);
        // The AI distribution has three buckets: Vận dụng cao counts as hard.
        Assert.Equal(2d / 3, plan.Hard, precision: 6);
    }

    [Fact]
    public void ActiveRows_CountsVanDungCaoInTheLevelTotal()
    {
        var error = Assert.Throws<BadRequestException>(() => AssignmentMatrixPlanner.ActiveRows(
        [
            new AssignmentMatrixRow(Guid.NewGuid(), Recognize: 0, Understand: 0, Apply: 0, Mcq: 1, TrueFalse: 0, Essay: 0, ApplyHigh: 2),
        ]));

        Assert.Equal("INVALID_MATRIX", error.Code);
        Assert.Throws<BadRequestException>(() => AssignmentMatrixPlanner.ActiveRows(
        [
            new AssignmentMatrixRow(Guid.NewGuid(), 1, 0, 0, 1, 0, 0, ApplyHigh: -1),
        ]));
    }

    [Fact]
    public void ActiveRows_RejectsARowWhoseLevelCountDiffersFromItsTypeCount()
    {
        var error = Assert.Throws<BadRequestException>(() => AssignmentMatrixPlanner.ActiveRows(
        [
            new AssignmentMatrixRow(Guid.NewGuid(), Recognize: 2, Understand: 0, Apply: 0, Mcq: 1, TrueFalse: 0, Essay: 0),
        ]));

        Assert.Equal("INVALID_MATRIX", error.Code);
    }

    [Fact]
    public void ActiveRows_RejectsAnEmptyMatrix()
    {
        var error = Assert.Throws<BadRequestException>(() => AssignmentMatrixPlanner.ActiveRows(
        [
            new AssignmentMatrixRow(Guid.NewGuid(), 0, 0, 0, 0, 0, 0),
        ]));

        Assert.Equal("INVALID_QUESTION_COUNTS", error.Code);
    }
}
