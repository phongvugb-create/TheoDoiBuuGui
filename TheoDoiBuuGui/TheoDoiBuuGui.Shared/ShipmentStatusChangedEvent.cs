namespace TheoDoiBuuGui.Shared;

public record ShipmentStatusChangedEvent(
    Guid EventId,
    string TrackingCode,
    string SenderName,
    string ReceiverName,
    ShipmentStatus PreviousStatus,
    ShipmentStatus NewStatus,
    string Location,
    string? Note,
    DateTimeOffset Timestamp,
    string? CorrelationId = null);
