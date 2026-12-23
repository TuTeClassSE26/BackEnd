namespace TuteClass.Application.Services.ClassTerms.Models;

public sealed record ClassTermDto(
    Guid TermId,
    string Name,
    DateOnly StartDate,
    DateOnly? EndDate,
    int ClassCount);

public sealed record SaveClassTermInput(string Name, DateOnly StartDate, DateOnly? EndDate);

public sealed record DeleteClassTermResultDto(int UnassignedClassCount);
