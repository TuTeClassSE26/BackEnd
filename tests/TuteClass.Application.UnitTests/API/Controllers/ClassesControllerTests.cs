using FluentAssertions;
using Moq;
using TuteClass.API.Contracts.Classes;
using TuteClass.API.Controllers;
using TuteClass.Application.Services.Classes;
using TuteClass.Application.Services.Classes.Models;

namespace TuteClass.Application.UnitTests.API.Controllers;

public sealed class ClassesControllerTests
{
    [Fact]
    public void UpdateClassSettingsRequest_DoesNotExposeOwnershipOrSubjectIdentifiers()
    {
        var propertyNames = typeof(UpdateClassSettingsRequest)
            .GetProperties()
            .Select(property => property.Name);

        propertyNames.Should().NotContain(
            ["ClassId", "TeacherId", "SubjectId", "CreatedAt", "IsDeleted", "DeletedAt", "DeletedByUserId"]);
    }

    [Fact]
    public async Task GenerateInvitation_VietnamOffsetExpiry_MapsToUtcBeforeCallingService()
    {
        var classId = Guid.NewGuid();
        var service = new Mock<IClassService>();
        GenerateClassInvitationInput? capturedInput = null;

        service
            .Setup(x => x.GenerateInvitationAsync(
                classId,
                It.IsAny<GenerateClassInvitationInput>(),
                It.IsAny<CancellationToken>()))
            .Callback<Guid, GenerateClassInvitationInput, CancellationToken>((_, input, _) => capturedInput = input)
            .ReturnsAsync(new ClassInvitationDto(
                Guid.NewGuid(),
                classId,
                "12345678",
                "token",
                "http://localhost:8081/join-class?token=token",
                10,
                0,
                new DateTime(2026, 8, 14, 3, 0, 0, DateTimeKind.Utc),
                true,
                Guid.NewGuid(),
                new DateTime(2026, 8, 13, 0, 0, 0, DateTimeKind.Utc)));

        var controller = new ClassesController(service.Object);
        var request = new GenerateClassInvitationRequest(
            10,
            new DateTimeOffset(2026, 8, 14, 10, 0, 0, TimeSpan.FromHours(7)));

        await controller.GenerateInvitation(classId, request, CancellationToken.None);

        capturedInput.Should().NotBeNull();
        capturedInput!.ExpiresAt.Should().Be(new DateTime(2026, 8, 14, 3, 0, 0, DateTimeKind.Utc));
    }
}
