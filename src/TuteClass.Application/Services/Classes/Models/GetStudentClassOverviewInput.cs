namespace TuteClass.Application.Services.Classes.Models;

public sealed record GetStudentClassOverviewInput(Guid? ClassId, string? Status = null);
