using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.ModelBinding.Validation;
using Microsoft.Extensions.DependencyInjection;
using Moq;
using TuteClass.API.Contracts.Assignments;
using TuteClass.API.Controllers;
using TuteClass.Application.Services.Assignments;
using TuteClass.Application.Services.Materials;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Domain.Enums;

namespace TuteClass.Application.UnitTests.API.Controllers;

public sealed class AntiCheatContractTests
{
    [Theory]
    [InlineData("TAB_SWITCH", true)]
    [InlineData("", false)]
    [InlineData(null, false)]
    [InlineData("ABCDEFGHIJKLMNOPQRSTUVWXYZ1234567890", false)]
    public void MvcValidation_HandlesRecordWithoutThrowing(string? type, bool valid)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddMvc();
        using var provider = services.BuildServiceProvider();
        var context = new ActionContext { HttpContext = new DefaultHttpContext { RequestServices = provider } };
        var validator = provider.GetRequiredService<IObjectModelValidator>();
        validator.Validate(context, null, "", new ReportViolationRequest(type!, Guid.NewGuid()));
        context.ModelState.IsValid.Should().Be(valid);
    }
    [Theory]
    [InlineData("studentId", "\"00000000-0000-0000-0000-000000000000\"")]
    [InlineData("violationCount", "0")]
    [InlineData("autoSubmit", "false")]
    [InlineData("status", "\"InProgress\"")]
    [InlineData("submitReason", "\"STUDENT_SUBMIT\"")]
    [InlineData("metadata", "\"browser contents\"")]
    public void ForbiddenProperties_AreRejectedByRequestDeserializer(string field, string value)
    {
        var json = "{\"type\":\"TAB_SWITCH\",\"incidentId\":\"" + Guid.NewGuid() + "\",\"" + field + "\":" + value + "}";
        var read = () => JsonSerializer.Deserialize<ReportViolationRequest>(json, new JsonSerializerOptions(JsonSerializerDefaults.Web));
        read.Should().Throw<JsonException>();
    }

    [Theory]
    [InlineData("TAB_SWITCH")]
    [InlineData("WINDOW_BLUR")]
    [InlineData("FULLSCREEN_EXIT")]
    [InlineData("COPY_ATTEMPT")]
    [InlineData("PASTE_ATTEMPT")]
    [InlineData("CUT_ATTEMPT")]
    [InlineData("SCREENSHOT_ATTEMPT")]
    [InlineData("SCREEN_RECORD_ATTEMPT")]
    public void SupportedTypes_AreAccepted(string type) => ExamViolationTypes.IsValid(type).Should().BeTrue();

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("tab_switch")]
    [InlineData("ARBITRARY")]
    public void ArbitraryTypes_AreRejected(string? type) => ExamViolationTypes.IsValid(type).Should().BeFalse();

    [Fact]
    public async Task Controller_RequiresStudent_MapsHeaderAndBody_ToApplicationInput()
    {
        var authorization = (AuthorizeAttribute)Attribute.GetCustomAttribute(typeof(StudentExamsController), typeof(AuthorizeAttribute))!;
        authorization.Roles.Should().Be(RoleNames.Student);
        var attemptId = Guid.NewGuid();
        var key = Guid.NewGuid();
        var request = new ReportViolationRequest("TAB_SWITCH", Guid.NewGuid(), DateTimeOffset.UtcNow);
        var expected = new ViolationResultDto(1, 2, "WARNING", "ACTIVE", null);
        var service = new Mock<IAssignmentService>();
        service.Setup(s => s.ReportViolationAsync(attemptId,
            new ReportViolationInput(request.Type, request.IncidentId, key, request.ClientOccurredAt), It.IsAny<CancellationToken>()))
            .ReturnsAsync(expected);
        var response = await new StudentExamsController(service.Object, new Mock<IMaterialService>().Object).ReportViolation(attemptId, key, request, default);
        response.Result.Should().BeOfType<OkObjectResult>().Which.Value.Should().Be(expected);
    }
}
