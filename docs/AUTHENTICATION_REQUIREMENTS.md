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

## Google OAuth Login

- Google ID token phải hợp lệ, đúng configured audience và có verified email.
- Google Login thành công cấp access token và refresh token giống Local Login.
- Refresh token chỉ được lưu dạng hash.
- Google-only account không được tự động tạo `PasswordHash`.

## Reset Password

- Forgot Password luôn trả response công khai giống nhau cho email tồn tại và không tồn tại.
- Reset token được sinh bằng cryptographic RNG; client nhận raw token qua email link,
  còn PostgreSQL chỉ lưu SHA-256 hash trong `UserTokens`.
- Reset token hết hạn sau 30 phút, bind với `UserId` và chỉ được consume một lần.
- Consume token, cập nhật `PasswordHash` và revoke toàn bộ active refresh tokens phải
  chạy atomically.
- Reset Password không nhận email/user id từ client để chọn target user.
- Google-only account (`Provider = Google`, chưa có `PasswordHash`) không được dùng
  Password Reset để tự động tạo local credential. Policy liên kết local credential
  cho Google-only account cần business decision riêng.
