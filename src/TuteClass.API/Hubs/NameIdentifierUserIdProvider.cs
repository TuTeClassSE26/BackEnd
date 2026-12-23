using System.Security.Claims;
using Microsoft.AspNetCore.SignalR;

namespace TuteClass.API.Hubs;

public sealed class NameIdentifierUserIdProvider : IUserIdProvider
{
    public string? GetUserId(HubConnectionContext connection)
        => connection.User?.FindFirst(ClaimTypes.NameIdentifier)?.Value;
}
