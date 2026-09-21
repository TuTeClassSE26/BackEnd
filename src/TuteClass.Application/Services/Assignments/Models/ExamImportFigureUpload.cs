namespace TuteClass.Application.Services.Assignments.Models;

public sealed record ExamImportFigureUploadInput(
    Stream Content,
    string FileName,
    string ContentType,
    long Length);

public sealed record ExamImportFigureUploadResultDto(
    string Filename,
    string ImageUrl);
