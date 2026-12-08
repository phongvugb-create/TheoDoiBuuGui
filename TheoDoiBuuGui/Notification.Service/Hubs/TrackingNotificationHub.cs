using Microsoft.AspNetCore.SignalR;

namespace Notification.Service.Hubs;

public class TrackingNotificationHub(ILogger<TrackingNotificationHub> logger) : Hub
{
    public const string AllShipmentsGroup = "ALL";

    public override async Task OnConnectedAsync()
    {
        logger.LogInformation("Customer client connected: {ConnectionId}", Context.ConnectionId);
        await base.OnConnectedAsync();
    }

    public override async Task OnDisconnectedAsync(Exception? exception)
    {
        logger.LogInformation("Customer client disconnected: {ConnectionId}", Context.ConnectionId);
        await base.OnDisconnectedAsync(exception);
    }

    public async Task SubscribeToShipment(string trackingCode)
    {
        var normalized = trackingCode.Trim().ToUpperInvariant();
        await Groups.AddToGroupAsync(Context.ConnectionId, normalized);
        logger.LogInformation(
            "Client {ConnectionId} subscribed to shipment {TrackingCode}",
            Context.ConnectionId,
            normalized);
    }

    public async Task UnsubscribeFromShipment(string trackingCode)
    {
        var normalized = trackingCode.Trim().ToUpperInvariant();
        await Groups.RemoveFromGroupAsync(Context.ConnectionId, normalized);
        logger.LogInformation(
            "Client {ConnectionId} unsubscribed from shipment {TrackingCode}",
            Context.ConnectionId,
            normalized);
    }

    public async Task SubscribeAll()
    {
        await Groups.AddToGroupAsync(Context.ConnectionId, AllShipmentsGroup);
        logger.LogInformation("Client {ConnectionId} subscribed to ALL shipments", Context.ConnectionId);
    }
}
