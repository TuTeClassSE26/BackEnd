"""Mục lục và yêu cầu cần đạt Toán 9 — Kết nối tri thức.

This slice follows the textbook table of contents. The other two series keep the
shorter shared outline until their own books are entered the same way.
"""

from __future__ import annotations

import json
from pathlib import Path

ROOT = Path(__file__).resolve().parent / "data"


def K(name: str, requirement: str) -> dict[str, str]:
    return {"name": name, "requirement": requirement}


def L(name: str, *items: dict[str, str]) -> dict:
    if not items:
        items = (K(name, f"Ôn tập và vận dụng nội dung: {name}."),)
    return {"name": name, "knowledge": list(items)}


def C(name: str, *lessons: dict) -> dict:
    return {"name": name, "lessons": list(lessons)}


def review(chapter: str) -> tuple[dict, dict]:
    return (
        L(
            "Luyện tập chung",
            K(
                "Ôn tập chương",
                f"Ôn tập và vận dụng các yêu cầu cần đạt của {chapter}.",
            ),
        ),
        L(
            f"Bài tập cuối {chapter}",
            K(
                "Bài tập tổng hợp",
                f"Vận dụng tổng hợp các yêu cầu cần đạt của {chapter}.",
            ),
        ),
    )


def chapters() -> list[dict]:
    luyen_i, cuoi_i = review("chương I")
    luyen_ii, cuoi_ii = review("chương II")
    luyen_iii, cuoi_iii = review("chương III")
    luyen_iv, cuoi_iv = review("chương IV")
    luyen_v_1 = L(
        "Luyện tập chung",
        K("Ôn tập các bài 13–15", "Ôn tập và vận dụng các yêu cầu cần đạt của bài 13, bài 14 và bài 15."),
    )
    luyen_v_2, cuoi_v = review("chương V")
    luyen_vi, cuoi_vi = review("chương VI")
    luyen_vii, cuoi_vii = review("chương VII")
    luyen_viii, cuoi_viii = review("chương VIII")
    luyen_ix_1 = L(
        "Luyện tập chung",
        K("Ôn tập các bài 27–28", "Ôn tập và vận dụng các yêu cầu cần đạt của bài 27 và bài 28."),
    )
    luyen_ix_2, cuoi_ix = review("chương IX")
    luyen_x, cuoi_x = review("chương X")

    return [
        C(
            "Chương I: Phương trình và hệ hai phương trình bậc nhất hai ẩn",
            L(
                "Bài 1: Khái niệm phương trình và hệ hai phương trình bậc nhất hai ẩn",
                K(
                    "Phương trình và hệ bậc nhất hai ẩn",
                    "Nhận biết được khái niệm phương trình bậc nhất hai ẩn, hệ hai phương trình bậc nhất hai ẩn.",
                ),
                K(
                    "Nghiệm của hệ",
                    "Nhận biết được khái niệm nghiệm của hệ hai phương trình bậc nhất hai ẩn.",
                ),
            ),
            L(
                "Bài 2: Giải hệ hai phương trình bậc nhất hai ẩn",
                K("Giải hệ", "Giải được hệ hai phương trình bậc nhất hai ẩn."),
                K(
                    "Máy tính cầm tay",
                    "Tính được nghiệm của hệ hai phương trình bậc nhất hai ẩn bằng máy tính cầm tay.",
                ),
                K(
                    "Bài toán thực tiễn",
                    "Giải quyết được một số vấn đề thực tiễn gắn với hệ hai phương trình bậc nhất hai ẩn.",
                ),
            ),
            luyen_i,
            L(
                "Bài 3: Giải bài toán bằng cách lập hệ phương trình",
                K(
                    "Lập hệ phương trình",
                    "Giải một số bài toán bằng cách lập hệ hai phương trình bậc nhất hai ẩn.",
                ),
            ),
            cuoi_i,
        ),
        C(
            "Chương II: Phương trình và bất phương trình bậc nhất một ẩn",
            L(
                "Bài 4: Phương trình quy về phương trình bậc nhất một ẩn",
                K(
                    "Phương trình tích",
                    "Giải được phương trình tích có dạng (ax + b)(a₂x + b₂) = 0.",
                ),
                K(
                    "Điều kiện xác định",
                    "Xác định được điều kiện của phương trình chứa ẩn ở mẫu.",
                ),
                K(
                    "Quy về bậc nhất",
                    "Giải được phương trình chứa ẩn ở mẫu quy về phương trình bậc nhất.",
                ),
                K(
                    "Giải phương trình chứa ẩn ở mẫu",
                    "Giải được phương trình chứa ẩn ở mẫu bằng cách quy về phương trình bậc nhất một ẩn.",
                ),
            ),
            L(
                "Bài 5: Bất đẳng thức và tính chất",
                K(
                    "Thứ tự trên tập số thực",
                    "Nhắc lại thứ tự trên tập số thực (các kí hiệu >, ≥, <, ≤).",
                ),
                K(
                    "Bất đẳng thức",
                    "Nhận biết bất đẳng thức, tính chất của bất đẳng thức.",
                ),
                K(
                    "Cộng và nhân",
                    "Nhận biết tính chất của bất đẳng thức liên quan đến phép cộng và phép nhân.",
                ),
                K(
                    "Tính chất bắc cầu",
                    "Vận dụng được các tính chất bắc cầu và các tính chất liên quan đến phép cộng, phép nhân của bất đẳng thức.",
                ),
            ),
            luyen_ii,
            L(
                "Bài 6: Bất phương trình bậc nhất một ẩn",
                K(
                    "Khái niệm và nghiệm",
                    "Nhận biết được khái niệm bất phương trình bậc nhất một ẩn, nghiệm của bất phương trình bậc nhất một ẩn.",
                ),
                K(
                    "Giải bất phương trình",
                    "Giải được bất phương trình bậc nhất một ẩn.",
                ),
            ),
            cuoi_ii,
        ),
        C(
            "Chương III: Căn bậc hai và căn bậc ba",
            L(
                "Bài 7: Căn bậc hai và căn thức bậc hai",
                K(
                    "Căn bậc hai số học",
                    "Nhận biết căn bậc hai của số thực không âm.",
                ),
                K(
                    "Căn thức bậc hai",
                    "Nhận biết căn thức bậc hai của một biểu thức đại số, điều kiện xác định của căn thức bậc hai; tính được giá trị căn thức bậc hai tại những giá trị đã cho của biến.",
                ),
                K(
                    "Hằng đẳng thức",
                    "Sử dụng được hằng đẳng thức căn bậc hai của một bình phương để đơn giản căn thức bậc hai.",
                ),
            ),
            L(
                "Bài 8: Khai căn bậc hai với phép nhân và phép chia",
                K(
                    "Khai căn tích và thương",
                    "Nhận biết cách khai căn bậc hai của một tích, một thương.",
                ),
                K(
                    "Nhân và chia căn",
                    "Nhận biết cách nhân và chia các căn bậc hai.",
                ),
                K(
                    "Tính toán căn thức",
                    "Vận dụng tính toán đơn giản về căn thức bậc hai của biểu thức đại số (căn thức bậc hai của một tích, một thương).",
                ),
            ),
            luyen_iii,
            L(
                "Bài 9: Biến đổi đơn giản và rút gọn biểu thức chứa căn thức bậc hai",
                K(
                    "Đưa thừa số vào và ra dấu căn",
                    "Thực hiện phép đưa thừa số ra ngoài dấu căn bậc hai, đưa thừa số vào trong dấu căn bậc hai.",
                ),
                K(
                    "Trục căn thức ở mẫu",
                    "Thực hiện phép trục căn thức bậc hai ở mẫu.",
                ),
                K(
                    "Rút gọn",
                    "Rút gọn biểu thức chứa căn thức bậc hai.",
                ),
            ),
            L(
                "Bài 10: Căn bậc ba và căn thức bậc ba",
                K(
                    "Căn bậc ba",
                    "Nhận biết được khái niệm căn bậc ba của một số thực.",
                ),
                K(
                    "Máy tính cầm tay",
                    "Tính được giá trị (đúng hoặc gần đúng) căn bậc ba của một số hữu tỉ bằng máy tính cầm tay.",
                ),
                K(
                    "Căn thức bậc ba",
                    "Nhận biết được khái niệm căn thức bậc ba của một biểu thức đại số, tính giá trị của căn thức bậc ba tại giá trị của biến.",
                ),
            ),
            L(
                "Luyện tập chung",
                K(
                    "Ôn tập chương III",
                    "Ôn tập và vận dụng các yêu cầu cần đạt của chương III.",
                ),
            ),
            cuoi_iii,
        ),
        C(
            "Chương IV: Hệ thức lượng trong tam giác vuông",
            L(
                "Bài 11: Tỉ số lượng giác của góc nhọn",
                K(
                    "Sin, côsin, tang, côtang",
                    "Nhận biết sin, côsin, tang, côtang của góc nhọn.",
                ),
                K(
                    "Góc đặc biệt",
                    "Giải thích bảng tỉ số lượng giác của các góc 30°, 45°, 60°.",
                ),
                K(
                    "Hai góc phụ nhau",
                    "Giải thích quan hệ giữa tỉ số lượng giác của hai góc phụ nhau.",
                ),
                K(
                    "Máy tính cầm tay",
                    "Biết dùng máy tính cầm tay để tính sin, côsin, tang, côtang của một góc nhọn.",
                ),
            ),
            L(
                "Bài 12: Một số hệ thức giữa cạnh, góc trong tam giác vuông và ứng dụng",
                K(
                    "Hệ thức cạnh và góc",
                    "Giải thích một số hệ thức giữa cạnh và góc trong tam giác vuông.",
                ),
                K("Giải tam giác vuông", "Giải tam giác vuông."),
                K(
                    "Bài toán thực tế",
                    "Giải quyết một số vấn đề thực tế gắn với tỉ số lượng giác của góc nhọn.",
                ),
            ),
            luyen_iv,
            cuoi_iv,
        ),
        C(
            "Chương V: Đường tròn",
            L(
                "Bài 13: Mở đầu về đường tròn",
                K(
                    "Điểm, bán kính, đường kính",
                    "Nhận biết điểm thuộc, không thuộc đường tròn; bán kính, đường kính.",
                ),
                K(
                    "Hai đường tròn",
                    "Xác định vị trí tương đối của hai đường tròn: cắt nhau, tiếp xúc, không giao nhau.",
                ),
            ),
            L(
                "Bài 14: Cung và dây của một đường tròn",
                K(
                    "Cung và dây cung",
                    "Nhận biết cung, dây cung; quan hệ giữa độ dài dây và khoảng cách từ dây đến tâm.",
                ),
            ),
            L(
                "Bài 15: Độ dài của cung tròn. Diện tích hình quạt tròn và hình vành khuyên",
                K(
                    "Độ dài cung tròn",
                    "Tính được độ dài của một cung tròn.",
                ),
                K(
                    "Hình quạt và hình vành khuyên",
                    "Tính được diện tích hình quạt tròn và diện tích hình vành khuyên.",
                ),
            ),
            luyen_v_1,
            L(
                "Bài 16: Vị trí tương đối của đường thẳng và đường tròn",
                K(
                    "Cắt, tiếp xúc, không cắt",
                    "Xác định vị trí tương đối của đường thẳng và đường tròn: cắt, tiếp xúc, không cắt.",
                ),
                K(
                    "Tiếp tuyến",
                    "Nhận biết, mô tả tiếp tuyến và dấu hiệu nhận biết tiếp tuyến.",
                ),
            ),
            L(
                "Bài 17: Vị trí tương đối của hai đường tròn",
                K(
                    "Góc ở tâm và góc nội tiếp",
                    "Nhận biết góc ở tâm, góc nội tiếp; giải thích quan hệ số đo giữa góc ở tâm, góc nội tiếp và cung chắn.",
                ),
            ),
            luyen_v_2,
            cuoi_v,
        ),
        C(
            "Hoạt động thực hành trải nghiệm",
            L(
                "Pha chế dung dịch theo nồng độ yêu cầu",
                K(
                    "Nồng độ dung dịch",
                    "Pha chế dung dịch theo nồng độ yêu cầu.",
                ),
            ),
            L(
                "Tính chiều cao và xác định khoảng cách",
                K(
                    "Chiều cao và khoảng cách",
                    "Tính chiều cao và xác định khoảng cách.",
                ),
            ),
        ),
        C(
            "Chương VI: Hàm số y = ax² (a ≠ 0). Phương trình bậc hai một ẩn",
            L(
                "Bài 18: Hàm số y = ax² (a ≠ 0)",
                K(
                    "Bảng giá trị",
                    "Thiết lập được bảng giá trị của hàm số y = ax² (a ≠ 0).",
                ),
                K(
                    "Đồ thị",
                    "Vẽ được đồ thị của hàm số y = ax² (a ≠ 0).",
                ),
                K(
                    "Trục đối xứng",
                    "Nhận biết được tính đối xứng trục và trục đối xứng của đồ thị hàm số y = ax² (a ≠ 0).",
                ),
                K(
                    "Bài toán thực tiễn",
                    "Giải quyết được một số vấn đề thực tiễn gắn với hàm số y = ax² (a ≠ 0) và đồ thị.",
                ),
            ),
            L(
                "Bài 19: Phương trình bậc hai một ẩn",
                K(
                    "Khái niệm",
                    "Nhận biết khái niệm phương trình bậc hai một ẩn.",
                ),
                K(
                    "Giải phương trình",
                    "Giải phương trình bậc hai một ẩn.",
                ),
                K(
                    "Máy tính cầm tay",
                    "Tính nghiệm của phương trình bậc hai một ẩn bằng máy tính cầm tay.",
                ),
                K(
                    "Bài toán thực tiễn",
                    "Vận dụng phương trình bậc hai một ẩn vào giải quyết bài toán thực tiễn.",
                ),
            ),
            luyen_vi,
            L(
                "Bài 20: Định lí Viète và ứng dụng",
                K("Định lí Viète", "Nhận biết được định lí Viète."),
                K("Giải thích định lí", "Giải thích được định lí Viète."),
                K(
                    "Ứng dụng",
                    "Ứng dụng được định lí Viète để tính nhẩm nghiệm của phương trình bậc hai, tìm hai số khi biết tổng và tích của chúng.",
                ),
            ),
            L(
                "Bài 21: Giải bài toán bằng cách lập phương trình",
                K(
                    "Lập phương trình bậc hai",
                    "Giải quyết một số vấn đề thực tiễn gắn với phương trình bậc hai một ẩn.",
                ),
            ),
            L(
                "Luyện tập chung",
                K(
                    "Ôn tập bài 20 và bài 21",
                    "Ôn tập và vận dụng các yêu cầu cần đạt của bài 20 và bài 21.",
                ),
            ),
            cuoi_vi,
        ),
        C(
            "Chương VII: Tần số và tần số tương đối",
            L(
                "Bài 22: Bảng tần số và biểu đồ tần số",
                K(
                    "Tần số",
                    "Xác định được tần số (frequency) của một giá trị.",
                ),
                K(
                    "Bảng và biểu đồ tần số",
                    "Thiết lập được bảng tần số, biểu đồ tần số (biểu diễn các giá trị và tần số của chúng ở dạng biểu đồ cột hoặc biểu đồ đoạn thẳng).",
                ),
                K(
                    "Ý nghĩa tần số",
                    "Giải thích được ý nghĩa và vai trò của tần số trong thực tiễn.",
                ),
            ),
            L(
                "Bài 23: Bảng tần số tương đối và biểu đồ tần số tương đối",
                K(
                    "Chọn dạng biểu diễn",
                    "Lí giải và thiết lập được dữ liệu vào bảng, biểu đồ thích hợp ở dạng: bảng thống kê; biểu đồ tranh; biểu đồ dạng cột hoặc cột kép; biểu đồ hình quạt tròn; biểu đồ đoạn thẳng.",
                ),
                K(
                    "Số liệu không chính xác",
                    "Phát hiện và lí giải được số liệu không chính xác dựa trên mối liên hệ toán học đơn giản giữa các số liệu đã được biểu diễn trong những ví dụ đơn giản.",
                ),
                K(
                    "Chuyển dạng biểu diễn",
                    "Lí giải và thực hiện được cách chuyển dữ liệu từ dạng biểu diễn này sang dạng biểu diễn khác.",
                ),
                K(
                    "Tần số tương đối",
                    "Xác định được tần số tương đối (relative frequency) của một giá trị.",
                ),
                K(
                    "Bảng và biểu đồ tần số tương đối",
                    "Thiết lập được bảng tần số tương đối, biểu đồ tần số tương đối (biểu diễn các giá trị và tần số tương đối của chúng ở dạng biểu đồ cột hoặc biểu đồ hình quạt tròn).",
                ),
                K(
                    "Ý nghĩa tần số tương đối",
                    "Giải thích được ý nghĩa và vai trò của tần số tương đối trong thực tiễn.",
                ),
            ),
            luyen_vii,
            L(
                "Bài 24: Bảng tần số, tần số tương đối ghép nhóm và biểu đồ",
                K(
                    "Ghép nhóm",
                    "Thiết lập được bảng tần số ghép nhóm, bảng tần số tương đối ghép nhóm.",
                ),
                K(
                    "Biểu đồ ghép nhóm",
                    "Thiết lập được biểu đồ tần số tương đối ghép nhóm (histogram) ở dạng biểu đồ cột hoặc biểu đồ đoạn thẳng.",
                ),
                K(
                    "Liên môn",
                    "Nhận biết được mối liên hệ giữa thống kê với những kiến thức của các môn học khác trong Chương trình lớp 9 và trong thực tiễn.",
                ),
            ),
            cuoi_vii,
        ),
        C(
            "Chương VIII: Xác suất của biến cố trong một số mô hình xác suất đơn giản",
            L(
                "Bài 25: Phép thử ngẫu nhiên và không gian mẫu",
                K(
                    "Phép thử và không gian mẫu",
                    "Nhận biết phép thử ngẫu nhiên và không gian mẫu của phép thử.",
                ),
                K(
                    "Số phần tử",
                    "Mô tả được không gian mẫu của phép thử và tính được số phần tử của không gian mẫu.",
                ),
            ),
            L(
                "Bài 26: Xác suất của biến cố liên quan tới phép thử",
                K(
                    "Xác suất cổ điển",
                    "Tính được xác suất của biến cố bằng cách kiểm đếm số trường hợp có thể và số trường hợp thuận lợi trong một số mô hình xác suất đơn giản.",
                ),
            ),
            luyen_viii,
            cuoi_viii,
        ),
        C(
            "Chương IX: Đường tròn ngoại tiếp và đường tròn nội tiếp",
            L(
                "Bài 27: Góc nội tiếp",
                K(
                    "Góc nội tiếp",
                    "Nhận biết góc nội tiếp của một đường tròn.",
                ),
                K(
                    "Cung bị chắn",
                    "Nhận biết cung bị chắn bởi góc nội tiếp của một đường tròn.",
                ),
                K(
                    "Quan hệ với góc ở tâm",
                    "Giải thích mối liên hệ giữa số đo góc nội tiếp với số đo góc ở tâm chắn cùng một cung.",
                ),
            ),
            L(
                "Bài 28: Đường tròn ngoại tiếp và đường tròn nội tiếp của một tam giác",
                K(
                    "Đường tròn ngoại tiếp và nội tiếp",
                    "Nhận biết đường tròn ngoại tiếp và đường tròn nội tiếp của một tam giác.",
                ),
                K(
                    "Tâm và bán kính",
                    "Xác định được tâm và bán kính của đường tròn ngoại tiếp, đường tròn nội tiếp một tam giác.",
                ),
            ),
            luyen_ix_1,
            L(
                "Bài 29: Tứ giác nội tiếp",
                K(
                    "Tứ giác nội tiếp",
                    "Nhận biết được tứ giác nội tiếp đường tròn và giải thích được định lí về tổng hai góc đối của tứ giác nội tiếp.",
                ),
                K(
                    "Hình chữ nhật và hình vuông",
                    "Xác định được tâm và bán kính đường tròn ngoại tiếp hình chữ nhật, hình vuông.",
                ),
                K(
                    "Bài toán thực tiễn",
                    "Giải quyết được một số vấn đề thực tiễn gắn với đường tròn.",
                ),
            ),
            L(
                "Bài 30: Đa giác đều",
                K("Đa giác đều", "Nhận biết đa giác đều và các yếu tố của đa giác đều."),
            ),
            luyen_ix_2,
            cuoi_ix,
        ),
        C(
            "Chương X: Một số hình khối trong thực tiễn",
            L(
                "Bài 31: Hình trụ và hình nón",
                K(
                    "Hình trụ",
                    "Nhận biết được hình trụ (hình được tạo ra khi quay một hình chữ nhật một vòng xung quanh đường thẳng cố định chứa một cạnh của nó).",
                ),
                K(
                    "Yếu tố của hình trụ",
                    "Nhận biết được các yếu tố của hình trụ: đường sinh, mặt xung quanh, mặt đáy, bán kính đáy, chiều cao.",
                ),
                K(
                    "Tạo lập hình trụ",
                    "Biết cách tạo lập hình trụ từ các hình tròn và hình chữ nhật khi các kích thước của chúng phù hợp với nhau.",
                ),
                K(
                    "Diện tích xung quanh hình trụ",
                    "Nhận biết được diện tích xung quanh của hình trụ và biết cách tính diện tích xung quanh của hình trụ.",
                ),
                K(
                    "Diện tích toàn phần hình trụ",
                    "Biết cách tính diện tích toàn phần của hình trụ.",
                ),
                K(
                    "Thể tích hình trụ",
                    "Nhận biết được thể tích của hình trụ và biết cách tính thể tích của hình trụ.",
                ),
                K(
                    "Tính hình trụ cụ thể",
                    "Tính được diện tích xung quanh, diện tích toàn phần, thể tích của một hình trụ cụ thể.",
                ),
                K("Hình nón", "Nhận biết được hình nón."),
                K(
                    "Yếu tố của hình nón",
                    "Nhận biết được các yếu tố của hình nón: đường sinh, mặt xung quanh, mặt đáy, bán kính đáy, chiều cao, đỉnh.",
                ),
                K(
                    "Tạo lập hình nón",
                    "Biết tạo lập hình nón từ hình tròn và hình quạt tròn khi các kích thước của chúng phù hợp với nhau.",
                ),
                K(
                    "Diện tích xung quanh hình nón",
                    "Nhận biết được diện tích xung quanh của hình nón và biết cách tính diện tích xung quanh của hình nón.",
                ),
                K(
                    "Diện tích toàn phần hình nón",
                    "Biết cách tính diện tích toàn phần của hình nón.",
                ),
                K(
                    "Thể tích hình nón",
                    "Nhận biết được thể tích của hình nón và biết cách tính thể tích của hình nón.",
                ),
                K(
                    "Tính hình nón cụ thể",
                    "Tính được diện tích xung quanh, diện tích toàn phần, thể tích của một hình nón cụ thể.",
                ),
            ),
            L(
                "Bài 32: Hình cầu",
                K("Hình cầu và mặt cầu", "Nhận biết được hình cầu, mặt cầu."),
                K(
                    "Yếu tố của hình cầu",
                    "Nhận biết được các yếu tố của hình cầu: tâm, đường kính, bán kính.",
                ),
                K(
                    "Mặt phẳng cắt mặt cầu",
                    "Nhận biết được phần chung giữa mặt phẳng và mặt cầu; biết được phần chung giữa mặt phẳng và mặt cầu khi mặt phẳng đi qua tâm là đường tròn lớn.",
                ),
                K(
                    "Diện tích mặt cầu",
                    "Nhận biết được diện tích của mặt cầu và biết cách tính diện tích của mặt cầu theo bán kính của nó.",
                ),
                K(
                    "Thể tích hình cầu",
                    "Nhận biết được thể tích của hình cầu và biết cách tính thể tích của hình cầu theo bán kính của nó.",
                ),
                K(
                    "Tính hình cầu cụ thể",
                    "Tính được diện tích xung quanh, diện tích toàn phần, thể tích của một hình cầu cụ thể và một vật thể có dạng hình cầu.",
                ),
            ),
            luyen_x,
            cuoi_x,
        ),
        C(
            "Hoạt động thực hành trải nghiệm cuối năm",
            L(
                "Giải phương trình, hệ phương trình và vẽ đồ thị hàm số với GeoGebra",
                K(
                    "GeoGebra",
                    "Sử dụng phần mềm GeoGebra để giải phương trình một ẩn, giải hệ hai phương trình bậc nhất hai ẩn và vẽ đồ thị của hàm số.",
                ),
            ),
            L(
                "Vẽ hình đơn giản với phần mềm GeoGebra",
                K(
                    "Đồ thị y = ax²",
                    "Nhận biết và thực hành tạo công cụ vẽ đồ thị của hàm số y = ax² (a ≠ 0) và trải nghiệm tính đối xứng trục của đồ thị hàm số này.",
                ),
                K(
                    "Đường tròn ngoại tiếp và nội tiếp",
                    "Nhận biết và thực hành một số lệnh để xác định tâm, bán kính, vẽ đường tròn ngoại tiếp và xác định tâm, bán kính, vẽ đường tròn nội tiếp tam giác.",
                ),
                K(
                    "Phép quay",
                    "Nhận biết và thực hành lệnh vẽ tam giác A'B'C' có được qua phép quay tam giác ABC, vẽ tứ giác A'B'C'D' có được qua phép quay tứ giác ABCD.",
                ),
                K(
                    "Hình khối",
                    "Nhận biết và thực hành một số lệnh để tạo lập hình trụ, hình nón, hình cầu.",
                ),
            ),
            L(
                "Xác định tần số và vẽ biểu đồ bằng Excel",
                K(
                    "Excel",
                    "Xác định tần số, tần số tương đối, vẽ các biểu đồ biểu diễn bằng tần số, tần số tương đối bằng Excel.",
                ),
            ),
            L(
                "Gene trội trong các thế hệ lai",
                K(
                    "Gene trội",
                    "Gene trội trong các thế hệ lai.",
                ),
            ),
        ),
        C(
            "Bài tập ôn tập cuối năm",
            L(
                "Ôn tập cuối năm",
                K(
                    "Ôn tập toàn bộ chương trình",
                    "Ôn tập và vận dụng các yêu cầu cần đạt của Toán 9.",
                ),
            ),
        ),
    ]


def payload() -> dict:
    return {
        "seriesCode": "kntt",
        "subjectSlug": "toan",
        "grade": 9,
        "programLabel": "Toán",
        "chapters": chapters(),
    }


def write_slice() -> Path:
    data = payload()
    for chapter in data["chapters"]:
        if not chapter["lessons"]:
            raise SystemExit(f"Chapter without lessons: {chapter['name']}")
        for lesson in chapter["lessons"]:
            if not lesson["knowledge"]:
                raise SystemExit(f"Lesson without knowledge: {lesson['name']}")
            for item in lesson["knowledge"]:
                if len(item["name"]) > 255 or len(item["requirement"]) > 2000:
                    raise SystemExit(f"Text too long: {item['name']}")
    path = ROOT / "kntt" / "toan" / "9.json"
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2) + "\n", encoding="utf-8")
    lessons = sum(len(chapter["lessons"]) for chapter in data["chapters"])
    knowledge = sum(len(lesson["knowledge"]) for chapter in data["chapters"] for lesson in chapter["lessons"])
    print(f"Wrote {path.name}: {len(data['chapters'])} chapters, {lessons} lessons, {knowledge} knowledge")
    return path


if __name__ == "__main__":
    write_slice()
