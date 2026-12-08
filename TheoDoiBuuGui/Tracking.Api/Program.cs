using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;
using TheoDoiBuuGui.Shared;
using Tracking.Api.Data;
using Tracking.Api.Models;
using Tracking.Api.Services;

var builder = WebApplication.CreateBuilder(args);

builder.Services.AddOpenApi();
builder.Services.AddSingleton<RabbitMqPublisher>();
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
        policy.AllowAnyOrigin()
              .AllowAnyHeader()
              .AllowAnyMethod());
});

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection")
    ?? "Host=localhost;Port=5432;Database=tracking_db;Username=postgres;Password=postgres";

builder.Services.AddDbContext<TrackingDbContext>(options =>
    options.UseNpgsql(connectionString));

var app = builder.Build();

await EnsureDatabaseCreatedWithRetryAsync(app.Services, app.Logger);

app.UseCors();

app.Use(async (context, next) =>
{
    var correlationId = context.Request.Headers["X-Correlation-ID"].FirstOrDefault()
        ?? Guid.NewGuid().ToString("N")[..12];

    context.Items["CorrelationId"] = correlationId;
    context.Response.Headers["X-Correlation-ID"] = correlationId;

    using (app.Logger.BeginScope(new Dictionary<string, object> { ["CorrelationId"] = correlationId }))
    {
        await next();
    }
});

app.MapOpenApi();
app.MapScalarApiReference();

app.MapGet("/health", async (TrackingDbContext db, CancellationToken ct) =>
{
    var canConnect = await db.Database.CanConnectAsync(ct);
    return canConnect
        ? Results.Ok(new { status = "Healthy", service = "Tracking.Api" })
        : Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
});

app.MapGet("/shipments", async (TrackingDbContext db, CancellationToken ct) =>
{
    var shipments = await db.Shipments
        .AsNoTracking()
        .OrderByDescending(s => s.UpdatedAt)
        .Take(50)
        .Select(s => new ShipmentDto(
            s.Id,
            s.TrackingCode,
            s.SenderName,
            s.ReceiverName,
            s.CurrentStatus,
            s.CurrentLocation,
            s.CreatedAt,
            s.UpdatedAt))
        .ToListAsync(ct);

    return Results.Ok(shipments);
});

app.MapPost("/shipments", async (
    CreateShipmentRequest request,
    HttpContext httpContext,
    TrackingDbContext db,
    RabbitMqPublisher publisher,
    ILogger<Program> logger,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.SenderName) || string.IsNullOrWhiteSpace(request.ReceiverName))
    {
        return Results.BadRequest(new { error = "SenderName and ReceiverName are required." });
    }

    var now = DateTimeOffset.UtcNow;
    var trackingCode = $"VN{now:yyyyMMdd}-{Guid.NewGuid().ToString("N")[..6].ToUpperInvariant()}";
    var initialLocation = string.IsNullOrWhiteSpace(request.InitialLocation)
        ? "Kho tiếp nhận"
        : request.InitialLocation.Trim();

    var shipment = new Shipment
    {
        Id = Guid.NewGuid(),
        TrackingCode = trackingCode,
        SenderName = request.SenderName.Trim(),
        ReceiverName = request.ReceiverName.Trim(),
        CurrentStatus = ShipmentStatus.Created,
        CurrentLocation = initialLocation,
        CreatedAt = now,
        UpdatedAt = now
    };

    var firstEvent = new TrackingEvent
    {
        Id = Guid.NewGuid(),
        ShipmentId = shipment.Id,
        Status = ShipmentStatus.Created,
        Location = initialLocation,
        Note = string.IsNullOrWhiteSpace(request.Note) ? "Bưu gửi được tạo mới" : request.Note.Trim(),
        Timestamp = now
    };

    db.Shipments.Add(shipment);
    db.TrackingEvents.Add(firstEvent);
    await db.SaveChangesAsync(ct);

    logger.LogInformation(
        "Created shipment {TrackingCode} from {Sender} to {Receiver} at {Location}",
        shipment.TrackingCode,
        shipment.SenderName,
        shipment.ReceiverName,
        shipment.CurrentLocation);

    var integrationEvent = new ShipmentStatusChangedEvent(
        EventId: firstEvent.Id,
        TrackingCode: shipment.TrackingCode,
        SenderName: shipment.SenderName,
        ReceiverName: shipment.ReceiverName,
        PreviousStatus: ShipmentStatus.Created,
        NewStatus: ShipmentStatus.Created,
        Location: firstEvent.Location,
        Note: firstEvent.Note,
        Timestamp: firstEvent.Timestamp,
        CorrelationId: httpContext.Items["CorrelationId"]?.ToString());

    await publisher.PublishStatusChangedAsync(integrationEvent, ct);

    return Results.Created($"/shipments/{shipment.TrackingCode}", ToDto(shipment));
});

app.MapGet("/shipments/{trackingCode}", async (
    string trackingCode,
    TrackingDbContext db,
    CancellationToken ct) =>
{
    var normalized = trackingCode.Trim().ToUpperInvariant();
    var shipment = await db.Shipments
        .AsNoTracking()
        .FirstOrDefaultAsync(s => s.TrackingCode == normalized, ct);

    return shipment is null
        ? Results.NotFound(new { error = $"Không tìm thấy bưu gửi với mã '{trackingCode}'." })
        : Results.Ok(ToDto(shipment));
});

app.MapPost("/shipments/{trackingCode}/events", async (
    string trackingCode,
    AddTrackingEventRequest request,
    HttpContext httpContext,
    TrackingDbContext db,
    RabbitMqPublisher publisher,
    ILogger<Program> logger,
    CancellationToken ct) =>
{
    if (string.IsNullOrWhiteSpace(request.Location))
    {
        return Results.BadRequest(new { error = "Location is required." });
    }

    var normalized = trackingCode.Trim().ToUpperInvariant();
    var shipment = await db.Shipments
        .FirstOrDefaultAsync(s => s.TrackingCode == normalized, ct);

    if (shipment is null)
    {
        return Results.NotFound(new { error = $"Không tìm thấy bưu gửi với mã '{trackingCode}'." });
    }

    var previousStatus = shipment.CurrentStatus;
    var now = DateTimeOffset.UtcNow;
    var location = request.Location.Trim();

    shipment.CurrentStatus = request.Status;
    shipment.CurrentLocation = location;
    shipment.UpdatedAt = now;

    var trackingEvent = new TrackingEvent
    {
        Id = Guid.NewGuid(),
        ShipmentId = shipment.Id,
        Status = request.Status,
        Location = location,
        Note = string.IsNullOrWhiteSpace(request.Note) ? null : request.Note.Trim(),
        Timestamp = now
    };

    db.TrackingEvents.Add(trackingEvent);
    await db.SaveChangesAsync(ct);

    logger.LogInformation(
        "Updated shipment {TrackingCode}: {OldStatus} -> {NewStatus} at {Location}",
        shipment.TrackingCode,
        previousStatus,
        shipment.CurrentStatus,
        shipment.CurrentLocation);

    var integrationEvent = new ShipmentStatusChangedEvent(
        EventId: trackingEvent.Id,
        TrackingCode: shipment.TrackingCode,
        SenderName: shipment.SenderName,
        ReceiverName: shipment.ReceiverName,
        PreviousStatus: previousStatus,
        NewStatus: trackingEvent.Status,
        Location: trackingEvent.Location,
        Note: trackingEvent.Note,
        Timestamp: trackingEvent.Timestamp,
        CorrelationId: httpContext.Items["CorrelationId"]?.ToString());

    await publisher.PublishStatusChangedAsync(integrationEvent, ct);

    var eventDto = new TrackingEventDto(
        trackingEvent.Id,
        shipment.TrackingCode,
        trackingEvent.Status,
        trackingEvent.Location,
        trackingEvent.Note,
        trackingEvent.Timestamp);

    return Results.Created($"/shipments/{shipment.TrackingCode}/history", eventDto);
});

app.MapGet("/shipments/{trackingCode}/history", async (
    string trackingCode,
    TrackingDbContext db,
    CancellationToken ct) =>
{
    var normalized = trackingCode.Trim().ToUpperInvariant();
    var shipment = await db.Shipments
        .AsNoTracking()
        .FirstOrDefaultAsync(s => s.TrackingCode == normalized, ct);

    if (shipment is null)
    {
        return Results.NotFound(new { error = $"Không tìm thấy bưu gửi với mã '{trackingCode}'." });
    }

    var history = await db.TrackingEvents
        .AsNoTracking()
        .Where(e => e.ShipmentId == shipment.Id)
        .OrderBy(e => e.Timestamp)
        .Select(e => new TrackingEventDto(
            e.Id,
            shipment.TrackingCode,
            e.Status,
            e.Location,
            e.Note,
            e.Timestamp))
        .ToListAsync(ct);

    return Results.Ok(new ShipmentHistoryResponse(ToDto(shipment), history));
});

app.Run();

static ShipmentDto ToDto(Shipment s) => new(
    s.Id,
    s.TrackingCode,
    s.SenderName,
    s.ReceiverName,
    s.CurrentStatus,
    s.CurrentLocation,
    s.CreatedAt,
    s.UpdatedAt);

static async Task EnsureDatabaseCreatedWithRetryAsync(IServiceProvider services, ILogger logger)
{
    const int maxAttempts = 10;
    for (var attempt = 1; attempt <= maxAttempts; attempt++)
    {
        try
        {
            using var scope = services.CreateScope();
            var db = scope.ServiceProvider.GetRequiredService<TrackingDbContext>();
            await db.Database.EnsureCreatedAsync();
            logger.LogInformation("Database schema ensured successfully.");
            return;
        }
        catch (Exception ex) when (attempt < maxAttempts)
        {
            logger.LogWarning(
                ex,
                "Database not ready yet (attempt {Attempt}/{Max}). Retrying in 2 seconds...",
                attempt,
                maxAttempts);
            await Task.Delay(TimeSpan.FromSeconds(2));
        }
    }
}
