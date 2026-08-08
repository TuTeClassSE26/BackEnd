using Moq;
using TuteClass.Application.Common.Interfaces;

namespace TuteClass.Application.UnitTests.TestHelpers;

public static class MockCurrentUser
{
    public static Mock<ICurrentUser> CreateAuthenticated(Guid userId, string email = "user@test.com")
    {
        var mock = new Mock<ICurrentUser>();
        mock.Setup(x => x.UserId).Returns(userId);
        mock.Setup(x => x.Email).Returns(email);
        mock.Setup(x => x.IsAuthenticated).Returns(true);
        return mock;
    }

    public static Mock<ICurrentUser> CreateAnonymous()
    {
        var mock = new Mock<ICurrentUser>();
        mock.Setup(x => x.UserId).Returns((Guid?)null);
        mock.Setup(x => x.Email).Returns((string?)null);
        mock.Setup(x => x.IsAuthenticated).Returns(false);
        return mock;
    }
}
