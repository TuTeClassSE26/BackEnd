using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Validators;

namespace TuteClass.Application.UnitTests.TestHelpers;

internal static class AssignmentServiceFactory
{
    public static AssignmentService Create(
        ICurrentUser currentUser,
        IUserRepository userRepository,
        IAssignmentRepository assignmentRepository,
        IClassRepository? classRepository = null,
        IScheduleRepository? scheduleRepository = null,
        IExamImportJobRepository? examImportJobRepository = null,
        ISubjectRepository? subjectRepository = null,
        IOutboxRepository? outboxRepository = null,
        IExamImportFileValidator? fileValidator = null,
        IGradingService? gradingService = null,
        IEssayGradingAiClient? essayGradingAiClient = null,
        IUnitOfWork? unitOfWork = null,
        IObjectStorageService? objectStorageService = null,
        IOptions<ObjectStorageOptions>? storageOptions = null,
        ILogger<AssignmentService>? logger = null,
        INotificationOutboxWriter? notificationOutboxWriter = null,
        TuteClass.Application.Services.Subscriptions.ISubscriptionService? subscriptionService = null,
        IProcessedEventRepository? processedEventRepository = null)
    {
        unitOfWork ??= Mock.Of<IUnitOfWork>();
        if (unitOfWork is IMocked<IUnitOfWork> mocked &&
            !mocked.Mock.Setups.Any(setup => setup.Expression.Body is System.Linq.Expressions.MethodCallExpression call &&
                call.Method.Name == nameof(IUnitOfWork.BeginTransactionAsync)))
            mocked.Mock.Setup(x => x.BeginTransactionAsync(It.IsAny<CancellationToken>()))
                .ReturnsAsync(() => Mock.Of<IApplicationTransaction>());
        return new(
            currentUser,
            userRepository,
            classRepository ?? Mock.Of<IClassRepository>(),
            assignmentRepository,
            scheduleRepository ?? Mock.Of<IScheduleRepository>(),
            examImportJobRepository ?? Mock.Of<IExamImportJobRepository>(),
            subjectRepository ?? Mock.Of<ISubjectRepository>(),
            outboxRepository ?? Mock.Of<IOutboxRepository>(),
            fileValidator ?? Mock.Of<IExamImportFileValidator>(),
            gradingService ?? new GradingService(),
            essayGradingAiClient ?? Mock.Of<IEssayGradingAiClient>(),
            unitOfWork ?? Mock.Of<IUnitOfWork>(),
            objectStorageService ?? Mock.Of<IObjectStorageService>(),
            storageOptions ?? Options.Create(new ObjectStorageOptions { BucketName = "test-bucket" }),
            logger ?? NullLogger<AssignmentService>.Instance,
            notificationOutboxWriter ?? Mock.Of<INotificationOutboxWriter>(),
            subscriptionService ?? Mock.Of<TuteClass.Application.Services.Subscriptions.ISubscriptionService>(),
            processedEventRepository ?? Mock.Of<IProcessedEventRepository>());
    }
}
