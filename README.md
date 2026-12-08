# Đề tài 08 - Hệ thống theo dõi bưu gửi

Hệ thống quản lý và theo dõi hành trình bưu gửi phân tán xây dựng trên **.NET 10**, **ASP.NET Core Minimal API**, **PostgreSQL**, **RabbitMQ**, **SignalR** và **Docker Compose**.

## 1. Kiến trúc hệ thống

```text
Operator Client --(HTTP/REST)--> Tracking API (Minimal API) --> PostgreSQL
                                        |
                                        | Event (ShipmentStatusChangedEvent)
                                        v
                                    RabbitMQ (Fanout Exchange: shipment.events)
                                        |
                                        v
                              Notification Service (Worker + SignalR Hub)
                                        |
                                        | SignalR Real-time Push
                                        v
                                  Customer Client
```

### Các thành phần trong Solution (`TheoDoiBuuGui/TheoDoiBuuGui.slnx`)
- `TheoDoiBuuGui.Shared`: Class Library chứa các DTOs, `ShipmentStatus` (`Created`, `InTransit`, `AtHub`, `Delivered`, `Failed`) và `ShipmentStatusChangedEvent`.
- `Tracking.Api`: ASP.NET Core Minimal API quản lý bưu gửi, lưu lịch sử hành trình vào PostgreSQL và phát sự kiện sang RabbitMQ.
- `Notification.Service`: ASP.NET Core service chạy `BackgroundService` tiêu thụ sự kiện từ RabbitMQ và đẩy thông báo real-time tới client qua SignalR (`/hubs/tracking`).
- `Operator.Client`: Console App dành cho nhân viên vận hành (tạo bưu gửi, cập nhật vị trí/trạng thái, xem lịch sử).
- `Customer.Client`: Console App dành cho khách hàng (tra cứu trạng thái, xem lịch sử hành trình, đăng ký nhận thông báo real-time qua SignalR).
- `Web.Client`: Giao diện Web (ASP.NET Core + HTML/CSS/JS + SignalR) tích hợp cả chế độ **Khách hàng** và **Nhân viên** tại `http://localhost:5003`.

## 2. Yêu cầu môi trường

- [.NET 10 SDK](https://dotnet.microsoft.com/)
- [Docker Desktop](https://www.docker.com/products/docker-desktop/) (hỗ trợ `docker compose`)

## 3. Hướng dẫn build và chạy bằng Docker Compose

Di chuyển vào thư mục `TheoDoiBuuGui` (nơi chứa `docker-compose.yml`):

```bash
cd TheoDoiBuuGui
docker compose up --build -d
```

Sau khi khởi chạy thành công:
- **Web UI (Khách hàng & Nhân viên)**: `http://localhost:5003`
- **Tracking API**: `http://localhost:5001` (OpenAPI Scalar UI: `http://localhost:5001/scalar/v1`)
- **Notification Service (SignalR Hub)**: `http://localhost:5002/hubs/tracking`
- **RabbitMQ Management UI**: `http://localhost:15672` (tài khoản/mật khẩu: `guest` / `guest`)
- **PostgreSQL**: `localhost:5432` (database: `tracking_db`, user/pass: `postgres` / `postgres`)

Kiểm tra trạng thái các container:

```bash
docker compose ps
```

## 4. Chạy Operator Client & Customer Client để minh họa

Mở 2 cửa sổ terminal riêng biệt trong thư mục `TheoDoiBuuGui`:

**Terminal 1 - Customer Client (theo dõi & nhận thông báo real-time):**
```bash
dotnet run --project Customer.Client/Customer.Client.csproj
```
Chọn mục `4` (đăng ký nhận thông báo tất cả bưu gửi) hoặc mục `3` (theo dõi theo mã cụ thể).

**Terminal 2 - Operator Client (tạo bưu gửi & cập nhật hành trình):**
```bash
dotnet run --project Operator.Client/Operator.Client.csproj
```
1. Chọn `1` để tạo bưu gửi mới và nhận mã theo dõi (ví dụ: `VN20261208-XXXXXX`).
2. Chọn `2` để cập nhật trạng thái (`InTransit`, `AtHub`, `Delivered`, `Failed`) và vị trí điểm xử lý.
3. Quan sát thông báo real-time lập tức xuất hiện bên cửa sổ **Customer Client**.

## 5. Danh sách API chính (`Tracking.Api`)

- `POST /shipments` — Tạo bưu gửi mới và sinh mã theo dõi
- `GET /shipments/{trackingCode}` — Tra cứu trạng thái hiện tại theo mã bưu gửi
- `POST /shipments/{trackingCode}/events` — Cập nhật vị trí hoặc trạng thái tại điểm xử lý
- `GET /shipments/{trackingCode}/history` — Tra cứu toàn bộ lịch sử hành trình
- `GET /shipments` — Danh sách bưu gửi gần đây
- `GET /health` — Kiểm tra tình trạng service và kết nối database

## 6. Các tính năng mở rộng đã tích hợp

- **Correlation ID (`X-Correlation-ID`)**: Theo dõi xuyên suốt log từ HTTP request tại `Tracking.Api` qua RabbitMQ tới `Notification.Service`.
- **Retry & Dead-Letter Queue (DLQ)**: Khi xử lý message gặp lỗi, `Notification.Service` tự động retry tối đa 3 lần trước khi chuyển message sang `notification.shipment.events.dlq` (qua exchange `shipment.events.dlx`).
- **Idempotent Consumer**: Loại bỏ trùng lặp theo `EventId` tại `Notification.Service`, đảm bảo không gửi thông báo SignalR lặp lại.
- **Resilience**: `Tracking.Api` vẫn lưu PostgreSQL thành công nếu RabbitMQ tạm ngưng; `Notification.Service` và `Customer.Client` tự động kết nối lại khi dịch vụ phục hồi.
