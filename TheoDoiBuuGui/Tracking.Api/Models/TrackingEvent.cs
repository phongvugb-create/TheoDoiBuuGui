using TheoDoiBuuGui.Shared;

namespace Tracking.Api.Models;

public class TrackingEvent
{
    public Guid Id { get; set; }
    public Guid ShipmentId { get; set; }
    public ShipmentStatus Status { get; set; }
    public string Location { get; set; } = string.Empty;
    public string? Note { get; set; }
    public DateTimeOffset Timestamp { get; set; }

    public Shipment Shipment { get; set; } = null!;
}
