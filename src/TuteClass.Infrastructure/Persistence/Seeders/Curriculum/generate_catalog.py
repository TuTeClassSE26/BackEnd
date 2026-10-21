"""Generate curriculum slice JSON files for the three GDPT 2018 textbook series.

Yêu cầu cần đạt follows the 2018 subject curricula. The same outcomes are written
for each series that publishes the subject at that grade, because the outcomes
belong to the ministry program. Series-specific files stay separate so a later
table-of-contents edit does not change another book.
"""

from __future__ import annotations

import json
from pathlib import Path

ROOT = Path(__file__).resolve().parent / "data"

SERIES = ("kntt", "cd", "ctst")

SUBJECT_NAMES = {
    "toan": "Toán",
    "ngu-van": "Ngữ văn",
    "tieng-anh": "Tiếng Anh",
    "tin-hoc": "Tin học",
    "vat-ly": "Vật lí",
    "hoa-hoc": "Hóa học",
    "sinh-hoc": "Sinh học",
    "lich-su": "Lịch sử",
    "dia-ly": "Địa lý",
}

# subject -> grades that have a published book
OFFERINGS = {
    "toan": range(1, 13),
    "ngu-van": range(1, 13),
    "tieng-anh": range(3, 13),
    "tin-hoc": range(3, 13),
    "vat-ly": range(6, 13),
    "hoa-hoc": range(6, 13),
    "sinh-hoc": range(6, 13),
    "lich-su": range(4, 13),
    "dia-ly": range(4, 13),
}


def program_label(subject: str, grade: int) -> str:
    if subject == "ngu-van" and grade <= 5:
        return "Tiếng Việt"
    if subject in {"vat-ly", "hoa-hoc", "sinh-hoc"} and grade <= 9:
        return "Khoa học tự nhiên"
    if subject in {"lich-su", "dia-ly"} and grade <= 9:
        return "Lịch sử và Địa lý"
    return SUBJECT_NAMES[subject]


def C(name: str, *lessons: tuple) -> dict:
    return {"name": name, "lessons": list(lessons)}


def L(name: str, *knowledge: tuple[str, str]) -> tuple:
    return (name, list(knowledge))


def chapters_from(raw: list) -> list[dict]:
    result = []
    for chapter in raw:
        lessons = []
        for lesson_name, knowledge in chapter["lessons"]:
            lessons.append({
                "name": lesson_name,
                "knowledge": [{"name": name, "requirement": requirement} for name, requirement in knowledge],
            })
        result.append({"name": chapter["name"], "lessons": lessons})
    return result


def catalog() -> dict[str, dict[int, list]]:
    data: dict[str, dict[int, list]] = {subject: {} for subject in OFFERINGS}
    data["toan"] = toan()
    data["ngu-van"] = ngu_van()
    data["tieng-anh"] = tieng_anh()
    data["tin-hoc"] = tin_hoc()
    data["vat-ly"] = vat_ly()
    data["hoa-hoc"] = hoa_hoc()
    data["sinh-hoc"] = sinh_hoc()
    data["lich-su"] = lich_su()
    data["dia-ly"] = dia_ly()
    return data


def toan() -> dict[int, list]:
    return {
        1: [
            C("Các số đến 10",
              L("Đếm, đọc, viết các số đến 10", ("Số 0 đến 10", "Đếm, đọc, viết được các số trong phạm vi 10.")),
              L("So sánh các số đến 10", ("So sánh số", "So sánh được hai số trong phạm vi 10."))),
            C("Phép cộng, phép trừ trong phạm vi 10",
              L("Phép cộng trong phạm vi 10", ("Phép cộng", "Thực hiện được phép cộng hai số trong phạm vi 10.")),
              L("Phép trừ trong phạm vi 10", ("Phép trừ", "Thực hiện được phép trừ hai số trong phạm vi 10."))),
            C("Các số đến 100",
              L("Đọc, viết số có hai chữ số", ("Số có hai chữ số", "Đọc, viết được các số đến 100.")),
              L("Phép cộng, trừ không nhớ trong phạm vi 100", ("Cộng trừ không nhớ", "Cộng, trừ không nhớ các số trong phạm vi 100."))),
        ],
        2: [
            C("Phép cộng, phép trừ có nhớ trong phạm vi 100",
              L("Phép cộng có nhớ", ("Cộng có nhớ", "Thực hiện được phép cộng có nhớ trong phạm vi 100.")),
              L("Phép trừ có nhớ", ("Trừ có nhớ", "Thực hiện được phép trừ có nhớ trong phạm vi 100."))),
            C("Phép nhân, phép chia",
              L("Bảng nhân", ("Bảng nhân 2, 3, 4, 5", "Thuộc bảng nhân 2, 3, 4, 5 và vận dụng tính nhẩm.")),
              L("Bảng chia", ("Bảng chia", "Thuộc bảng chia tương ứng và giải bài toán chia đều."))),
            C("Các số đến 1000",
              L("Đọc, viết số đến 1000", ("Số có ba chữ số", "Đọc, viết, so sánh được các số đến 1000.")),
              L("Cộng, trừ các số có ba chữ số", ("Cộng trừ trong phạm vi 1000", "Cộng, trừ các số có ba chữ số không quá nhớ."))),
        ],
        3: [
            C("Phép nhân, phép chia trong phạm vi 1000",
              L("Nhân số có hai, ba chữ số", ("Nhân với số có một chữ số", "Nhân được số có đến ba chữ số với số có một chữ số.")),
              L("Chia số có đến ba chữ số", ("Chia hết và chia có dư", "Chia được số có đến ba chữ số cho số có một chữ số."))),
            C("Các số đến 10 000 và 100 000",
              L("Đọc, viết, so sánh số", ("Hàng và lớp", "Đọc, viết, so sánh được các số đến 100 000.")),
              L("Các phép tính với số có nhiều chữ số", ("Cộng trừ nhân chia", "Thực hiện được bốn phép tính với số có đến năm chữ số."))),
            C("Hình học và đo lường",
              L("Chu vi, diện tích", ("Hình chữ nhật và hình vuông", "Tính được chu vi, diện tích hình chữ nhật và hình vuông.")),
              L("Đơn vị đo", ("Độ dài, khối lượng, thời gian", "Đổi và tính toán với đơn vị đo độ dài, khối lượng, thời gian thông dụng."))),
        ],
        4: [
            C("Số tự nhiên và bốn phép tính",
              L("Số có nhiều chữ số", ("Đọc viết số lớn", "Đọc, viết, so sánh số tự nhiên có nhiều chữ số.")),
              L("Nhân, chia số có nhiều chữ số", ("Nhân chia", "Nhân, chia số có nhiều chữ số với số có không quá hai chữ số."))),
            C("Phân số",
              L("Khái niệm phân số", ("Phân số", "Nhận biết tử số, mẫu số và so sánh được một số phân số đơn giản.")),
              L("Phép tính với phân số", ("Cộng trừ phân số", "Cộng, trừ được hai phân số cùng mẫu số."))),
            C("Hình học",
              L("Góc và đường thẳng", ("Góc vuông, góc nhọn, góc tù", "Nhận biết và vẽ được góc vuông, góc nhọn, góc tù.")),
              L("Hình bình hành, hình thoi", ("Chu vi và diện tích", "Nhận biết hình bình hành, hình thoi và tính chu vi."))),
        ],
        5: [
            C("Số thập phân",
              L("Đọc, viết số thập phân", ("Số thập phân", "Đọc, viết, so sánh được số thập phân.")),
              L("Các phép tính với số thập phân", ("Cộng trừ nhân chia số thập phân", "Thực hiện được bốn phép tính với số thập phân."))),
            C("Phân số và tỉ số phần trăm",
              L("Hỗn số và phân số", ("Rút gọn và quy đồng", "Rút gọn, quy đồng mẫu và so sánh được phân số.")),
              L("Tỉ số phần trăm", ("Phần trăm", "Tính được tỉ số phần trăm của một số và giải bài toán phần trăm đơn."))),
            C("Hình học",
              L("Hình tam giác, hình thang", ("Diện tích", "Tính được diện tích hình tam giác và hình thang.")),
              L("Hình tròn", ("Chu vi và diện tích hình tròn", "Tính được chu vi, diện tích hình tròn khi biết bán kính."))),
        ],
        6: [
            C("Số tự nhiên",
              L("Tập hợp số tự nhiên", ("Tính chất phép tính", "Nêu được tập hợp số tự nhiên và các tính chất cơ bản của phép cộng, nhân.")),
              L("Ước và bội", ("Ước chung lớn nhất, bội chung nhỏ nhất", "Tìm được ƯCLN, BCNN của hai số tự nhiên và vận dụng vào bài toán chia hết."))),
            C("Số nguyên",
              L("Số nguyên âm", ("Thứ tự trên trục số", "Biểu diễn và so sánh được số nguyên trên trục số.")),
              L("Phép tính với số nguyên", ("Cộng trừ nhân chia số nguyên", "Thực hiện được các phép tính với số nguyên."))),
            C("Hình học phẳng",
              L("Góc và đường thẳng vuông góc", ("Số đo góc", "Đo, vẽ góc và nhận biết hai đường thẳng vuông góc, song song.")),
              L("Tam giác", ("Tổng ba góc", "Vận dụng tổng ba góc của tam giác bằng 180 độ."))),
        ],
        7: [
            C("Số hữu tỉ",
              L("Tập hợp số hữu tỉ", ("Biểu diễn số hữu tỉ", "Nhận biết số hữu tỉ và biểu diễn được trên trục số.")),
              L("Các phép tính với số hữu tỉ", ("Tính toán số hữu tỉ", "Cộng, trừ, nhân, chia được số hữu tỉ."))),
            C("Biểu thức đại số",
              L("Đơn thức và đa thức", ("Thu gọn biểu thức", "Thu gọn được đơn thức, đa thức và tính giá trị biểu thức.")),
              L("Hằng đẳng thức đáng nhớ", ("Hằng đẳng thức", "Vận dụng các hằng đẳng thức đáng nhớ để biến đổi biểu thức."))),
            C("Hình học",
              L("Quan hệ song song", ("Đường thẳng song song", "Vẽ và chứng minh được hai đường thẳng song song trong các trường hợp cơ bản.")),
              L("Tam giác bằng nhau", ("Trường hợp bằng nhau", "Nhận biết trường hợp bằng nhau của tam giác và vận dụng chứng minh."))),
        ],
        8: [
            C("Đa thức và hằng đẳng thức",
              L("Nhân, chia đa thức", ("Phân tích đa thức", "Phân tích đa thức thành nhân tử bằng phương pháp đặt nhân tử chung và hằng đẳng thức.")),
              L("Phân thức đại số", ("Rút gọn phân thức", "Rút gọn và thực hiện được phép tính với phân thức đại số đơn giản."))),
            C("Phương trình và bất phương trình",
              L("Phương trình bậc nhất một ẩn", ("Nghiệm phương trình", "Giải được phương trình bậc nhất một ẩn và trình bày nghiệm.")),
              L("Bất phương trình bậc nhất", ("Biểu diễn nghiệm", "Giải và biểu diễn được tập nghiệm của bất phương trình bậc nhất."))),
            C("Hình học",
              L("Định lí Thalès", ("Tỉ số đoạn thẳng", "Phát biểu và vận dụng được định lí Thalès trong tam giác.")),
              L("Tam giác đồng dạng", ("Trường hợp đồng dạng", "Nhận biết hai tam giác đồng dạng và tính độ dài đoạn thẳng tương ứng."))),
        ],
        9: [
            C("Căn bậc hai và hàm số bậc nhất",
              L("Căn bậc hai số học", ("Điều kiện xác định", "Tính được căn bậc hai số học và nêu điều kiện của biểu thức chứa căn.")),
              L("Hàm số bậc nhất", ("Đồ thị hàm số bậc nhất", "Xác định được hàm số đồng biến, nghịch biến và vẽ đồ thị đường thẳng."))),
            C("Hệ phương trình và phương trình bậc hai",
              L("Hệ phương trình bậc nhất hai ẩn", ("Phương pháp thế và cộng", "Giải được hệ hai phương trình bậc nhất hai ẩn.")),
              L("Phương trình bậc hai", ("Công thức nghiệm", "Giải phương trình bậc hai bằng công thức nghiệm và biệt thức."))),
            C("Đường tròn và hình trụ",
              L("Góc nội tiếp", ("Số đo góc nội tiếp", "Vận dụng góc nội tiếp bằng nửa số đo cung bị chắn.")),
              L("Hình trụ, hình nón, hình cầu", ("Diện tích và thể tích", "Tính được diện tích xung quanh và thể tích hình trụ, hình nón, hình cầu."))),
        ],
        10: [
            C("Mệnh đề và tập hợp",
              L("Mệnh đề", ("Mệnh đề phủ định", "Xác định được tính đúng sai của mệnh đề và phát biểu mệnh đề phủ định.")),
              L("Tập hợp", ("Phép toán tập hợp", "Biểu diễn và thực hiện được giao, hợp, hiệu của hai tập hợp."))),
            C("Hàm số và phương trình, bất phương trình",
              L("Hàm số bậc hai", ("Đồ thị parabol", "Khảo sát được chiều biến thiên và vẽ đồ thị hàm số bậc hai.")),
              L("Bất phương trình bậc hai", ("Tập nghiệm", "Giải được bất phương trình bậc hai bằng dấu của tam thức."))),
            C("Hệ thức lượng và vectơ",
              L("Hệ thức lượng trong tam giác", ("Định lí côsin, sin", "Vận dụng định lí côsin và định lí sin để tính cạnh, góc.")),
              L("Vectơ trong mặt phẳng", ("Tọa độ vectơ", "Thực hiện được cộng, trừ vectơ và tính tích vô hướng bằng tọa độ."))),
            C("Thống kê",
              L("Số liệu và biểu đồ", ("Bảng tần số", "Lập được bảng tần số và chọn biểu đồ phù hợp với mẫu số liệu.")),
              L("Các số đặc trưng", ("Số trung bình và trung vị", "Tính được số trung bình, trung vị, mốt của mẫu số liệu không ghép nhóm."))),
        ],
        11: [
            C("Hàm số lượng giác và phương trình lượng giác",
              L("Giá trị lượng giác", ("Đường tròn lượng giác", "Xác định được giá trị lượng giác của một cung trên đường tròn lượng giác.")),
              L("Phương trình lượng giác cơ bản", ("Nghiệm tổng quát", "Giải được các phương trình lượng giác cơ bản và viết nghiệm tổng quát."))),
            C("Dãy số và giới hạn",
              L("Cấp số cộng, cấp số nhân", ("Số hạng tổng quát", "Xác định được số hạng tổng quát và tính tổng n số hạng đầu.")),
              L("Giới hạn của dãy số và hàm số", ("Giới hạn hữu hạn", "Tính được giới hạn hữu hạn của dãy số và hàm số trong các dạng cơ bản."))),
            C("Hàm số mũ, logarit",
              L("Lũy thừa và logarit", ("Công thức logarit", "Vận dụng các công thức logarit để biến đổi biểu thức.")),
              L("Phương trình mũ và logarit", ("Đưa về cùng cơ số", "Giải được phương trình mũ, logarit cơ bản."))),
            C("Quan hệ trong không gian",
              L("Đường thẳng song song và vuông góc", ("Quan hệ song song", "Chứng minh được một số quan hệ song song trong không gian.")),
              L("Góc và khoảng cách", ("Đường thẳng vuông góc mặt phẳng", "Nhận biết đường thẳng vuông góc với mặt phẳng và tính khoảng cách đơn giản."))),
        ],
        12: [
            C("Ứng dụng đạo hàm để khảo sát và vẽ đồ thị hàm số",
              L("Tính đơn điệu của hàm số", ("Dấu của đạo hàm", "Nhận biết hàm số đồng biến, nghịch biến trên một khoảng dựa vào dấu của đạo hàm.")),
              L("Cực trị và giá trị lớn nhất, nhỏ nhất", ("Cực trị", "Tìm được cực trị của hàm số và giá trị lớn nhất, nhỏ nhất trên một đoạn.")),
              L("Khảo sát và vẽ đồ thị", ("Sơ đồ khảo sát", "Lập được bảng biến thiên và vẽ đồ thị các hàm số đã học."))),
            C("Vectơ và hệ trục tọa độ trong không gian",
              L("Vectơ trong không gian", ("Cộng trừ vectơ", "Thực hiện được các phép toán vectơ trong không gian và biểu diễn được vectơ.")),
              L("Hệ trục tọa độ", ("Tọa độ điểm và vectơ", "Xác định tọa độ điểm, vectơ và tính được độ dài vectơ, tích vô hướng trong hệ trục Oxyz."))),
            C("Các số đặc trưng đo mức độ phân tán của mẫu số liệu ghép nhóm",
              L("Phương sai và độ lệch chuẩn", ("Độ lệch chuẩn", "Tính được phương sai và độ lệch chuẩn của mẫu số liệu ghép nhóm.")),
              L("Ý nghĩa số đặc trưng", ("So sánh độ phân tán", "Giải thích được ý nghĩa của độ lệch chuẩn khi so sánh hai mẫu số liệu."))),
            C("Nguyên hàm và tích phân",
              L("Nguyên hàm", ("Bảng nguyên hàm", "Tìm được nguyên hàm của các hàm số cơ bản bằng bảng nguyên hàm và quy tắc tuyến tính.")),
              L("Tích phân", ("Công thức Newton-Leibniz", "Tính được tích phân xác định bằng nguyên hàm và công thức Newton-Leibniz."))),
            C("Phương pháp tọa độ trong không gian",
              L("Phương trình mặt phẳng", ("Vectơ pháp tuyến", "Viết được phương trình mặt phẳng khi biết điểm đi qua và vectơ pháp tuyến.")),
              L("Phương trình đường thẳng", ("Đường thẳng trong không gian", "Viết được phương trình tham số của đường thẳng và xét vị trí tương đối cơ bản."))),
        ],
    }


def ngu_van() -> dict[int, list]:
    primary = {
        1: [
            C("Học vần và tập đọc",
              L("Đọc thành tiếng", ("Đọc đúng", "Đọc đúng âm, vần, tiếng và câu ngắn, rõ ràng.")),
              L("Viết chữ", ("Viết đúng cỡ chữ", "Viết đúng chữ ghi vần và câu ngắn theo mẫu."))),
            C("Kể chuyện và nói",
              L("Nghe kể chuyện", ("Kể lại ý chính", "Nghe và kể lại được ý chính của câu chuyện ngắn.")),
              L("Nói về bản thân", ("Giới thiệu ngắn", "Nói được vài câu giới thiệu về bản thân và đồ vật quen thuộc."))),
        ],
        2: [
            C("Đọc hiểu văn bản",
              L("Văn bản thơ và truyện", ("Nhân vật và sự việc", "Nêu được nhân vật, sự việc chính của văn bản đã học.")),
              L("Từ ngữ", ("Nghĩa của từ", "Giải nghĩa được từ ngữ quen thuộc trong bài đọc."))),
            C("Viết và nói",
              L("Viết đoạn văn ngắn", ("Câu kể", "Viết được đoạn văn ngắn 3 đến 5 câu kể một việc đã làm.")),
              L("Kể chuyện", ("Kể theo tranh", "Kể được câu chuyện theo tranh, có mở đầu và kết thúc."))),
        ],
        3: [
            C("Đọc hiểu",
              L("Văn bản truyện", ("Chi tiết tiêu biểu", "Chỉ ra được chi tiết tiêu biểu và bài học rút ra từ truyện.")),
              L("Văn bản thông tin", ("Ý chính", "Tìm được ý chính của văn bản thông tin ngắn."))),
            C("Viết",
              L("Đoạn văn tả", ("Tả đồ vật", "Viết được đoạn văn tả một đồ vật quen thuộc.")),
              L("Bài văn kể", ("Bố cục ba phần", "Viết bài văn kể một việc có mở bài, thân bài, kết bài đơn giản."))),
        ],
        4: [
            C("Đọc hiểu văn bản",
              L("Truyện và thơ", ("Nhân vật, người kể", "Phân biệt được nhân vật, người kể chuyện và nêu cảm xúc của nhân vật.")),
              L("Văn bản miêu tả", ("Đặc điểm nổi bật", "Nêu được đặc điểm nổi bật của đối tượng được miêu tả."))),
            C("Viết và nói nghe",
              L("Tả người, tả cảnh", ("Quan sát và chọn chi tiết", "Viết đoạn văn tả người hoặc cảnh dựa trên chi tiết quan sát được.")),
              L("Thảo luận", ("Ý kiến và lí do", "Nêu được ý kiến của mình kèm một lí do khi thảo luận."))),
        ],
        5: [
            C("Đọc hiểu",
              L("Truyện", ("Chủ đề", "Nêu được chủ đề của truyện và dẫn được chi tiết làm rõ chủ đề.")),
              L("Văn bản nghị luận đơn giản", ("Ý kiến", "Nhận biết được ý kiến của người viết trong văn bản ngắn."))),
            C("Viết",
              L("Văn kể chuyện", ("Nhân vật và tình huống", "Viết được bài văn kể chuyện có nhân vật, tình huống và kết thúc.")),
              L("Văn tả", ("Bố cục bài tả", "Viết bài văn tả cảnh hoặc tả người có bố cục rõ."))),
        ],
    }
    secondary = {
        6: [
            C("Truyện và ký",
              L("Truyện đồng thoại và truyện ngụ ngôn", ("Nhân vật và bài học", "Nêu được bài học từ nhân vật và tình huống trong truyện.")),
              L("Ký", ("Người kể và sự thật", "Phân biệt được yếu tố người thật, việc thật trong ký."))),
            C("Thơ và tiếng Việt",
              L("Thơ lục bát, thơ bốn chữ", ("Vần và nhịp", "Chỉ ra được vần, nhịp và cảm xúc chủ đạo của bài thơ.")),
              L("Từ vựng", ("Nghĩa tường minh", "Giải thích được nghĩa của từ ngữ then chốt trong văn bản."))),
        ],
        7: [
            C("Truyện và thơ trung đại, hiện đại",
              L("Truyện", ("Tình huống truyện", "Xác định được tình huống và ý nghĩa của tình huống.")),
              L("Thơ", ("Hình ảnh thơ", "Phân tích được một hình ảnh thơ góp phần thể hiện chủ đề."))),
            C("Văn bản nghị luận và viết",
              L("Nghị luận xã hội ngắn", ("Luận điểm", "Tìm được luận điểm và một lí lẽ trong văn bản nghị luận.")),
              L("Viết bài nghị luận", ("Bố cục nghị luận", "Viết được bài nghị luận ngắn có luận điểm, lí lẽ và dẫn chứng."))),
        ],
        8: [
            C("Văn bản truyện",
              L("Truyện ngắn", ("Nhân vật và xung đột", "Phân tích được diễn biến của nhân vật trong một xung đột.")),
              L("Truyện thơ", ("Lời nhân vật", "Chỉ ra được tác dụng của lời nhân vật trong truyện thơ."))),
            C("Nghị luận và tiếng Việt",
              L("Nghị luận văn học", ("Dẫn chứng", "Nêu được nhận xét về một chi tiết và đưa dẫn chứng từ văn bản.")),
              L("Liên kết câu", ("Phép liên kết", "Nhận biết được phép thế và phép nối trong đoạn văn."))),
        ],
        9: [
            C("Văn học hiện đại",
              L("Thơ", ("Giọng điệu", "Nêu được giọng điệu và cảm xúc chủ đạo của bài thơ.")),
              L("Truyện ngắn", ("Chủ đề", "Khái quát được chủ đề của truyện ngắn đã học."))),
            C("Nghị luận",
              L("Nghị luận xã hội", ("Lí lẽ và dẫn chứng", "Viết bài nghị luận xã hội khoảng 600 chữ có lí lẽ và dẫn chứng.")),
              L("Nghị luận văn học", ("Phân tích nhân vật", "Viết bài phân tích một nhân vật trong tác phẩm đã học."))),
        ],
    }
    upper = {
        10: [
            C("Ngữ liệu truyện và thơ",
              L("Truyện", ("Người kể chuyện", "Phân tích được vai trò của người kể chuyện ngôi thứ nhất hoặc ngôi thứ ba.")),
              L("Thơ", ("Biện pháp tu từ", "Chỉ ra và nêu tác dụng của một biện pháp tu từ trong bài thơ."))),
            C("Viết",
              L("Nghị luận xã hội", ("Đề tài đời sống", "Viết bài nghị luận về một hiện tượng đời sống có luận điểm rõ.")),
              L("Nghị luận văn học", ("Chi tiết nghệ thuật", "Phân tích được ý nghĩa của một chi tiết nghệ thuật."))),
        ],
        11: [
            C("Văn bản văn học",
              L("Thơ Việt Nam", ("Mạch cảm xúc", "Theo dõi được mạch cảm xúc và chỉ ra hình ảnh then chốt.")),
              L("Truyện ngắn và tùy bút", ("Cái tôi trữ tình", "Nêu được biểu hiện của cái tôi trữ tình hoặc nhân vật chính."))),
            C("Nghị luận",
              L("Nghị luận xã hội", ("Bàn về một tư tưởng đạo lí", "Viết bài nghị luận về một tư tưởng đạo lí, có phản đề ngắn.")),
              L("Nghị luận văn học", ("So sánh", "So sánh được hai chi tiết hoặc hai nhân vật để làm rõ chủ đề."))),
        ],
        12: [
            C("Đọc hiểu văn học",
              L("Thơ và kịch", ("Xung đột kịch", "Xác định được xung đột và thái độ của nhân vật trong đoạn kịch hoặc bài thơ.")),
              L("Truyện", ("Thông điệp", "Khái quát được thông điệp của tác phẩm dựa trên chi tiết tiêu biểu."))),
            C("Viết nghị luận",
              L("Nghị luận xã hội", ("Liên hệ thực tiễn", "Viết bài nghị luận xã hội có liên hệ thực tiễn và kết bài rút ra bài học.")),
              L("Nghị luận văn học", ("Phân tích tác phẩm", "Viết bài nghị luận về một tác phẩm hoặc đoạn trích, có luận điểm và dẫn chứng."))),
        ],
    }
    return {**primary, **secondary, **upper}


def tieng_anh() -> dict[int, list]:
    themes = {
        3: ("Me and my family", "Giới thiệu tên, tuổi và thành viên gia đình bằng câu ngắn."),
        4: ("My school and hobbies", "Nói và viết được câu đơn về trường lớp và sở thích."),
        5: ("My day and places", "Mô tả được hoạt động hằng ngày và địa điểm quen thuộc."),
        6: ("School life", "Dùng thì hiện tại đơn để nói về thói quen học tập."),
        7: ("Past experiences", "Kể được một trải nghiệm đã xảy ra bằng thì quá khứ đơn."),
        8: ("Future plans", "Nói và viết được kế hoạch tương lai bằng be going to hoặc will."),
        9: ("Community and environment", "Trình bày ý kiến đơn giản về cộng đồng và môi trường."),
        10: ("People and places", "Viết đoạn văn ngắn mô tả người, nơi chốn, có từ nối."),
        11: ("Culture and society", "Đọc hiểu bài khóa ngắn và nêu được ý chính, ý phụ."),
        12: ("Study and career", "Viết bài luận ngắn về học tập hoặc nghề nghiệp, có luận điểm và ví dụ."),
    }
    result = {}
    for grade, (theme, outcome) in themes.items():
        result[grade] = [
            C(f"Language focus: {theme}",
              L("Vocabulary and pronunciation", ("Từ vựng chủ đề", f"Sử dụng được vốn từ của chủ đề {theme} trong câu đúng ngữ pháp đã học.")),
              L("Grammar in context", ("Mẫu câu", outcome))),
            C("Skills",
              L("Reading and listening", ("Ý chính", "Xác định được ý chính của đoạn đọc hoặc đoạn nghe ngắn thuộc chủ đề.")),
              L("Speaking and writing", ("Sản sinh ngôn ngữ", outcome))),
        ]
    return result


def tin_hoc() -> dict[int, list]:
    bands = {
        3: ("Máy tính quanh em", "Nhận biết các bộ phận chính của máy tính và thao tác chuột, bàn phím an toàn."),
        4: ("Soạn thảo văn bản đơn giản", "Soạn và định dạng được một văn bản ngắn."),
        5: ("Trình bày thông tin", "Tạo được bài trình chiếu ngắn gồm vài trang có chữ và hình."),
        6: ("Máy tính và xã hội thông tin", "Nêu được vai trò của thông tin số và các thiết bị vào, ra."),
        7: ("Tổ chức lưu trữ và tìm kiếm", "Tạo thư mục, đặt tên tệp và tìm được tệp theo tên."),
        8: ("Xử lý văn bản và bảng tính", "Định dạng văn bản và dùng công thức cộng, trung bình trong bảng tính."),
        9: ("Lập trình trực quan", "Tạo được chương trình đơn giản có tuần tự, rẽ nhánh."),
        10: ("Máy tính và mạng", "Mô tả được chức năng của phần cứng, phần mềm và mô hình mạng cơ bản."),
        11: ("Thuật toán và lập trình", "Diễn đạt được thuật toán bằng liệt kê bước và viết chương trình có vòng lặp."),
        12: ("Đạo đức và an toàn thông tin", "Nêu được nguyên tắc bảo vệ dữ liệu cá nhân và bản quyền nội dung số."),
    }
    result = {}
    for grade, (title, outcome) in bands.items():
        result[grade] = [
            C(title,
              L("Khái niệm cốt lõi", (title, outcome)),
              L("Thực hành", ("Bài thực hành", f"Thực hiện được nhiệm vụ thực hành tương ứng: {outcome}"))),
            C("Hướng ứng dụng",
              L("Dự án nhỏ", ("Sản phẩm số", "Hoàn thành một sản phẩm số ngắn đúng yêu cầu của chủ đề.")),
              L("An toàn", ("Thói quen an toàn", "Nêu và thực hiện được một thói quen sử dụng thiết bị, tài khoản an toàn."))),
        ]
    return result


def vat_ly() -> dict[int, list]:
    lower = {
        6: ("Đo lường và chuyển động", "Đo được độ dài, thời gian và mô tả chuyển động bằng tốc độ."),
        7: ("Ánh sáng và âm thanh", "Giải thích được sự truyền thẳng của ánh sáng và sự phản xạ trong tình huống đơn giản."),
        8: ("Lực và áp suất", "Biểu diễn được lực và nêu được tác dụng của áp suất chất lỏng."),
        9: ("Điện và năng lượng", "Mắc được mạch điện đơn giản và nêu chiều chuyển hóa năng lượng."),
    }
    upper = {
        10: [
            C("Động học",
              L("Chuyển động thẳng", ("Vận tốc và gia tốc", "Tính được vận tốc, gia tốc của chuyển động thẳng biến đổi đều.")),
              L("Đồ thị chuyển động", ("Đọc đồ thị", "Đọc được đồ thị độ dịch chuyển-thời gian và vận tốc-thời gian."))),
            C("Động lực học",
              L("Các định luật Newton", ("Định luật II Newton", "Vận dụng định luật II Newton cho vật chịu lực không đổi.")),
              L("Lực hấp dẫn", ("Trọng lực", "Tính trọng lực và phân biệt khối lượng với trọng lượng."))),
        ],
        11: [
            C("Dao động",
              L("Dao động điều hòa", ("Li độ, vận tốc", "Viết được phương trình li độ của dao động điều hòa khi biết biên độ và pha ban đầu.")),
              L("Năng lượng dao động", ("Thế năng và động năng", "Mô tả sự chuyển hóa cơ năng trong dao động điều hòa."))),
            C("Sóng và điện xoay chiều",
              L("Sóng cơ", ("Bước sóng", "Tính được bước sóng, tần số và tốc độ truyền sóng.")),
              L("Dòng điện xoay chiều", ("Giá trị hiệu dụng", "Tính được cường độ hiệu dụng và công suất tiêu thụ đơn giản."))),
        ],
        12: [
            C("Vật lí nhiệt",
              L("Nội năng", ("Định luật I nhiệt động lực học", "Vận dụng định luật I cho quá trình đẳng tích, đẳng áp đơn giản.")),
              L("Khí lí tưởng", ("Phương trình trạng thái", "Dùng phương trình trạng thái khí lí tưởng để tìm một đại lượng còn lại."))),
            C("Hạt nhân nguyên tử",
              L("Phóng xạ", ("Độ phóng xạ", "Nêu được bản chất phóng xạ alpha, beta, gamma và viết được phương trình phân rã đơn giản.")),
              L("Phản ứng hạt nhân", ("Độ hụt khối", "Tính được năng lượng tỏa ra từ độ hụt khối trong phản ứng đơn giản."))),
        ],
    }
    result = {}
    for grade, (title, outcome) in lower.items():
        result[grade] = [
            C(f"Mạch Vật lí: {title}",
              L("Hiện tượng", (title, outcome)),
              L("Bài thực nghiệm", ("Quan sát và đo", f"Thực hiện được một quan sát hoặc phép đo minh họa: {outcome}"))),
        ]
    result.update(upper)
    return result


def hoa_hoc() -> dict[int, list]:
    lower = {
        6: ("Chất và sự biến đổi", "Phân biệt được chất tinh khiết, hỗn hợp và một biến đổi vật lí, hóa học đơn giản."),
        7: ("Nguyên tử và phân tử", "Nêu được nguyên tử gồm hạt nhân và electron, viết được công thức hóa học đơn giản."),
        8: ("Phản ứng hóa học", "Lập được phương trình chữ và cân bằng phương trình hóa học đơn giản."),
        9: ("Kim loại và phi kim", "Nêu được tính chất hóa học cơ bản của oxi, nước và một số axit, bazơ thông dụng."),
    }
    upper = {
        10: [
            C("Cấu tạo nguyên tử",
              L("Hạt nhân và electron", ("Số proton, neutron", "Xác định được số proton, neutron, electron của nguyên tử khi biết số hiệu và số khối.")),
              L("Bảng tuần hoàn", ("Quy luật tuần hoàn", "Dựa vào vị trí nguyên tố để nêu tính kim loại, phi kim biến đổi trong một chu kì, nhóm."))),
            C("Liên kết hóa học",
              L("Liên kết ion và cộng hóa trị", ("Công thức Lewis", "Viết được công thức Lewis của phân tử đơn giản và phân loại liên kết.")),
              L("Phản ứng oxi hóa khử", ("Số oxi hóa", "Xác định số oxi hóa và cân bằng được phản ứng oxi hóa khử đơn giản."))),
        ],
        11: [
            C("Cân bằng hóa học",
              L("Tốc độ phản ứng", ("Yếu tố ảnh hưởng", "Nêu và giải thích được ảnh hưởng của nồng độ, nhiệt độ, chất xúc tác tới tốc độ phản ứng.")),
              L("Cân bằng", ("Chuyển dịch cân bằng", "Vận dụng nguyên lí Le Chatelier cho một cân bằng đã cho."))),
            C("Đại cương hóa hữu cơ",
              L("Hiđrocacbon", ("Ankan, anken", "Viết được công thức cấu tạo và gọi tên ankan, anken đơn giản.")),
              L("Dẫn xuất", ("Ancol và axit cacboxylic", "Nêu được phản ứng tiêu biểu của ancol và axit cacboxylic."))),
        ],
        12: [
            C("Điện hóa",
              L("Pin điện", ("Chiều dòng electron", "Xác định được cực dương, cực âm và viết được sơ đồ pin đơn giản.")),
              L("Điện phân", ("Sản phẩm điện phân", "Dự đoán được sản phẩm điện phân dung dịch muối đơn giản."))),
            C("Hóa học hữu cơ",
              L("Este và lipit", ("Phản ứng xà phòng hóa", "Viết được phương trình thủy phân este trong môi trường kiềm.")),
              L("Polime", ("Phản ứng trùng hợp", "Viết được công thức mắt xích của polime tạo thành từ monome đã cho."))),
        ],
    }
    result = {}
    for grade, (title, outcome) in lower.items():
        result[grade] = [
            C(f"Mạch Hóa học: {title}",
              L("Khái niệm", (title, outcome)),
              L("Thí nghiệm", ("Quan sát thí nghiệm", f"Mô tả được hiện tượng thí nghiệm minh họa: {outcome}"))),
        ]
    result.update(upper)
    return result


def sinh_hoc() -> dict[int, list]:
    lower = {
        6: ("Tế bào và cơ thể", "Nêu được tế bào là đơn vị sống và phân biệt được tế bào thực vật, động vật ở mức cơ bản."),
        7: ("Trao đổi chất và cảm ứng", "Mô tả được quang hợp, hô hấp và một phản xạ đơn giản ở sinh vật."),
        8: ("Sinh sản và di truyền cấp độ tế bào", "Phân biệt được nguyên phân, giảm phân ở mức sơ đồ và nêu ý nghĩa."),
        9: ("Tiến hóa và sinh thái", "Nêu được quan hệ sinh vật với môi trường và một bằng chứng tiến hóa đơn giản."),
    }
    upper = {
        10: [
            C("Sinh học tế bào",
              L("Thành phần tế bào", ("Bào quan", "Nêu được chức năng của nhân, ti thể, lục lạp và màng sinh chất.")),
              L("Trao đổi chất qua màng", ("Vận chuyển thụ động", "Phân biệt được khuếch tán, thẩm thấu và vận chuyển chủ động."))),
            C("Trao đổi chất và chuyển hóa năng lượng",
              L("Quang hợp", ("Pha sáng và pha tối", "Nêu được nguyên liệu, sản phẩm của quang hợp.")),
              L("Hô hấp tế bào", ("ATP", "Trình bày được vai trò của ATP trong hô hấp tế bào."))),
        ],
        11: [
            C("Di truyền học",
              L("ADN và gen", ("Nhân đôi ADN", "Mô tả được nguyên tắc bổ sung trong nhân đôi ADN.")),
              L("Quy luật Mendel", ("Lai một tính trạng", "Viết được sơ đồ lai và tính tỉ lệ kiểu gen, kiểu hình."))),
            C("Tiến hóa",
              L("Bằng chứng tiến hóa", ("Bằng chứng giải phẫu", "Nêu được một bằng chứng giải phẫu so sánh về nguồn gốc chung.")),
              L("Chọn lọc tự nhiên", ("Thích nghi", "Giải thích được một ví dụ thích nghi bằng chọn lọc tự nhiên."))),
        ],
        12: [
            C("Di truyền người và ứng dụng",
              L("Đột biến", ("Đột biến gen", "Phân biệt được đột biến gen và đột biến nhiễm sắc thể về hậu quả.")),
              L("Công nghệ gen", ("Nguyên tắc", "Nêu được các bước cơ bản của kỹ thuật chuyển gen."))),
            C("Sinh thái học",
              L("Quần thể và quần xã", ("Các mối quan hệ", "Phân biệt được quan hệ hỗ trợ và đối kháng trong quần xã.")),
              L("Hệ sinh thái", ("Dòng năng lượng", "Vẽ được chuỗi thức ăn và nêu sự thất thoát năng lượng qua bậc dinh dưỡng."))),
        ],
    }
    result = {}
    for grade, (title, outcome) in lower.items():
        result[grade] = [
            C(f"Mạch Sinh học: {title}",
              L("Kiến thức", (title, outcome)),
              L("Quan sát", ("Sơ đồ hoặc mẫu vật", f"Đọc được sơ đồ hoặc mẫu vật để minh họa: {outcome}"))),
        ]
    result.update(upper)
    return result


def lich_su() -> dict[int, list]:
    lower = {
        4: ("Địa phương và cộng đồng", "Kể được một sự kiện lịch sử gắn với gia đình hoặc quê hương."),
        5: ("Buổi đầu dựng nước", "Nêu được một sự kiện hoặc nhân vật tiêu biểu thời dựng nước và giữ nước."),
        6: ("Văn minh cổ đại", "Nêu được một thành tựu của văn minh Ai Cập, Lưỡng Hà, Ấn Độ hoặc Trung Hoa."),
        7: ("Việt Nam trung đại", "Trình bày được một mốc độc lập hoặc một triều đại tiêu biểu."),
        8: ("Cách mạng tư sản", "Nêu được nguyên nhân và kết quả chính của Cách mạng tư sản Pháp hoặc Mỹ."),
        9: ("Chiến tranh và cách mạng thế kỷ XX", "Tóm tắt được diễn biến chính của Cách mạng tháng Tám hoặc một sự kiện thế giới đã học."),
    }
    upper = {
        10: [
            C("Lịch sử thế giới cận đại",
              L("Cách mạng công nghiệp", ("Hệ quả", "Nêu được hệ quả kinh tế, xã hội của cách mạng công nghiệp.")),
              L("Chủ nghĩa tư bản", ("Xã hội công nghiệp", "Phân biệt được đặc điểm xã hội nông nghiệp và xã hội công nghiệp."))),
            C("Việt Nam từ thế kỷ X đến thế kỷ XIX",
              L("Nhà nước độc lập", ("Các triều đại", "Trình bày được công cuộc dựng nước của một triều đại đã học.")),
              L("Văn hóa", ("Thành tựu", "Nêu được một thành tựu văn hóa tiêu biểu của giai đoạn."))),
        ],
        11: [
            C("Thế giới hiện đại",
              L("Chiến tranh thế giới", ("Nguyên nhân", "Nêu được nguyên nhân chính của Chiến tranh thế giới thứ nhất hoặc thứ hai.")),
              L("Trật tự thế giới", ("Hệ quả", "Nêu được một hệ quả của chiến tranh đối với bản đồ chính trị."))),
            C("Việt Nam 1858-1945",
              L("Thực dân Pháp xâm lược", ("Quá trình xâm lược", "Tóm tắt được các giai đoạn Pháp xâm lược Việt Nam.")),
              L("Phong trào giải phóng", ("Một phong trào", "Trình bày được mục tiêu và kết quả của một phong trào yêu nước."))),
        ],
        12: [
            C("Việt Nam từ 1945 đến nay",
              L("Cách mạng tháng Tám và tuyên ngôn độc lập", ("Ý nghĩa", "Nêu được ý nghĩa lịch sử của Cách mạng tháng Tám và Tuyên ngôn Độc lập.")),
              L("Kháng chiến và xây dựng đất nước", ("Một giai đoạn", "Tóm tắt được nhiệm vụ của một giai đoạn kháng chiến hoặc đổi mới."))),
            C("Thế giới sau 1945",
              L("Chiến tranh lạnh", ("Đặc điểm", "Nêu được biểu hiện chính của Chiến tranh lạnh.")),
              L("Toàn cầu hóa", ("Cơ hội và thách thức", "Nêu được một cơ hội và một thách thức của toàn cầu hóa đối với Việt Nam."))),
        ],
    }
    result = {}
    for grade, (title, outcome) in lower.items():
        result[grade] = [
            C(f"Mạch Lịch sử: {title}",
              L("Sự kiện", (title, outcome)),
              L("Nhân vật và thời gian", ("Mốc thời gian", f"Xác định được mốc thời gian và nhân vật gắn với nội dung: {outcome}"))),
        ]
    result.update(upper)
    return result


def dia_ly() -> dict[int, list]:
    lower = {
        4: ("Bản đồ và quê hương", "Đọc được kí hiệu đơn giản trên bản đồ và giới thiệu được quê hương."),
        5: ("Thiên nhiên Việt Nam", "Nêu được vị trí địa lí và một đặc điểm khí hậu của Việt Nam."),
        6: ("Trái Đất và bản đồ", "Xác định được kinh tuyến, vĩ tuyến và đọc tọa độ địa lí đơn giản."),
        7: ("Khí hậu và sinh vật", "Giải thích được sự khác nhau cơ bản của một đới khí hậu."),
        8: ("Dân cư và hoạt động kinh tế", "Nêu được mối quan hệ giữa dân cư và một hoạt động sản xuất."),
        9: ("Địa lí Việt Nam", "Trình bày được đặc điểm tự nhiên của một vùng đã học."),
    }
    upper = {
        10: [
            C("Bản đồ và Trái Đất",
              L("Bản đồ", ("Tỉ lệ và kí hiệu", "Sử dụng được tỉ lệ bản đồ để tính khoảng cách thực.")),
              L("Khí hậu", ("Nhân tố chi phối", "Giải thích được vai trò của vĩ độ và lục địa, đại dương đối với khí hậu."))),
            C("Địa lí dân cư",
              L("Quy mô dân số", ("Gia tăng dân số", "Phân biệt được gia tăng tự nhiên và gia tăng cơ học.")),
              L("Cơ cấu dân số", ("Tháp dân số", "Đọc được tháp tuổi và nêu đặc điểm cơ cấu dân số."))),
        ],
        11: [
            C("Địa lí tự nhiên Việt Nam",
              L("Vị trí và phạm vi", ("Ý nghĩa vị trí", "Phân tích được ảnh hưởng của vị trí địa lí đối với khí hậu và giao thương.")),
              L("Địa hình và khí hậu", ("Phân hóa", "Giải thích được sự phân hóa khí hậu từ Bắc vào Nam và theo độ cao."))),
            C("Địa lí dân cư Việt Nam",
              L("Phân bố dân cư", ("Đồng bằng và miền núi", "Giải thích được sự chênh lệch phân bố dân cư.")),
              L("Đô thị hóa", ("Hệ quả", "Nêu được một hệ quả tích cực và một hệ quả tiêu cực của đô thị hóa."))),
        ],
        12: [
            C("Địa lí các ngành kinh tế",
              L("Nông nghiệp", ("Chuyên môn hóa", "Nêu được cây trồng, vật nuôi chủ yếu của một vùng nông nghiệp.")),
              L("Công nghiệp", ("Trung tâm công nghiệp", "Giải thích được yếu tố ảnh hưởng tới sự phân bố một ngành công nghiệp."))),
            C("Địa lí vùng kinh tế",
              L("Một vùng kinh tế", ("Thế mạnh", "Trình bày được thế mạnh và hạn chế của một vùng kinh tế đã học.")),
              L("Biển đảo", ("Kinh tế biển", "Nêu được ý nghĩa của biển đối với phát triển kinh tế."))),
        ],
    }
    result = {}
    for grade, (title, outcome) in lower.items():
        result[grade] = [
            C(f"Mạch Địa lý: {title}",
              L("Kiến thức", (title, outcome)),
              L("Kĩ năng bản đồ", ("Đọc bản đồ, lược đồ", f"Chỉ được trên lược đồ nội dung tương ứng: {outcome}"))),
        ]
    result.update(upper)
    return result


def validate(data: dict[str, dict[int, list]]) -> None:
    for subject, grades in OFFERINGS.items():
        for grade in grades:
            chapters = data[subject].get(grade)
            if not chapters:
                raise SystemExit(f"Missing content for {subject} grade {grade}")
            for chapter in chapters:
                if not chapter["lessons"]:
                    raise SystemExit(f"Chapter without lessons: {subject} {grade} {chapter['name']}")
                for lesson_name, knowledge in chapter["lessons"]:
                    if not knowledge:
                        raise SystemExit(f"Lesson without knowledge: {subject} {grade} {lesson_name}")


def preserved_slices() -> set[str]:
    manifest = Path(__file__).resolve().parent / "vietjack_slices.txt"
    if not manifest.exists():
        return set()
    return {
        line.strip().replace("\\", "/")
        for line in manifest.read_text(encoding="utf-8").splitlines()
        if line.strip() and not line.startswith("#")
    }


def main() -> None:
    data = catalog()
    validate(data)
    keep = preserved_slices()
    if ROOT.exists():
        for path in ROOT.rglob("*.json"):
            relative = path.relative_to(ROOT).as_posix()
            if relative in keep:
                continue
            path.unlink()
    count = 0
    for series in SERIES:
        for subject, grades in OFFERINGS.items():
            for grade in grades:
                relative = f"{series}/{subject}/{grade}.json"
                if relative in keep:
                    continue
                payload = {
                    "seriesCode": series,
                    "subjectSlug": subject,
                    "grade": grade,
                    "programLabel": program_label(subject, grade),
                    "chapters": chapters_from(data[subject][grade]),
                }
                path = ROOT / series / subject / f"{grade}.json"
                path.parent.mkdir(parents=True, exist_ok=True)
                path.write_text(json.dumps(payload, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
                count += 1
    print(f"Wrote {count} curriculum slices, kept {len(keep)} Vietjack slices")


if __name__ == "__main__":
    main()
