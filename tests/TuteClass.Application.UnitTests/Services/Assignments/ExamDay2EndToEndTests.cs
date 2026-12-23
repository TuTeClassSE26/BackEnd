using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Assignments;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Subjects;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class ExamDay2EndToEndTests
{
    [Fact]
    public async Task CompleteDay2Flow_FromReviewRequired_ToPublished_ToStudentResult_Succeeds()
    {
        // -------------------------------------------------------------
        // Setup Identities & State Store
        // -------------------------------------------------------------
        var teacherUserId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var teacherProfile = new TeacherProfile { TeacherId = teacherId, UserId = teacherUserId };

        var studentUserId = Guid.NewGuid();
        var studentId = Guid.NewGuid();
        var studentProfile = new StudentProfile { StudentId = studentId, UserId = studentUserId };

        var subjectId = Guid.NewGuid();
        var classId = Guid.NewGuid();
        var sessionId = Guid.NewGuid();
        var jobId = Guid.NewGuid();

        // In-memory repositories state
        var jobs = new Dictionary<Guid, ExamImportJob>();
        var corrections = new List<ExamImportQuestionCorrection>();
        var assignments = new Dictionary<Guid, Assignment>();
        var attempts = new Dictionary<Guid, AssignmentAttempt>();
        var studentAnswers = new List<StudentAnswer>();

        var job = new ExamImportJob
        {
            JobId = jobId,
            TeacherId = teacherId,
            ExamName = "Kiểm tra Đại số 10",
            SubjectId = subjectId,
            GradeId = "Grade10",
            SessionId = sessionId,
            OriginalFileName = "algebra_exam.pdf",
            ResultBucket = "test-bucket",
            ResultKey = $"imports/{jobId}/result.json",
            PreviewBucket = "test-bucket",
            PreviewKey = $"imports/{jobId}/preview.pdf",
            Status = ExamImportStatus.ReviewRequired,
            Progress = 100,
            CurrentStage = "reviewRequired"
        };
        jobs[jobId] = job;

        var session = new ClassSession
        {
            SessionId = sessionId,
            ClassId = classId,
            Class = new ClassEntity
            {
                ClassId = classId,
                TeacherId = teacherId,
                ClassName = "Lớp 10 Chuyên Toán",
                Subject = new Subject { SubjectId = subjectId, SubjectName = "Toán" }
            },
            StartDateTime = DateTime.UtcNow.AddHours(1),
            EndDateTime = DateTime.UtcNow.AddDays(7),
            Status = SessionStatus.Scheduled.ToString()
        };

        var q1Id = Guid.NewGuid();
        var q2Id = Guid.NewGuid();
        var aiArtifact = new
        {
            documentId = job.DocumentId,
            blocks = Array.Empty<object>(),
            questions = new[]
            {
                new
                {
                    questionId = q1Id,
                    sequence = 1,
                    stem = "Phương trình bậc nhất $ax + b = 0$ có nghiệm khi nào?",
                    choices = new[]
                    {
                        new { label = "A", content = "$a \\neq 0$", sourceBlockIds = Array.Empty<Guid>() },
                        new { label = "B", content = "$a = 0$", sourceBlockIds = Array.Empty<Guid>() }
                    },
                    answer = "A",
                    sourceBlockIds = Array.Empty<Guid>()
                },
                new
                {
                    questionId = q2Id,
                    sequence = 2,
                    stem = "Hàm số $y = x^2$ đồng biến trên khoảng nào?",
                    choices = new[]
                    {
                        new { label = "A", content = "$(0, +\\infty)$", sourceBlockIds = Array.Empty<Guid>() },
                        new { label = "B", content = "$(-\\infty, 0)$", sourceBlockIds = Array.Empty<Guid>() }
                    },
                    answer = "B", // AI initially selected the wrong label
                    sourceBlockIds = Array.Empty<Guid>()
                }
            },
            reviewIssues = Array.Empty<object>(),
            processingVersion = "exam-import-v1"
        };

        var storageMock = new Mock<IObjectStorageService>();
        storageMock
            .Setup(s => s.DownloadAsync("test-bucket", $"imports/{jobId}/result.json", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(aiArtifact))));
        storageMock
            .Setup(s => s.GetPresignedUrlAsync("test-bucket", $"imports/{jobId}/preview.pdf", It.IsAny<TimeSpan>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync("https://s3.amazonaws.com/preview.pdf");

        var userRepoMock = new Mock<IUserRepository>();
        userRepoMock.Setup(u => u.GetTeacherProfileByUserIdAsync(teacherUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(teacherProfile);
        userRepoMock.Setup(u => u.GetStudentProfileByUserIdAsync(studentUserId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(studentProfile);

        var jobRepoMock = new Mock<IExamImportJobRepository>();
        jobRepoMock.Setup(j => j.GetByIdAsync(jobId, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, bool _, CancellationToken _) => jobs.GetValueOrDefault(id));
        jobRepoMock.Setup(j => j.GetCorrectionsByJobIdAsync(jobId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, CancellationToken _) => corrections.Where(c => c.JobId == id).ToList());
        jobRepoMock.Setup(j => j.GetCorrectionAsync(jobId, It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid jId, Guid qId, CancellationToken _) => corrections.FirstOrDefault(c => c.JobId == jId && c.QuestionId == qId));
        jobRepoMock.Setup(j => j.AddCorrectionAsync(It.IsAny<ExamImportQuestionCorrection>(), It.IsAny<CancellationToken>()))
            .Callback<ExamImportQuestionCorrection, CancellationToken>((c, _) => corrections.Add(c));
        jobRepoMock.Setup(j => j.UpdateCorrection(It.IsAny<ExamImportQuestionCorrection>()));
        jobRepoMock.Setup(j => j.Update(It.IsAny<ExamImportJob>()));

        var scheduleRepoMock = new Mock<IScheduleRepository>();
        scheduleRepoMock.Setup(s => s.GetSessionWithDetailsAsync(sessionId, It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(session);

        var assignmentRepoMock = new Mock<IAssignmentRepository>();
        assignmentRepoMock.Setup(a => a.AddAssignmentAsync(It.IsAny<Assignment>(), It.IsAny<CancellationToken>()))
            .Callback<Assignment, CancellationToken>((a, _) => assignments[a.AssignmentId] = a);
        assignmentRepoMock.Setup(a => a.GetAssignmentByIdAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, bool _, bool _, CancellationToken _) => assignments.GetValueOrDefault(id));
        assignmentRepoMock.Setup(a => a.GetPublishedExamsForStudentAsync(studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => assignments.Values.Where(a => a.IsExam && a.Status == AssignmentStatuses.Published).ToList());
        assignmentRepoMock.Setup(a => a.IsStudentEnrolledInClassAsync(classId, studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        assignmentRepoMock.Setup(a => a.GetActiveAttemptAsync(It.IsAny<Guid>(), studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid examId, Guid sId, CancellationToken _) => attempts.Values.FirstOrDefault(at => at.AssignmentId == examId && at.StudentId == sId && at.Status == AttemptStatuses.InProgress));
        assignmentRepoMock.Setup(a => a.GetAttemptsByAssignmentAndStudentAsync(It.IsAny<Guid>(), studentId, It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid examId, Guid sId, CancellationToken _) => attempts.Values.Where(at => at.AssignmentId == examId && at.StudentId == sId).ToList());
        assignmentRepoMock.Setup(a => a.AddAttemptAsync(It.IsAny<AssignmentAttempt>(), It.IsAny<CancellationToken>()))
            .Callback<AssignmentAttempt, CancellationToken>((at, _) => attempts[at.AttemptId] = at);
        assignmentRepoMock.Setup(a => a.GetAttemptByIdAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid id, bool _, bool _, CancellationToken _) =>
            {
                if (!attempts.TryGetValue(id, out var attempt)) return null;
                attempt.Assignment = assignments[attempt.AssignmentId];
                attempt.StudentAnswers = studentAnswers.Where(sa => sa.AttemptId == id).ToList();
                return attempt;
            });
        assignmentRepoMock.Setup(a => a.GetStudentAnswerAsync(It.IsAny<Guid>(), It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((Guid atId, Guid qId, CancellationToken _) => studentAnswers.FirstOrDefault(sa => sa.AttemptId == atId && sa.QuestionId == qId));
        assignmentRepoMock.Setup(a => a.AddStudentAnswerAsync(It.IsAny<StudentAnswer>(), It.IsAny<CancellationToken>()))
            .Callback<StudentAnswer, CancellationToken>((sa, _) => studentAnswers.Add(sa));

        var unitOfWorkMock = new Mock<IUnitOfWork>();
        unitOfWorkMock.Setup(u => u.BeginTransactionAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Mock<IApplicationTransaction>().Object);

        var storageOptions = Options.Create(new ObjectStorageOptions { BucketName = "test-bucket" });

        // -------------------------------------------------------------
        // Step 1: Teacher Review
        // -------------------------------------------------------------
        var teacherCurrentUser = MockCurrentUser.CreateAuthenticated(teacherUserId);
        var reviewService = AssignmentServiceFactory.Create(
            teacherCurrentUser.Object,
            userRepoMock.Object,
            Mock.Of<IAssignmentRepository>(),
            examImportJobRepository: jobRepoMock.Object,
            unitOfWork: unitOfWorkMock.Object,
            objectStorageService: storageMock.Object,
            storageOptions: storageOptions);

        var reviewDto = await reviewService.GetReviewAsync(jobId);
        reviewDto.Status.Should().Be("REVIEW_REQUIRED");
        reviewDto.Questions.Should().HaveCount(2);
        reviewDto.PreviewUrl.Should().Be("https://s3.amazonaws.com/preview.pdf");

        // -------------------------------------------------------------
        // Step 2: Teacher Correction (Fix Q2 answer: (0, +inf) is correct)
        // -------------------------------------------------------------
        var q2Review = reviewDto.Questions.Single(question => question.QuestionId == q2Id);
        var correctedChoices = new List<UpdateExamImportChoiceInput>
        {
            new(q2Review.Choices[0].OptionId, "$(0, +\\infty)$", true, 1),
            new(q2Review.Choices[1].OptionId, "$(-\\infty, 0)$", false, 2)
        };

        var updateQ2Input = new UpdateExamImportQuestionInput(
            Content: "Hàm số $y = x^2$ đồng biến trên khoảng nào?",
            QuestionType: "MCQ",
            Score: 1.0m,
            OrderIndex: 2,
            Explanation: "Đạo hàm $y' = 2x > 0 \\forall x > 0$",
            Choices: correctedChoices);

        var updatedQ2 = await reviewService.UpdateQuestionAsync(jobId, q2Id, updateQ2Input);
        updatedQ2.Choices.First(c => c.Content.Contains("0, +")).IsCorrect.Should().BeTrue();

        await reviewService.UpdateQuestionScoresAsync(
            jobId,
            new UpdateExamImportQuestionScoresInput(
            [
                new UpdateExamImportQuestionScoreItemInput(q1Id, 5.0m),
                new UpdateExamImportQuestionScoreItemInput(q2Id, 5.0m)
            ]));

        // -------------------------------------------------------------
        // Step 3: Teacher Verify
        // -------------------------------------------------------------
        var verifyStatus = await reviewService.VerifyImportAsync(jobId);
        verifyStatus.Status.Should().Be("VERIFIED");
        job.Status.Should().Be(ExamImportStatus.Verified);

        // -------------------------------------------------------------
        // Step 4: Teacher Publish
        // -------------------------------------------------------------
        var publishService = AssignmentServiceFactory.Create(
            teacherCurrentUser.Object,
            userRepoMock.Object,
            assignmentRepoMock.Object,
            scheduleRepository: scheduleRepoMock.Object,
            examImportJobRepository: jobRepoMock.Object,
            unitOfWork: unitOfWorkMock.Object,
            objectStorageService: storageMock.Object,
            storageOptions: storageOptions);

        var publishedExam = await publishService.PublishExamAsync(
            jobId,
            new PublishExamInput(
                SessionId: sessionId,
                Deadline: DateTime.UtcNow.AddDays(7),
                DurationMinutes: 45));
        publishedExam.Should().NotBeNull();
        publishedExam.Status.Should().Be(AssignmentStatuses.Published);
        publishedExam.QuestionCount.Should().Be(2);
        job.Status.Should().Be(ExamImportStatus.Published);
        var createdExamId = publishedExam.ExamId;
        var correctedPublishedQuestion = assignments[createdExamId].Questions.Single(question => question.OrderIndex == 2);
        correctedPublishedQuestion.Options.Single(option => option.Content.Contains("0, +")).IsCorrect.Should().BeTrue();
        correctedPublishedQuestion.Options.Single(option => option.Content.Contains("-\\infty, 0")).IsCorrect.Should().BeFalse();

        // -------------------------------------------------------------
        // Step 5: Student Exam List & Detail
        // -------------------------------------------------------------
        var studentCurrentUser = MockCurrentUser.CreateAuthenticated(studentUserId);
        var gradingService = new GradingService();
        var studentExamService = AssignmentServiceFactory.Create(
            studentCurrentUser.Object,
            userRepoMock.Object,
            assignmentRepoMock.Object,
            gradingService: gradingService,
            unitOfWork: unitOfWorkMock.Object);

        var studentExams = await studentExamService.GetPublishedExamsAsync();
        studentExams.Should().ContainSingle(e => e.ExamId == createdExamId);
        studentExams.First().Name.Should().Be("Kiểm tra Đại số 10");

        var examDetail = await studentExamService.GetExamDetailAsync(createdExamId);
        examDetail.QuestionCount.Should().Be(2);

        // -------------------------------------------------------------
        // Step 6: Student Start Attempt
        // -------------------------------------------------------------
        var attemptStart = await studentExamService.StartAttemptAsync(createdExamId);
        attemptStart.Should().NotBeNull();
        attemptStart.Status.Should().Be(AttemptStatuses.InProgress);
        var attemptId = attemptStart.AttemptId;

        // -------------------------------------------------------------
        // Step 7: Student Fetches Questions (Verify NO answer key leakage)
        // -------------------------------------------------------------
        var attemptQuestions = await studentExamService.GetAttemptQuestionsAsync(attemptId);
        attemptQuestions.Questions.Should().HaveCount(2);
        attemptQuestions.Questions.All(q => q.Choices.Count == 2).Should().BeTrue();
        attemptQuestions.Questions
            .SelectMany(question => question.Choices)
            .Should()
            .OnlyContain(choice => choice.GetType().GetProperty("IsCorrect") == null);

        // -------------------------------------------------------------
        // Step 8: Student Saves Answers (Q1 -> Choice A [correct], Q2 -> Choice A [correct])
        // -------------------------------------------------------------
        var publishedQ1 = assignments[createdExamId].Questions.First(q => q.OrderIndex == 1);
        var publishedQ2 = assignments[createdExamId].Questions.First(q => q.OrderIndex == 2);
        var publishedQ1CorrectChoice = publishedQ1.Options.First(o => o.IsCorrect).OptionId;
        var publishedQ2CorrectChoice = publishedQ2.Options.First(o => o.IsCorrect).OptionId;

        await studentExamService.SaveAnswerAsync(attemptId, publishedQ1.QuestionId, new SaveStudentAnswerInput(publishedQ1CorrectChoice));
        await studentExamService.SaveAnswerAsync(attemptId, publishedQ2.QuestionId, new SaveStudentAnswerInput(publishedQ2CorrectChoice));

        // -------------------------------------------------------------
        // Step 9: Student Reloads (Verify Answers Restored)
        // -------------------------------------------------------------
        var reloadedAttempt = await studentExamService.GetAttemptQuestionsAsync(attemptId);
        reloadedAttempt.SavedAnswers.Should().HaveCount(2);
        reloadedAttempt.SavedAnswers.First(a => a.QuestionId == publishedQ1.QuestionId).SelectedOptionId.Should().Be(publishedQ1CorrectChoice);

        // -------------------------------------------------------------
        // Step 10: Student Submits Attempt & Auto-Grades (10/10 Score)
        // -------------------------------------------------------------
        var submitResult = await studentExamService.SubmitAttemptAsync(attemptId);
        submitResult.Status.Should().Be(AttemptStatuses.Graded);
        attempts[attemptId].Score.Should().Be(10.0m);
        submitResult.Score.Should().BeNull();
        submitResult.CorrectCount.Should().BeNull();
        submitResult.WrongCount.Should().BeNull();
        submitResult.UnansweredCount.Should().BeNull();

        // -------------------------------------------------------------
        // Step 11: Idempotent Double Submit
        // -------------------------------------------------------------
        var doubleSubmitResult = await studentExamService.SubmitAttemptAsync(attemptId);
        doubleSubmitResult.Score.Should().BeNull();
        doubleSubmitResult.Status.Should().Be(AttemptStatuses.Graded);

        // -------------------------------------------------------------
        // Step 12: Student Views Result API
        // -------------------------------------------------------------
        assignmentRepoMock.Setup(a => a.HaveAllStudentsSubmittedAsync(createdExamId, classId, It.IsAny<CancellationToken>())).ReturnsAsync(true);
        (await studentExamService.GetAttemptResultAsync(attemptId)).Score.Should().BeNull("scores stay hidden until the teacher publishes grades");
        attempts[attemptId].GradesPublishedAt = DateTime.UtcNow;
        var finalResult = await studentExamService.GetAttemptResultAsync(attemptId);
        finalResult.Score.Should().Be(10.0m);
        finalResult.TotalQuestions.Should().Be(2);
        finalResult.CorrectCount.Should().Be(2);
    }
}
