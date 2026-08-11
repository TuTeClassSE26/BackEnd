# Authentication — Functional Requirements

Tài liệu này ghi nhận các business rules đã được phê duyệt cho public Authentication endpoints.

## Public Register

- Cho phép role `Student` và `Teacher` tự đăng ký công khai.
- Không cho phép role `Admin` tự đăng ký công khai.
- Account mới luôn được tạo với `EmailVerified = false`.
- Register phải tạo email verification token, gửi link xác minh qua email và trả `emailVerificationExpiresAt`, `resendAvailableAt`.
- Đăng ký Student phải tạo Student profile tương ứng.
- Đăng ký Teacher phải tạo Teacher profile tương ứng.

## Login

- Local Login phải kiểm tra password bằng password hasher đã cấu hình.
- User phải có `EmailVerified = true` thì Login mới thành công.
- User chưa xác minh email không được cấp access token hoặc refresh token.

## Google OAuth Login

- Google ID token phải hợp lệ, đúng configured audience và có verified email.
- Google Login thành công cấp access token và refresh token giống Local Login.
- Google account mới được chọn role `Student` hoặc `Teacher`; nếu client không gửi role thì mặc định là `Student`.
- Google Login cho account đã tồn tại phải giữ role hiện tại, không cho client đổi role qua login payload.
- Refresh token chỉ được lưu dạng hash.
- Google-only account không được tự động tạo `PasswordHash`.

## Reset Password

- Forgot Password luôn trả response công khai giống nhau cho email tồn tại và không tồn tại.
- Forgot Password sinh OTP 6 số bằng cryptographic RNG; client nhận OTP qua email,
  còn PostgreSQL chỉ lưu SHA-256 hash trong `UserTokens`.
- Forgot Password response trả `otpExpiresInMinutes`, `otpExpiresAt` và `resendAvailableAt` để client hiển thị thời gian hết hạn và khóa nút resend.
- Reset Password request nhận `otp` và `newPassword`; không nhận `token` hoặc `resetToken`.
- Password reset OTP hết hạn sau 5 phút, bind với `UserId` và chỉ được consume một lần.
- Forgot Password và resend email verification có cooldown 60 giây cho cùng user/email.
- Consume OTP, cập nhật `PasswordHash` và revoke toàn bộ active refresh tokens phải
  chạy atomically.
- Reset Password không nhận email/user id từ client để chọn target user.
- Google-only account (`Provider = Google`, chưa có `PasswordHash`) không được dùng
  Password Reset để tự động tạo local credential. Policy liên kết local credential
  cho Google-only account cần business decision riêng.

## Public Auth Response Contracts

- Google Login request nhận `idToken` và optional `role`; `role` chỉ dùng khi tạo Google account mới.
- Register response phải gồm `emailVerified`, `emailVerificationExpiresAt`, `resendAvailableAt`.
- Request Email Verification response phải gồm `tokenExpiresInMinutes`, `tokenExpiresAt`, `resendAvailableAt`.
- Forgot Password response phải gồm `otpExpiresInMinutes`, `otpExpiresAt`, `resendAvailableAt`.
- Reset Password thành công trả `204 No Content`.
- Verify Email thành công trả `204 No Content`.
