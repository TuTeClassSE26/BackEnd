using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace TuteClass.API.Contracts.StudentExams;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReportViolationRequest(
    [property: Required, StringLength(30)] string Type,
    Guid IncidentId,
    DateTimeOffset? ClientOccurredAt = null);
