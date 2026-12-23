using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class ExamImportReviewServiceTests
{
    private readonly Guid _userId = Guid.NewGuid();
    private readonly Guid _teacherId = Guid.NewGuid();
    private readonly TeacherProfile _teacherProfile;

    private readonly Mock<ICurrentUser> _currentUserMock;
    private readonly Mock<IUserRepository> _userRepositoryMock = new();
    private readonly Mock<IExamImportJobRepository> _jobRepositoryMock = new();
    private readonly Mock<IUnitOfWork> _unitOfWorkMock = new();
    private readonly Mock<IObjectStorageService> _objectStorageServiceMock = new();
    private readonly IOptions<ObjectStorageOptions> _storageOptions = Options.Create(new ObjectStorageOptions
    {
        BucketName = "test-bucket"
    });

    private readonly AssignmentService _service;

    public ExamImportReviewServiceTests()
    {
        _currentUserMock = MockCurrentUser.CreateAuthenticated(_userId);
        _teacherProfile = new TeacherProfile
        {
            TeacherId = _teacherId,
            UserId = _userId
        };

        _userRepositoryMock
            .Setup(u => u.GetTeacherProfileByUserIdAsync(_userId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(_teacherProfile);

        _service = AssignmentServiceFactory.Create(
            _currentUserMock.Object,
            _userRepositoryMock.Object,
            Mock.Of<IAssignmentRepository>(),
            examImportJobRepository: _jobRepositoryMock.Object,
            unitOfWork: _unitOfWorkMock.Object,
            objectStorageService: _objectStorageServiceMock.Object,
            storageOptions: _storageOptions);
    }

    [Fact]
    public async Task GetReview_ValidJob_ReturnsReviewWithQuestionsAndPresignedUrl()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);

        var q1Id = Guid.NewGuid();
        var opt1Id = Guid.NewGuid();
        var opt2Id = Guid.NewGuid();

        var aiResult = new ExamImportParsedResult(
            ExamName: "Đề thi thử Toán",
            Subject: "Toán",
            Grade: "10",
            DurationMinutes: 45,
            TotalScore: 10.0m,
            Questions:
            [
                new ExamImportParsedQuestion(
                    QuestionId: q1Id,
                    OrderIndex: 1,
                    QuestionType: "MCQ",
                    Content: "1 + 1 = ?",
                    Score: 1.0m,
                    Explanation: "Phép cộng cơ bản",
                    Choices:
                    [
                        new ExamImportParsedChoice(opt1Id, "2", true, 1),
                        new ExamImportParsedChoice(opt2Id, "3", false, 2)
                    ],
                    Options: null,
                    ReviewIssues: null)
            ],
            ReviewIssues:
            [
                new ExamImportReviewIssue("WARN_LOW_RES", "Ảnh mờ", "warning")
            ]);

        SetupJobAndStorage(job, aiResult);
        _objectStorageServiceMock
            .Setup(s => s.GetPresignedUrlAsync("preview-bucket", "preview-key.pdf", It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("https://s3.amazonaws.com/preview-signed-url");

        // Act
        var result = await _service.GetReviewAsync(jobId);

        // Assert
        result.Should().NotBeNull();
        result.JobId.Should().Be(jobId);
        result.Status.Should().Be("REVIEW_REQUIRED");
        result.PreviewUrl.Should().Be("https://s3.amazonaws.com/preview-signed-url");
        result.Questions.Should().HaveCount(1);
        result.Questions[0].QuestionId.Should().Be(q1Id);
        result.Questions[0].Content.Should().Be("1 + 1 = ?");
        result.Questions[0].Choices.Should().HaveCount(2);
        result.Questions[0].Choices[0].IsCorrect.Should().BeTrue();
        result.ReviewIssues.Should().HaveCount(1);
    }

    [Fact]
    public async Task GetReview_ActualAiExamImportResult_MapsStemAnswerSequenceAndIssueType()
    {
        var jobId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        var questionId = Guid.NewGuid();
        var blockId = Guid.NewGuid();
        var issueId = Guid.NewGuid();
        var payload = new
        {
            documentId = job.DocumentId,
            blocks = new[]
            {
                new
                {
                    blockId,
                    pageNumber = 1,
                    blockType = "text",
                    text = "Câu 1"
                }
            },
            questions = new[]
            {
                new
                {
                    questionId,
                    sequence = 3,
                    stem = "2 + 2 = ?",
                    choices = new[]
                    {
                        new { label = "A", content = "3", sourceBlockIds = new[] { blockId } },
                        new { label = "B", content = "4", sourceBlockIds = new[] { blockId } }
                    },
                    answer = "B",
                    sourceBlockIds = new[] { blockId },
                    metadata = new { }
                }
            },
            reviewIssues = new[]
            {
                new
                {
                    issueId,
                    pageNumber = 1,
                    issueType = "lowConfidence",
                    severity = "medium",
                    status = "unverified",
                    blockId,
                    message = "OCR confidence is low"
                }
            },
            processingVersion = "exam-import-v1"
        };

        _jobRepositoryMock
            .Setup(repository => repository.GetByIdAsync(jobId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);
        _objectStorageServiceMock
            .Setup(storage => storage.DownloadAsync("result-bucket", "result-key.json", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload))));

        var result = await _service.GetReviewAsync(jobId);

        result.Questions.Should().ContainSingle();
        result.Questions[0].QuestionId.Should().Be(questionId);
        result.Questions[0].OrderIndex.Should().Be(1);
        result.Questions[0].Sequence.Should().Be(3);
        result.Questions[0].Content.Should().Be("2 + 2 = ?");
        result.Questions[0].QuestionType.Should().Be("MCQ");
        result.Questions[0].Choices.Should().HaveCount(2);
        result.Questions[0].Choices.Single(choice => choice.Content == "4").IsCorrect.Should().BeTrue();
        result.ReviewIssues.Single().Code.Should().Be("lowConfidence");
        result.Questions[0].ReviewIssues.Single().Code.Should().Be("lowConfidence");
    }

    [Fact]
    public async Task GetReview_AiArtifactForDifferentDocument_ThrowsTypedApplicationError()
    {
        var jobId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        var payload = new
        {
            documentId = Guid.NewGuid(),
            blocks = Array.Empty<object>(),
            questions = Array.Empty<object>(),
            reviewIssues = Array.Empty<object>(),
            processingVersion = "exam-import-v1"
        };

        _jobRepositoryMock
            .Setup(repository => repository.GetByIdAsync(jobId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);
        _objectStorageServiceMock
            .Setup(storage => storage.DownloadAsync("result-bucket", "result-key.json", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(payload))));

        var act = () => _service.GetReviewAsync(jobId);

        var exception = await act.Should().ThrowAsync<BadRequestException>();
        exception.Which.Code.Should().Be("IMPORT_RESULT_DOCUMENT_MISMATCH");
    }

    [Fact]
    public async Task GetReview_OtherTeacher_ThrowsForbiddenException()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var otherTeacherId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, otherTeacherId);

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        // Act
        var act = () => _service.GetReviewAsync(jobId);

        // Assert
        await act.Should().ThrowAsync<ForbiddenException>();
    }

    [Fact]
    public async Task GetReview_StaleTeacherProfileWithNonTeacherRole_ThrowsForbidden()
    {
        _teacherProfile.User = new User
        {
            UserId = _userId,
            Role = new Role { RoleName = RoleNames.Student }
        };

        var act = () => _service.GetReviewAsync(Guid.NewGuid());

        await act.Should().ThrowAsync<ForbiddenException>();
        _jobRepositoryMock.Verify(
            repository => repository.GetByIdAsync(
                It.IsAny<Guid>(),
                It.IsAny<bool>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Theory]
    [InlineData(ExamImportStatus.Queued)]
    [InlineData(ExamImportStatus.Uploading)]
    [InlineData(ExamImportStatus.Processing)]
    public async Task GetReview_NotReadyJob_ThrowsBadRequest(ExamImportStatus status)
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        job.Status = status;

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        // Act
        var act = () => _service.GetReviewAsync(jobId);

        // Assert
        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("JOB_NOT_READY");
    }

    [Fact]
    public async Task GetReview_FailedJob_ThrowsBadRequestJobFailed()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        job.Status = ExamImportStatus.Failed;

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        // Act
        var act = () => _service.GetReviewAsync(jobId);

        // Assert
        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("JOB_FAILED");
    }

    [Fact]
    public async Task GetReview_MalformedJson_ThrowsBadRequestMalformedImportResult()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        var malformedStream = new MemoryStream(Encoding.UTF8.GetBytes("{ not valid json !!! }"));
        _objectStorageServiceMock
            .Setup(s => s.DownloadAsync("result-bucket", "result-key.json", It.IsAny<CancellationToken>()))
            .ReturnsAsync(malformedStream);

        // Act
        var act = () => _service.GetReviewAsync(jobId);

        // Assert
        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("MALFORMED_IMPORT_RESULT");
    }

    [Fact]
    public async Task GetReview_WithDbCorrections_MergesCorrectionOverAiResult()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);

        var q1Id = Guid.NewGuid();
        var aiResult = new ExamImportParsedResult(
            ExamName: "Đề thi Toán",
            Subject: "Toán",
            Grade: "10",
            DurationMinutes: 45,
            TotalScore: 10.0m,
            Questions:
            [
                new ExamImportParsedQuestion(
                    QuestionId: q1Id,
                    OrderIndex: 1,
                    QuestionType: "MCQ",
                    Content: "AI extracted content",
                    Score: 1.0m,
                    Explanation: null,
                    Choices:
                    [
                        new ExamImportParsedChoice(Guid.NewGuid(), "A", true, 1),
                        new ExamImportParsedChoice(Guid.NewGuid(), "B", false, 2)
                    ],
                    Options: null,
                    ReviewIssues: null)
            ],
            ReviewIssues: []);

        SetupJobAndStorage(job, aiResult);

        var correctedChoices = new List<ExamImportReviewChoiceDto>
        {
            new(Guid.NewGuid(), "Corrected A", false, 1),
            new(Guid.NewGuid(), "Corrected B", true, 2)
        };

        var correction = new ExamImportQuestionCorrection
        {
            CorrectionId = Guid.NewGuid(),
            JobId = jobId,
            QuestionId = q1Id,
            Content = "Teacher updated question content",
            QuestionType = "MCQ",
            Score = 2.5m,
            OrderIndex = 1,
            ChoicesJson = JsonSerializer.Serialize(correctedChoices),
            Explanation = "Teacher updated explanation"
        };

        _jobRepositoryMock
            .Setup(j => j.GetCorrectionsByJobIdAsync(jobId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([correction]);

        // Act
        var review = await _service.GetReviewAsync(jobId);

        // Assert
        review.Questions[0].Content.Should().Be("Teacher updated question content");
        review.Questions[0].Score.Should().Be(2.5m);
        review.Questions[0].Explanation.Should().Be("Teacher updated explanation");
        review.Questions[0].Choices.Should().HaveCount(2);
        review.Questions[0].Choices[1].Content.Should().Be("Corrected B");
        review.Questions[0].Choices[1].IsCorrect.Should().BeTrue();
    }

    /// <summary>
    /// A correction without explanation falls back to the generated one when merged, so an emptied
    /// solution (teacher, or an applied AI edit whose old solution no longer fits) is stored as "".
    /// </summary>
    [Theory]
    [InlineData("Lời giải của đề cũ", "")]
    [InlineData(null, null)]
    public async Task UpdateQuestion_EmptiedExplanation_StaysEmpty(string? generated, string? stored)
    {
        var jobId = Guid.NewGuid();
        var qId = Guid.NewGuid();
        SetupJobAndStorage(CreateReviewRequiredJob(jobId, _teacherId), new ExamImportParsedResult("Exam", "Toán", "10", 45, 10,
            [new ExamImportParsedQuestion(qId, 1, "MCQ", "Old content", 1, generated, [], [], null)], []));
        var input = new UpdateExamImportQuestionInput(
            Content: "Updated question content",
            QuestionType: "MCQ",
            Score: 1.0m,
            OrderIndex: 1,
            Explanation: null,
            Choices:
            [
                new UpdateExamImportChoiceInput(Guid.NewGuid(), "Option 1", true, 1),
                new UpdateExamImportChoiceInput(Guid.NewGuid(), "Option 2", false, 2)
            ]);

        await _service.UpdateQuestionAsync(jobId, qId, input);

        _jobRepositoryMock.Verify(j => j.AddCorrectionAsync(It.Is<ExamImportQuestionCorrection>(c =>
            c.Explanation == stored), It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task GetReview_EmptiedExplanationCorrection_DoesNotBringBackTheGeneratedOne()
    {
        var jobId = Guid.NewGuid();
        var qId = Guid.NewGuid();
        SetupJobAndStorage(CreateReviewRequiredJob(jobId, _teacherId), new ExamImportParsedResult("Exam", "Toán", "10", 45, 10,
            [new ExamImportParsedQuestion(qId, 1, "MCQ", "Old content", 1, "Lời giải của đề cũ", [], [], null)], []));
        _jobRepositoryMock
            .Setup(j => j.GetCorrectionsByJobIdAsync(jobId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([new ExamImportQuestionCorrection
            {
                CorrectionId = Guid.NewGuid(), JobId = jobId, QuestionId = qId, Content = "Đề mới",
                QuestionType = "MCQ", Score = 1, OrderIndex = 1, ChoicesJson = "[]", Explanation = "",
            }]);

        var review = await _service.GetReviewAsync(jobId);

        review.Questions[0].Explanation.Should().BeEmpty();
    }

    [Fact]
    public async Task UpdateQuestion_ValidMcq_PersistsCorrectionInDb()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var qId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);

        var aiResult = new ExamImportParsedResult("Exam", "Toán", "10", 45, 10,
            [new ExamImportParsedQuestion(qId, 1, "MCQ", "Old content", 1, null, [], [], null)], []);

        SetupJobAndStorage(job, aiResult);

        var input = new UpdateExamImportQuestionInput(
            Content: "Updated question content",
            QuestionType: "MCQ",
            Score: 1.0m,
            OrderIndex: 1,
            Explanation: "Updated explanation",
            Choices:
            [
                new UpdateExamImportChoiceInput(Guid.NewGuid(), "Option 1", true, 1),
                new UpdateExamImportChoiceInput(Guid.NewGuid(), "Option 2", false, 2)
            ]);

        // Act
        var result = await _service.UpdateQuestionAsync(jobId, qId, input);

        // Assert
        result.Should().NotBeNull();
        result.Content.Should().Be("Updated question content");
        result.Score.Should().Be(1.0m);
        result.Choices.Should().HaveCount(2);

        _jobRepositoryMock.Verify(j => j.AddCorrectionAsync(It.Is<ExamImportQuestionCorrection>(c =>
            c.JobId == jobId &&
            c.QuestionId == qId &&
            c.Content == "Updated question content" &&
            c.Score == 1.0m), It.IsAny<CancellationToken>()), Times.Once);

        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateQuestion_ChangingScore_ThrowsScoreUpdateRequiresBatch()
    {
        var jobId = Guid.NewGuid();
        var qId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        var aiResult = new ExamImportParsedResult("Exam", "Toán", "10", 45, 10,
            [new ExamImportParsedQuestion(qId, 1, "MCQ", "Old content", 1.0m, null,
                [
                    new ExamImportParsedChoice(Guid.NewGuid(), "A", true, 1),
                    new ExamImportParsedChoice(Guid.NewGuid(), "B", false, 2)
                ], [], null)], []);
        SetupJobAndStorage(job, aiResult);

        var input = new UpdateExamImportQuestionInput(
            Content: "Updated",
            QuestionType: "MCQ",
            Score: 2.0m,
            OrderIndex: 1,
            Explanation: null,
            Choices:
            [
                new UpdateExamImportChoiceInput(Guid.NewGuid(), "Option 1", true, 1),
                new UpdateExamImportChoiceInput(Guid.NewGuid(), "Option 2", false, 2)
            ]);

        var act = () => _service.UpdateQuestionAsync(jobId, qId, input);

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("SCORE_UPDATE_REQUIRES_BATCH");
    }

    [Fact]
    public async Task UpdateQuestionScores_ValidBatch_UpdatesAllScoresInOneSave()
    {
        var jobId = Guid.NewGuid();
        var q1 = Guid.NewGuid();
        var q2 = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        var aiResult = new ExamImportParsedResult("Exam", "Toán", "10", 45, 10,
            [
                new ExamImportParsedQuestion(q1, 1, "MCQ", "Q1", 1.0m, null,
                    [new ExamImportParsedChoice(Guid.NewGuid(), "A", true, 1), new ExamImportParsedChoice(Guid.NewGuid(), "B", false, 2)], [], null),
                new ExamImportParsedQuestion(q2, 2, "MCQ", "Q2", 1.0m, null,
                    [new ExamImportParsedChoice(Guid.NewGuid(), "A", true, 1), new ExamImportParsedChoice(Guid.NewGuid(), "B", false, 2)], [], null)
            ], []);
        SetupJobAndStorage(job, aiResult);

        var result = await _service.UpdateQuestionScoresAsync(
            jobId,
            new UpdateExamImportQuestionScoresInput(
            [
                new UpdateExamImportQuestionScoreItemInput(q1, 4.0m),
                new UpdateExamImportQuestionScoreItemInput(q2, 6.0m)
            ]));

        result.TotalScore.Should().Be(10.0m);
        result.Questions.Should().HaveCount(2);
        _jobRepositoryMock.Verify(
            j => j.AddCorrectionAsync(It.IsAny<ExamImportQuestionCorrection>(), It.IsAny<CancellationToken>()),
            Times.Exactly(2));
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateQuestionScores_TotalNotTen_ThrowsAndDoesNotSave()
    {
        var jobId = Guid.NewGuid();
        var q1 = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        var aiResult = new ExamImportParsedResult("Exam", "Toán", "10", 45, 10,
            [new ExamImportParsedQuestion(q1, 1, "MCQ", "Q1", 1.0m, null,
                [new ExamImportParsedChoice(Guid.NewGuid(), "A", true, 1), new ExamImportParsedChoice(Guid.NewGuid(), "B", false, 2)], [], null)], []);
        SetupJobAndStorage(job, aiResult);

        var act = () => _service.UpdateQuestionScoresAsync(
            jobId,
            new UpdateExamImportQuestionScoresInput(
            [new UpdateExamImportQuestionScoreItemInput(q1, 9.0m)]));

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("TOTAL_SCORE_MUST_EQUAL_TEN");
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ReopenReview_VerifiedJob_TransitionsToReviewRequired()
    {
        var jobId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        job.Status = ExamImportStatus.Verified;
        job.CurrentStage = "verified";
        job.AssignmentId = null;
        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        var result = await _service.ReopenReviewAsync(jobId);

        result.Status.Should().Be("REVIEW_REQUIRED");
        job.Status.Should().Be(ExamImportStatus.ReviewRequired);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ReopenReview_LegacyVerifiedLinkedToDraft_ClearsAssignmentIdAndReopens()
    {
        var jobId = Guid.NewGuid();
        var draftAssignmentId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        job.Status = ExamImportStatus.Verified;
        job.AssignmentId = draftAssignmentId;

        var assignmentRepository = new Mock<IAssignmentRepository>();
        assignmentRepository
            .Setup(a => a.GetAssignmentByIdAsync(draftAssignmentId, false, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Assignment
            {
                AssignmentId = draftAssignmentId,
                Status = AssignmentStatuses.Draft
            });

        var service = AssignmentServiceFactory.Create(
            _currentUserMock.Object,
            _userRepositoryMock.Object,
            assignmentRepository.Object,
            examImportJobRepository: _jobRepositoryMock.Object,
            unitOfWork: _unitOfWorkMock.Object,
            objectStorageService: _objectStorageServiceMock.Object,
            storageOptions: _storageOptions);

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        var result = await service.ReopenReviewAsync(jobId);

        result.Status.Should().Be("REVIEW_REQUIRED");
        job.AssignmentId.Should().BeNull();
        job.Status.Should().Be(ExamImportStatus.ReviewRequired);
    }

    [Fact]
    public async Task ReopenReview_PublishedJob_ThrowsAssignmentAlreadyPublished()
    {
        var jobId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        job.Status = ExamImportStatus.Published;
        job.AssignmentId = Guid.NewGuid();
        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        var act = () => _service.ReopenReviewAsync(jobId);

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("ASSIGNMENT_ALREADY_PUBLISHED");
    }

    [Fact]
    public async Task ReopenReview_VerifiedLinkedToPublishedAssignment_Throws()
    {
        var jobId = Guid.NewGuid();
        var publishedAssignmentId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        job.Status = ExamImportStatus.Verified;
        job.AssignmentId = publishedAssignmentId;

        var assignmentRepository = new Mock<IAssignmentRepository>();
        assignmentRepository
            .Setup(a => a.GetAssignmentByIdAsync(publishedAssignmentId, false, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Assignment
            {
                AssignmentId = publishedAssignmentId,
                Status = AssignmentStatuses.Published
            });

        var service = AssignmentServiceFactory.Create(
            _currentUserMock.Object,
            _userRepositoryMock.Object,
            assignmentRepository.Object,
            examImportJobRepository: _jobRepositoryMock.Object,
            unitOfWork: _unitOfWorkMock.Object,
            objectStorageService: _objectStorageServiceMock.Object,
            storageOptions: _storageOptions);

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        var act = () => service.ReopenReviewAsync(jobId);

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("ASSIGNMENT_ALREADY_PUBLISHED");
    }

    [Fact]
    public async Task ReopenReview_ReviewRequired_ThrowsInvalidStateTransition()
    {
        var jobId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        var act = () => _service.ReopenReviewAsync(jobId);

        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("INVALID_STATE_TRANSITION");
    }

    [Fact]
    public async Task UpdateQuestion_EmptyContent_ThrowsValidation()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var qId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        var input = new UpdateExamImportQuestionInput(
            Content: "   ",
            QuestionType: "MCQ",
            Score: 1.0m,
            OrderIndex: 1,
            Explanation: null,
            Choices: [new UpdateExamImportChoiceInput(Guid.NewGuid(), "A", true, 1), new UpdateExamImportChoiceInput(Guid.NewGuid(), "B", false, 2)]);

        // Act
        var act = () => _service.UpdateQuestionAsync(jobId, qId, input);

        // Assert
        var ex = await act.Should().ThrowAsync<ValidationException>();
        ex.Which.Errors.Should().ContainKey("Content");
    }

    [Fact]
    public async Task UpdateQuestion_NoCorrectChoice_ThrowsBadRequest()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var qId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        var aiResult = new ExamImportParsedResult("Exam", "Toán", "10", 45, 10,
            [new ExamImportParsedQuestion(qId, 1, "MCQ", "Question content", 1.0m, null,
                [
                    new ExamImportParsedChoice(Guid.NewGuid(), "A", true, 1),
                    new ExamImportParsedChoice(Guid.NewGuid(), "B", false, 2)
                ], [], null)], []);
        SetupJobAndStorage(job, aiResult);

        var input = new UpdateExamImportQuestionInput(
            Content: "Question content",
            QuestionType: "MCQ",
            Score: 1.0m,
            OrderIndex: 1,
            Explanation: null,
            Choices:
            [
                new UpdateExamImportChoiceInput(Guid.NewGuid(), "A", false, 1),
                new UpdateExamImportChoiceInput(Guid.NewGuid(), "B", false, 2)
            ]);

        // Act
        var act = () => _service.UpdateQuestionAsync(jobId, qId, input);

        // Assert
        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("NO_CORRECT_ANSWER");
    }

    [Fact]
    public async Task UpdateQuestion_MultipleCorrectChoices_PersistsCorrection()
    {
        var jobId = Guid.NewGuid();
        var qId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        var aiResult = new ExamImportParsedResult("Exam", "Toán", "10", 45, 10,
            [new ExamImportParsedQuestion(qId, 1, "MCQ", "Question content", 1.0m, null,
                [
                    new ExamImportParsedChoice(Guid.NewGuid(), "A", true, 1),
                    new ExamImportParsedChoice(Guid.NewGuid(), "B", false, 2)
                ], [], null)], []);
        SetupJobAndStorage(job, aiResult);

        var input = new UpdateExamImportQuestionInput(
            Content: "Chọn các phát biểu đúng",
            QuestionType: "MCQ",
            Score: 1.0m,
            OrderIndex: 1,
            Explanation: null,
            Choices:
            [
                new UpdateExamImportChoiceInput(Guid.NewGuid(), "A", true, 1),
                new UpdateExamImportChoiceInput(Guid.NewGuid(), "B", true, 2),
                new UpdateExamImportChoiceInput(Guid.NewGuid(), "C", false, 3),
                new UpdateExamImportChoiceInput(Guid.NewGuid(), "D", false, 4)
            ]);

        var result = await _service.UpdateQuestionAsync(jobId, qId, input);

        result.Choices.Should().HaveCount(4);
        result.Choices.Count(choice => choice.IsCorrect).Should().Be(2);
        result.Choices.Where(choice => choice.IsCorrect).Select(choice => choice.Content)
            .Should().BeEquivalentTo("A", "B");
        _jobRepositoryMock.Verify(j => j.AddCorrectionAsync(It.IsAny<ExamImportQuestionCorrection>(), It.IsAny<CancellationToken>()), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task UpdateQuestion_PublishedJob_ThrowsBadRequestInvalidJobStatus()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var qId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        job.Status = ExamImportStatus.Published;

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        var input = new UpdateExamImportQuestionInput("Content", "MCQ", 1, 1, null,
            [new UpdateExamImportChoiceInput(Guid.NewGuid(), "A", true, 1), new UpdateExamImportChoiceInput(Guid.NewGuid(), "B", false, 2)]);

        // Act
        var act = () => _service.UpdateQuestionAsync(jobId, qId, input);

        // Assert
        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("INVALID_JOB_STATUS");
    }

    [Fact]
    public async Task VerifyImport_ReviewRequired_TransitionsToVerified()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);

        var aiResult = new ExamImportParsedResult("Exam", "Toán", "10", 45, 10,
            [
                new ExamImportParsedQuestion(Guid.NewGuid(), 1, "MCQ", "Câu hỏi 1", 10.0m, null,
                    [
                        new ExamImportParsedChoice(Guid.NewGuid(), "A", true, 1),
                        new ExamImportParsedChoice(Guid.NewGuid(), "B", false, 2)
                    ], [], null)
            ], []);

        SetupJobAndStorage(job, aiResult);

        // Act
        var result = await _service.VerifyImportAsync(jobId);

        // Assert
        result.Status.Should().Be("VERIFIED");
        job.Status.Should().Be(ExamImportStatus.Verified);
        _jobRepositoryMock.Verify(j => j.Update(job), Times.Once);
        _unitOfWorkMock.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task VerifyImport_AlreadyVerified_ReturnsVerifiedStatusIdempotently()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        job.Status = ExamImportStatus.Verified;

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        // Act
        var result = await _service.VerifyImportAsync(jobId);

        // Assert
        result.Status.Should().Be("VERIFIED");
        _jobRepositoryMock.Verify(j => j.Update(job), Times.Never);
    }

    [Fact]
    public async Task VerifyImport_InvalidState_ThrowsBadRequest()
    {
        // Arrange
        var jobId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        job.Status = ExamImportStatus.Processing;

        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(jobId, false, It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);

        // Act
        var act = () => _service.VerifyImportAsync(jobId);

        // Assert
        var ex = await act.Should().ThrowAsync<BadRequestException>();
        ex.Which.Code.Should().Be("INVALID_STATE_TRANSITION");
    }

    [Fact]
    public async Task UpdateQuestion_QuestionOutsideArtifact_ThrowsNotFoundAndDoesNotPersist()
    {
        var jobId = Guid.NewGuid();
        var artifactQuestionId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        var aiResult = new ExamImportParsedResult("Exam", "Toán", "10", 45, 10,
            [new ExamImportParsedQuestion(artifactQuestionId, 1, "MCQ", "Question", 1, null,
                [
                    new ExamImportParsedChoice(Guid.NewGuid(), "A", true, 1),
                    new ExamImportParsedChoice(Guid.NewGuid(), "B", false, 2)
                ], null, null)], []);
        SetupJobAndStorage(job, aiResult);

        var input = new UpdateExamImportQuestionInput(
            "Tampered question",
            "MCQ",
            1,
            1,
            null,
            [
                new UpdateExamImportChoiceInput(Guid.NewGuid(), "A", true, 1),
                new UpdateExamImportChoiceInput(Guid.NewGuid(), "B", false, 2)
            ]);

        var act = () => _service.UpdateQuestionAsync(jobId, Guid.NewGuid(), input);

        await act.Should().ThrowAsync<NotFoundException>();
        _jobRepositoryMock.Verify(
            repository => repository.AddCorrectionAsync(
                It.IsAny<ExamImportQuestionCorrection>(),
                It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task MissingArtifactIds_AreStableAndTeacherCorrectionRemainsApplied()
    {
        var jobId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        var aiResult = new ExamImportParsedResult("Exam", "Toán", "10", 45, 10,
            [new ExamImportParsedQuestion(null, 1, "MCQ", "Original", 1, null,
                [
                    new ExamImportParsedChoice(null, "A", true, 1),
                    new ExamImportParsedChoice(null, "B", false, 2)
                ], null, null)], []);

        _jobRepositoryMock
            .Setup(repository => repository.GetByIdAsync(jobId, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);
        _objectStorageServiceMock
            .Setup(storage => storage.DownloadAsync("result-bucket", "result-key.json", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(aiResult))));

        var corrections = new List<ExamImportQuestionCorrection>();
        _jobRepositoryMock
            .Setup(repository => repository.GetCorrectionsByJobIdAsync(jobId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => corrections);
        _jobRepositoryMock
            .Setup(repository => repository.GetCorrectionAsync(jobId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid _, Guid questionId, CancellationToken _) =>
                corrections.FirstOrDefault(correction => correction.QuestionId == questionId));
        _jobRepositoryMock
            .Setup(repository => repository.AddCorrectionAsync(
                It.IsAny<ExamImportQuestionCorrection>(),
                It.IsAny<CancellationToken>()))
            .Callback<ExamImportQuestionCorrection, CancellationToken>((correction, _) => corrections.Add(correction));

        var firstReview = await _service.GetReviewAsync(jobId);
        var secondReview = await _service.GetReviewAsync(jobId);
        secondReview.Questions[0].QuestionId.Should().Be(firstReview.Questions[0].QuestionId);
        secondReview.Questions[0].Choices.Select(choice => choice.OptionId)
            .Should().Equal(firstReview.Questions[0].Choices.Select(choice => choice.OptionId));

        await _service.UpdateQuestionAsync(
            jobId,
            firstReview.Questions[0].QuestionId,
            new UpdateExamImportQuestionInput(
                "Teacher corrected",
                "MCQ",
                1.0m,
                1,
                null,
                [
                    new UpdateExamImportChoiceInput(firstReview.Questions[0].Choices[0].OptionId, "A", false, 1),
                    new UpdateExamImportChoiceInput(firstReview.Questions[0].Choices[1].OptionId, "B", true, 2)
                ]));

        var correctedReview = await _service.GetReviewAsync(jobId);
        correctedReview.Questions[0].Content.Should().Be("Teacher corrected");
        correctedReview.Questions[0].Choices[1].IsCorrect.Should().BeTrue();
    }

    [Fact]
    public async Task GetReview_MalformedPersistedCorrection_ThrowsTypedApplicationError()
    {
        var jobId = Guid.NewGuid();
        var questionId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        var aiResult = new ExamImportParsedResult("Exam", "Toán", "10", 45, 10,
            [new ExamImportParsedQuestion(questionId, 1, "MCQ", "Question", 1, null,
                [
                    new ExamImportParsedChoice(Guid.NewGuid(), "A", true, 1),
                    new ExamImportParsedChoice(Guid.NewGuid(), "B", false, 2)
                ], null, null)], []);
        SetupJobAndStorage(job, aiResult);
        _jobRepositoryMock
            .Setup(repository => repository.GetCorrectionsByJobIdAsync(jobId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([
                new ExamImportQuestionCorrection
                {
                    JobId = jobId,
                    QuestionId = questionId,
                    Content = "Broken",
                    ChoicesJson = "{ not-json"
                }
            ]);

        var act = () => _service.GetReviewAsync(jobId);

        var exception = await act.Should().ThrowAsync<BadRequestException>();
        exception.Which.Code.Should().Be("MALFORMED_CORRECTION_DATA");
    }

    [Fact]
    public async Task VerifyImport_ConcurrentCorrection_ReturnsConflictInsteadOfOverwriting()
    {
        var jobId = Guid.NewGuid();
        var job = CreateReviewRequiredJob(jobId, _teacherId);
        var aiResult = new ExamImportParsedResult("Exam", "Toán", "10", 45, 10,
            [new ExamImportParsedQuestion(Guid.NewGuid(), 1, "MCQ", "Question", 10.0m, null,
                [
                    new ExamImportParsedChoice(Guid.NewGuid(), "A", true, 1),
                    new ExamImportParsedChoice(Guid.NewGuid(), "B", false, 2)
                ], null, null)], []);
        SetupJobAndStorage(job, aiResult);
        _jobRepositoryMock
            .Setup(repository => repository.GetByIdAsync(jobId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateReviewRequiredJob(jobId, _teacherId));
        _unitOfWorkMock
            .Setup(unitOfWork => unitOfWork.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new TransactionConflictException("stale", new InvalidOperationException()));

        var act = () => _service.VerifyImportAsync(jobId);

        var exception = await act.Should().ThrowAsync<ConflictException>();
        exception.Which.Code.Should().Be("IMPORT_VERIFY_CONFLICT");
    }

    private static ExamImportJob CreateReviewRequiredJob(Guid jobId, Guid teacherId)
    {
        return new ExamImportJob
        {
            JobId = jobId,
            TeacherId = teacherId,
            ExamName = "Kiểm tra 1 tiết Toán",
            SubjectId = Guid.NewGuid(),
            GradeId = "Grade10",
            SessionId = Guid.NewGuid(),
            OriginalFileName = "test.pdf",
            PreviewBucket = "preview-bucket",
            PreviewKey = "preview-key.pdf",
            ResultBucket = "result-bucket",
            ResultKey = "result-key.json",
            Status = ExamImportStatus.ReviewRequired,
            Progress = 100,
            CurrentStage = "reviewRequired",
            CompletedAt = DateTime.UtcNow
        };
    }

    private void SetupJobAndStorage(ExamImportJob job, ExamImportParsedResult parsedResult)
    {
        _jobRepositoryMock
            .Setup(j => j.GetByIdAsync(job.JobId, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(job);
        _jobRepositoryMock
            .Setup(j => j.GetCorrectionsByJobIdAsync(job.JobId, It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        _jobRepositoryMock
            .Setup(j => j.GetCorrectionAsync(job.JobId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ExamImportQuestionCorrection?)null);

        var json = JsonSerializer.Serialize(parsedResult);
        _objectStorageServiceMock
            .Setup(s => s.DownloadAsync(job.ResultBucket!, job.ResultKey!, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream(Encoding.UTF8.GetBytes(json)));
    }
}
