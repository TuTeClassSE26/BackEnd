using Microsoft.EntityFrameworkCore;
using MockQueryable.Moq;
using Moq;
using TuteClass.Application.Common.Interfaces;

namespace TuteClass.Application.UnitTests.TestHelpers;

public static class MockDbContextFactory
{
    public static Mock<IApplicationDbContext> Create()
    {
        var mock = new Mock<IApplicationDbContext>();
        mock.Setup(x => x.SaveChangesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(1);
        return mock;
    }

    public static Mock<DbSet<T>> CreateDbSet<T>(IEnumerable<T> data)
        where T : class
    {
        return data.AsQueryable().BuildMockDbSet();
    }
}
