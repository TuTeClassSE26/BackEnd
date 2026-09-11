using FluentAssertions;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Notifications.Outbox;
using TuteClass.Domain.Entities.Notifications;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Notifications.Outbox;

public sealed class NotificationOutboxWriterTests
{
    [Fact]
    public async Task Enqueue_SkipsWhenOperationKeyExists()
    {
        var outbox = new Mock<INotificationOutboxRepository>();
        outbox.Setup(x => x.OperationKeyExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        var clock = new Mock<IDateTime>();
        clock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        var writer = new NotificationOutboxWriter(outbox.Object, clock.Object);
        await writer.EnqueueAsync(
            NotificationEvents.MembershipRequested(
                Guid.NewGuid(),
                Guid.NewGuid(),
                "Lớp A",
                Guid.NewGuid()));

        outbox.Verify(
            x => x.AddAsync(It.IsAny<NotificationOutbox>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    [Fact]
    public async Task Enqueue_WritesWhenRecipientsExist()
    {
        var outbox = new Mock<INotificationOutboxRepository>();
        outbox.Setup(x => x.OperationKeyExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);
        var clock = new Mock<IDateTime>();
        clock.Setup(x => x.UtcNow).Returns(DateTime.UtcNow);

        var writer = new NotificationOutboxWriter(outbox.Object, clock.Object);
        var teacherId = Guid.NewGuid();
        await writer.EnqueueAsync(
            NotificationEvents.MembershipRequested(
                Guid.NewGuid(),
                Guid.NewGuid(),
                "Lớp A",
                teacherId));

        outbox.Verify(
            x => x.AddAsync(
                It.Is<NotificationOutbox>(e =>
                    e.EventType == NotificationEventTypes.MembershipRequested
                    && e.RecipientUserIdsJson.Contains(teacherId.ToString())),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Enqueue_NoRecipients_DoesNotWrite()
    {
        var outbox = new Mock<INotificationOutboxRepository>();
        var writer = new NotificationOutboxWriter(outbox.Object, Mock.Of<IDateTime>());

        await writer.EnqueueAsync(
            new NotificationOutboxEnqueueCommand(
                NotificationEventTypes.ScheduleCreated,
                "schedule.created:x",
                NotificationCategory.Schedule,
                "t",
                "s",
                "c",
                null,
                null,
                null,
                Guid.NewGuid(),
                []));

        outbox.Verify(
            x => x.AddAsync(It.IsAny<NotificationOutbox>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }
}
