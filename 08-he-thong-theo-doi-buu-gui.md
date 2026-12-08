# Đề tài 08 - Hệ thống theo dõi bưu gửi

## 1. Mô tả đề tài

Xây dựng hệ thống quản lý và theo dõi hành trình của bưu gửi qua nhiều điểm xử lý. Mỗi lần trạng thái bưu gửi thay đổi, hệ thống ghi nhận sự kiện và thông báo đến người dùng đang theo dõi.

Kiến trúc tối thiểu của hệ thống:

```text
Operator Client -> Tracking API -> Database
                         |
                         | Event
                         v
                      RabbitMQ -> Notification Service -> Customer Client
```

## 2. Chức năng chính

1. Tạo bưu gửi mới và sinh mã theo dõi.
2. Cập nhật vị trí hoặc trạng thái tại từng điểm xử lý.
3. Lưu lịch sử hành trình của bưu gửi.
4. Phát sự kiện khi trạng thái thay đổi.
5. Notification Service nhận sự kiện và gửi thông báo đến client.
6. Tra cứu trạng thái hiện tại theo mã bưu gửi.
7. Tra cứu toàn bộ lịch sử hành trình.
8. Hỗ trợ tối thiểu các trạng thái `Created`, `InTransit`, `AtHub`, `Delivered`, `Failed`.

## 3. API tối thiểu

```text
POST  /shipments
GET   /shipments/{trackingCode}
POST  /shipments/{trackingCode}/events
GET   /shipments/{trackingCode}/history
```

Dữ liệu tối thiểu gồm mã bưu gửi, người gửi, người nhận, vị trí, thời điểm và trạng thái.
