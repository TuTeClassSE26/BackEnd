using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Common.Interfaces;
using TuteClass.Application.IRepository;
using TuteClass.Application.Services.Schedules;
using TuteClass.Application.Services.Schedules.Models;
using TuteClass.Application.Services.Schedules.Validators;
using TuteClass.Application.UnitTests.TestHelpers;
using TuteClass.Domain.Entities.Classes;
using TuteClass.Domain.Entities.Schedules;
using TuteClass.Domain.Entities.Users;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.Services.Schedules;

public sealed class CreateScheduleTests
{
    [Fact]
    public async Task CreateSchedule_SingleSchedule_OptionalLocationAndLink_Succeeds()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        var classEntity = new ClassEntity
        {
            ClassId = classId,
            TeacherId = teacherId
        };

        var classRepo = new Mock<IClassRepository>();
        classRepo.Setup(x => x.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(classEntity);

        var userRepo = new Mock<IUserRepository>();
        userRepo.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                Role = new Role { RoleId = 2, RoleName = RoleNames.Teacher },
                TeacherProfile = new TeacherProfile { TeacherId = teacherId, UserId = userId }
            });

        var scheduleRepo = new Mock<IScheduleRepository>();
        scheduleRepo.Setup(x => x.HasConflictingSessionAsync(
            classId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var sut = new ScheduleService(
            scheduleRepo.Object,
            classRepo.Object,
            userRepo.Object,
            Mock.Of<IUnitOfWork>(),
            Mock.Of<IAssignmentRepository>(),
            new UpdateSessionInputValidator(),
            new UpdateSessionStatusInputValidator(),
            new UpdatePatternInputValidator(Mock.Of<IDateTime>(value => value.UtcNow == DateTime.UtcNow)),
            new ConvertToRecurringInputValidator(),
            MockCurrentUser.CreateAuthenticated(userId).Object,
            Mock.Of<IDateTime>(value => value.UtcNow == DateTime.UtcNow),
            new CreateScheduleInputValidator(),
            NullLogger<ScheduleService>.Instance,
            Mock.Of<INotificationOutboxWriter>());

        var input = new CreateScheduleInput(
            ClassId: classId,
            DailySchedules:
            [
                new DayScheduleInput(
                    DayOfWeek.Monday,
                    [
                        new TimeSlotInput("12:30", "14:00"),
                        new TimeSlotInput("17:30", "20:00")
                    ]
                )
            ],
            IsRecurring: false,
            StartDate: new DateTime(2026, 8, 10, 0, 0, 0, DateTimeKind.Utc),
            Location: null,      // Optional
            MeetingLink: null    // Optional
        );

        // Act
        var result = await sut.CreateScheduleAsync(input);

        // Assert
        result.Should().NotBeNull();
        result.GeneratedSessionsCount.Should().Be(2);
        result.PatternId.Should().BeNull();
        result.Message.Should().Contain("thành công");

        scheduleRepo.Verify(x => x.AddSessionsAsync(
            It.Is<IEnumerable<ClassSession>>(sessions =>
                sessions.Count() == 2 &&
                sessions.All(s => s.Location == null && s.MeetingLink == null)),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task CreateSchedule_ConflictingTime_ThrowsBadRequest()
    {
        // Arrange
        var userId = Guid.NewGuid();
        var teacherId = Guid.NewGuid();
        var classId = Guid.NewGuid();

        var classRepo = new Mock<IClassRepository>();
        classRepo.Setup(x => x.GetByIdWithDetailsAsync(classId, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new ClassEntity { ClassId = classId, TeacherId = teacherId });

        var userRepo = new Mock<IUserRepository>();
        userRepo.Setup(x => x.GetByIdWithProfilesAsync(userId, true, It.IsAny<CancellationToken>()))
            .ReturnsAsync(new User
            {
                UserId = userId,
                Role = new Role { RoleId = 2, RoleName = RoleNames.Teacher },
                TeacherProfile = new TeacherProfile { TeacherId = teacherId, UserId = userId }
            });

        var scheduleRepo = new Mock<IScheduleRepository>();
        scheduleRepo.Setup(x => x.HasConflictingSessionAsync(
            classId, It.IsAny<DateTime>(), It.IsAny<DateTime>(), null, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true); // Simulate conflict

        var sut = new ScheduleService(
            scheduleRepo.Object,
            classRepo.Object,
            userRepo.Object,
            Mock.Of<IUnitOfWork>(),
            Mock.Of<IAssignmentRepository>(),
            new UpdateSessionInputValidator(),
            new UpdateSessionStatusInputValidator(),
            new UpdatePatternInputValidator(Mock.Of<IDateTime>(value => value.UtcNow == DateTime.UtcNow)),
            new ConvertToRecurringInputValidator(),
            MockCurrentUser.CreateAuthenticated(userId).Object,
            Mock.Of<IDateTime>(value => value.UtcNow == DateTime.UtcNow),
            new CreateScheduleInputValidator(),
            NullLogger<ScheduleService>.Instance,
            Mock.Of<INotificationOutboxWriter>());

        var input = new CreateScheduleInput(
            ClassId: classId,
            DailySchedules:
            [
                new DayScheduleInput(DayOfWeek.Monday, [new TimeSlotInput("12:30", "14:00")])
            ],
            IsRecurring: false,
            StartDate: new DateTime(2026, 8, 10, 0, 0, 0, DateTimeKind.Utc)
        );

        // Act & Assert
        var act = () => sut.CreateScheduleAsync(input);
        await act.Should().ThrowAsync<BadRequestException>()
            .WithMessage("*trùng khung giờ*");
    }
}
