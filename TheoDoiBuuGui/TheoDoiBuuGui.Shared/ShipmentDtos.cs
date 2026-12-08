namespace TheoDoiBuuGui.Shared;

public record CreateShipmentRequest(
    string SenderName,
    string ReceiverName,
    string? InitialLocation,
    string? Note = null);

public record AddTrackingEventRequest(
    ShipmentStatus Status,
    string Location,
    string? Note = null);

public record TrackingEventDto(
    Guid Id,
    string TrackingCode,
    ShipmentStatus Status,
    string Location,
    string? Note,
    DateTimeOffset Timestamp);

public record ShipmentDto(
    Guid Id,
    string TrackingCode,
    string SenderName,
    string ReceiverName,
    ShipmentStatus CurrentStatus,
    string CurrentLocation,
    DateTimeOffset CreatedAt,
    DateTimeOffset UpdatedAt);

public record ShipmentHistoryResponse(
    ShipmentDto Shipment,
    IReadOnlyList<TrackingEventDto> History);
