# Luồng học phí

Tài liệu mô tả cách một kỳ học phí được tính, phát hành và thu tiền. Mã việc: DE181017.

## Điều kiện trước khi thu

Lớp đã có tài khoản ngân hàng nhận tiền và đã có học sinh. Giáo viên chọn một trong ba cách thu:

| Cách thu | Cách tính tiền | Khi nào phát hành |
|---|---|---|
| Miễn phí | Không tạo khoản | Không phát hành |
| Theo buổi | Giá một buổi × số buổi đã học trong kỳ | Đủ số buổi của kỳ, rồi chờ 48 giờ |
| Theo tháng | Giá một buổi × số buổi hoàn thành trong khoảng ngày của kỳ | Hết ngày kết thúc kỳ |

Buổi hủy không tính. Buổi đã diễn ra vẫn tính kể cả khi học sinh vắng. Khoản đã phát hành giữ nguyên số tiền. Đổi giá buổi chỉ tính lại khoản đang tạm tính hoặc đang hạn sửa.

## Học sinh vào muộn hoặc rời lớp

Học sinh vào đúng ngày lớp bắt đầu đóng đủ các buổi của kỳ.

Học sinh vào muộn chỉ tính các buổi từ ngày vào lớp. Các buổi trước ngày đó bị trừ khỏi khoản của học sinh này.

Học sinh rời lớp chỉ tính đến ngày rời. Các buổi sau ngày rời không tính. Nếu học sinh rời khi kỳ chưa đủ buổi, kỳ của học sinh đó được chốt ngay với số buổi đã học.

## Theo buổi

Mỗi kỳ có ngày bắt đầu và ngày kết thúc. Kỳ đầu lấy buổi học đầu tiên làm mốc bắt đầu, rồi lấy ngày của buổi cuối trong chu kỳ làm ngày kết thúc. Ví dụ chu kỳ 1 buổi, bắt đầu 18/10/2026, thì ngày kết thúc là ngày buổi đó học xong. Kỳ sau bắt đầu sau buổi cuối của kỳ trước. Hai kỳ không dùng lại cùng một buổi đã nằm trong khoản đã phát hành.

### Tạm tính

Kỳ chưa đủ số buổi. Tiền tăng theo buổi đã học: 0 buổi là 0đ, 1 buổi là giá một buổi, 2 buổi là gấp đôi.

Card tổng quan và bảng học phí hiện:

- tổng tiền đang tính
- số buổi đã học / tổng buổi của kỳ
- kỳ từ ngày đến ngày
- trạng thái **Tạm tính**

Giáo viên vẫn sửa được giá, số buổi của chu kỳ và ngày tính học phí của từng học sinh.

### Hạn sửa

Số buổi đã dạy bằng đúng tổng buổi của kỳ. Kỳ chuyển sang kiểm tra 48 giờ. Trạng thái đếm ngược từng giây, ví dụ **Hạn sửa còn 47:59:59**.

Trong 48 giờ, giáo viên vẫn sửa được khoản chưa phát hành. Sửa giá không kéo dài 48 giờ. Đổi số buổi của chu kỳ hoặc đổi các buổi trong kỳ thì hạn 48 giờ tính lại.

Kỳ tiếp theo bắt đầu đếm buổi riêng trong lúc kỳ này đang hạn sửa. Card tổng quan vẫn đứng ở kỳ đang hạn sửa.

Hết 48 giờ, worker phát hành kỳ này. Worker chạy mỗi phút.

### Đã phát hành

Kỳ đã đủ buổi và đã qua 48 giờ. Học sinh được nộp tiền. Hạn nộp là 7 ngày kể từ lúc phát hành.

Card tổng quan giữ số tiền, khoảng ngày và trạng thái **Đã phát hành** của kỳ này cho đến khi hết hạn nộp. Hết hạn nộp, card chuyển sang kỳ tiếp theo với trạng thái **Tạm tính**.

Giáo viên không sửa số tiền và không thêm buổi vào kỳ đã phát hành. Các buổi của kỳ đó đã nằm trong quá khứ của khoản thu.

## Theo tháng

Giáo viên chọn từ ngày bắt đầu kỳ đến ngày kết thúc kỳ. Tiền của kỳ là số buổi hoàn thành trong khoảng đó nhân giá một buổi. Ví dụ 5 buổi × 2.000đ = 10.000đ.

Trong kỳ, khoản ở trạng thái **Tạm tính** và tiền tăng khi có thêm buổi hoàn thành. Hết ngày kết thúc kỳ, khoản được phát hành thành **Chưa nộp**. Hạn nộp là 7 ngày sau ngày kết thúc kỳ. Học sinh vào muộn hoặc rời sớm chỉ giữ những buổi nằm trong thời gian mình còn ở lớp.

## Giáo viên

Trang tổng quan của lớp hiện một kỳ tại một thời điểm: số tiền, số buổi đã học trên tổng buổi, tên kỳ kèm từ ngày đến ngày, và một trạng thái là Tạm tính, Hạn sửa còn thời gian đếm ngược, hoặc Đã phát hành.

Trang học phí lọc theo tên học sinh và theo trạng thái. Mỗi dòng có tên, khoản thu là kỳ học, số tiền, hạn, trạng thái và thao tác.

| Trạng thái | Khi nào |
|---|---|
| Tạm tính | Kỳ chưa đủ buổi, hoặc chưa hết ngày với học phí tháng |
| Hạn sửa | Theo buổi, đã đủ buổi và còn trong 48 giờ |
| Chưa nộp | Đã phát hành và còn trong hạn nộp |
| Quá hạn | Đã phát hành và quá hạn nộp |
| Chờ giáo viên xác nhận | Học sinh đã báo chuyển khoản |
| Đã nộp | Giáo viên đã xác nhận đã nhận tiền |

Chi tiết mở lịch sử thanh toán, ngày vào và ngày rời lớp, cùng các buổi được tính tiền.

Học sinh chưa báo chuyển khoản thì giáo viên bấm **Thu tiền mặt**. Học sinh đã báo chuyển khoản thì giáo viên chọn **Đã nhận** hoặc **Chưa nhận**. Chọn chưa nhận đưa khoản về Chưa nộp để học sinh nộp lại.

## Học sinh

Thẻ học phí trên tổng quan hiện số tiền chưa nộp. Có khoản quá hạn thì ghi **Quá hạn**. Chưa có khoản đến hạn thì ghi chưa có học phí cần nộp.

Bấm vào xem từng kỳ: số tiền, hạn nộp và trạng thái. Học sinh chỉ mở mã VietQR và báo chuyển khoản khi khoản đã phát hành và đang Chưa nộp. Kỳ tạm tính và kỳ đang hạn sửa chưa có mã thanh toán.

Học sinh quét QR đúng số tiền, đúng tài khoản và đúng nội dung chuyển khoản đang hiển thị. Nếu giáo viên đổi tài khoản nhận tiền sau khi mã đã mở, học sinh phải mở lại mã trước khi báo đã chuyển.

## Việc hệ thống chưa làm

- Học phí theo tháng phát hành ngay khi hết kỳ, chưa có bước hạn sửa 48 giờ.
- Hạn nộp là 7 ngày cố định, giáo viên chưa sửa hạn nộp trên giao diện.
- Học sinh quá hạn chưa bị chặn làm bài tập và tải tài liệu.
