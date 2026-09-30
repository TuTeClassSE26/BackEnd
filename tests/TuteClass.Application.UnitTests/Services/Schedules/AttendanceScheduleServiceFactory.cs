using FluentValidation;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Notifications.Outbox;
using TuteClass.Application.Services.Schedules;
using TuteClass.Application.Services.Schedules.Models;

namespace TuteClass.Application.UnitTests.Services.Schedules;

internal static class AttendanceScheduleServiceFactory
{
    internal static ScheduleService Create(
        IScheduleRepository schedules, IUserRepository users, ICurrentUser current,
        IDateTime clock, IUnitOfWork unitOfWork) => new(
            schedules,
            new Mock<IClassRepository>().Object,
            users,
            unitOfWork,
            new Mock<IAssignmentRepository>().Object,
            new Mock<IValidator<UpdateSessionInput>>().Object,
            new Mock<IValidator<UpdateSessionStatusInput>>().Object,
            new Mock<IValidator<UpdatePatternInput>>().Object,
            new Mock<IValidator<ConvertToRecurringInput>>().Object,
            current,
            clock,
            new Mock<IValidator<CreateScheduleInput>>().Object,
            NullLogger<ScheduleService>.Instance,
            new Mock<INotificationOutboxWriter>().Object);
}
