using System.Net.Http.Json;
using System.Text;
using TheoDoiBuuGui.Shared;

Console.OutputEncoding = Encoding.UTF8;
Console.InputEncoding = Encoding.UTF8;

var apiBaseUrl = Environment.GetEnvironmentVariable("TRACKING_API_URL")
    ?? (args.Length > 0 ? args[0] : "http://localhost:5001");

using var http = new HttpClient { BaseAddress = new Uri(apiBaseUrl) };

Console.WriteLine("==============================================");
Console.WriteLine("   OPERATOR CLIENT - QUẢN LÝ BƯU GỬI (ĐỀ TÀI 08)");
Console.WriteLine($"   Tracking API: {apiBaseUrl}");
Console.WriteLine("==============================================");

while (true)
{
    Console.WriteLine();
    Console.WriteLine("Chọn chức năng:");
    Console.WriteLine("  1. Tạo bưu gửi mới");
    Console.WriteLine("  2. Cập nhật trạng thái / vị trí bưu gửi");
    Console.WriteLine("  3. Xem danh sách bưu gửi gần đây");
    Console.WriteLine("  4. Xem lịch sử hành trình theo mã");
    Console.WriteLine("  0. Thoát");
    Console.Write("> Lựa chọn của bạn: ");

    var choice = Console.ReadLine()?.Trim();
    switch (choice)
    {
        case "1":
            await CreateShipmentAsync(http);
            break;
        case "2":
            await AddTrackingEventAsync(http);
            break;
        case "3":
            await ListShipmentsAsync(http);
            break;
        case "4":
            await ViewHistoryAsync(http);
            break;
        case "0":
            return;
        default:
            Console.WriteLine("Lựa chọn không hợp lệ.");
            break;
    }
}

static async Task CreateShipmentAsync(HttpClient http)
{
    Console.Write("Tên người gửi: ");
    var sender = Console.ReadLine()?.Trim() ?? "";
    Console.Write("Tên người nhận: ");
    var receiver = Console.ReadLine()?.Trim() ?? "";
    Console.Write("Vị trí tiếp nhận ban đầu (bỏ trống = 'Kho tiếp nhận'): ");
    var location = Console.ReadLine()?.Trim();
    Console.Write("Ghi chú (tùy chọn): ");
    var note = Console.ReadLine()?.Trim();

    try
    {
        var req = new CreateShipmentRequest(sender, receiver, location, note);
        var resp = await http.PostAsJsonAsync("/shipments", req);
        if (!resp.IsSuccessStatusCode)
        {
            Console.WriteLine($"Lỗi ({(int)resp.StatusCode}): {await resp.Content.ReadAsStringAsync()}");
            return;
        }

        var created = await resp.Content.ReadFromJsonAsync<ShipmentDto>();
        if (created is not null)
        {
            Console.WriteLine();
            Console.WriteLine("[THÀNH CÔNG] Đã tạo bưu gửi mới:");
            Console.WriteLine($"  Mã theo dõi : {created.TrackingCode}");
            Console.WriteLine($"  Người gửi   : {created.SenderName}");
            Console.WriteLine($"  Người nhận  : {created.ReceiverName}");
            Console.WriteLine($"  Trạng thái  : {created.CurrentStatus}");
            Console.WriteLine($"  Vị trí      : {created.CurrentLocation}");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Không thể kết nối Tracking API: {ex.Message}");
    }
}

static async Task AddTrackingEventAsync(HttpClient http)
{
    Console.Write("Nhập mã bưu gửi: ");
    var code = Console.ReadLine()?.Trim() ?? "";
    if (string.IsNullOrWhiteSpace(code))
    {
        Console.WriteLine("Mã bưu gửi không được để trống.");
        return;
    }

    Console.WriteLine("Chọn trạng thái mới:");
    Console.WriteLine("  1. Created");
    Console.WriteLine("  2. InTransit");
    Console.WriteLine("  3. AtHub");
    Console.WriteLine("  4. Delivered");
    Console.WriteLine("  5. Failed");
    Console.Write("> Trạng thái (1-5): ");

    ShipmentStatus? status = Console.ReadLine()?.Trim() switch
    {
        "1" => ShipmentStatus.Created,
        "2" => ShipmentStatus.InTransit,
        "3" => ShipmentStatus.AtHub,
        "4" => ShipmentStatus.Delivered,
        "5" => ShipmentStatus.Failed,
        _ => null
    };

    if (status is null)
    {
        Console.WriteLine("Trạng thái không hợp lệ.");
        return;
    }

    Console.Write("Vị trí điểm xử lý hiện tại: ");
    var location = Console.ReadLine()?.Trim() ?? "";
    Console.Write("Ghi chú (tùy chọn): ");
    var note = Console.ReadLine()?.Trim();

    try
    {
        var req = new AddTrackingEventRequest(status.Value, location, note);
        var resp = await http.PostAsJsonAsync($"/shipments/{Uri.EscapeDataString(code)}/events", req);
        if (!resp.IsSuccessStatusCode)
        {
            Console.WriteLine($"Lỗi ({(int)resp.StatusCode}): {await resp.Content.ReadAsStringAsync()}");
            return;
        }

        var evt = await resp.Content.ReadFromJsonAsync<TrackingEventDto>();
        if (evt is not null)
        {
            Console.WriteLine();
            Console.WriteLine($"[THÀNH CÔNG] Đã cập nhật {evt.TrackingCode} -> {evt.Status} tại '{evt.Location}' ({evt.Timestamp.ToLocalTime():HH:mm:ss dd/MM/yyyy}).");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Không thể kết nối Tracking API: {ex.Message}");
    }
}

static async Task ListShipmentsAsync(HttpClient http)
{
    try
    {
        var list = await http.GetFromJsonAsync<List<ShipmentDto>>("/shipments");
        if (list is null || list.Count == 0)
        {
            Console.WriteLine("Chưa có bưu gửi nào.");
            return;
        }

        Console.WriteLine();
        Console.WriteLine($"{"Mã bưu gửi",-20} | {"Trạng thái",-12} | {"Vị trí hiện tại",-22} | {"Người gửi -> Người nhận"}");
        Console.WriteLine(new string('-', 85));
        foreach (var s in list)
        {
            Console.WriteLine($"{s.TrackingCode,-20} | {s.CurrentStatus,-12} | {s.CurrentLocation,-22} | {s.SenderName} -> {s.ReceiverName}");
        }
    }
    catch (Exception ex)
    {
        Console.WriteLine($"Không thể kết nối Tracking API: {ex.Message}");
    }
}

static async Task ViewHistoryAsync(HttpClient http)
{
    Console.Write("Nhập mã bưu gửi: ");
    var code = Console.ReadLine()?.Trim() ?? "";
    if (string.IsNullOrWhiteSpace(code))
    {
        return;
    }

    try
    {
        var resp = await http.GetAsync($"/shipments/{Uri.EscapeDataString(code)}/history");
        if (!resp.IsSuccessStatusCode)
        {
            Console.WriteLine($"Lỗi ({(int)resp.StatusCode}): {await resp.Content.ReadAsStringAsync()}");
            return;
        }

        var data = await resp.Content.ReadFromJsonAsync<ShipmentHistoryResponse>();
        if (data is null) return;

        Console.WriteLine();
        Console.WriteLine($"=== BƯU GỬI {data.Shipment.TrackingCode} ({data.Shipment.CurrentStatus}) ===");
        Console.WriteLine($"Từ: {data.Shipment.SenderName} -> Đến: {data.Shipment.ReceiverName}");
        Console.WriteLine("Lịch sử hành trình:");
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
