using System.Text.Json.Serialization;

namespace TheoDoiBuuGui.Shared;

[JsonConverter(typeof(JsonStringEnumConverter))]
public enum ShipmentStatus
{
    Created,
    InTransit,
    AtHub,
    Delivered,
    Failed
}
