using FluentAssertions;
using Moq;
using TuteClass.Application.IRepository;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public class ReviewVisibilityTests
{
    [Theory]
    [InlineData(false, false, "Graded", false, false)]
    [InlineData(false, true, "Graded", false, false)]
    [InlineData(true, false, "Graded", true, false)]
    [InlineData(true, true, "Submitted", true, false)]
    [InlineData(true, true, "Graded", true, true)]
    public async Task Result_EnforcesAllThreeConditions(bool completed, bool released, string status, bool review, bool answersVisible)
    {
        var userId = Guid.NewGuid();
        var student = new StudentProfile { StudentId = Guid.NewGuid(), UserId = userId };
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetStudentProfileByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(student);
        var question = new AssignmentQuestion { QuestionId = Guid.NewGuid(), QuestionType = "SINGLE_CHOICE", Content = "Question", Score = 1 };
        var correct = new AssignmentQuestionOption { OptionId = Guid.NewGuid(), IsCorrect = true, Content = "Correct" };
        question.Options.Add(correct);
        var assignment = new Assignment { AssignmentId = Guid.NewGuid(), AllowViewScore = !released, Questions = [question], TotalScore = 1, DurationMinutes = 60 };
        var attempt = new AssignmentAttempt { AttemptId = Guid.NewGuid(), Assignment = assignment, AssignmentId = assignment.AssignmentId,
            StudentId = student.StudentId, Status = status, Score = 1, StartedAt = DateTime.UtcNow.AddMinutes(-5), SubmittedAt = DateTime.UtcNow,
            StudentAnswers = [new StudentAnswer { QuestionId = question.QuestionId, SelectedOptionId = correct.OptionId, Score = 1 }] };
        var repository = new Mock<IAssignmentRepository>();
        repository.Setup(x => x.GetAttemptByIdAsync(attempt.AttemptId, true, false, It.IsAny<CancellationToken>())).ReturnsAsync(attempt);
        repository.Setup(x => x.HaveAllStudentsSubmittedAsync(assignment.AssignmentId, assignment.ClassId, It.IsAny<CancellationToken>())).ReturnsAsync(completed);
        repository.Setup(x => x.IsClassScoreVisibleAsync(assignment.ClassId, It.IsAny<CancellationToken>())).ReturnsAsync(released);
        var service = AssignmentServiceFactory.Create(MockCurrentUser.CreateAuthenticated(userId).Object, users.Object, repository.Object);
        var result = await service.GetAttemptResultAsync(attempt.AttemptId);
        result.AllStudentsCompleted.Should().Be(completed);
        result.Questions.Should().HaveCount(review ? 1 : 0);
        if (answersVisible)
        {
            result.Score.Should().Be(1);
            result.Questions![0].CorrectOptionIds.Should().ContainSingle().Which.Should().Be(correct.OptionId);
        }
        else
        {
            result.Score.Should().BeNull();
            result.CorrectCount.Should().BeNull();
            result.Questions!.All(q => q.CorrectOptionIds == null && q.EarnedScore == null && q.IsCorrect == null).Should().BeTrue();
        }
        if (!completed)
        {
            var detail = await service.GetAttemptQuestionsAsync(attempt.AttemptId);
            detail.Questions.Should().BeEmpty();
            detail.SavedAnswers.Should().BeEmpty();
        }
    }
}
