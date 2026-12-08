var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

app.UseDefaultFiles();
app.UseStaticFiles();

app.MapGet("/config.js", (IConfiguration config) =>
{
    var apiUrl = config["TRACKING_API_URL"] ?? "http://localhost:5001";
    var hubUrl = config["NOTIFICATION_HUB_URL"] ?? "http://localhost:5002/hubs/tracking";

    var js = $"window.APP_CONFIG = {{ trackingApiUrl: \"{apiUrl}\", notificationHubUrl: \"{hubUrl}\" }};";
    return Results.Text(js, "application/javascript");
});

app.Run();
