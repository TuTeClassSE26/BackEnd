using TuteClass.Domain.Enums;
using Xunit;

namespace TuteClass.Application.UnitTests.Domain.Enums;

public class ClassGradeLevelsTests
{
    [Theory]
    [InlineData("Grade9", 9)]
    [InlineData("Grade10", 10)]
    [InlineData("Grade11", 11)]
    [InlineData("Grade12", 12)]
    [InlineData("grade6", 6)]
    public void ToSchoolGrade_ParsesSchoolGrades(string storageValue, int expected)
        => Assert.Equal(expected, ClassGradeLevels.ToSchoolGrade(storageValue));

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("University")]
    [InlineData("College")]
    [InlineData("Other")]
    [InlineData("Grade13")]
    public void ToSchoolGrade_ReturnsNullOutsideSchoolGrades(string? storageValue)
        => Assert.Null(ClassGradeLevels.ToSchoolGrade(storageValue));
}
