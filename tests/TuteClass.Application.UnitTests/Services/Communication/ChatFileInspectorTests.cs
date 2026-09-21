using System.Buffers.Binary;
using System.Text;
using FluentAssertions;
using TuteClass.Application.Common.Exceptions;
using TuteClass.Application.Services.Communication;
using TuteClass.Domain.Enums;
using TuteClass.Infrastructure.FileStorage;

namespace TuteClass.Application.UnitTests.Services.Communication;

public sealed class ChatFileInspectorTests
{
    private readonly ChatFileInspector _inspector = new();

    [Fact]
    public void Inspect_ZipWithPkMagic_ReturnsArchive()
    {
        var content = Encoding.ASCII.GetBytes("PK\u0003\u0004payload");
        var result = _inspector.Inspect("notes.zip", "application/zip", content, content.Length);

        result.MediaKind.Should().Be(ChatMediaKind.Archive);
        result.ContentType.Should().Be("application/zip");
        result.Extension.Should().Be(".zip");
    }

    [Fact]
    public void Inspect_RarMagic_ReturnsArchive()
    {
        var content = Encoding.ASCII.GetBytes("Rar!\u001a\u0007\u0000payload");
        var result = _inspector.Inspect("pack.rar", "application/vnd.rar", content, content.Length);

        result.MediaKind.Should().Be(ChatMediaKind.Archive);
        result.Extension.Should().Be(".rar");
    }

    [Fact]
    public void Inspect_ZipExtensionWithoutPk_ThrowsUnsupported()
    {
        var content = Encoding.ASCII.GetBytes("Rar!notazip");
        var act = () => _inspector.Inspect("notes.zip", "application/zip", content, content.Length);
        act.Should().Throw<UnsupportedMediaTypeException>();
    }

    [Theory]
    [InlineData("setup.exe", "MZ")]
    [InlineData("archive.7z", "7z")]
    public void Inspect_BlockedTypes_ThrowUnsupported(string fileName, string kind)
    {
        byte[] content = kind == "7z"
            ? [0x37, 0x7A, 0xBC, 0xAF, 0x27, 0x1C, 0x00]
            : [0x4D, 0x5A, 0x90, 0x00];
        var act = () => _inspector.Inspect(fileName, "application/octet-stream", content, content.Length);
        act.Should().Throw<UnsupportedMediaTypeException>();
    }

    [Fact]
    public void Inspect_Png_ReturnsImageDimensions()
    {
        var content = MinimalPng(32, 16);
        var result = _inspector.Inspect("photo.png", "image/png", content, content.Length);
        result.MediaKind.Should().Be(ChatMediaKind.Image);
        result.Width.Should().Be(32);
        result.Height.Should().Be(16);
    }

    [Fact]
    public void Inspect_JfifWithJpegMagic_ReturnsImage()
    {
        var content = MinimalJpeg(40, 24);
        var result = _inspector.Inspect("photo.jfif", "image/jpeg", content, content.Length);

        result.MediaKind.Should().Be(ChatMediaKind.Image);
        result.ContentType.Should().Be("image/jpeg");
        result.Extension.Should().Be(".jfif");
        result.Width.Should().Be(40);
        result.Height.Should().Be(24);
    }

    [Fact]
    public void Inspect_JfifWithImageJfifMime_ReturnsImage()
    {
        var content = MinimalJpeg(40, 24);
        var result = _inspector.Inspect("photo.jfif", "image/jfif", content, content.Length);

        result.MediaKind.Should().Be(ChatMediaKind.Image);
        result.ContentType.Should().Be("image/jpeg");
    }

    [Fact]
    public void Inspect_WebmMagic_ReturnsAudio()
    {
        byte[] content = [0x1A, 0x45, 0xDF, 0xA3, 0x00, 0x00, 0x00, 0x01];
        var result = _inspector.Inspect("voice.webm", "audio/webm", content, content.Length);

        result.MediaKind.Should().Be(ChatMediaKind.Audio);
        result.ContentType.Should().Be("audio/webm");
        result.Extension.Should().Be(".webm");
    }

    [Fact]
    public void Inspect_OggMagic_ReturnsAudio()
    {
        var content = Encoding.ASCII.GetBytes("OggS").Concat(new byte[] { 0x00, 0x02 }).ToArray();
        var result = _inspector.Inspect("voice.ogg", "audio/ogg", content, content.Length);

        result.MediaKind.Should().Be(ChatMediaKind.Audio);
        result.Extension.Should().Be(".ogg");
    }

    [Fact]
    public void Inspect_Mp4Ftyp_ReturnsAudio()
    {
        var content = new byte[16];
        Encoding.ASCII.GetBytes("ftyp").CopyTo(content, 4);
        Encoding.ASCII.GetBytes("M4A ").CopyTo(content, 8);
        var result = _inspector.Inspect("voice.m4a", "audio/mp4", content, content.Length);

        result.MediaKind.Should().Be(ChatMediaKind.Audio);
        result.ContentType.Should().Be("audio/mp4");
    }

    [Fact]
    public void Inspect_JfifWithoutJpegMagic_ThrowsUnsupported()
    {
        var content = MinimalPng(32, 16);
        var act = () => _inspector.Inspect("photo.jfif", "image/jpeg", content, content.Length);
        act.Should().Throw<UnsupportedMediaTypeException>();
    }

    private static byte[] MinimalPng(int width, int height)
    {
        var bytes = new byte[24];
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        signature.CopyTo(bytes);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16, 4), width);
        BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20, 4), height);
        return bytes;
    }

    private static byte[] MinimalJpeg(int width, int height)
    {
        var bytes = new byte[12];
        bytes[0] = 0xFF;
        bytes[1] = 0xD8;
        bytes[2] = 0xFF;
        bytes[3] = 0xC0;
        bytes[4] = 0x00;
        bytes[5] = 0x0B;
        bytes[6] = 0x08;
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(7, 2), (ushort)height);
        BinaryPrimitives.WriteUInt16BigEndian(bytes.AsSpan(9, 2), (ushort)width);
        return bytes;
    }
}
