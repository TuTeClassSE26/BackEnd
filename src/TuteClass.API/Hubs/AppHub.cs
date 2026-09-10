using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace TuteClass.API.Hubs;

[Authorize]
public sealed class AppHub : Hub
{
}
