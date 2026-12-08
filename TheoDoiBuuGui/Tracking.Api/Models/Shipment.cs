using TheoDoiBuuGui.Shared;

namespace Tracking.Api.Models;

public class Shipment
{
    public Guid Id { get; set; }
    public string TrackingCode { get; set; } = string.Empty;
    public string SenderName { get; set; } = string.Empty;
    public string ReceiverName { get; set; } = string.Empty;
    public ShipmentStatus CurrentStatus { get; set; }
    public string CurrentLocation { get; set; } = string.Empty;
    public DateTimeOffset CreatedAt { get; set; }
    public DateTimeOffset UpdatedAt { get; set; }

    public List<TrackingEvent> Events { get; set; } = new();
}
