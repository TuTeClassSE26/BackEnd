using Microsoft.AspNetCore.Http;

namespace TuteClass.API.Contracts.ExamImports;

public sealed record ExamImportFigureUploadRequest(IFormFile? File);

public sealed record ExamImportFigureUploadResponse(string Filename, string ImageUrl);
