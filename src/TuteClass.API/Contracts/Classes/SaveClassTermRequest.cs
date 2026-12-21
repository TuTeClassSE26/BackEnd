namespace TuteClass.API.Contracts.Classes;

public sealed record SaveClassTermRequest(string Name, DateOnly StartDate, DateOnly? EndDate);
