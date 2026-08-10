using System.Text.RegularExpressions;
using FluentAssertions;
using TuteClass.Infrastructure.Services;

namespace TuteClass.Application.UnitTests.Infrastructure.Services;

public sealed class TokenHasherTests
{
    [Fact]
    public void Hash_ValidToken_ReturnsDeterministicSha256WithoutRawToken()
    {
        const string rawToken = "sensitive-reset-token";
        var hasher = new TokenHasher();

        var first = hasher.Hash(rawToken);
        var second = hasher.Hash(rawToken);

        first.Should().Be(second);
        first.Should().HaveLength(64);
        Regex.IsMatch(first, "^[0-9a-f]{64}$").Should().BeTrue();
        first.Should().NotContain(rawToken);
    }
}
