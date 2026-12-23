using FluentAssertions;
using TuteClass.Application.Common.Validation;
using TuteClass.Application.Services.Assignments.Models;
using TuteClass.Application.Services.Assignments.Validators;
using AppValidationException = TuteClass.Application.Common.Exceptions.ValidationException;

namespace TuteClass.Application.UnitTests.Services.Assignments;

public sealed class StemVisualValidatorTests
{
    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task RegenerateRejectsIncompleteSourceBinding(bool hasId, bool hasVersion)
    {
        var input = new VisualRegenerateInput(1, new string('a', 64), "request",
            hasId ? Guid.NewGuid() : null, hasVersion ? 1 : null);
        await Assert.ThrowsAsync<AppValidationException>(() =>
            new VisualRegenerateValidator().ValidateAndThrowAppAsync(input));
    }

    [Theory]
    [InlineData(0, 1, "invalid")]
    [InlineData(1, 0, "invalid")]
    [InlineData(1, 1, "invalid")]
    public async Task SelectionRejectsInvalidRevisionOrHash(int questionVersion, int visualVersion, string hash)
    {
        var input = new VisualSelectionInput(questionVersion, hash, Guid.NewGuid(), visualVersion);
        await Assert.ThrowsAsync<AppValidationException>(() =>
            new VisualSelectionValidator().ValidateAndThrowAppAsync(input));
    }

    [Fact]
    public async Task RegenerateAcceptsCompleteSourceBinding()
    {
        var input = new VisualRegenerateInput(1, new string('a', 64), "request", Guid.NewGuid(), 2);
        (await new VisualRegenerateValidator().ValidateAsync(input)).IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task CancelSelectionCanOmitOutputHash()
    {
        var input = new VisualSelectionInput(1, new string('a', 64), Guid.NewGuid(), 1);
        (await new VisualSelectionValidator().ValidateAsync(input)).IsValid.Should().BeTrue();
    }
}
