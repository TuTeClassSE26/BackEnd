using FluentAssertions;
using Moq;
using TuteClass.Application.Common.Interfaces;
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
    [InlineData(true, false, "Graded", false, false)]
    [InlineData(false, true, "Graded", true, true)]
    [InlineData(false, true, "Submitted", true, false)]
    [InlineData(true, true, "Graded", true, true)]
    public async Task Result_RequiresTeacherPublishedGradesAndGradedStatus(bool completed, bool published, string status, bool review, bool answersVisible)
    {
        var userId = Guid.NewGuid();
        var student = new StudentProfile { StudentId = Guid.NewGuid(), UserId = userId };
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetStudentProfileByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(student);
        var question = new AssignmentQuestion { QuestionId = Guid.NewGuid(), QuestionType = "SINGLE_CHOICE", Content = "Question", Score = 1 };
        var correct = new AssignmentQuestionOption { OptionId = Guid.NewGuid(), IsCorrect = true, Content = "Correct" };
        question.Options.Add(correct);
        var assignment = new Assignment { AssignmentId = Guid.NewGuid(), Deadline = DateTime.UtcNow.AddMinutes(-1), Questions = [question], TotalScore = 1, DurationMinutes = 60 };
        var attempt = new AssignmentAttempt { AttemptId = Guid.NewGuid(), Assignment = assignment, AssignmentId = assignment.AssignmentId,
            StudentId = student.StudentId, Status = status, Score = 1, GradesPublishedAt = published ? DateTime.UtcNow : null, StartedAt = DateTime.UtcNow.AddMinutes(-5), SubmittedAt = DateTime.UtcNow,
            StudentAnswers = [new StudentAnswer { QuestionId = question.QuestionId, SelectedOptionId = correct.OptionId, Score = 1 }] };
        var repository = new Mock<IAssignmentRepository>();
        repository.Setup(x => x.GetAttemptByIdAsync(attempt.AttemptId, true, false, It.IsAny<CancellationToken>())).ReturnsAsync(attempt);
        repository.Setup(x => x.HaveAllStudentsSubmittedAsync(assignment.AssignmentId, assignment.ClassId, It.IsAny<CancellationToken>())).ReturnsAsync(completed);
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
            result.TeacherFeedback.Should().BeNull();
            result.Questions!.All(q => q.CorrectOptionIds == null && q.EarnedScore == null && q.IsCorrect == null && q.Feedback == null && q.Steps == null).Should().BeTrue();
        }
        if (!published)
        {
            var detail = await service.GetAttemptQuestionsAsync(attempt.AttemptId);
            detail.Questions.Should().BeEmpty();
            detail.SavedAnswers.Should().BeEmpty();
        }
    }

    [Theory]
    [InlineData("Graded", true)]
    [InlineData("Submitted", false)]
    public async Task EssayReview_ShowsTeacherStepsOnlyAfterGrading(string status, bool visible)
    {
        var userId = Guid.NewGuid();
        var student = new StudentProfile { StudentId = Guid.NewGuid(), UserId = userId };
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetStudentProfileByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(student);
        var question = new AssignmentQuestion { QuestionId = Guid.NewGuid(), QuestionType = "ESSAY", Content = "Giải phương trình", Score = 2 };
        var assignment = new Assignment
        {
            AssignmentId = Guid.NewGuid(),
            Deadline = DateTime.UtcNow.AddMinutes(-1),
            Questions = [question],
            TotalScore = 2,
            DurationMinutes = 60
        };
        var attempt = new AssignmentAttempt
        {
            AttemptId = Guid.NewGuid(),
            Assignment = assignment,
            AssignmentId = assignment.AssignmentId,
            StudentId = student.StudentId,
            Status = status,
            Score = 1,
            GradesPublishedAt = DateTime.UtcNow,
            StartedAt = DateTime.UtcNow.AddMinutes(-5),
            SubmittedAt = DateTime.UtcNow,
            TeacherFeedback = "  Xem lại bước đặt ẩn.  ",
            StudentAnswers =
            [
                new StudentAnswer
                {
                    QuestionId = question.QuestionId,
                    AnswerText = "x = 1",
                    Score = 1,
                    Feedback = "  Sai dấu ở bước 2.  ",
                    AiFeedbackJson = """
                        {"step_evaluations":[{"stepNumber":2,"stepName":"Đặt ẩn","description":"Gọi x là số cần tìm","status":"FAILED","awardedScore":0,"maxScore":2,"feedback":"Sai dấu","evidence":"Dòng 2","consequentialError":true}]}
                        """
                }
            ]
        };
        var repository = new Mock<IAssignmentRepository>();
        repository.Setup(x => x.GetAttemptByIdAsync(attempt.AttemptId, true, false, It.IsAny<CancellationToken>())).ReturnsAsync(attempt);
        repository.Setup(x => x.HaveAllStudentsSubmittedAsync(assignment.AssignmentId, assignment.ClassId, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        var service = AssignmentServiceFactory.Create(MockCurrentUser.CreateAuthenticated(userId).Object, users.Object, repository.Object);

        var result = await service.GetAttemptResultAsync(attempt.AttemptId);
        var essay = result.Questions.Should().ContainSingle().Subject;
        if (visible)
        {
            result.TeacherFeedback.Should().Be("Xem lại bước đặt ẩn.");
            essay.EarnedScore.Should().Be(1);
            essay.Feedback.Should().Be("Sai dấu ở bước 2.");
            var step = essay.Steps.Should().ContainSingle().Subject;
            step.StepNumber.Should().Be(2);
            step.StepName.Should().Be("Đặt ẩn");
            step.Description.Should().Be("Gọi x là số cần tìm");
            step.Status.Should().Be("failed");
            step.AwardedScore.Should().Be(0);
            step.MaxScore.Should().Be(2);
            step.Feedback.Should().Be("Sai dấu");
            step.Evidence.Should().Be("Dòng 2");
            step.ConsequentialError.Should().BeTrue();
        }
        else
        {
            result.Score.Should().BeNull();
            result.TeacherFeedback.Should().BeNull();
            essay.EarnedScore.Should().BeNull();
            essay.Feedback.Should().BeNull();
            essay.Steps.Should().BeNull();
            essay.Files.Should().BeEmpty();
        }
    }

    [Fact]
    public async Task EssayReview_IncludesSavedMarksOnlyAfterGrading()
    {
        var userId = Guid.NewGuid();
        var student = new StudentProfile { StudentId = Guid.NewGuid(), UserId = userId };
        var users = new Mock<IUserRepository>();
        users.Setup(x => x.GetStudentProfileByUserIdAsync(userId, It.IsAny<CancellationToken>())).ReturnsAsync(student);
        var question = new AssignmentQuestion { QuestionId = Guid.NewGuid(), QuestionType = "ESSAY", Content = "Bài file", Score = 2 };
        var attachment = new StudentAnswerAttachment
        {
            AttachmentId = Guid.NewGuid(),
            OriginalName = "bai.png",
            FileName = "bai.png",
            ContentType = "image/png",
            ObjectKey = "answers/bai.png",
            SizeBytes = 10
        };
        var assignment = new Assignment
        {
            AssignmentId = Guid.NewGuid(),
            Deadline = DateTime.UtcNow.AddMinutes(-1),
            Questions = [question],
            TotalScore = 2,
            DurationMinutes = 60
        };
        var attempt = new AssignmentAttempt
        {
            AttemptId = Guid.NewGuid(),
            Assignment = assignment,
            AssignmentId = assignment.AssignmentId,
            StudentId = student.StudentId,
            Status = AttemptStatuses.Graded,
            Score = 1,
            GradesPublishedAt = DateTime.UtcNow,
            StartedAt = DateTime.UtcNow.AddMinutes(-5),
            SubmittedAt = DateTime.UtcNow,
            StudentAnswers =
            [
                new StudentAnswer
                {
                    QuestionId = question.QuestionId,
                    AnswerText = "1",
                    Score = 1,
                    Attachments = [attachment]
                }
            ]
        };
        var repository = new Mock<IAssignmentRepository>();
        repository.Setup(x => x.GetAttemptByIdAsync(attempt.AttemptId, true, false, It.IsAny<CancellationToken>())).ReturnsAsync(attempt);
        repository.Setup(x => x.HaveAllStudentsSubmittedAsync(assignment.AssignmentId, assignment.ClassId, It.IsAny<CancellationToken>())).ReturnsAsync(false);
        repository.Setup(x => x.GetAttemptAnswerAnnotationAsync(attempt.AttemptId, question.QuestionId, attachment.AttachmentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new AttemptAnswerAnnotation
            {
                AttemptId = attempt.AttemptId,
                QuestionId = question.QuestionId,
                AttachmentId = attachment.AttachmentId,
                PayloadJson = """{"layers":[{"layerKey":"0","pageIndex":0,"annotations":[{"id":"n1","type":"note","x":0.2,"y":0.3,"text":"Sai dấu","color":"#4a3910"}]}]}"""
            });
        var storage = new Mock<IObjectStorageService>();
        storage.Setup(x => x.ExistsAsync("test-bucket", attachment.ObjectKey, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        storage.Setup(x => x.GetPresignedUrlAsync("test-bucket", attachment.ObjectKey, It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("https://files.example/bai.png");
        var service = AssignmentServiceFactory.Create(
            MockCurrentUser.CreateAuthenticated(userId).Object,
            users.Object,
            repository.Object,
            objectStorageService: storage.Object);

        var result = await service.GetAttemptResultAsync(attempt.AttemptId);
        var file = result.Questions.Should().ContainSingle().Subject.Files.Should().ContainSingle().Subject;
        file.Kind.Should().Be("images");
        file.Url.Should().Be("https://files.example/bai.png");
        file.Layers.Should().ContainSingle();
        file.Layers[0].Annotations.GetArrayLength().Should().Be(1);
    }
}
