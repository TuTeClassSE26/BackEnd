using System.Reflection;
using TuteClass.API.Contracts.StudentExams;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.StudentExams;
using TuteClass.Application.Services.StudentExams.Models;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.StudentExams;

public sealed class StudentExamSecurityTests
{
    [Fact]
    public async Task StudentService_StaleStudentProfileWithNonStudentRole_ThrowsForbidden()
    {
        var userId = Guid.NewGuid();
        var currentUserMock = MockCurrentUser.CreateAuthenticated(userId);
        var userRepositoryMock = new Mock<IUserRepository>();
        var assignmentRepositoryMock = new Mock<IAssignmentRepository>();
        userRepositoryMock
            .Setup(repository => repository.GetStudentProfileByUserIdAsync(
                userId,
                It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StudentProfile
            {
                UserId = userId,
                User = new User
                {
                    UserId = userId,
                    Role = new Role { RoleName = RoleNames.Teacher }
                }
            });
        var service = new StudentExamService(
            currentUserMock.Object,
            userRepositoryMock.Object,
            assignmentRepositoryMock.Object,
            Mock.Of<IGradingService>(),
            Mock.Of<IUnitOfWork>(),
            NullLogger<StudentExamService>.Instance);

        var act = () => service.GetPublishedExamsAsync();

        await act.Should().ThrowAsync<ForbiddenException>();
        assignmentRepositoryMock.Verify(
            repository => repository.GetPublishedExamsForStudentAsync(
                It.IsAny<Guid>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public void StudentChoiceDto_HasNoIsCorrectOrAnswerKeyProperty()
    {
        var properties = typeof(StudentChoiceDto).GetProperties(BindingFlags.Public | BindingFlags.Instance);
        var propertyNames = properties.Select(p => p.Name).ToList();

        propertyNames.Should().NotContain("IsCorrect");
        propertyNames.Should().NotContain("Correct");
        propertyNames.Should().NotContain("AnswerKey");
        propertyNames.Should().NotContain("CorrectAnswer");
    }

    [Fact]
    public void StudentQuestionDto_HasNoCorrectAnswerOrAiInternalsProperty()
    {
        var properties = typeof(StudentQuestionDto).GetProperties(BindingFlags.Public | BindingFlags.Instance);
        var propertyNames = properties.Select(p => p.Name).ToList();

        propertyNames.Should().NotContain("CorrectAnswer");
        propertyNames.Should().NotContain("AnswerKey");
        propertyNames.Should().NotContain("ReviewIssue");
        propertyNames.Should().NotContain("ReviewIssues");
        propertyNames.Should().NotContain("Confidence");
        propertyNames.Should().NotContain("AiMetadata");
        propertyNames.Should().NotContain("Explanation");
    }

    [Fact]
    public void PublicStudentContracts_ContainNoAnswerKeyOrReviewMetadata()
    {
        var publicContractTypes = new[]
        {
            typeof(StudentExamSummaryResponse),
            typeof(StudentExamDetailResponse),
            typeof(StudentAttemptStartResponse),
            typeof(StudentAttemptResponse),
            typeof(StudentQuestionResponse),
            typeof(StudentChoiceResponse),
            typeof(StudentSavedAnswerResponse),
            typeof(StudentAttemptResultResponse)
        };
        var forbiddenNames = new[]
        {
            "CorrectAnswer",
            "CorrectChoiceId",
            "IsCorrect",
            "AnswerKey",
            "ReviewIssues",
            "AiConfidence",
            "AiMetadata",
            "ProviderMetadata",
            "TeacherNotes"
        };

        foreach (var contractType in publicContractTypes)
        {
            var propertyNames = contractType
                .GetProperties(BindingFlags.Public | BindingFlags.Instance)
                .Select(property => property.Name);
            propertyNames.Should().NotIntersectWith(
                forbiddenNames,
                $"{contractType.Name} is serialized to students");
        }
    }

    [Fact]
    public async Task GetAttemptQuestions_NeverExposesIsCorrectOrAnswerKeys()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var attemptId = Guid.NewGuid();
        var examId = Guid.NewGuid();

        var currentUserMock = MockCurrentUser.CreateAuthenticated(userId);
        var userRepositoryMock = new Mock<IUserRepository>();
        var assignmentRepositoryMock = new Mock<IAssignmentRepository>();
        var gradingServiceMock = new Mock<IGradingService>();
        var unitOfWorkMock = new Mock<IUnitOfWork>();

        userRepositoryMock
            .Setup(u => u.GetStudentProfileByUserIdAsync(userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StudentProfile { StudentId = studentId, UserId = userId });

        var question = new AssignmentQuestion
        {
            QuestionId = Guid.NewGuid(),
            OrderIndex = 1,
            QuestionType = "MCQ",
            Content = "Thủ đô của Việt Nam là gì?",
            Score = 1.0m,
            Options =
            [
                new AssignmentQuestionOption { OptionId = Guid.NewGuid(), Content = "Hà Nội", IsCorrect = true, OrderIndex = 1 },
                new AssignmentQuestionOption { OptionId = Guid.NewGuid(), Content = "Hồ Chí Minh", IsCorrect = false, OrderIndex = 2 }
            ]
        };

        var attempt = new AssignmentAttempt
        {
            AttemptId = attemptId,
            AssignmentId = examId,
            StudentId = studentId,
            StartedAt = DateTime.UtcNow.AddMinutes(-5),
            Status = AttemptStatuses.InProgress,
            Assignment = new Assignment
            {
                AssignmentId = examId,
                Title = "Địa lý",
                DurationMinutes = 45,
                Questions = [question]
            },
            StudentAnswers = []
        };

        assignmentRepositoryMock
            .Setup(a => a.GetAttemptByIdAsync(attemptId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attempt);

        var service = new StudentExamService(
            currentUserMock.Object,
            userRepositoryMock.Object,
            assignmentRepositoryMock.Object,
            gradingServiceMock.Object,
            unitOfWorkMock.Object,
            NullLogger<StudentExamService>.Instance);

        // Act
        var result = await service.GetAttemptQuestionsAsync(attemptId);

        // Assert
        result.Should().NotBeNull();
        result.Questions.Should().HaveCount(1);
        result.Questions[0].Choices.Should().HaveCount(2);

        // Verify choices are strictly StudentChoiceDto without answer leakage
        foreach (var choice in result.Questions[0].Choices)
        {
            choice.GetType().GetProperty("IsCorrect").Should().BeNull();
        }
    }

    [Fact]
    public async Task StudentA_CannotAccessAttemptOfStudentB()
    {
        // Arrange
        var studentAUserId = Guid.NewGuid();
        var studentAId = Guid.NewGuid();
        var studentBId = Guid.NewGuid();
        var attemptBId = Guid.NewGuid();

        var currentUserMock = MockCurrentUser.CreateAuthenticated(studentAUserId);
        var userRepositoryMock = new Mock<IUserRepository>();
        var assignmentRepositoryMock = new Mock<IAssignmentRepository>();
        var gradingServiceMock = new Mock<IGradingService>();
        var unitOfWorkMock = new Mock<IUnitOfWork>();

        userRepositoryMock
            .Setup(u => u.GetStudentProfileByUserIdAsync(studentAUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new StudentProfile { StudentId = studentAId, UserId = studentAUserId });

        var attemptB = new AssignmentAttempt
        {
            AttemptId = attemptBId,
            StudentId = studentBId, // Belongs to Student B
            StartedAt = DateTime.UtcNow.AddMinutes(-5),
            Status = AttemptStatuses.InProgress,
            Assignment = new Assignment { DurationMinutes = 45, Questions = [] }
        };

        assignmentRepositoryMock
            .Setup(a => a.GetAttemptByIdAsync(attemptBId, true, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(attemptB);

        var service = new StudentExamService(
            currentUserMock.Object,
            userRepositoryMock.Object,
            assignmentRepositoryMock.Object,
            gradingServiceMock.Object,
            unitOfWorkMock.Object,
            NullLogger<StudentExamService>.Instance);

        // Act & Assert 1: Get Questions
        var actGet = () => service.GetAttemptQuestionsAsync(attemptBId);
        await actGet.Should().ThrowAsync<ForbiddenException>();

        // Act & Assert 2: Save Answer
        var actSave = () => service.SaveAnswerAsync(attemptBId, Guid.NewGuid(), new SaveStudentAnswerInput(Guid.NewGuid()));
        await actSave.Should().ThrowAsync<ForbiddenException>();

        // Act & Assert 3: Submit Attempt
        var actSubmit = () => service.SubmitAttemptAsync(attemptBId);
        await actSubmit.Should().ThrowAsync<ForbiddenException>();

        // Act & Assert 4: Result
        var actResult = () => service.GetAttemptResultAsync(attemptBId);
        await actResult.Should().ThrowAsync<ForbiddenException>();
    }
}
