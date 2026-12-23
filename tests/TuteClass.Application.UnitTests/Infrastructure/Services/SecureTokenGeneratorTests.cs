using System.Text.RegularExpressions;
using FluentAssertions;
using TuteClass.Infrastructure.Services;

namespace TuteClass.Application.UnitTests.Infrastructure.Services;

public sealed class SecureTokenGeneratorTests
{
    [Fact]
    public void GenerateToken_DefaultLength_ReturnsUniqueUrlSafeHighEntropyTokens()
    {
        var generator = new SecureTokenGenerator();

        var tokens = Enumerable.Range(0, 100)
            .Select(_ => generator.GenerateToken())
            .ToArray();

        tokens.Should().OnlyHaveUniqueItems();
        tokens.Should().OnlyContain(token => token.Length >= 43);
        tokens.Should().OnlyContain(token => Regex.IsMatch(token, "^[A-Za-z0-9_-]+$"));
    }

    [Fact]
    public void GenerateToken_UnsafeByteLength_ThrowsArgumentOutOfRangeException()
    {
        var generator = new SecureTokenGenerator();

        var act = () => generator.GenerateToken(15);

        act.Should().Throw<ArgumentOutOfRangeException>();
    }

    [Fact]
    public void GenerateNumericCode_DefaultLength_ReturnsSixDigitCode()
    {
        var generator = new SecureTokenGenerator();

        var code = generator.GenerateNumericCode();

        code.Should().MatchRegex(@"^\d{6}$");
    }
}
