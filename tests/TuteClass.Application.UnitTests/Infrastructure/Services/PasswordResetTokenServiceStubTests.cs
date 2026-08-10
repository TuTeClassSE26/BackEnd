using FluentAssertions;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Infrastructure.Services;

namespace TuteClass.Application.UnitTests.Infrastructure.Services;

public sealed class PasswordResetTokenServiceStubTests
{
    private readonly PasswordResetTokenServiceStub _sut = new();

    [Fact]
    public async Task ValidateTokenAndGetEmailAsync_ShouldFailSafeWithServiceUnavailable()
    {
        var act = async () => await _sut.ValidateTokenAndGetEmailAsync("any-token");

        await act.Should().ThrowAsync<ServiceUnavailableException>()
            .WithMessage("*unavailable*");
    }

    [Fact]
    public async Task InvalidateTokenAsync_ShouldFailSafeWithServiceUnavailable()
    {
        var act = async () => await _sut.InvalidateTokenAsync("any-token");

        await act.Should().ThrowAsync<ServiceUnavailableException>()
            .WithMessage("*unavailable*");
    }
}
