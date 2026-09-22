using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace TuteClass.API.Contracts.Assignments;

[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record ReportViolationRequest(
    [Required, StringLength(30)] string Type,
    Guid IncidentId,
    DateTimeOffset? ClientOccurredAt = null);
