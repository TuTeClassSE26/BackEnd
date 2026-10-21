# Báo cáo triển khai học phí — 11/10/2026

## Phạm vi

BE/FE tính giá mỗi buổi, chu kỳ riêng từng học sinh, kiểm tra 48 giờ cho chu kỳ N buổi, tự phát hành bằng worker và thanh toán VietQR/tiền mặt. Badge yêu cầu xác nhận, Dashboard duyệt và thông báo chưa triển khai. Không có số dư, hoàn tiền hoặc bù trừ.

## Backend

- Lớp chủ động chuyển sang giá/buổi khi lưu cấu hình; ngày hiệu lực là hôm nay theo giờ Việt Nam. Giữ các khoản cũ, không tự đổi giá tháng cũ.
- Lưu chi tiết từng buổi trong kỳ; vắng vẫn trả, hủy không tính; chỉ tính trong ngày bắt đầu/ngày cuối (bao gồm cả hai).
- Kỳ N buổi đủ số lượng chuyển Review, hết 48 giờ chuyển Unpaid. Tháng kết thúc và kỳ thiếu khi rời/kết thúc lớp được chốt riêng. Kỳ tiếp theo tích lũy ngay.
- Sửa giá tính lại kỳ chưa phát hành, không kéo dài hạn kiểm tra. Sửa N/thành phần buổi tính lại các kỳ chưa phát hành, không đụng buổi của khoản đã phát hành.
- Preview ngày học bắt buộc trước save, có fingerprint chống dữ liệu thay đổi. Khoản đã phát hành chỉ điều chỉnh cho người vào muộn và chưa Paid/Pending; giữ Amount gốc, lưu AdjustedAmount và lịch sử.
- Người rời lớp vẫn có quyền thanh toán nợ riêng qua API; không có quyền xác nhận tiền.
- Thêm request contract và payment validator; audit CreatedAt do interceptor quản lý.

## Frontend

- Tổng quan giáo viên: card học phí có đơn giá, tiến độ các kỳ đang tích lũy và Sửa → Cài đặt lớp, cuộn đến khu học phí. Tiến độ hiển thị kỳ có số buổi lớn nhất trong lớp; kỳ chi tiết theo từng học sinh.
- Cài đặt: thu cuối tháng/đủ N buổi, giá một buổi và xác nhận preview thay đổi trước lưu.
- Tổng quan học sinh: ưu tiên tổng khoản đã phát hành còn nợ; tạm tính chỉ xuất hiện trong Xem khi còn nợ. Khi hết nợ, card chuyển sang tạm tính. Draft/Review không có QR.
- Trang quản lý học phí giữ các nút xác nhận/từ chối/thu tiền mặt; thêm popup ngày tính học phí. Nút đồng bộ tải lại dữ liệu thay vì gọi endpoint chốt không tồn tại.
- Popup có giới hạn viewport và cuộn nội dung bên trong.

## Database và kiểm thử

Migration EF CLI: `20261011134811_AddPerStudentTuitionReviewCycles`. Thêm hai bảng TuitionInvoiceSessions/TuitionDateChanges và metadata cho kỳ/ngày tính tiền/cấu hình. Không sửa migration đã merge hoặc reset DB. Seed không thay đổi.

PostgreSQL dùng fixture hiện có, không tạo DB mới; không kết nối được sẽ fail hoặc skip khi chủ động đặt SKIP_POSTGRES_TESTS=1. Test hiện có được mở rộng để kiểm tra chu kỳ mới Review → Unpaid sau 48 giờ. Migration đã áp dụng lên PostgreSQL hiện có sau khi người dùng đồng ý tiếp tục.

Tham chiếu: frontend-api-contract.md, TuteClass_Database_Design.md, DATABASE_SCHEMA_DBML.md và STRUCTURE.md.

## Kết quả xác minh

- BE: build thành công; 188 test unit học phí/ClassService/CreateClassInputValidator pass.
- FE: build và lint thành công; 13 test học phí/Tổng quan pass (9 + 4).
- EF CLI xác nhận model và migration snapshot đồng bộ.
- PostgreSQL: 2 kiểm thử học phí và E2E cấu hình lớp/xóa mềm pass, không skip. Đã sửa truy vấn xác minh cấu hình còn lưu sau xóa mềm bằng IgnoreQueryFilters, tương tự các bảng liên quan trong cùng test.
- Migration AddPerStudentTuitionReviewCycles đã áp dụng thành công sau khi người dùng cho phép; không tạo DB mới.
- Chưa commit/push. Popup đã chỉnh viewport bằng CSS; chưa xác minh hình ảnh bằng trình duyệt thật.

## Sửa sau review nguyên tắc (2026-10-12)

- FE giữ đầy đủ cấu hình từ API, không tự đổi chu kỳ đã lưu thành 8 buổi. Chuyển sang giá mỗi buổi phải chọn rõ và nhập lại đơn giá; lưu tên/mô tả lớp không tự kích hoạt cách tính mới.
- Ngày tính học phí có thể chỉnh từ menu của từng học sinh trong danh sách/thẻ, kể cả chưa có invoice. Component popup dùng useTuitionDates để tải, preview, lưu và làm mới cache.
- Tuition không import nội bộ Classes. Card Tổng quan thuộc Classes; trang ghép dữ liệu quản lý học phí nằm ở app/pages, dùng public exports của Tuition và truyền dữ liệu lớp/học sinh vào panel.
- BE bổ sung Application validators cho input ngày học và preview cấu hình. Preview sửa ngày chạy calculator trên bản sao, bao gồm kỳ thêm/xóa/chia lại; save áp dụng cùng kế hoạch sau kiểm tra fingerprint. Preview không sửa entity đang được EF theo dõi.
- Theo yêu cầu gom file, phần chỉnh sửa và tính chu kỳ đều nằm trong TuitionService.cs. SynchronizeCycles dùng chung cho preview/lưu/worker; kiểm thử chu kỳ ở TuitionServiceCycleTests. Không còn hai file Editing và Calculator riêng.
- Không đổi schema ở lần sửa này, không cần migration mới. Kiểm thử PostgreSQL hiện có đã pass, gồm preview/lưu các kỳ mới và E2E cấu hình/xóa mềm lớp.
- Xác minh sau sửa: 191 kiểm thử BE, 2 kiểm thử PostgreSQL và 19 kiểm thử FE liên quan pass. FE lint và production build thành công. Chưa commit/push, chưa kiểm tra popup bằng trình duyệt thật.
