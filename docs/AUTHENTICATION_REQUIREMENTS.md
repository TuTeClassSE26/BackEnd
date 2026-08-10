# Authentication — Functional Requirements

Tài liệu này ghi nhận các business rules đã được phê duyệt cho public Authentication endpoints.

## Public Register

- Cho phép role `Student` và `Teacher` tự đăng ký công khai.
- Không cho phép role `Admin` tự đăng ký công khai.
- Account mới luôn được tạo với `EmailVerified = false`.
- Đăng ký Student phải tạo Student profile tương ứng.
- Đăng ký Teacher phải tạo Teacher profile tương ứng.

## Login

- Local Login phải kiểm tra password bằng password hasher đã cấu hình.
- User phải có `EmailVerified = true` thì Login mới thành công.
- User chưa xác minh email không được cấp access token hoặc refresh token.

## Reset Password

Reset Password backend phụ thuộc implementation thật của `IPasswordResetTokenService`
thuộc Integration Services. Cho đến khi implementation đó được merge, Reset Password
giữ trạng thái **BLOCKED BY INTEGRATION** và phải fail closed. Authentication backend
không được thay dependency này bằng implementation không an toàn hoặc accept-all.
