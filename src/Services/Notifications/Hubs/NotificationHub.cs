using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;

namespace ShipForMe.Notifications.Hubs;

/// <summary>Server-to-client only: clients just connect and receive "notification" events for their own user id.</summary>
[Authorize]
public sealed class NotificationHub : Hub;
