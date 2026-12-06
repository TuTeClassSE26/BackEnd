using System.Net;
using System.Net.Http.Headers;
using System.Text;
using TuteClass.IntegrationTests.Infrastructure;

namespace TuteClass.IntegrationTests.Tests;

/// <summary>
/// Module 6 - Document Management (TCMS-DOC-*): API ↔ MinIO (S3) ↔ Postgres.
/// </summary>
[Trait("Module", "Document Management")]
public sealed class DocumentManagementTests
{
    private static readonly byte[] TinyPdf = Encoding.ASCII.GetBytes("%PDF-1.4\n1 0 obj<<>>endobj\ntrailer<<>>\n%%EOF\n");
    private static readonly byte[] TinyPng = Convert.FromBase64String(
        "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mP8z8BQDwAEhQGAhKmMIQAAAABJRU5ErkJggg==");

    private static MultipartFormDataContent Form(byte[] bytes, string fileName, string mime, string kind)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue(mime);
        return new MultipartFormDataContent { { file, "file", fileName }, { new StringContent(kind), "kind" } };
    }

    private static async Task<Guid> UploadAsync(ApiClient teacher, string name = "it-doc.pdf")
    {
        var res = await teacher.PostMultipartAsync("/api/materials/upload", Form(TinyPdf, name, "application/pdf", "docs"));
        res.ShouldBe(HttpStatusCode.OK);
        return res.Id("materialId");
    }

    [Fact, Trait("TC", "TCMS-DOC-01")]
    public async Task Upload_Pdf_Stores_Metadata_And_Object()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var id = await UploadAsync(teacher, $"it-{TestEnv.RunId}.pdf");

        (await TestDb.ScalarAsync<long>("""SELECT "FileSize" FROM "LearningMaterials" WHERE "MaterialId" = @id""", ("id", id)))
            .Should().Be(TinyPdf.Length);

        // TCMS-DOC-03 Download: nội dung tải về phải trùng byte với file đã upload (đi qua MinIO)
        var (status, bytes, _) = await teacher.GetBytesAsync($"/api/materials/{id}/download");
        status.Should().Be(HttpStatusCode.OK);
        bytes.Should().Equal(TinyPdf);
    }

    [Fact, Trait("TC", "TCMS-DOC-01")]
    public async Task Upload_Image_As_Media()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var res = await teacher.PostMultipartAsync("/api/materials/upload", Form(TinyPng, "it.png", "image/png", "media"));
        res.ShouldBe(HttpStatusCode.OK)["kind"]!.GetValue<string>().Should().Be("media");
    }

    [Theory, Trait("TC", "TCMS-DOC-01")]
    [InlineData("virus.exe", "application/octet-stream", "docs")]   // định dạng không hỗ trợ
    [InlineData("fake.pdf", "application/pdf", "docs")]             // nội dung không khớp đuôi
    [InlineData("doc.pdf", "application/pdf", "media")]             // sai nhóm
    public async Task Upload_Invalid_File_Returns_400(string name, string mime, string kind)
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var bytes = name == "doc.pdf" ? TinyPdf : Encoding.ASCII.GetBytes("not really a pdf");
        (await teacher.PostMultipartAsync("/api/materials/upload", Form(bytes, name, mime, kind))).ShouldBe(HttpStatusCode.BadRequest);
    }

    [Fact, Trait("TC", "TCMS-DOC-02")]
    public async Task Library_Lists_Uploaded_File_And_Search_Works()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var name = $"search-{Guid.NewGuid().ToString("N")[..8]}.pdf";
        var id = await UploadAsync(teacher, name);
        var lib = (await teacher.GetAsync($"/api/materials/library?search={Uri.EscapeDataString(name[..15])}")).ShouldBe(HttpStatusCode.OK);
        lib["files"]!["items"]!.AsArray().Select(x => x!["materialId"]!.GetValue<string>()).Should().ContainSingle().Which.Should().Be(id.ToString());
    }

    [Fact, Trait("TC", "TCMS-DOC-02")]
    public async Task Material_Attached_To_Session_Is_Visible_To_Enrolled_Student_Only()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var sessionId = Guid.Parse("aaaaaaaa-aaaa-aaaa-aaaa-aaaaaaaaaa01"); // buổi Toán 9A tuần sau (seed)
        var id = await UploadAsync(teacher);
        (await teacher.PutAsync($"/api/materials/sessions/{sessionId}/{id}")).ShouldBeSuccess();

        using var enrolled = await ApiClient.LoginAsync(TestEnv.Student1Email);
        var list = (await enrolled.GetAsync($"/api/materials/sessions/{sessionId}")).ShouldBe(HttpStatusCode.OK);
        list.ToJsonString().Should().Contain(id.ToString());

        using var outsider = await ApiClient.LoginAsync("student15@tuteclass.local");
        var res = await outsider.GetAsync($"/api/materials/sessions/{sessionId}");
        ((int)res.Status).Should().BeOneOf(403, 404);

        (await teacher.DeleteAsync($"/api/materials/sessions/{sessionId}/{id}")).ShouldBeSuccess();
    }

    [Fact, Trait("TC", "TCMS-DOC-04")]
    public async Task Delete_Material_Removes_From_Library()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var id = await UploadAsync(teacher);
        (await teacher.DeleteAsync($"/api/materials/{id}")).ShouldBeSuccess();
        var (status, _, _) = await teacher.GetBytesAsync($"/api/materials/{id}/download");
        status.Should().Be(HttpStatusCode.NotFound);
    }

    [Fact, Trait("TC", "TCMS-DOC-04")]
    public async Task Student_Cannot_Delete_Teacher_Material()
    {
        using var teacher = await ApiClient.LoginAsync(TestEnv.TeacherEmail);
        var id = await UploadAsync(teacher);
        using var student = await ApiClient.LoginAsync(TestEnv.Student1Email);
        var res = await student.DeleteAsync($"/api/materials/{id}");
        ((int)res.Status).Should().BeOneOf(403, 404);
    }
}
