using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Moq;
using TuteClass.API.Contracts.Assignments;
using TuteClass.API.Controllers;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.API.Controllers;

public sealed class AssignmentBankContractTests
{
    [Theory]
    [InlineData("teacherId", "\"00000000-0000-0000-0000-000000000001\"")]
    [InlineData("ownerId", "\"00000000-0000-0000-0000-000000000001\"")]
    [InlineData("isDeleted", "true")]
    [InlineData("isRemovedFromBank", "true")]
    [InlineData("status", "\"Closed\"")]
    public void Move_RejectsUnexpectedFields(string field, string value)
    {
        var json = "{\"folderId\":null,\"expectedVersion\":\"" + Guid.NewGuid() + "\",\"" + field + "\":" + value + "}";
        Action read = () => JsonSerializer.Deserialize<MoveBankAssignmentRequest>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        read.Should().Throw<JsonException>();
    }

    [Fact]
    public void OmittedDestination_IsNotInterpretedAsMoveToRoot()
    {
        Action read = () => JsonSerializer.Deserialize<MoveBankAssignmentRequest>("{}", new JsonSerializerOptions(JsonSerializerDefaults.Web));
        read.Should().Throw<JsonException>();
        Action folderRead = () => JsonSerializer.Deserialize<MoveAssignmentFolderRequest>("{}", new JsonSerializerOptions(JsonSerializerDefaults.Web));
        folderRead.Should().Throw<JsonException>();
    }

    [Theory]
    [InlineData(FolderDeleteModes.MoveToRoot)]
    [InlineData(FolderDeleteModes.RemoveFromBank)]
    public async Task Delete_RequiresTeacherAndForwardsExplicitModeAndVersion(string mode)
    {
        var auth = (AuthorizeAttribute)Attribute.GetCustomAttribute(typeof(AssignmentsController), typeof(AuthorizeAttribute))!;
        auth.Roles.Should().Be(RoleNames.Teacher);
        var id = Guid.NewGuid();
        var version = Guid.NewGuid();
        var expected = new DeleteAssignmentFolderResult(id, mode, 3, 1, null);
        var service = new Mock<IAssignmentService>(MockBehavior.Strict);
        service.Setup(s => s.DeleteAssignmentFolderAsync(id, mode, version, default)).ReturnsAsync(expected);
        var response = await new AssignmentsController(service.Object).DeleteFolder(id, mode, version, default);
        response.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(expected);
        service.VerifyAll();
    }
}
