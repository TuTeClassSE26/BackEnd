# Gói dịch vụ giáo viên — backend

Module `Subscriptions` độc lập với học phí `Tuition` (VietQR, xác nhận thủ công). Backend tích hợp NuGet `payOS` 2.1.0 qua `IPaymentGateway`; không đưa kiểu SDK vào Application/Domain. Frontend chưa triển khai.

## Quy tắc

- Free mặc định khi không có kỳ trả phí đang hiệu lực; không tạo subscription/đơn Free cho user cũ.
- Monthly = 1 tháng lịch, Yearly = 12 tháng lịch. Cả hai cho phép AI, chưa giới hạn lượt/token/dung lượng.
- Giá seed bằng 0 và `IsAvailable=false` cho gói trả phí: admin phải đặt giá dương và mở bán.
- Giá, mã gói, thời hạn và quyền AI được chụp vào đơn khi tạo. Sửa catalog không đổi đơn đã tạo.
- Thời điểm bắt đầu kỳ mới = max(now UTC, ngày kết thúc cuối cùng của các kỳ còn hiệu lực hoặc đã xếp lịch). Mua khác gói cũng xếp sau kỳ hiện tại, không quy đổi tiền giữa kỳ.
- Một tháng tính bằng `AddMonths(1)`; 31/01 chuyển đến ngày cuối tháng 02. Năm nhuận xử lý theo lịch .NET.
- Subscription có hiệu lực trong `[StartsAt, EndsAt)`. Hết hạn tự về Free khi truy vấn, không phụ thuộc job cập nhật trạng thái.
- `IsVip` cũ không được dùng làm nguồn quyền. Kiểm tra AI tại `AssignmentService.UploadExamImportAsync`, trước lưu tệp/tạo job; đọc kết quả cũ không bị khóa.
- Mỗi giáo viên chỉ tạo đơn mới khi không còn đơn Creating/Pending/NeedsReview. Retry dùng cùng RequestId; đổi gói với cùng RequestId bị từ chối.

## API

Prefix: `/api/subscriptions`. Endpoint giáo viên xác minh role và quyền sở hữu trong service. Admin endpoints có thêm `[Authorize(Roles="Admin")]` và kiểm tra trong service.

| Method/path | Quyền | Ý nghĩa |
|---|---|---|
| GET `/plans` | Public | Danh mục, giá, quyền, trạng thái mở bán |
| GET `/me` | Teacher | Gói hiện tại, ngày hết hạn, các kỳ đã xếp lịch |
| POST `/orders` | Teacher | Tạo/retry đơn và link thanh toán |
| GET `/orders?page=1&pageSize=20` | Teacher | Lịch sử gồm các giao dịch; pageSize tối đa 100 |
| GET `/orders/{id}` | Chủ đơn | Chi tiết đơn |
| POST `/orders/{id}/refresh` | Chủ đơn | Đối soát lại với PayOS |
| POST `/orders/{id}/cancel` | Chủ đơn | Hủy link chưa nhận tiền |
| POST `/payos/webhook` | Chữ ký PayOS | Xác minh webhook, truy vấn PayOS và ghi nhận kết quả |
| PUT `/admin/plans/{Monthly\|Yearly}` | Admin | Cập nhật giá và mở/đóng bán |
| GET `/admin/orders?teacherId=...&page=1&pageSize=20` | Admin | Tra cứu đơn và giao dịch |
| POST `/admin/orders/{id}/refresh` | Admin | Đối soát đơn |
| GET `/admin/teachers/{teacherId}` | Admin | Gói hiện tại và các kỳ đã xếp lịch |

Tạo đơn:

```json
{ "planCode": "Monthly", "requestId": "ed1cf76a-a724-4dbe-8f23-290dc3ca4155" }
```

Client tạo RequestId một lần cho một ý định mua, giữ nguyên khi retry. Không gửi giá, TeacherId hoặc URL redirect từ client.

Cập nhật gói (giá chỉ minh họa, không phải giá kinh doanh đã chốt):

```json
{ "priceVnd": 100000, "isAvailable": true }
```

OrderDto trả: orderId, teacherId, planCode, amountVnd, durationMonths, status, orderCode, checkoutUrl, createdAt, expiresAt, paidAt, reviewReason, payments. Thanh toán không có số tài khoản hoặc khóa bí mật trong response.

Trạng thái: Creating, Pending, Paid, Cancelled, Expired, NeedsReview. Lỗi dùng middleware hiện có (400/401/403/404/409). `OPEN_SUBSCRIPTION_ORDER` yêu cầu xử lý đơn đang mở; `PAYMENT_PROVIDER_UNAVAILABLE` yêu cầu retry cùng đơn; `PAYMENT_NOT_READY` cho biết chưa đối soát được. Không coi lỗi mạng là thanh toán thất bại.

## Tính nhất quán

Đơn được commit trước khi gọi PayOS. Mã đơn lấy từ PostgreSQL sequence, giới hạn số nguyên an toàn JavaScript. Không giữ transaction khi gọi mạng.

Khi ghi nhận: transaction Read Committed + khóa dòng TeacherProfiles (`FOR UPDATE`), đọc lại đơn, ghi giao dịch và cấp kỳ sử dụng trong cùng transaction. Unique OrderCode, (TeacherId, RequestId), PaymentLinkId, Reference và SubscriptionOrderId của kỳ sử dụng áp dụng cả lịch sử đã xóa mềm. Không có API xóa dữ liệu thanh toán.

Webhook dùng SDK xác minh chữ ký; dữ liệu xác nhận cuối cùng được truy vấn từ PayOS, đối chiếu mã đơn/link/số tiền và tổng giao dịch. Chỉ PAID đúng tiền mới tự cấp gói. Webhook hợp lệ không khớp đơn (bao gồm probe đăng ký) được bỏ qua. Sai chữ ký trả 400. Lỗi xác minh với provider không trả 200 thành công giả.

Link hết hạn sau 15 phút. Thanh toán muộn hoặc sai tiền được ghi lại với NeedsReview và không tự cấp quyền. Admin có thể refresh sau khi đối soát; hoàn tiền/duyệt thủ công ngoại lệ chưa nằm trong bản đầu. Không tự xóa số tiền đã nhận. Worker chạy mỗi phút, tối đa 50 đơn/lượt, ưu tiên đơn lâu chưa kiểm tra; tiếp tục theo dõi đơn hủy/hết hạn trong 7 ngày. Ngoài khoảng đó vẫn có thể refresh hoặc nhận webhook.

## Cấu hình và triển khai

1. Build/test backend; áp dụng migration `AddTeacherSubscriptions` trong quy trình triển khai được duyệt.
2. Chạy ServicePlanSeeder hoặc bật `Database__SeedOnStartup=true` theo cấu hình môi trường. Seeder chỉ INSERT ON CONFLICT DO NOTHING, không ghi đè giá đã chỉnh. Không cần reset database.
3. Thiết lập các biến PayOS trong `.env`/secret môi trường (xem `.env.example`). `Enabled=false` mặc định: API khác vẫn hoạt động; không thể tạo thanh toán.
4. Điền giá và mở bán bằng API admin.
5. Đăng ký webhook HTTPS công khai: `https://<backend>/api/subscriptions/payos/webhook` trong kênh PayOS của admin. ReturnUrl/CancelUrl phải là URL cố định do server cấu hình; không cấp quyền từ query string redirect.
6. Kiểm thử đầu cuối bằng kênh PayOS được cấu hình. Local tests dùng gateway giả, không chuyển tiền thật.

Không chạy backend với startup migration/seed khi chỉ muốn đọc database. Không đưa ClientId/ApiKey/ChecksumKey thật vào repository, response hoặc log.

## Kiểm thử

```powershell
dotnet test tests/TuteClass.Application.UnitTests --filter FullyQualifiedName~Subscriptions
```

Postgres tests dùng connection local nhưng thay database thành `subscriptions_test`; tự migrate database kiểm thử riêng, không migrate TuteClassDb. Đặt `SKIP_POSTGRES_TESTS=1` chỉ khi muốn chạy unit tests offline.

Nguồn tích hợp: https://payos.vn/docs/api/ và https://github.com/payOSHQ/payos-lib-dotnet (SDK phiên bản 2.1.0).
