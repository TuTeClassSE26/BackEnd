using Microsoft.AspNetCore.Http;

namespace TuteClass.API.Contracts.Assignments;

public sealed record ExamImportFigureUploadRequest(IFormFile? File);

public sealed record ExamImportFigureUploadResponse(string Filename, string ImageUrl);
