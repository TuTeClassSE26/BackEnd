using System.Text;
using FluentAssertions;
using TuteClass.Application.Common.Exceptions;

namespace TuteClass.Application.UnitTests.Services.Materials;

public sealed partial class MaterialServiceTests
{
    [Fact]
    public async Task Upload_WithoutKind_FilesImagesAsMediaAndPdfsAsDocuments()
    {
        var image = await service.UploadAsync(null, "hinh.png", new MemoryStream([137, 80, 78, 71, 13, 10, 26, 10, 1]), first.SessionId, default);
        var pdf = await service.UploadAsync(null, "de-cuong.pdf", new MemoryStream(Encoding.ASCII.GetBytes("%PDF-1.7 test")), first.SessionId, default);

        image.Kind.Should().Be("media");
        pdf.Kind.Should().Be("docs");
        db.LearningMaterials.Single(x => x.MaterialId == image.MaterialId).ContentType.Should().Be("image/png");
    }

    [Fact]
    public async Task Upload_WithoutKind_RejectsUnsupportedFilesBeforeStoringThem()
    {
        await FluentActions.Awaiting(() => service.UploadAsync(null, "ghi-chu.txt", new MemoryStream(Encoding.ASCII.GetBytes("hello")), null, default))
            .Should().ThrowAsync<BadRequestException>().WithMessage("Định dạng file không được hỗ trợ*");
        files.Should().BeEmpty();
    }
}
