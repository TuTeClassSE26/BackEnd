namespace TuteClass.Application.Services.Schedules.Models;

public sealed record ScheduleOccurrence(
    DateTime Date,
    DateTime StartDateTime,
    DateTime EndDateTime);
