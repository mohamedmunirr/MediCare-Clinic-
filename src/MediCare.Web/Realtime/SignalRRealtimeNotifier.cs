using MediCare.Services.Contracts.Accounts;
using MediCare.Web.Hubs;
using Microsoft.AspNetCore.SignalR;

namespace MediCare.Web.Realtime;

public class SignalRRealtimeNotifier : IRealtimeNotifier
{
    private readonly IHubContext<NotificationHub> _hub;
    public SignalRRealtimeNotifier(IHubContext<NotificationHub> hub) => _hub = hub;

    // Clients listen to the "notify" message (Malak's SignalR client shows the toast and bumps the bell).
    public Task PushAsync(string userId, string title, string body, CancellationToken ct = default) =>
        _hub.Clients.User(userId).SendAsync("notify", new { title, body }, ct);
}
