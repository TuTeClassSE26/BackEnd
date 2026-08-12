namespace TuteClass.Application.Services.Classes.Models;

public record UploadClassImageInput(
    Stream Content,
    string FileName,
    string ContentType);
