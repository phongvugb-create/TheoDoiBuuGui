using System.Net.Http.Json;
using System.Text;
using Microsoft.AspNetCore.SignalR.Client;
using TheoDoiBuuGui.Shared;

Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;

var apiBaseUrl = Environment.GetEnvironmentVariable("TRACKING_API_URL")
    ?? (args.Length > 0 ? args[0] : "http://localhost:5001");
var hubUrl = Environment.GetEnvironmentVariable("NOTIFICATION_HUB_URL")
    ?? (args.Length > 1 ? args[1] : "http://localhost:5002/hubs/tracking");

using var http = new HttpClient { BaseAddress = new Uri(apiBaseUrl) };

var hubConnection = new HubConnectionBuilder()
    .WithUrl(hubUrl)
    .WithAutomaticReconnect()
    .Build();

hubConnection.On<ShipmentStatusChangedEvent>("ShipmentStatusChanged", evt =>
{
    Console.WriteLine();
    Console.ForegroundColor = ConsoleColor.Cyan;
    Console.WriteLine("**************************************************");
    Console.WriteLine($"[THÔNG BÁO REAL-TIME] Mã bưu gửi: {evt.TrackingCode}");
    Console.WriteLine($"  Trạng thái : {evt.PreviousStatus} -> {evt.NewStatus}");
    Console.WriteLine($"  Vị trí     : {evt.Location}");
    Console.WriteLine($"  Người nhận : {evt.ReceiverName}");
    if (!string.IsNullOrWhiteSpace(evt.Note))
    {
        Console.WriteLine($"  Ghi chú    : {evt.Note}");
    }
    Console.WriteLine($"  Thời điểm  : {evt.Timestamp.ToLocalTime():dd/MM/yyyy HH:mm:ss}");
    Console.WriteLine("**************************************************");
    Console.ResetColor();
    Console.Write("> Lựa chọn của bạn: ");
});

hubConnection.Reconnecting += ex =>
{
    Console.WriteLine($"\n[SignalR] Mất kết nối tạm thời ({ex?.Message}). Đang tự động kết nối lại...");
    return Task.CompletedTask;
};

hubConnection.Reconnected += _ =>
{
    Console.WriteLine("\n[SignalR] Đã kết nối lại Notification Service!");
    return Task.CompletedTask;
};

Console.WriteLine("==============================================");
Console.WriteLine("   CUSTOMER CLIENT - THEO DÕI BƯU GỬI (ĐỀ TÀI 08)");
Console.WriteLine($"   Tracking API        : {apiBaseUrl}");
Console.WriteLine($"   Notification Hub    : {hubUrl}");
Console.WriteLine("==============================================");

await TryConnectSignalRAsync(hubConnection);

while (true)
{
    Console.WriteLine();
    Console.WriteLine("Chọn chức năng:");
    Console.WriteLine("  1. Tra cứu trạng thái hiện tại theo mã bưu gửi");
    Console.WriteLine("  2. Tra cứu toàn bộ lịch sử hành trình");
    Console.WriteLine("  3. Đăng ký nhận thông báo real-time cho 1 mã bưu gửi");
    Console.WriteLine("  4. Đăng ký nhận thông báo real-time TẤT CẢ bưu gửi");
    Console.WriteLine("  5. Hủy nhận thông báo 1 mã bưu gửi");
    Console.WriteLine("  0. Thoát");
    Console.Write("> Lựa chọn của bạn: ");

    var choice = Console.ReadLine()?.Trim();
    switch (choice)
    {
        case "1":
            await LookupCurrentStatusAsync(http);
            break;
        case "2":
            await LookupHistoryAsync(http);
            break;
        case "3":
            await SubscribeOneAsync(hubConnection);
            break;
        case "4":
            await SubscribeAllAsync(hubConnection);
            break;
        case "5":
            await UnsubscribeOneAsync(hubConnection);
            break;
        case "0":
            await hubConnection.DisposeAsync();
            return;
        default:
            Console.WriteLine("Lựa chọn không hợp lệ.");
            break;
    }
}

static async Task TryConnectSignalRAsync(HubConnection connection)
{
    try
    {
        await connection.StartAsync();
        Console.WriteLine("[SignalR] Đã kết nối tới Notification Service.");
    }
    catch (Exception ex)
    {
        Console.WriteLine($"[SignalR] Chưa kết nối được Notification Service ({ex.Message}). Tra cứu HTTP vẫn hoạt động bình thường.");
    }
}

static async Task LookupCurrentStatusAsync(HttpClient http)
{
    Console.Write("Nhập mã bưu gửi: ");
    var code = Console.ReadLine()?.Trim() ?? "";
    if (string.IsNullOrWhiteSpace(code)) return;

    try
    {
        var resp = await http.GetAsync($"/shipments/{Uri.EscapeDataString(code)}");
        if (!resp.IsSuccessStatusCode)
        {
            Console.WriteLine($"Không tìm thấy hoặc lỗi ({(int)resp.StatusCode}): {await resp.Content.ReadAsStringAsync()}");
            return;
        }

        var shipment = await resp.Content.ReadFromJsonAsync<ShipmentDto>();
        if (shipment is not null)
        {
            Console.WriteLine();
            Console.WriteLine($"  Mã bưu gửi        : {shipment.TrackingCode}");
            Console.WriteLine($"  Người gửi         : {shipment.SenderName}");
            Console.WriteLine($"  Người nhận        : {shipment.ReceiverName}");
            Console.WriteLine($"  Trạng thái        : {shipment.CurrentStatus}");
            Console.WriteLine($"  Vị trí hiện tại   : {shipment.CurrentLocation}");
            Console.WriteLine($"  Cập nhật lúc      : {shipment.UpdatedAt.ToLocalTime():dd/MM/yyyy HH:mm:ss}");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Không thể kết nối Tracking API: {ex.Message}");
    }
}

static async Task LookupHistoryAsync(HttpClient http)
{
    Console.Write("Nhập mã bưu gửi: ");
    var code = Console.ReadLine()?.Trim() ?? "";
    if (string.IsNullOrWhiteSpace(code)) return;

    try
    {
        var resp = await http.GetAsync($"/shipments/{Uri.EscapeDataString(code)}/history");
        if (!resp.IsSuccessStatusCode)
        {
            Console.WriteLine($"Không tìm thấy hoặc lỗi ({(int)resp.StatusCode}): {await resp.Content.ReadAsStringAsync()}");
            return;
        }

        var data = await resp.Content.ReadFromJsonAsync<ShipmentHistoryResponse>();
        if (data is null) return;

        Console.WriteLine();
        Console.WriteLine($"=== HÀNH TRÌNH BƯU GỬI {data.Shipment.TrackingCode} ===");
        Console.WriteLine($"Người gửi: {data.Shipment.SenderName} | Người nhận: {data.Shipment.ReceiverName}");
        Console.WriteLine($"Trạng thái hiện tại: {data.Shipment.CurrentStatus} tại '{data.Shipment.CurrentLocation}'");
        Console.WriteLine("Chi tiết các chặng:");
        foreach (var item in data.History)
        {
            Console.WriteLine($"  [{item.Timestamp.ToLocalTime():dd/MM/yyyy HH:mm:ss}] {item.Status,-10} | {item.Location} {(string.IsNullOrWhiteSpace(item.Note) ? "" : $"({item.Note})")}");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Không thể kết nối Tracking API: {ex.Message}");
    }
}

static async Task SubscribeOneAsync(HubConnection hub)
{
    if (hub.State != HubConnectionState.Connected)
    {
        await TryConnectSignalRAsync(hub);
        if (hub.State != HubConnectionState.Connected) return;
    }

    Console.Write("Nhập mã bưu gửi muốn theo dõi real-time: ");
    var code = Console.ReadLine()?.Trim() ?? "";
    if (string.IsNullOrWhiteSpace(code)) return;

    await hub.InvokeAsync("SubscribeToShipment", code);
    Console.WriteLine($"Đã đăng ký nhận thông báo real-time cho mã '{code.ToUpperInvariant()}'.");
}

static async Task SubscribeAllAsync(HubConnection hub)
{
    if (hub.State != HubConnectionState.Connected)
    {
        await TryConnectSignalRAsync(hub);
        if (hub.State != HubConnectionState.Connected) return;
    }

    await hub.InvokeAsync("SubscribeAll");
    Console.WriteLine("Đã đăng ký nhận thông báo real-time cho TẤT CẢ bưu gửi.");
}

static async Task UnsubscribeOneAsync(HubConnection hub)
{
    if (hub.State != HubConnectionState.Connected) return;

    Console.Write("Nhập mã bưu gửi muốn hủy theo dõi: ");
    var code = Console.ReadLine()?.Trim() ?? "";
    if (string.IsNullOrWhiteSpace(code)) return;

    await hub.InvokeAsync("UnsubscribeFromShipment", code);
    Console.WriteLine($"Đã hủy theo dõi mã '{code.ToUpperInvariant()}'.");
}
