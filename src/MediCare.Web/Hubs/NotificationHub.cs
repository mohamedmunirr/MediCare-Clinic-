using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace MediCare.Web.Hubs;

// Owner: Mohamed. Clients connect to /hubs/notifications; messages go to a user by their NameIdentifier claim.
[Authorize]
public class NotificationHub : Hub
{
}
