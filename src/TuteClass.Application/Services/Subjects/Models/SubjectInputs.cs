namespace TuteClass.Application.Services.Subjects.Models;

public sealed record CreateSubjectInput(
    string SubjectName,
    string? Description,
    string? Status
);

public sealed record UpdateSubjectInput(
    string SubjectName,
    string? Description,
    string Status
);

public sealed record CreateSubjectRequestInput(
    string SubjectName,
    string? Description
);

