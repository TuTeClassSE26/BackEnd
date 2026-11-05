# Báo cáo chi tiết seed đánh giá học sinh — Toán 9A

Nguồn gốc: DB Docker sau seed `2026.11.05.3`.  
Bản chỉnh GPT (`2026.11.05.5`): `docs/seed-assessment-detail-revised.csv` — bỏ đề Toán 12 khỏi analytics Toán 9, sửa 3 nhãn cognitive, chỉnh vài câu Minh Anh / Ngọc Lan. Seeder đã áp overrides + untag essay.

> Snapshot chi tiết từng câu bên dưới vẫn là bản gốc; dùng CSV revised + bảng tổng hợp mục 4 làm nguồn đúng sau chỉnh.

## 1. Ma trận persona (code seed)

| Học sinh | Persona code | Ý đồ thiết kế |
|---|---|---|
| Minh Anh | `Excellent` | Xuất sắc / lên dần |
| Bảo Khang | `GoodWeakApply` | Giỏi nhưng yếu Apply (đặc biệt Ch2) |
| Thảo Vy | `Improving` | Khá, tiến bộ theo thời gian |
| Hoàng Phúc | `AverageWeakChapters` | Trung bình, lệch chương (yếu Ch1/Ch2) |
| Ngọc Lan | `Weak` | Kém / LowAcademic |
| Quang Huy | `FairAbsent` | Khá + vắng nhiều |
| Mai Chi | `PartialOnly` | Chỉ làm ~2 đề đầu |
| Đức Anh | `StrongCh3WeakCh1` | Giỏi căn (ch05), yếu Ch1 |
| Phương Linh | `StableFair` | Khá ổn định |
| Gia Hân | `None` | Không attempt |

## 2. Catalog đề (câu hỏi / mức tư duy / kiến thức)

### KT 15' — Phương trình quy về bậc nhất
- Tổng điểm đề (raw): **6.00**

| # | Cognitive | Knowledge code | Knowledge name | Nội dung câu |
|---|---|---|---|---|
| 1 | Recognize | `cd.toan.9.ch01.b01.k01` | Nhận biết được dạng tổng quát của phương trình tích và cách giải phương trình tí | Dạng tổng quát của phương trình tích là: |
| 2 | Recognize | `cd.toan.9.ch01.b01.k02` | Nhận biết được phương trình chứa ẩn ở mẫu và cách giải phương trình chứa ẩn ở mẫ | Phương trình chứa ẩn ở mẫu cần điều kiện: |
| 3 | Understand | `cd.toan.9.ch01.b01.k03` | Giải được phương trình tích và phương trình chứa ẩn ở mẫu cơ bản. | Nghiệm của (x−2)(x+3)=0 là: |
| 4 | Understand | `cd.toan.9.ch01.b01.k02` | Nhận biết được phương trình chứa ẩn ở mẫu và cách giải phương trình chứa ẩn ở mẫ | Điều kiện xác định của 1/(x−1)=2 là: |
| 5 | Apply | `cd.toan.9.ch01.b01.k03` | Giải được phương trình tích và phương trình chứa ẩn ở mẫu cơ bản. | Giải (2x−4)(x+1)=0 được: |
| 6 | Apply | `cd.toan.9.ch01.b01.k04` | Vận dụng dạng phương trình quy về phương trình bậc nhất một ẩn để giải các bài t | Bài toán thực tế đưa về PT tích: chọn bước đúng: |

### KT — Phương trình & hệ bậc nhất hai ẩn
- Tổng điểm đề (raw): **6.00**

| # | Cognitive | Knowledge code | Knowledge name | Nội dung câu |
|---|---|---|---|---|
| 1 | Recognize | `cd.toan.9.ch01.b02.k01` | Nhận biết phương trình, hệ hai phương trình bậc nhất hai ẩn. | Phương trình bậc nhất hai ẩn có dạng: |
| 2 | Recognize | `cd.toan.9.ch01.b02.k02` | Nhận biết được nghiệm của phương trình và hệ hai phương trình bậc nhất hai ẩn. | Một nghiệm của hệ hai PT bậc nhất hai ẩn là: |
| 3 | Understand | `cd.toan.9.ch01.b02.k03` | Viết được nghiệm và biểu diễn hình học tất cả các nghiệm của phương trình bậc nh | Biểu diễn hình học nghiệm của ax+by=c là: |
| 4 | Understand | `cd.toan.9.ch01.b02.k02` | Nhận biết được nghiệm của phương trình và hệ hai phương trình bậc nhất hai ẩn. | Hệ {x+y=5; x−y=1} có nghiệm: |
| 5 | Apply | `cd.toan.9.ch01.b02.k03` | Viết được nghiệm và biểu diễn hình học tất cả các nghiệm của phương trình bậc nh | Viết nghiệm tổng quát của x+2y=4: |
| 6 | Apply | `cd.toan.9.ch01.b02.k03` | Viết được nghiệm và biểu diễn hình học tất cả các nghiệm của phương trình bậc nh | Điểm nào thuộc đường thẳng x−y=0? |

### KT — Giải hệ bậc nhất hai ẩn
- Tổng điểm đề (raw): **6.00**

| # | Cognitive | Knowledge code | Knowledge name | Nội dung câu |
|---|---|---|---|---|
| 1 | Recognize | `cd.toan.9.ch01.b03.k01` | Giải được hệ phương trình bậc nhất hai ẩn bằng phương pháp thế và phương pháp cộ | Phương pháp thế dùng để: |
| 2 | Understand | `cd.toan.9.ch01.b03.k01` | Giải được hệ phương trình bậc nhất hai ẩn bằng phương pháp thế và phương pháp cộ | Phương pháp cộng đại số dựa trên: |
| 3 | Apply | `cd.toan.9.ch01.b03.k01` | Giải được hệ phương trình bậc nhất hai ẩn bằng phương pháp thế và phương pháp cộ | Giải {x+y=7; x−y=1} bằng thế được: |
| 4 | Apply | `cd.toan.9.ch01.b03.k01` | Giải được hệ phương trình bậc nhất hai ẩn bằng phương pháp thế và phương pháp cộ | Giải {2x+y=5; x−y=1} bằng cộng đại số: |
| 5 | Understand | `cd.toan.9.ch01.b03.k02` | Tìm được nghiệm của hệ hai phương trình bậc nhất hai ẩn bằng máy tính cầm tay. | Máy tính cầm tay hỗ trợ tìm nghiệm hệ khi: |
| 6 | Apply | `cd.toan.9.ch01.b03.k03` | Giải quyết được một số vấn đề thực tiễn gắn với hệ hai phương trình bậc nhất hai | Bài toán thực tế (tuổi/tiền) thường đưa về: |

### KT — Bất đẳng thức
- Tổng điểm đề (raw): **6.00**

| # | Cognitive | Knowledge code | Knowledge name | Nội dung câu |
|---|---|---|---|---|
| 1 | Recognize | `cd.toan.9.ch02.b01.k01` | Nhận biết được thứ tự trên tập hợp các số thực. | Trên tập số thực, thứ tự thỏa: |
| 2 | Recognize | `cd.toan.9.ch02.b01.k02` | Nhận biết được bất đẳng thức và mô tả được một số tính chất cơ bản của bất đẳng  | Bất đẳng thức là quan hệ: |
| 3 | Understand | `cd.toan.9.ch02.b01.k02` | Nhận biết được bất đẳng thức và mô tả được một số tính chất cơ bản của bất đẳng  | Nếu a < b và b < c thì: |
| 4 | Understand | `cd.toan.9.ch02.b01.k02` | Nhận biết được bất đẳng thức và mô tả được một số tính chất cơ bản của bất đẳng  | Nếu a < b thì a+c ? b+c: |
| 5 | Recognize | `cd.toan.9.ch02.b01.k02` | Nhận biết được bất đẳng thức và mô tả được một số tính chất cơ bản của bất đẳng  | Nếu a < b và c > 0 thì: |
| 6 | Apply | `cd.toan.9.ch02.b01.k01` | Nhận biết được thứ tự trên tập hợp các số thực. | Với a=2, b=5: bất đẳng thức đúng là: |

### KT — Bất phương trình bậc nhất một ẩn
- Tổng điểm đề (raw): **6.00**

| # | Cognitive | Knowledge code | Knowledge name | Nội dung câu |
|---|---|---|---|---|
| 1 | Recognize | `cd.toan.9.ch02.b02.k01` | Nhận biết được khái niệm bất phương trình bậc nhất một ẩn, nghiệm của bất phương | Bất phương trình bậc nhất một ẩn có dạng: |
| 2 | Recognize | `cd.toan.9.ch02.b02.k01` | Nhận biết được khái niệm bất phương trình bậc nhất một ẩn, nghiệm của bất phương | Nghiệm của bất phương trình là: |
| 3 | Understand | `cd.toan.9.ch02.b02.k02` | Giải được bất phương trình bậc nhất một ẩn. | Giải 2x − 4 > 0 được: |
| 4 | Understand | `cd.toan.9.ch02.b02.k02` | Giải được bất phương trình bậc nhất một ẩn. | Giải −3x + 6 ≤ 0 được: |
| 5 | Apply | `cd.toan.9.ch02.b02.k02` | Giải được bất phương trình bậc nhất một ẩn. | Khi nhân hai vế với số âm, chiều bất phương trình: |
| 6 | Apply | `cd.toan.9.ch02.b02.k02` | Giải được bất phương trình bậc nhất một ẩn. | Tập nghiệm x < −1 trên trục số là: |

### Kiểm tra 15 phút — Đại số lớp 9
- Tổng điểm đề (raw): **10.00**

| # | Cognitive | Knowledge code | Knowledge name | Nội dung câu |
|---|---|---|---|---|
| 1 | Apply | `cd.toan.9.ch01.b01.k03` | Giải được phương trình tích và phương trình chứa ẩn ở mẫu cơ bản. | Giá trị của biểu thức 2x + 3 khi x = 4 là: |
| 2 | Apply | `cd.toan.9.ch01.b01.k03` | Giải được phương trình tích và phương trình chứa ẩn ở mẫu cơ bản. | Nghiệm của phương trình 3x − 6 = 0 là: |
| 3 | Recognize | `cd.toan.9.ch05.b01.k01` | Nhận biết được khái niệm về căn bậc hai của số thực không âm, căn bậc ba của một | Trong các số sau, số nào là số chính phương? |

### Kiểm tra Tự luận Toán 12 — Biến ngẫu nhiên rời rạc & Xác suất
- Tổng điểm đề (raw): **10.00**

| # | Cognitive | Knowledge code | Knowledge name | Nội dung câu |
|---|---|---|---|---|
| 1 | Recognize | `cd.toan.9.ch01.b01.k01` | Nhận biết được dạng tổng quát của phương trình tích và cách giải phương trình tí | Bài 1: Giả sử số ca cấp cứu ở một bệnh viện vào tối thứ Bảy là một biến ngẫu nhiên rời rạc $X$ có bả |
| 2 | Understand | `cd.toan.9.ch01.b01.k02` | Nhận biết được phương trình chứa ẩn ở mẫu và cách giải phương trình chứa ẩn ở mẫ | Bài 2: Số cuộc điện thoại gọi đến một trung tâm cứu hộ trong khoảng thời gian từ 12 giờ đến 13 giờ l |
| 3 | Apply | `cd.toan.9.ch01.b01.k03` | Giải được phương trình tích và phương trình chứa ẩn ở mẫu cơ bản. | Bài 3: Một túi gồm các tấm thẻ giống hệt nhau chỉ khác màu, trong đó có 10 tấm thẻ màu đỏ và 6 tấm t |
| 4 | Understand | `cd.toan.9.ch02.b01.k01` | Nhận biết được thứ tự trên tập hợp các số thực. | Bài 4: Hai xạ thủ An và Bình tập bắn một cách độc lập với nhau. Mỗi người thực hiện hai phát bắn một |
| 5 | Apply | `cd.toan.9.ch02.b01.k02` | Nhận biết được bất đẳng thức và mô tả được một số tính chất cơ bản của bất đẳng  | Bài 5: Trong một chiếc hộp có 10 quả cầu có kích thước và khối lượng giống nhau, trong đó có 4 quả g |

### KT — Căn thức cơ bản
- Tổng điểm đề (raw): **6.00**

| # | Cognitive | Knowledge code | Knowledge name | Nội dung câu |
|---|---|---|---|---|
| 1 | Recognize | `cd.toan.9.ch05.b01.k01` | Nhận biết được khái niệm về căn bậc hai của số thực không âm, căn bậc ba của một | Căn bậc hai của số không âm là số: |
| 2 | Recognize | `cd.toan.9.ch05.b01.k01` | Nhận biết được khái niệm về căn bậc hai của số thực không âm, căn bậc ba của một | √9 bằng: |
| 3 | Understand | `cd.toan.9.ch05.b01.k01` | Nhận biết được khái niệm về căn bậc hai của số thực không âm, căn bậc ba của một | Căn bậc ba của −8 bằng: |
| 4 | Apply | `cd.toan.9.ch05.b01.k02` | Tính được giá trị (đúng hoặc gần đúng) căn bậc hai, căn bậc ba của một số hữu tỉ | √16 gần đúng bằng: |
| 5 | Understand | `cd.toan.9.ch05.b01.k02` | Tính được giá trị (đúng hoặc gần đúng) căn bậc hai, căn bậc ba của một số hữu tỉ | Máy tính cầm tay dùng để: |
| 6 | Apply | `cd.toan.9.ch05.b01.k02` | Tính được giá trị (đúng hoặc gần đúng) căn bậc hai, căn bậc ba của một số hữu tỉ | √0,25 bằng: |

### Ôn tập Chương 1–2
- Tổng điểm đề (raw): **8.00**

| # | Cognitive | Knowledge code | Knowledge name | Nội dung câu |
|---|---|---|---|---|
| 1 | Apply | `cd.toan.9.ch01.b01.k03` | Giải được phương trình tích và phương trình chứa ẩn ở mẫu cơ bản. | Nghiệm của x(x−5)=0: |
| 2 | Apply | `cd.toan.9.ch01.b03.k01` | Giải được hệ phương trình bậc nhất hai ẩn bằng phương pháp thế và phương pháp cộ | Hệ {x+y=4; x−y=0} có nghiệm: |
| 3 | Recognize | `cd.toan.9.ch01.b02.k03` | Viết được nghiệm và biểu diễn hình học tất cả các nghiệm của phương trình bậc nh | ax+by=c biểu diễn: |
| 4 | Understand | `cd.toan.9.ch02.b01.k02` | Nhận biết được bất đẳng thức và mô tả được một số tính chất cơ bản của bất đẳng  | Nếu a < b và c < 0 thì ac ? bc: |
| 5 | Apply | `cd.toan.9.ch02.b02.k02` | Giải được bất phương trình bậc nhất một ẩn. | Giải 5 − x ≥ 2: |
| 6 | Recognize | `cd.toan.9.ch01.b01.k02` | Nhận biết được phương trình chứa ẩn ở mẫu và cách giải phương trình chứa ẩn ở mẫ | Phương trình chứa ẩn ở mẫu 2/(x+1)=1 cần: |
| 7 | Understand | `cd.toan.9.ch01.b03.k03` | Giải quyết được một số vấn đề thực tiễn gắn với hệ hai phương trình bậc nhất hai | Bài toán tuổi thường dùng: |
| 8 | Recognize | `cd.toan.9.ch02.b01.k02` | Nhận biết được bất đẳng thức và mô tả được một số tính chất cơ bản của bất đẳng  | a < b và b < c ⇒: |

### KT — Phép tính căn bậc hai
- Tổng điểm đề (raw): **6.00**

| # | Cognitive | Knowledge code | Knowledge name | Nội dung câu |
|---|---|---|---|---|
| 1 | Recognize | `cd.toan.9.ch05.b02.k01` | Thực hiện được một số phép tính đơn giản về căn bậc hai của số thực không âm (că | √(a²) với a ≥ 0 bằng: |
| 2 | Understand | `cd.toan.9.ch05.b02.k01` | Thực hiện được một số phép tính đơn giản về căn bậc hai của số thực không âm (că | √(a·b) (a,b ≥ 0) bằng: |
| 3 | Understand | `cd.toan.9.ch05.b02.k01` | Thực hiện được một số phép tính đơn giản về căn bậc hai của số thực không âm (că | √(a/b) (a ≥ 0, b > 0) bằng: |
| 4 | Apply | `cd.toan.9.ch05.b02.k01` | Thực hiện được một số phép tính đơn giản về căn bậc hai của số thực không âm (că | Đưa thừa số ra ngoài: √18 = |
| 5 | Apply | `cd.toan.9.ch05.b02.k01` | Thực hiện được một số phép tính đơn giản về căn bậc hai của số thực không âm (că | Đưa thừa số vào trong: 2√3 = |
| 6 | Apply | `cd.toan.9.ch05.b02.k01` | Thực hiện được một số phép tính đơn giản về căn bậc hai của số thực không âm (că | Rút gọn √50 = |

### KT — Hệ thức lượng tam giác vuông
- Tổng điểm đề (raw): **6.00**

| # | Cognitive | Knowledge code | Knowledge name | Nội dung câu |
|---|---|---|---|---|
| 1 | Recognize | `cd.toan.9.ch06.b01.k01` | Nhận biết được các giá trị sin, côsin, tang, côtang của góc nhọn. | Trong tam giác vuông, sin góc nhọn A là: |
| 2 | Recognize | `cd.toan.9.ch06.b01.k01` | Nhận biết được các giá trị sin, côsin, tang, côtang của góc nhọn. | cos A bằng: |
| 3 | Understand | `cd.toan.9.ch06.b01.k01` | Nhận biết được các giá trị sin, côsin, tang, côtang của góc nhọn. | tan A bằng: |
| 4 | Understand | `cd.toan.9.ch06.b01.k02` | Giải thích được tỉ số lượng giác của các góc nhọn đặc biệt và của hai góc phụ nh | sin 30° bằng: |
| 5 | Apply | `cd.toan.9.ch06.b01.k02` | Giải thích được tỉ số lượng giác của các góc nhọn đặc biệt và của hai góc phụ nh | cos 60° bằng: |
| 6 | Apply | `cd.toan.9.ch06.b01.k03` | Tính được giá trị (đúng hoặc gần đúng) tỉ số lượng giác của góc nhọn bằng máy tí | Máy tính cầm tay dùng để: |

### KT — Đường tròn cơ bản
- Tổng điểm đề (raw): **6.00**

| # | Cognitive | Knowledge code | Knowledge name | Nội dung câu |
|---|---|---|---|---|
| 1 | Recognize | `cd.toan.9.ch07.b01.k01` | Nhận biết được tâm đối xứng, trục đối xứng của đường tròn. | Tâm đối xứng của đường tròn là: |
| 2 | Recognize | `cd.toan.9.ch07.b01.k01` | Nhận biết được tâm đối xứng, trục đối xứng của đường tròn. | Trục đối xứng của đường tròn là: |
| 3 | Understand | `cd.toan.9.ch07.b01.k02` | So sánh được độ dài của đường kính và dây. | So sánh đường kính d và dây AB không qua tâm: |
| 4 | Understand | `cd.toan.9.ch07.b01.k03` | Mô tả được ba vị trí tương đối của hai đường tròn (hai đường tròn cắt nhau, hai  | Hai đường tròn cắt nhau khi: |
| 5 | Apply | `cd.toan.9.ch07.b01.k03` | Mô tả được ba vị trí tương đối của hai đường tròn (hai đường tròn cắt nhau, hai  | Hai đường tròn tiếp xúc khi: |
| 6 | Apply | `cd.toan.9.ch07.b01.k03` | Mô tả được ba vị trí tương đối của hai đường tròn (hai đường tròn cắt nhau, hai  | Hai đường tròn không giao nhau khi: |

## 3. Chi tiết từng học sinh

### Bảo Khang
- Persona: `GoodWeakApply` — Giỏi nhưng yếu Apply (đặc biệt Ch2)
- Số đề đã chấm: **12** · TB /10: **7.88** · Min/Max: 6.0/10.0

| Mức tư duy (toàn bộ đề) | Đúng/Tổng | Tỷ lệ |
|---|---|---|
| Recognize | 21/22 | 95% |
| Understand | 21/22 | 95% |
| Apply | 16/26 | 62% |

#### KT 15' — Phương trình quy về bậc nhất
- Nộp: `2026-08-24` · Raw `6.00/6.00` · **10.0/10** · Đúng 6/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 2/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b01.k01` | Dạng tổng quát của phương trình tích là: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b01.k02` | Phương trình chứa ẩn ở mẫu cần điều kiện: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b01.k03` | Nghiệm của (x−2)(x+3)=0 là: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b01.k02` | Điều kiện xác định của 1/(x−1)=2 là: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b01.k03` | Giải (2x−4)(x+1)=0 được: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b01.k04` | Bài toán thực tế đưa về PT tích: chọn bước đúng: |

#### KT — Phương trình & hệ bậc nhất hai ẩn
- Nộp: `2026-08-31` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 2/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b02.k01` | Phương trình bậc nhất hai ẩn có dạng: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b02.k02` | Một nghiệm của hệ hai PT bậc nhất hai ẩn là: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | Biểu diễn hình học nghiệm của ax+by=c là: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b02.k02` | Hệ {x+y=5; x−y=1} có nghiệm: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | Viết nghiệm tổng quát của x+2y=4: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b02.k03` | Điểm nào thuộc đường thẳng x−y=0? |

#### KT — Giải hệ bậc nhất hai ẩn
- Nộp: `2026-08-31` · Raw `4.00/6.00` · **6.7/10** · Đúng 4/6 câu
- Theo mức tư duy trong đề: Recognize 1/1; Understand 2/2; Apply 1/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Phương pháp thế dùng để: |
| 2 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Phương pháp cộng đại số dựa trên: |
| 3 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b03.k01` | Giải {x+y=7; x−y=1} bằng thế được: |
| 4 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b03.k01` | Giải {2x+y=5; x−y=1} bằng cộng đại số: |
| 5 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b03.k02` | Máy tính cầm tay hỗ trợ tìm nghiệm hệ khi: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k03` | Bài toán thực tế (tuổi/tiền) thường đưa về: |

#### KT — Bất đẳng thức
- Nộp: `2026-09-02` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 3/3; Understand 2/2; Apply 0/1

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k01` | Trên tập số thực, thứ tự thỏa: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Bất đẳng thức là quan hệ: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và b < c thì: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b thì a+c ? b+c: |
| 5 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và c > 0 thì: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch02.b01.k01` | Với a=2, b=5: bất đẳng thức đúng là: |

#### KT — Bất phương trình bậc nhất một ẩn
- Nộp: `2026-09-05` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 2/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b02.k01` | Bất phương trình bậc nhất một ẩn có dạng: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b02.k01` | Nghiệm của bất phương trình là: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải 2x − 4 > 0 được: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải −3x + 6 ≤ 0 được: |
| 5 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch02.b02.k02` | Khi nhân hai vế với số âm, chiều bất phương trình: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Tập nghiệm x < −1 trên trục số là: |

#### Kiểm tra 15 phút — Đại số lớp 9
- Nộp: `2026-09-07` · Raw `6.00/10.00` · **6.0/10** · Đúng 2/3 câu
- Theo mức tư duy trong đề: Recognize 1/1; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Apply | 0.00/4.00 | `cd.toan.9.ch01.b01.k03` | Giá trị của biểu thức 2x + 3 khi x = 4 là: |
| 2 | OK | Apply | 3.00/3.00 | `cd.toan.9.ch01.b01.k03` | Nghiệm của phương trình 3x − 6 = 0 là: |
| 3 | OK | Recognize | 3.00/3.00 | `cd.toan.9.ch05.b01.k01` | Trong các số sau, số nào là số chính phương? |

#### Kiểm tra Tự luận Toán 12 — Biến ngẫu nhiên rời rạc & Xác suất
- Nộp: `2026-09-07` · Raw `6.50/10.00` · **6.5/10** · Đúng 5/5 câu
- Theo mức tư duy trong đề: Recognize 1/1; Understand 2/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.50/2.00 | `cd.toan.9.ch01.b01.k01` | Bài 1: Giả sử số ca cấp cứu ở một bệnh viện vào tối thứ Bảy là một biến ngẫu nhiên rời rạc $X$ có bả |
| 2 | OK | Understand | 1.50/2.00 | `cd.toan.9.ch01.b01.k02` | Bài 2: Số cuộc điện thoại gọi đến một trung tâm cứu hộ trong khoảng thời gian từ 12 giờ đến 13 giờ l |
| 3 | OK | Apply | 1.00/2.00 | `cd.toan.9.ch01.b01.k03` | Bài 3: Một túi gồm các tấm thẻ giống hệt nhau chỉ khác màu, trong đó có 10 tấm thẻ màu đỏ và 6 tấm t |
| 4 | OK | Understand | 1.50/2.00 | `cd.toan.9.ch02.b01.k01` | Bài 4: Hai xạ thủ An và Bình tập bắn một cách độc lập với nhau. Mỗi người thực hiện hai phát bắn một |
| 5 | OK | Apply | 1.00/2.00 | `cd.toan.9.ch02.b01.k02` | Bài 5: Trong một chiếc hộp có 10 quả cầu có kích thước và khối lượng giống nhau, trong đó có 4 quả g |

#### KT — Căn thức cơ bản
- Nộp: `2026-09-07` · Raw `6.00/6.00` · **10.0/10** · Đúng 6/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 2/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch05.b01.k01` | Căn bậc hai của số không âm là số: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch05.b01.k01` | √9 bằng: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b01.k01` | Căn bậc ba của −8 bằng: |
| 4 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b01.k02` | √16 gần đúng bằng: |
| 5 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b01.k02` | Máy tính cầm tay dùng để: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b01.k02` | √0,25 bằng: |

#### Ôn tập Chương 1–2
- Nộp: `2026-09-07` · Raw `7.00/8.00` · **8.8/10** · Đúng 7/8 câu
- Theo mức tư duy trong đề: Recognize 3/3; Understand 2/2; Apply 2/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b01.k03` | Nghiệm của x(x−5)=0: |
| 2 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Hệ {x+y=4; x−y=0} có nghiệm: |
| 3 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | ax+by=c biểu diễn: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và c < 0 thì ac ? bc: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải 5 − x ≥ 2: |
| 6 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b01.k02` | Phương trình chứa ẩn ở mẫu 2/(x+1)=1 cần: |
| 7 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b03.k03` | Bài toán tuổi thường dùng: |
| 8 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | a < b và b < c ⇒: |

#### KT — Phép tính căn bậc hai
- Nộp: `2026-09-07` · Raw `4.00/6.00` · **6.7/10** · Đúng 4/6 câu
- Theo mức tư duy trong đề: Recognize 0/1; Understand 2/2; Apply 2/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a²) với a ≥ 0 bằng: |
| 2 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a·b) (a,b ≥ 0) bằng: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a/b) (a ≥ 0, b > 0) bằng: |
| 4 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | Đưa thừa số ra ngoài: √18 = |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | Đưa thừa số vào trong: 2√3 = |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch05.b02.k01` | Rút gọn √50 = |

#### KT — Hệ thức lượng tam giác vuông
- Nộp: `2026-09-07` · Raw `4.00/6.00` · **6.7/10** · Đúng 4/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 1/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch06.b01.k01` | Trong tam giác vuông, sin góc nhọn A là: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch06.b01.k01` | cos A bằng: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch06.b01.k01` | tan A bằng: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch06.b01.k02` | sin 30° bằng: |
| 5 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch06.b01.k02` | cos 60° bằng: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch06.b01.k03` | Máy tính cầm tay dùng để: |

#### KT — Đường tròn cơ bản
- Nộp: `2026-09-08` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 2/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch07.b01.k01` | Tâm đối xứng của đường tròn là: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch07.b01.k01` | Trục đối xứng của đường tròn là: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch07.b01.k02` | So sánh đường kính d và dây AB không qua tâm: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn cắt nhau khi: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn tiếp xúc khi: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn không giao nhau khi: |

### Đức Anh
- Persona: `StrongCh3WeakCh1` — Giỏi căn (ch05), yếu Ch1
- Số đề đã chấm: **10** · TB /10: **7.33** · Min/Max: 5.0/10.0

| Mức tư duy (toàn bộ đề) | Đúng/Tổng | Tỷ lệ |
|---|---|---|
| Recognize | 14/20 | 70% |
| Understand | 15/20 | 75% |
| Apply | 16/22 | 73% |

#### KT 15' — Phương trình quy về bậc nhất
- Nộp: `2026-08-24` · Raw `4.00/6.00` · **6.7/10** · Đúng 4/6 câu
- Theo mức tư duy trong đề: Recognize 1/2; Understand 2/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b01.k01` | Dạng tổng quát của phương trình tích là: |
| 2 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch01.b01.k02` | Phương trình chứa ẩn ở mẫu cần điều kiện: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b01.k03` | Nghiệm của (x−2)(x+3)=0 là: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b01.k02` | Điều kiện xác định của 1/(x−1)=2 là: |
| 5 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b01.k03` | Giải (2x−4)(x+1)=0 được: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b01.k04` | Bài toán thực tế đưa về PT tích: chọn bước đúng: |

#### KT — Phương trình & hệ bậc nhất hai ẩn
- Nộp: `2026-08-31` · Raw `4.00/6.00` · **6.7/10** · Đúng 4/6 câu
- Theo mức tư duy trong đề: Recognize 1/2; Understand 1/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch01.b02.k01` | Phương trình bậc nhất hai ẩn có dạng: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b02.k02` | Một nghiệm của hệ hai PT bậc nhất hai ẩn là: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | Biểu diễn hình học nghiệm của ax+by=c là: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b02.k02` | Hệ {x+y=5; x−y=1} có nghiệm: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | Viết nghiệm tổng quát của x+2y=4: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | Điểm nào thuộc đường thẳng x−y=0? |

#### KT — Giải hệ bậc nhất hai ẩn
- Nộp: `2026-08-31` · Raw `3.00/6.00` · **5.0/10** · Đúng 3/6 câu
- Theo mức tư duy trong đề: Recognize 1/1; Understand 2/2; Apply 0/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Phương pháp thế dùng để: |
| 2 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Phương pháp cộng đại số dựa trên: |
| 3 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b03.k01` | Giải {x+y=7; x−y=1} bằng thế được: |
| 4 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b03.k01` | Giải {2x+y=5; x−y=1} bằng cộng đại số: |
| 5 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b03.k02` | Máy tính cầm tay hỗ trợ tìm nghiệm hệ khi: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b03.k03` | Bài toán thực tế (tuổi/tiền) thường đưa về: |

#### KT — Bất đẳng thức
- Nộp: `2026-09-02` · Raw `4.00/6.00` · **6.7/10** · Đúng 4/6 câu
- Theo mức tư duy trong đề: Recognize 2/3; Understand 1/2; Apply 1/1

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch02.b01.k01` | Trên tập số thực, thứ tự thỏa: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Bất đẳng thức là quan hệ: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và b < c thì: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b thì a+c ? b+c: |
| 5 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và c > 0 thì: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b01.k01` | Với a=2, b=5: bất đẳng thức đúng là: |

#### KT — Bất phương trình bậc nhất một ẩn
- Nộp: `2026-09-05` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 1/2; Understand 2/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b02.k01` | Bất phương trình bậc nhất một ẩn có dạng: |
| 2 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch02.b02.k01` | Nghiệm của bất phương trình là: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải 2x − 4 > 0 được: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải −3x + 6 ≤ 0 được: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Khi nhân hai vế với số âm, chiều bất phương trình: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Tập nghiệm x < −1 trên trục số là: |

#### KT — Căn thức cơ bản
- Nộp: `2026-09-07` · Raw `6.00/6.00` · **10.0/10** · Đúng 6/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 2/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch05.b01.k01` | Căn bậc hai của số không âm là số: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch05.b01.k01` | √9 bằng: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b01.k01` | Căn bậc ba của −8 bằng: |
| 4 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b01.k02` | √16 gần đúng bằng: |
| 5 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b01.k02` | Máy tính cầm tay dùng để: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b01.k02` | √0,25 bằng: |

#### Ôn tập Chương 1–2
- Nộp: `2026-09-07` · Raw `4.00/8.00` · **5.0/10** · Đúng 4/8 câu
- Theo mức tư duy trong đề: Recognize 1/3; Understand 1/2; Apply 2/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b01.k03` | Nghiệm của x(x−5)=0: |
| 2 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b03.k01` | Hệ {x+y=4; x−y=0} có nghiệm: |
| 3 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | ax+by=c biểu diễn: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và c < 0 thì ac ? bc: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải 5 − x ≥ 2: |
| 6 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch01.b01.k02` | Phương trình chứa ẩn ở mẫu 2/(x+1)=1 cần: |
| 7 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b03.k03` | Bài toán tuổi thường dùng: |
| 8 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch02.b01.k02` | a < b và b < c ⇒: |

#### KT — Phép tính căn bậc hai
- Nộp: `2026-09-07` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 1/1; Understand 2/2; Apply 2/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a²) với a ≥ 0 bằng: |
| 2 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a·b) (a,b ≥ 0) bằng: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a/b) (a ≥ 0, b > 0) bằng: |
| 4 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch05.b02.k01` | Đưa thừa số ra ngoài: √18 = |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | Đưa thừa số vào trong: 2√3 = |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | Rút gọn √50 = |

#### KT — Hệ thức lượng tam giác vuông
- Nộp: `2026-09-07` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 1/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch06.b01.k01` | Trong tam giác vuông, sin góc nhọn A là: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch06.b01.k01` | cos A bằng: |
| 3 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch06.b01.k01` | tan A bằng: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch06.b01.k02` | sin 30° bằng: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch06.b01.k02` | cos 60° bằng: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch06.b01.k03` | Máy tính cầm tay dùng để: |

#### KT — Đường tròn cơ bản
- Nộp: `2026-09-08` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 1/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch07.b01.k01` | Tâm đối xứng của đường tròn là: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch07.b01.k01` | Trục đối xứng của đường tròn là: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch07.b01.k02` | So sánh đường kính d và dây AB không qua tâm: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn cắt nhau khi: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn tiếp xúc khi: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn không giao nhau khi: |

### Hoàng Phúc
- Persona: `AverageWeakChapters` — Trung bình, lệch chương (yếu Ch1/Ch2)
- Số đề đã chấm: **10** · TB /10: **5.3** · Min/Max: 1.7/8.3

| Mức tư duy (toàn bộ đề) | Đúng/Tổng | Tỷ lệ |
|---|---|---|
| Recognize | 14/20 | 70% |
| Understand | 6/20 | 30% |
| Apply | 13/22 | 59% |

#### KT 15' — Phương trình quy về bậc nhất
- Nộp: `2026-08-24` · Raw `4.00/6.00` · **6.7/10** · Đúng 4/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 0/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b01.k01` | Dạng tổng quát của phương trình tích là: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b01.k02` | Phương trình chứa ẩn ở mẫu cần điều kiện: |
| 3 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b01.k03` | Nghiệm của (x−2)(x+3)=0 là: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b01.k02` | Điều kiện xác định của 1/(x−1)=2 là: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b01.k03` | Giải (2x−4)(x+1)=0 được: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b01.k04` | Bài toán thực tế đưa về PT tích: chọn bước đúng: |

#### KT — Phương trình & hệ bậc nhất hai ẩn
- Nộp: `2026-08-31` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 2/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b02.k01` | Phương trình bậc nhất hai ẩn có dạng: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b02.k02` | Một nghiệm của hệ hai PT bậc nhất hai ẩn là: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | Biểu diễn hình học nghiệm của ax+by=c là: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b02.k02` | Hệ {x+y=5; x−y=1} có nghiệm: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | Viết nghiệm tổng quát của x+2y=4: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b02.k03` | Điểm nào thuộc đường thẳng x−y=0? |

#### KT — Giải hệ bậc nhất hai ẩn
- Nộp: `2026-08-31` · Raw `4.00/6.00` · **6.7/10** · Đúng 4/6 câu
- Theo mức tư duy trong đề: Recognize 1/1; Understand 0/2; Apply 3/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Phương pháp thế dùng để: |
| 2 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b03.k01` | Phương pháp cộng đại số dựa trên: |
| 3 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Giải {x+y=7; x−y=1} bằng thế được: |
| 4 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Giải {2x+y=5; x−y=1} bằng cộng đại số: |
| 5 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b03.k02` | Máy tính cầm tay hỗ trợ tìm nghiệm hệ khi: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k03` | Bài toán thực tế (tuổi/tiền) thường đưa về: |

#### KT — Bất đẳng thức
- Nộp: `2026-09-02` · Raw `1.00/6.00` · **1.7/10** · Đúng 1/6 câu
- Theo mức tư duy trong đề: Recognize 1/3; Understand 0/2; Apply 0/1

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch02.b01.k01` | Trên tập số thực, thứ tự thỏa: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Bất đẳng thức là quan hệ: |
| 3 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và b < c thì: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b thì a+c ? b+c: |
| 5 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và c > 0 thì: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch02.b01.k01` | Với a=2, b=5: bất đẳng thức đúng là: |

#### KT — Bất phương trình bậc nhất một ẩn
- Nộp: `2026-09-05` · Raw `2.00/6.00` · **3.3/10** · Đúng 2/6 câu
- Theo mức tư duy trong đề: Recognize 1/2; Understand 0/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b02.k01` | Bất phương trình bậc nhất một ẩn có dạng: |
| 2 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch02.b02.k01` | Nghiệm của bất phương trình là: |
| 3 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải 2x − 4 > 0 được: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải −3x + 6 ≤ 0 được: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Khi nhân hai vế với số âm, chiều bất phương trình: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch02.b02.k02` | Tập nghiệm x < −1 trên trục số là: |

#### KT — Căn thức cơ bản
- Nộp: `2026-09-07` · Raw `3.00/6.00` · **5.0/10** · Đúng 3/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 0/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch05.b01.k01` | Căn bậc hai của số không âm là số: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch05.b01.k01` | √9 bằng: |
| 3 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch05.b01.k01` | Căn bậc ba của −8 bằng: |
| 4 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch05.b01.k02` | √16 gần đúng bằng: |
| 5 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch05.b01.k02` | Máy tính cầm tay dùng để: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b01.k02` | √0,25 bằng: |

#### Ôn tập Chương 1–2
- Nộp: `2026-09-07` · Raw `5.00/8.00` · **6.3/10** · Đúng 5/8 câu
- Theo mức tư duy trong đề: Recognize 2/3; Understand 1/2; Apply 2/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b01.k03` | Nghiệm của x(x−5)=0: |
| 2 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Hệ {x+y=4; x−y=0} có nghiệm: |
| 3 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | ax+by=c biểu diễn: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và c < 0 thì ac ? bc: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải 5 − x ≥ 2: |
| 6 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b01.k02` | Phương trình chứa ẩn ở mẫu 2/(x+1)=1 cần: |
| 7 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b03.k03` | Bài toán tuổi thường dùng: |
| 8 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch02.b01.k02` | a < b và b < c ⇒: |

#### KT — Phép tính căn bậc hai
- Nộp: `2026-09-07` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 1/1; Understand 2/2; Apply 2/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a²) với a ≥ 0 bằng: |
| 2 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a·b) (a,b ≥ 0) bằng: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a/b) (a ≥ 0, b > 0) bằng: |
| 4 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | Đưa thừa số ra ngoài: √18 = |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | Đưa thừa số vào trong: 2√3 = |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch05.b02.k01` | Rút gọn √50 = |

#### KT — Hệ thức lượng tam giác vuông
- Nộp: `2026-09-07` · Raw `1.00/6.00` · **1.7/10** · Đúng 1/6 câu
- Theo mức tư duy trong đề: Recognize 0/2; Understand 1/2; Apply 0/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch06.b01.k01` | Trong tam giác vuông, sin góc nhọn A là: |
| 2 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch06.b01.k01` | cos A bằng: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch06.b01.k01` | tan A bằng: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch06.b01.k02` | sin 30° bằng: |
| 5 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch06.b01.k02` | cos 60° bằng: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch06.b01.k03` | Máy tính cầm tay dùng để: |

#### KT — Đường tròn cơ bản
- Nộp: `2026-09-08` · Raw `3.00/6.00` · **5.0/10** · Đúng 3/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 0/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch07.b01.k01` | Tâm đối xứng của đường tròn là: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch07.b01.k01` | Trục đối xứng của đường tròn là: |
| 3 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch07.b01.k02` | So sánh đường kính d và dây AB không qua tâm: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn cắt nhau khi: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn tiếp xúc khi: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn không giao nhau khi: |

### Mai Chi
- Persona: `PartialOnly` — Chỉ làm ~2 đề đầu
- Số đề đã chấm: **2** · TB /10: **8.3** · Min/Max: 8.3/8.3

| Mức tư duy (toàn bộ đề) | Đúng/Tổng | Tỷ lệ |
|---|---|---|
| Recognize | 3/4 | 75% |
| Understand | 4/4 | 100% |
| Apply | 3/4 | 75% |

#### KT 15' — Phương trình quy về bậc nhất
- Nộp: `2026-08-24` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 1/2; Understand 2/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b01.k01` | Dạng tổng quát của phương trình tích là: |
| 2 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch01.b01.k02` | Phương trình chứa ẩn ở mẫu cần điều kiện: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b01.k03` | Nghiệm của (x−2)(x+3)=0 là: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b01.k02` | Điều kiện xác định của 1/(x−1)=2 là: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b01.k03` | Giải (2x−4)(x+1)=0 được: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b01.k04` | Bài toán thực tế đưa về PT tích: chọn bước đúng: |

#### KT — Phương trình & hệ bậc nhất hai ẩn
- Nộp: `2026-08-31` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 2/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b02.k01` | Phương trình bậc nhất hai ẩn có dạng: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b02.k02` | Một nghiệm của hệ hai PT bậc nhất hai ẩn là: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | Biểu diễn hình học nghiệm của ax+by=c là: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b02.k02` | Hệ {x+y=5; x−y=1} có nghiệm: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | Viết nghiệm tổng quát của x+2y=4: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b02.k03` | Điểm nào thuộc đường thẳng x−y=0? |

### Minh Anh
- Persona: `Excellent` — Xuất sắc / lên dần
- Số đề đã chấm: **12** · TB /10: **9.59** · Min/Max: 8.3/10.0

| Mức tư duy (toàn bộ đề) | Đúng/Tổng | Tỷ lệ |
|---|---|---|
| Recognize | 21/22 | 95% |
| Understand | 21/22 | 95% |
| Apply | 26/26 | 100% |

#### KT 15' — Phương trình quy về bậc nhất
- Nộp: `2026-08-24` · Raw `6.00/6.00` · **10.0/10** · Đúng 6/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 2/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b01.k01` | Dạng tổng quát của phương trình tích là: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b01.k02` | Phương trình chứa ẩn ở mẫu cần điều kiện: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b01.k03` | Nghiệm của (x−2)(x+3)=0 là: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b01.k02` | Điều kiện xác định của 1/(x−1)=2 là: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b01.k03` | Giải (2x−4)(x+1)=0 được: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b01.k04` | Bài toán thực tế đưa về PT tích: chọn bước đúng: |

#### KT — Phương trình & hệ bậc nhất hai ẩn
- Nộp: `2026-08-31` · Raw `6.00/6.00` · **10.0/10** · Đúng 6/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 2/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b02.k01` | Phương trình bậc nhất hai ẩn có dạng: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b02.k02` | Một nghiệm của hệ hai PT bậc nhất hai ẩn là: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | Biểu diễn hình học nghiệm của ax+by=c là: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b02.k02` | Hệ {x+y=5; x−y=1} có nghiệm: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | Viết nghiệm tổng quát của x+2y=4: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | Điểm nào thuộc đường thẳng x−y=0? |

#### KT — Giải hệ bậc nhất hai ẩn
- Nộp: `2026-08-31` · Raw `6.00/6.00` · **10.0/10** · Đúng 6/6 câu
- Theo mức tư duy trong đề: Recognize 1/1; Understand 2/2; Apply 3/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Phương pháp thế dùng để: |
| 2 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Phương pháp cộng đại số dựa trên: |
| 3 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Giải {x+y=7; x−y=1} bằng thế được: |
| 4 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Giải {2x+y=5; x−y=1} bằng cộng đại số: |
| 5 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b03.k02` | Máy tính cầm tay hỗ trợ tìm nghiệm hệ khi: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k03` | Bài toán thực tế (tuổi/tiền) thường đưa về: |

#### KT — Bất đẳng thức
- Nộp: `2026-09-02` · Raw `6.00/6.00` · **10.0/10** · Đúng 6/6 câu
- Theo mức tư duy trong đề: Recognize 3/3; Understand 2/2; Apply 1/1

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k01` | Trên tập số thực, thứ tự thỏa: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Bất đẳng thức là quan hệ: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và b < c thì: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b thì a+c ? b+c: |
| 5 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và c > 0 thì: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b01.k01` | Với a=2, b=5: bất đẳng thức đúng là: |

#### KT — Bất phương trình bậc nhất một ẩn
- Nộp: `2026-09-05` · Raw `6.00/6.00` · **10.0/10** · Đúng 6/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 2/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b02.k01` | Bất phương trình bậc nhất một ẩn có dạng: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b02.k01` | Nghiệm của bất phương trình là: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải 2x − 4 > 0 được: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải −3x + 6 ≤ 0 được: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Khi nhân hai vế với số âm, chiều bất phương trình: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Tập nghiệm x < −1 trên trục số là: |

#### Kiểm tra 15 phút — Đại số lớp 9
- Nộp: `2026-09-07` · Raw `10.00/10.00` · **10.0/10** · Đúng 3/3 câu
- Theo mức tư duy trong đề: Recognize 1/1; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Apply | 4.00/4.00 | `cd.toan.9.ch01.b01.k03` | Giá trị của biểu thức 2x + 3 khi x = 4 là: |
| 2 | OK | Apply | 3.00/3.00 | `cd.toan.9.ch01.b01.k03` | Nghiệm của phương trình 3x − 6 = 0 là: |
| 3 | OK | Recognize | 3.00/3.00 | `cd.toan.9.ch05.b01.k01` | Trong các số sau, số nào là số chính phương? |

#### Kiểm tra Tự luận Toán 12 — Biến ngẫu nhiên rời rạc & Xác suất
- Nộp: `2026-09-07` · Raw `8.50/10.00` · **8.5/10** · Đúng 5/5 câu
- Theo mức tư duy trong đề: Recognize 1/1; Understand 2/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 2.00/2.00 | `cd.toan.9.ch01.b01.k01` | Bài 1: Giả sử số ca cấp cứu ở một bệnh viện vào tối thứ Bảy là một biến ngẫu nhiên rời rạc $X$ có bả |
| 2 | OK | Understand | 2.00/2.00 | `cd.toan.9.ch01.b01.k02` | Bài 2: Số cuộc điện thoại gọi đến một trung tâm cứu hộ trong khoảng thời gian từ 12 giờ đến 13 giờ l |
| 3 | OK | Apply | 1.50/2.00 | `cd.toan.9.ch01.b01.k03` | Bài 3: Một túi gồm các tấm thẻ giống hệt nhau chỉ khác màu, trong đó có 10 tấm thẻ màu đỏ và 6 tấm t |
| 4 | OK | Understand | 1.50/2.00 | `cd.toan.9.ch02.b01.k01` | Bài 4: Hai xạ thủ An và Bình tập bắn một cách độc lập với nhau. Mỗi người thực hiện hai phát bắn một |
| 5 | OK | Apply | 1.50/2.00 | `cd.toan.9.ch02.b01.k02` | Bài 5: Trong một chiếc hộp có 10 quả cầu có kích thước và khối lượng giống nhau, trong đó có 4 quả g |

#### KT — Căn thức cơ bản
- Nộp: `2026-09-07` · Raw `6.00/6.00` · **10.0/10** · Đúng 6/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 2/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch05.b01.k01` | Căn bậc hai của số không âm là số: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch05.b01.k01` | √9 bằng: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b01.k01` | Căn bậc ba của −8 bằng: |
| 4 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b01.k02` | √16 gần đúng bằng: |
| 5 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b01.k02` | Máy tính cầm tay dùng để: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b01.k02` | √0,25 bằng: |

#### Ôn tập Chương 1–2
- Nộp: `2026-09-07` · Raw `8.00/8.00` · **10.0/10** · Đúng 8/8 câu
- Theo mức tư duy trong đề: Recognize 3/3; Understand 2/2; Apply 3/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b01.k03` | Nghiệm của x(x−5)=0: |
| 2 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Hệ {x+y=4; x−y=0} có nghiệm: |
| 3 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | ax+by=c biểu diễn: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và c < 0 thì ac ? bc: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải 5 − x ≥ 2: |
| 6 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b01.k02` | Phương trình chứa ẩn ở mẫu 2/(x+1)=1 cần: |
| 7 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b03.k03` | Bài toán tuổi thường dùng: |
| 8 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | a < b và b < c ⇒: |

#### KT — Phép tính căn bậc hai
- Nộp: `2026-09-07` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 1/1; Understand 1/2; Apply 3/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a²) với a ≥ 0 bằng: |
| 2 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a·b) (a,b ≥ 0) bằng: |
| 3 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a/b) (a ≥ 0, b > 0) bằng: |
| 4 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | Đưa thừa số ra ngoài: √18 = |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | Đưa thừa số vào trong: 2√3 = |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | Rút gọn √50 = |

#### KT — Hệ thức lượng tam giác vuông
- Nộp: `2026-09-07` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 1/2; Understand 2/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch06.b01.k01` | Trong tam giác vuông, sin góc nhọn A là: |
| 2 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch06.b01.k01` | cos A bằng: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch06.b01.k01` | tan A bằng: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch06.b01.k02` | sin 30° bằng: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch06.b01.k02` | cos 60° bằng: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch06.b01.k03` | Máy tính cầm tay dùng để: |

#### KT — Đường tròn cơ bản
- Nộp: `2026-09-08` · Raw `6.00/6.00` · **10.0/10** · Đúng 6/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 2/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch07.b01.k01` | Tâm đối xứng của đường tròn là: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch07.b01.k01` | Trục đối xứng của đường tròn là: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch07.b01.k02` | So sánh đường kính d và dây AB không qua tâm: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn cắt nhau khi: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn tiếp xúc khi: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn không giao nhau khi: |

### Ngọc Lan
- Persona: `Weak` — Kém / LowAcademic
- Số đề đã chấm: **10** · TB /10: **1.97** · Min/Max: 0.0/5.0

| Mức tư duy (toàn bộ đề) | Đúng/Tổng | Tỷ lệ |
|---|---|---|
| Recognize | 6/20 | 30% |
| Understand | 2/20 | 10% |
| Apply | 4/22 | 18% |

#### KT 15' — Phương trình quy về bậc nhất
- Nộp: `2026-08-24` · Raw `2.00/6.00` · **3.3/10** · Đúng 2/6 câu
- Theo mức tư duy trong đề: Recognize 1/2; Understand 0/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b01.k01` | Dạng tổng quát của phương trình tích là: |
| 2 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch01.b01.k02` | Phương trình chứa ẩn ở mẫu cần điều kiện: |
| 3 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b01.k03` | Nghiệm của (x−2)(x+3)=0 là: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b01.k02` | Điều kiện xác định của 1/(x−1)=2 là: |
| 5 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b01.k03` | Giải (2x−4)(x+1)=0 được: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b01.k04` | Bài toán thực tế đưa về PT tích: chọn bước đúng: |

#### KT — Phương trình & hệ bậc nhất hai ẩn
- Nộp: `2026-08-31` · Raw `1.00/6.00` · **1.7/10** · Đúng 1/6 câu
- Theo mức tư duy trong đề: Recognize 0/2; Understand 0/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch01.b02.k01` | Phương trình bậc nhất hai ẩn có dạng: |
| 2 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch01.b02.k02` | Một nghiệm của hệ hai PT bậc nhất hai ẩn là: |
| 3 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b02.k03` | Biểu diễn hình học nghiệm của ax+by=c là: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b02.k02` | Hệ {x+y=5; x−y=1} có nghiệm: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | Viết nghiệm tổng quát của x+2y=4: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b02.k03` | Điểm nào thuộc đường thẳng x−y=0? |

#### KT — Giải hệ bậc nhất hai ẩn
- Nộp: `2026-08-31` · Raw `1.00/6.00` · **1.7/10** · Đúng 1/6 câu
- Theo mức tư duy trong đề: Recognize 0/1; Understand 1/2; Apply 0/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch01.b03.k01` | Phương pháp thế dùng để: |
| 2 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Phương pháp cộng đại số dựa trên: |
| 3 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b03.k01` | Giải {x+y=7; x−y=1} bằng thế được: |
| 4 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b03.k01` | Giải {2x+y=5; x−y=1} bằng cộng đại số: |
| 5 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b03.k02` | Máy tính cầm tay hỗ trợ tìm nghiệm hệ khi: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b03.k03` | Bài toán thực tế (tuổi/tiền) thường đưa về: |

#### KT — Bất đẳng thức
- Nộp: `2026-09-02` · Raw `3.00/6.00` · **5.0/10** · Đúng 3/6 câu
- Theo mức tư duy trong đề: Recognize 3/3; Understand 0/2; Apply 0/1

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k01` | Trên tập số thực, thứ tự thỏa: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Bất đẳng thức là quan hệ: |
| 3 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và b < c thì: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b thì a+c ? b+c: |
| 5 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và c > 0 thì: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch02.b01.k01` | Với a=2, b=5: bất đẳng thức đúng là: |

#### KT — Bất phương trình bậc nhất một ẩn
- Nộp: `2026-09-05` · Raw `0.00/6.00` · **0.0/10** · Đúng 0/6 câu
- Theo mức tư duy trong đề: Recognize 0/2; Understand 0/2; Apply 0/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch02.b02.k01` | Bất phương trình bậc nhất một ẩn có dạng: |
| 2 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch02.b02.k01` | Nghiệm của bất phương trình là: |
| 3 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải 2x − 4 > 0 được: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải −3x + 6 ≤ 0 được: |
| 5 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch02.b02.k02` | Khi nhân hai vế với số âm, chiều bất phương trình: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch02.b02.k02` | Tập nghiệm x < −1 trên trục số là: |

#### KT — Căn thức cơ bản
- Nộp: `2026-09-07` · Raw `0.00/6.00` · **0.0/10** · Đúng 0/6 câu
- Theo mức tư duy trong đề: Recognize 0/2; Understand 0/2; Apply 0/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch05.b01.k01` | Căn bậc hai của số không âm là số: |
| 2 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch05.b01.k01` | √9 bằng: |
| 3 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch05.b01.k01` | Căn bậc ba của −8 bằng: |
| 4 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch05.b01.k02` | √16 gần đúng bằng: |
| 5 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch05.b01.k02` | Máy tính cầm tay dùng để: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch05.b01.k02` | √0,25 bằng: |

#### Ôn tập Chương 1–2
- Nộp: `2026-09-07` · Raw `1.00/8.00` · **1.3/10** · Đúng 1/8 câu
- Theo mức tư duy trong đề: Recognize 0/3; Understand 0/2; Apply 1/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b01.k03` | Nghiệm của x(x−5)=0: |
| 2 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b03.k01` | Hệ {x+y=4; x−y=0} có nghiệm: |
| 3 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch01.b02.k03` | ax+by=c biểu diễn: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và c < 0 thì ac ? bc: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải 5 − x ≥ 2: |
| 6 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch01.b01.k02` | Phương trình chứa ẩn ở mẫu 2/(x+1)=1 cần: |
| 7 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b03.k03` | Bài toán tuổi thường dùng: |
| 8 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch02.b01.k02` | a < b và b < c ⇒: |

#### KT — Phép tính căn bậc hai
- Nộp: `2026-09-07` · Raw `1.00/6.00` · **1.7/10** · Đúng 1/6 câu
- Theo mức tư duy trong đề: Recognize 0/1; Understand 0/2; Apply 1/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a²) với a ≥ 0 bằng: |
| 2 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a·b) (a,b ≥ 0) bằng: |
| 3 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a/b) (a ≥ 0, b > 0) bằng: |
| 4 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch05.b02.k01` | Đưa thừa số ra ngoài: √18 = |
| 5 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch05.b02.k01` | Đưa thừa số vào trong: 2√3 = |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | Rút gọn √50 = |

#### KT — Hệ thức lượng tam giác vuông
- Nộp: `2026-09-07` · Raw `1.00/6.00` · **1.7/10** · Đúng 1/6 câu
- Theo mức tư duy trong đề: Recognize 1/2; Understand 0/2; Apply 0/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch06.b01.k01` | Trong tam giác vuông, sin góc nhọn A là: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch06.b01.k01` | cos A bằng: |
| 3 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch06.b01.k01` | tan A bằng: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch06.b01.k02` | sin 30° bằng: |
| 5 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch06.b01.k02` | cos 60° bằng: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch06.b01.k03` | Máy tính cầm tay dùng để: |

#### KT — Đường tròn cơ bản
- Nộp: `2026-09-08` · Raw `2.00/6.00` · **3.3/10** · Đúng 2/6 câu
- Theo mức tư duy trong đề: Recognize 1/2; Understand 1/2; Apply 0/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch07.b01.k01` | Tâm đối xứng của đường tròn là: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch07.b01.k01` | Trục đối xứng của đường tròn là: |
| 3 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch07.b01.k02` | So sánh đường kính d và dây AB không qua tâm: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn cắt nhau khi: |
| 5 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn tiếp xúc khi: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn không giao nhau khi: |

### Phương Linh
- Persona: `StableFair` — Khá ổn định
- Số đề đã chấm: **10** · TB /10: **7.58** · Min/Max: 5.0/10.0

| Mức tư duy (toàn bộ đề) | Đúng/Tổng | Tỷ lệ |
|---|---|---|
| Recognize | 14/20 | 70% |
| Understand | 14/20 | 70% |
| Apply | 19/22 | 86% |

#### KT 15' — Phương trình quy về bậc nhất
- Nộp: `2026-08-24` · Raw `4.00/6.00` · **6.7/10** · Đúng 4/6 câu
- Theo mức tư duy trong đề: Recognize 1/2; Understand 1/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b01.k01` | Dạng tổng quát của phương trình tích là: |
| 2 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch01.b01.k02` | Phương trình chứa ẩn ở mẫu cần điều kiện: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b01.k03` | Nghiệm của (x−2)(x+3)=0 là: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b01.k02` | Điều kiện xác định của 1/(x−1)=2 là: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b01.k03` | Giải (2x−4)(x+1)=0 được: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b01.k04` | Bài toán thực tế đưa về PT tích: chọn bước đúng: |

#### KT — Phương trình & hệ bậc nhất hai ẩn
- Nộp: `2026-08-31` · Raw `3.00/6.00` · **5.0/10** · Đúng 3/6 câu
- Theo mức tư duy trong đề: Recognize 1/2; Understand 1/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b02.k01` | Phương trình bậc nhất hai ẩn có dạng: |
| 2 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch01.b02.k02` | Một nghiệm của hệ hai PT bậc nhất hai ẩn là: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | Biểu diễn hình học nghiệm của ax+by=c là: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b02.k02` | Hệ {x+y=5; x−y=1} có nghiệm: |
| 5 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b02.k03` | Viết nghiệm tổng quát của x+2y=4: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | Điểm nào thuộc đường thẳng x−y=0? |

#### KT — Giải hệ bậc nhất hai ẩn
- Nộp: `2026-08-31` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 0/1; Understand 2/2; Apply 3/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch01.b03.k01` | Phương pháp thế dùng để: |
| 2 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Phương pháp cộng đại số dựa trên: |
| 3 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Giải {x+y=7; x−y=1} bằng thế được: |
| 4 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Giải {2x+y=5; x−y=1} bằng cộng đại số: |
| 5 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b03.k02` | Máy tính cầm tay hỗ trợ tìm nghiệm hệ khi: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k03` | Bài toán thực tế (tuổi/tiền) thường đưa về: |

#### KT — Bất đẳng thức
- Nộp: `2026-09-02` · Raw `6.00/6.00` · **10.0/10** · Đúng 6/6 câu
- Theo mức tư duy trong đề: Recognize 3/3; Understand 2/2; Apply 1/1

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k01` | Trên tập số thực, thứ tự thỏa: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Bất đẳng thức là quan hệ: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và b < c thì: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b thì a+c ? b+c: |
| 5 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và c > 0 thì: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b01.k01` | Với a=2, b=5: bất đẳng thức đúng là: |

#### KT — Bất phương trình bậc nhất một ẩn
- Nộp: `2026-09-05` · Raw `4.00/6.00` · **6.7/10** · Đúng 4/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 1/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b02.k01` | Bất phương trình bậc nhất một ẩn có dạng: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b02.k01` | Nghiệm của bất phương trình là: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải 2x − 4 > 0 được: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải −3x + 6 ≤ 0 được: |
| 5 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch02.b02.k02` | Khi nhân hai vế với số âm, chiều bất phương trình: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Tập nghiệm x < −1 trên trục số là: |

#### KT — Căn thức cơ bản
- Nộp: `2026-09-07` · Raw `6.00/6.00` · **10.0/10** · Đúng 6/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 2/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch05.b01.k01` | Căn bậc hai của số không âm là số: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch05.b01.k01` | √9 bằng: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b01.k01` | Căn bậc ba của −8 bằng: |
| 4 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b01.k02` | √16 gần đúng bằng: |
| 5 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b01.k02` | Máy tính cầm tay dùng để: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b01.k02` | √0,25 bằng: |

#### Ôn tập Chương 1–2
- Nộp: `2026-09-07` · Raw `6.00/8.00` · **7.5/10** · Đúng 6/8 câu
- Theo mức tư duy trong đề: Recognize 2/3; Understand 1/2; Apply 3/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b01.k03` | Nghiệm của x(x−5)=0: |
| 2 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Hệ {x+y=4; x−y=0} có nghiệm: |
| 3 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | ax+by=c biểu diễn: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và c < 0 thì ac ? bc: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải 5 − x ≥ 2: |
| 6 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b01.k02` | Phương trình chứa ẩn ở mẫu 2/(x+1)=1 cần: |
| 7 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b03.k03` | Bài toán tuổi thường dùng: |
| 8 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch02.b01.k02` | a < b và b < c ⇒: |

#### KT — Phép tính căn bậc hai
- Nộp: `2026-09-07` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 1/1; Understand 1/2; Apply 3/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a²) với a ≥ 0 bằng: |
| 2 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a·b) (a,b ≥ 0) bằng: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a/b) (a ≥ 0, b > 0) bằng: |
| 4 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | Đưa thừa số ra ngoài: √18 = |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | Đưa thừa số vào trong: 2√3 = |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | Rút gọn √50 = |

#### KT — Hệ thức lượng tam giác vuông
- Nộp: `2026-09-07` · Raw `3.00/6.00` · **5.0/10** · Đúng 3/6 câu
- Theo mức tư duy trong đề: Recognize 1/2; Understand 1/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch06.b01.k01` | Trong tam giác vuông, sin góc nhọn A là: |
| 2 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch06.b01.k01` | cos A bằng: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch06.b01.k01` | tan A bằng: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch06.b01.k02` | sin 30° bằng: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch06.b01.k02` | cos 60° bằng: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch06.b01.k03` | Máy tính cầm tay dùng để: |

#### KT — Đường tròn cơ bản
- Nộp: `2026-09-08` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 1/2; Understand 2/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch07.b01.k01` | Tâm đối xứng của đường tròn là: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch07.b01.k01` | Trục đối xứng của đường tròn là: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch07.b01.k02` | So sánh đường kính d và dây AB không qua tâm: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn cắt nhau khi: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn tiếp xúc khi: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn không giao nhau khi: |

### Quang Huy
- Persona: `FairAbsent` — Khá + vắng nhiều
- Số đề đã chấm: **10** · TB /10: **6.38** · Min/Max: 3.3/10.0

| Mức tư duy (toàn bộ đề) | Đúng/Tổng | Tỷ lệ |
|---|---|---|
| Recognize | 11/20 | 55% |
| Understand | 15/20 | 75% |
| Apply | 14/22 | 64% |

#### KT 15' — Phương trình quy về bậc nhất
- Nộp: `2026-08-24` · Raw `4.00/6.00` · **6.7/10** · Đúng 4/6 câu
- Theo mức tư duy trong đề: Recognize 1/2; Understand 2/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b01.k01` | Dạng tổng quát của phương trình tích là: |
| 2 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch01.b01.k02` | Phương trình chứa ẩn ở mẫu cần điều kiện: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b01.k03` | Nghiệm của (x−2)(x+3)=0 là: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b01.k02` | Điều kiện xác định của 1/(x−1)=2 là: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b01.k03` | Giải (2x−4)(x+1)=0 được: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b01.k04` | Bài toán thực tế đưa về PT tích: chọn bước đúng: |

#### KT — Phương trình & hệ bậc nhất hai ẩn
- Nộp: `2026-08-31` · Raw `3.00/6.00` · **5.0/10** · Đúng 3/6 câu
- Theo mức tư duy trong đề: Recognize 0/2; Understand 1/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch01.b02.k01` | Phương trình bậc nhất hai ẩn có dạng: |
| 2 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch01.b02.k02` | Một nghiệm của hệ hai PT bậc nhất hai ẩn là: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | Biểu diễn hình học nghiệm của ax+by=c là: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b02.k02` | Hệ {x+y=5; x−y=1} có nghiệm: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | Viết nghiệm tổng quát của x+2y=4: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | Điểm nào thuộc đường thẳng x−y=0? |

#### KT — Giải hệ bậc nhất hai ẩn
- Nộp: `2026-08-31` · Raw `2.00/6.00` · **3.3/10** · Đúng 2/6 câu
- Theo mức tư duy trong đề: Recognize 0/1; Understand 0/2; Apply 2/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch01.b03.k01` | Phương pháp thế dùng để: |
| 2 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b03.k01` | Phương pháp cộng đại số dựa trên: |
| 3 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Giải {x+y=7; x−y=1} bằng thế được: |
| 4 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Giải {2x+y=5; x−y=1} bằng cộng đại số: |
| 5 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b03.k02` | Máy tính cầm tay hỗ trợ tìm nghiệm hệ khi: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b03.k03` | Bài toán thực tế (tuổi/tiền) thường đưa về: |

#### KT — Bất đẳng thức
- Nộp: `2026-09-02` · Raw `6.00/6.00` · **10.0/10** · Đúng 6/6 câu
- Theo mức tư duy trong đề: Recognize 3/3; Understand 2/2; Apply 1/1

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k01` | Trên tập số thực, thứ tự thỏa: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Bất đẳng thức là quan hệ: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và b < c thì: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b thì a+c ? b+c: |
| 5 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và c > 0 thì: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b01.k01` | Với a=2, b=5: bất đẳng thức đúng là: |

#### KT — Bất phương trình bậc nhất một ẩn
- Nộp: `2026-09-05` · Raw `3.00/6.00` · **5.0/10** · Đúng 3/6 câu
- Theo mức tư duy trong đề: Recognize 1/2; Understand 1/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b02.k01` | Bất phương trình bậc nhất một ẩn có dạng: |
| 2 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch02.b02.k01` | Nghiệm của bất phương trình là: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải 2x − 4 > 0 được: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải −3x + 6 ≤ 0 được: |
| 5 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch02.b02.k02` | Khi nhân hai vế với số âm, chiều bất phương trình: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Tập nghiệm x < −1 trên trục số là: |

#### KT — Căn thức cơ bản
- Nộp: `2026-09-07` · Raw `4.00/6.00` · **6.7/10** · Đúng 4/6 câu
- Theo mức tư duy trong đề: Recognize 0/2; Understand 2/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch05.b01.k01` | Căn bậc hai của số không âm là số: |
| 2 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch05.b01.k01` | √9 bằng: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b01.k01` | Căn bậc ba của −8 bằng: |
| 4 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b01.k02` | √16 gần đúng bằng: |
| 5 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b01.k02` | Máy tính cầm tay dùng để: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b01.k02` | √0,25 bằng: |

#### Ôn tập Chương 1–2
- Nộp: `2026-09-07` · Raw `7.00/8.00` · **8.8/10** · Đúng 7/8 câu
- Theo mức tư duy trong đề: Recognize 3/3; Understand 2/2; Apply 2/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b01.k03` | Nghiệm của x(x−5)=0: |
| 2 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Hệ {x+y=4; x−y=0} có nghiệm: |
| 3 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | ax+by=c biểu diễn: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và c < 0 thì ac ? bc: |
| 5 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải 5 − x ≥ 2: |
| 6 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b01.k02` | Phương trình chứa ẩn ở mẫu 2/(x+1)=1 cần: |
| 7 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b03.k03` | Bài toán tuổi thường dùng: |
| 8 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | a < b và b < c ⇒: |

#### KT — Phép tính căn bậc hai
- Nộp: `2026-09-07` · Raw `4.00/6.00` · **6.7/10** · Đúng 4/6 câu
- Theo mức tư duy trong đề: Recognize 1/1; Understand 2/2; Apply 1/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a²) với a ≥ 0 bằng: |
| 2 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a·b) (a,b ≥ 0) bằng: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a/b) (a ≥ 0, b > 0) bằng: |
| 4 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch05.b02.k01` | Đưa thừa số ra ngoài: √18 = |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | Đưa thừa số vào trong: 2√3 = |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch05.b02.k01` | Rút gọn √50 = |

#### KT — Hệ thức lượng tam giác vuông
- Nộp: `2026-09-07` · Raw `2.00/6.00` · **3.3/10** · Đúng 2/6 câu
- Theo mức tư duy trong đề: Recognize 0/2; Understand 1/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch06.b01.k01` | Trong tam giác vuông, sin góc nhọn A là: |
| 2 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch06.b01.k01` | cos A bằng: |
| 3 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch06.b01.k01` | tan A bằng: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch06.b01.k02` | sin 30° bằng: |
| 5 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch06.b01.k02` | cos 60° bằng: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch06.b01.k03` | Máy tính cầm tay dùng để: |

#### KT — Đường tròn cơ bản
- Nộp: `2026-09-08` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 2/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch07.b01.k01` | Tâm đối xứng của đường tròn là: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch07.b01.k01` | Trục đối xứng của đường tròn là: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch07.b01.k02` | So sánh đường kính d và dây AB không qua tâm: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn cắt nhau khi: |
| 5 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn tiếp xúc khi: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn không giao nhau khi: |

### Thảo Vy
- Persona: `Improving` — Khá, tiến bộ theo thời gian
- Số đề đã chấm: **12** · TB /10: **7.55** · Min/Max: 5.0/10.0

| Mức tư duy (toàn bộ đề) | Đúng/Tổng | Tỷ lệ |
|---|---|---|
| Recognize | 17/22 | 77% |
| Understand | 15/22 | 68% |
| Apply | 23/26 | 88% |

#### KT 15' — Phương trình quy về bậc nhất
- Nộp: `2026-08-24` · Raw `3.00/6.00` · **5.0/10** · Đúng 3/6 câu
- Theo mức tư duy trong đề: Recognize 1/2; Understand 1/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch01.b01.k01` | Dạng tổng quát của phương trình tích là: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b01.k02` | Phương trình chứa ẩn ở mẫu cần điều kiện: |
| 3 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b01.k03` | Nghiệm của (x−2)(x+3)=0 là: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b01.k02` | Điều kiện xác định của 1/(x−1)=2 là: |
| 5 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch01.b01.k03` | Giải (2x−4)(x+1)=0 được: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b01.k04` | Bài toán thực tế đưa về PT tích: chọn bước đúng: |

#### KT — Phương trình & hệ bậc nhất hai ẩn
- Nộp: `2026-08-31` · Raw `4.00/6.00` · **6.7/10** · Đúng 4/6 câu
- Theo mức tư duy trong đề: Recognize 1/2; Understand 1/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch01.b02.k01` | Phương trình bậc nhất hai ẩn có dạng: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b02.k02` | Một nghiệm của hệ hai PT bậc nhất hai ẩn là: |
| 3 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch01.b02.k03` | Biểu diễn hình học nghiệm của ax+by=c là: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b02.k02` | Hệ {x+y=5; x−y=1} có nghiệm: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | Viết nghiệm tổng quát của x+2y=4: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | Điểm nào thuộc đường thẳng x−y=0? |

#### KT — Giải hệ bậc nhất hai ẩn
- Nộp: `2026-08-31` · Raw `6.00/6.00` · **10.0/10** · Đúng 6/6 câu
- Theo mức tư duy trong đề: Recognize 1/1; Understand 2/2; Apply 3/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Phương pháp thế dùng để: |
| 2 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Phương pháp cộng đại số dựa trên: |
| 3 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Giải {x+y=7; x−y=1} bằng thế được: |
| 4 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Giải {2x+y=5; x−y=1} bằng cộng đại số: |
| 5 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b03.k02` | Máy tính cầm tay hỗ trợ tìm nghiệm hệ khi: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k03` | Bài toán thực tế (tuổi/tiền) thường đưa về: |

#### KT — Bất đẳng thức
- Nộp: `2026-09-02` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 3/3; Understand 1/2; Apply 1/1

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k01` | Trên tập số thực, thứ tự thỏa: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Bất đẳng thức là quan hệ: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và b < c thì: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b thì a+c ? b+c: |
| 5 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và c > 0 thì: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b01.k01` | Với a=2, b=5: bất đẳng thức đúng là: |

#### KT — Bất phương trình bậc nhất một ẩn
- Nộp: `2026-09-05` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 1/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b02.k01` | Bất phương trình bậc nhất một ẩn có dạng: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b02.k01` | Nghiệm của bất phương trình là: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải 2x − 4 > 0 được: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải −3x + 6 ≤ 0 được: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Khi nhân hai vế với số âm, chiều bất phương trình: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Tập nghiệm x < −1 trên trục số là: |

#### Kiểm tra 15 phút — Đại số lớp 9
- Nộp: `2026-09-07` · Raw `7.00/10.00` · **7.0/10** · Đúng 2/3 câu
- Theo mức tư duy trong đề: Recognize 0/1; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Apply | 4.00/4.00 | `cd.toan.9.ch01.b01.k03` | Giá trị của biểu thức 2x + 3 khi x = 4 là: |
| 2 | OK | Apply | 3.00/3.00 | `cd.toan.9.ch01.b01.k03` | Nghiệm của phương trình 3x − 6 = 0 là: |
| 3 | SAI | Recognize | 0.00/3.00 | `cd.toan.9.ch05.b01.k01` | Trong các số sau, số nào là số chính phương? |

#### Kiểm tra Tự luận Toán 12 — Biến ngẫu nhiên rời rạc & Xác suất
- Nộp: `2026-09-07` · Raw `7.00/10.00` · **7.0/10** · Đúng 5/5 câu
- Theo mức tư duy trong đề: Recognize 1/1; Understand 2/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.50/2.00 | `cd.toan.9.ch01.b01.k01` | Bài 1: Giả sử số ca cấp cứu ở một bệnh viện vào tối thứ Bảy là một biến ngẫu nhiên rời rạc $X$ có bả |
| 2 | OK | Understand | 1.50/2.00 | `cd.toan.9.ch01.b01.k02` | Bài 2: Số cuộc điện thoại gọi đến một trung tâm cứu hộ trong khoảng thời gian từ 12 giờ đến 13 giờ l |
| 3 | OK | Apply | 1.50/2.00 | `cd.toan.9.ch01.b01.k03` | Bài 3: Một túi gồm các tấm thẻ giống hệt nhau chỉ khác màu, trong đó có 10 tấm thẻ màu đỏ và 6 tấm t |
| 4 | OK | Understand | 1.00/2.00 | `cd.toan.9.ch02.b01.k01` | Bài 4: Hai xạ thủ An và Bình tập bắn một cách độc lập với nhau. Mỗi người thực hiện hai phát bắn một |
| 5 | OK | Apply | 1.50/2.00 | `cd.toan.9.ch02.b01.k02` | Bài 5: Trong một chiếc hộp có 10 quả cầu có kích thước và khối lượng giống nhau, trong đó có 4 quả g |

#### KT — Căn thức cơ bản
- Nộp: `2026-09-07` · Raw `3.00/6.00` · **5.0/10** · Đúng 3/6 câu
- Theo mức tư duy trong đề: Recognize 1/2; Understand 1/2; Apply 1/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch05.b01.k01` | Căn bậc hai của số không âm là số: |
| 2 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch05.b01.k01` | √9 bằng: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b01.k01` | Căn bậc ba của −8 bằng: |
| 4 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b01.k02` | √16 gần đúng bằng: |
| 5 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch05.b01.k02` | Máy tính cầm tay dùng để: |
| 6 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch05.b01.k02` | √0,25 bằng: |

#### Ôn tập Chương 1–2
- Nộp: `2026-09-07` · Raw `8.00/8.00` · **10.0/10** · Đúng 8/8 câu
- Theo mức tư duy trong đề: Recognize 3/3; Understand 2/2; Apply 3/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b01.k03` | Nghiệm của x(x−5)=0: |
| 2 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch01.b03.k01` | Hệ {x+y=4; x−y=0} có nghiệm: |
| 3 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b02.k03` | ax+by=c biểu diễn: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | Nếu a < b và c < 0 thì ac ? bc: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch02.b02.k02` | Giải 5 − x ≥ 2: |
| 6 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch01.b01.k02` | Phương trình chứa ẩn ở mẫu 2/(x+1)=1 cần: |
| 7 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch01.b03.k03` | Bài toán tuổi thường dùng: |
| 8 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch02.b01.k02` | a < b và b < c ⇒: |

#### KT — Phép tính căn bậc hai
- Nộp: `2026-09-07` · Raw `4.00/6.00` · **6.7/10** · Đúng 4/6 câu
- Theo mức tư duy trong đề: Recognize 1/1; Understand 1/2; Apply 2/3

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a²) với a ≥ 0 bằng: |
| 2 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a·b) (a,b ≥ 0) bằng: |
| 3 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch05.b02.k01` | √(a/b) (a ≥ 0, b > 0) bằng: |
| 4 | SAI | Apply | 0.00/1.00 | `cd.toan.9.ch05.b02.k01` | Đưa thừa số ra ngoài: √18 = |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | Đưa thừa số vào trong: 2√3 = |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch05.b02.k01` | Rút gọn √50 = |

#### KT — Hệ thức lượng tam giác vuông
- Nộp: `2026-09-07` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 1/2; Understand 2/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch06.b01.k01` | Trong tam giác vuông, sin góc nhọn A là: |
| 2 | SAI | Recognize | 0.00/1.00 | `cd.toan.9.ch06.b01.k01` | cos A bằng: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch06.b01.k01` | tan A bằng: |
| 4 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch06.b01.k02` | sin 30° bằng: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch06.b01.k02` | cos 60° bằng: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch06.b01.k03` | Máy tính cầm tay dùng để: |

#### KT — Đường tròn cơ bản
- Nộp: `2026-09-08` · Raw `5.00/6.00` · **8.3/10** · Đúng 5/6 câu
- Theo mức tư duy trong đề: Recognize 2/2; Understand 1/2; Apply 2/2

| # | KQ | Cognitive | Điểm | Knowledge | Câu |
|---|---|---|---|---|---|
| 1 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch07.b01.k01` | Tâm đối xứng của đường tròn là: |
| 2 | OK | Recognize | 1.00/1.00 | `cd.toan.9.ch07.b01.k01` | Trục đối xứng của đường tròn là: |
| 3 | OK | Understand | 1.00/1.00 | `cd.toan.9.ch07.b01.k02` | So sánh đường kính d và dây AB không qua tâm: |
| 4 | SAI | Understand | 0.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn cắt nhau khi: |
| 5 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn tiếp xúc khi: |
| 6 | OK | Apply | 1.00/1.00 | `cd.toan.9.ch07.b01.k03` | Hai đường tròn không giao nhau khi: |

### Gia Hân
- Persona: `None` — Không attempt
- **Không có attempt đã chấm**.

## 4. Bảng tổng hợp điểm /10 theo đề (sau GPT revised — không gồm E7 Toán 12)

| Học sinh | E1 | E2 | E3 | E4 | E5 | E6 | E8 | E9 | E10 | E11 | E12 | TB | #đề |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Minh Anh | 10.0 | 8.3 | 10.0 | 10.0 | 10.0 | 10.0 | 10.0 | 10.0 | 8.3 | 8.3 | 8.3 | 9.4 | 11 |
| Bảo Khang | 10.0 | 8.3 | 6.7 | 8.3 | 8.3 | 6.0 | 10.0 | 8.8 | 6.7 | 6.7 | 8.3 | 8.0 | 11 |
| Thảo Vy | 5.0 | 6.7 | 10.0 | 8.3 | 8.3 | 7.0 | 5.0 | 10.0 | 6.7 | 8.3 | 8.3 | 7.6 | 11 |
| Hoàng Phúc | 6.7 | 8.3 | 6.7 | 1.7 | 3.3 | — | 5.0 | 6.2 | 8.3 | 1.7 | 5.0 | 5.3 | 10 |
| Ngọc Lan | 5.0 | 3.3 | 3.3 | 5.0 | 1.7 | — | 1.7 | 1.2 | 1.7 | 1.7 | 5.0 | 3.0 | 10 |
| Quang Huy | 6.7 | 5.0 | 3.3 | 10.0 | 5.0 | — | 6.7 | 8.8 | 6.7 | 3.3 | 8.3 | 6.4 | 10 |
| Mai Chi | 8.3 | 8.3 | — | — | — | — | — | — | — | — | — | 8.3 | 2 |
| Đức Anh | 6.7 | 6.7 | 5.0 | 6.7 | 8.3 | — | 10.0 | 5.0 | 8.3 | 8.3 | 8.3 | 7.3 | 10 |
| Phương Linh | 6.7 | 5.0 | 8.3 | 10.0 | 6.7 | — | 10.0 | 7.5 | 8.3 | 5.0 | 8.3 | 7.6 | 10 |
| Gia Hân | — | — | — | — | — | — | — | — | — | — | — | — | 0 |

### Chú thích cột E
- **E1**: KT 15' — Phương trình quy về bậc nhất
- **E2**: KT — Phương trình & hệ bậc nhất hai ẩn
- **E3**: KT — Giải hệ bậc nhất hai ẩn
- **E4**: KT — Bất đẳng thức
- **E5**: KT — Bất phương trình bậc nhất một ẩn
- **E6**: Kiểm tra 15 phút — Đại số lớp 9
- **E7** *(đã loại khỏi analytics Toán 9)*: Kiểm tra Tự luận Toán 12 — Biến ngẫu nhiên rời rạc & Xác suất
- **E8**: KT — Căn thức cơ bản
- **E9**: Ôn tập Chương 1–2
- **E10**: KT — Phép tính căn bậc hai
- **E11**: KT — Hệ thức lượng tam giác vuông
- **E12**: KT — Đường tròn cơ bản

## 5. Checklist chỉnh seed (cho agent)

1. Khớp persona kỳ vọng với tỷ lệ Recognize / Understand / Apply và điểm theo `ch01`…`ch07`.
2. Mai Chi: chỉ vài đề đầu; Gia Hân: 0 đề.
3. Bảo Khang: Apply thấp hơn Recognize; yếu hơn ở Ch2.
4. Đức Anh: ch05 cao, ch01 thấp.
5. Tránh chuỗi full 10 không tự nhiên; phân bố điểm lớp nên có phân tán.
6. CSV gốc: `docs/seed-assessment-detail-raw.csv`. CSV revised (đã áp seed): `docs/seed-assessment-detail-revised.csv`.
7. Essay Toán 12: giữ đề demo AI grading nhưng **không** `TagConfirmed` vào ch01/ch02 Toán 9.
