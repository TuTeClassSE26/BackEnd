"""Vận dụng cao questions of Toán 9 KNTT written for TuteClass (the VietJack pages hold only a few).

Every question is an original multi-step MCQ tagged to a knowledge node ("yêu cầu cần đạt") of the curriculum, with a
short solution and a check that recomputes its answer, so a wrong key fails the build instead of reaching students.

    python vdc_toan9.py            # check every answer, write data/kntt-toan-9-vdc.json and the AI seed rubrics
    python vdc_toan9.py --check    # check only

Outputs:
- data/kntt-toan-9-vdc.json: read by LearningBankSeeder next to kntt-toan-9.json (shared bank "Kho chung").
- AI_Services/data/seed_rubrics/9/math/tuteclass_van_dung_cao/*.json: knowledge documents for the AI (RAG).
The first option written is the right one; the build moves it so the keys spread over A–D.
"""

from __future__ import annotations

import argparse
import itertools
import json
import math
import sys
from dataclasses import dataclass
from fractions import Fraction as F
from pathlib import Path
from typing import Callable

HERE = Path(__file__).resolve().parent
OUTPUT = HERE / "data" / "kntt-toan-9-vdc.json"
RUBRICS_OUT = HERE.parents[5] / "AI_Services" / "data" / "seed_rubrics" / "9" / "math" / "tuteclass_van_dung_cao"
CURRICULUM = HERE.parent / "Curriculum" / "data" / "kntt" / "toan" / "9.json"
SOURCE_TITLE = "Vận dụng cao – {chapter} (TuteClass biên soạn)"


@dataclass(frozen=True)
class Question:
    knowledge: str  # "ch01.b02.k01"
    content: str
    options: list[str]  # the right one first
    solution: str
    check: Callable[[], bool]


def close(a: float, b: float) -> bool:
    return abs(a - b) < 1e-9


def roots2(a: float, b: float, c: float) -> list[float]:
    d = b * b - 4 * a * c
    if d < 0:
        return []
    if d == 0:
        return [-b / (2 * a)]
    s = math.sqrt(d)
    return sorted([(-b - s) / (2 * a), (-b + s) / (2 * a)])


def solve2(a1, b1, c1, a2, b2, c2):
    """a1 x + b1 y = c1, a2 x + b2 y = c2 → (x, y) or None (not exactly one solution)."""
    det = F(a1) * b2 - F(a2) * b1
    if det == 0:
        return None
    return (F(c1) * b2 - F(c2) * b1) / det, (F(a1) * c2 - F(a2) * c1) / det


def cbrt(x: float) -> float:
    return math.copysign(abs(x) ** (1 / 3), x)


def _isqrt_exact(n: int) -> int | None:
    r = math.isqrt(n)
    return r if r * r == n else None


def _system_kind(m: F) -> str:
    """mx + y = 3, 4x + my = 6: 'one', 'none' or 'many'."""
    if m * m - 4 != 0:
        return "one"
    return "many" if F(3) / F(6) == F(1) / m else "none"


def _check_ch02_inequality_claims() -> bool:
    pairs = [(a, b) for a in range(-6, 7) for b in range(-6, 7) if a > b]
    always = [
        all(-3 * a + 1 < -3 * b + 1 for a, b in pairs),
        all(a * a > b * b for a, b in pairs),
        all(2 * a - 5 > 2 * b - 7 for a, b in pairs),
        all(F(a, -2) > F(b, -2) for a, b in pairs),
    ]
    return always == [True, False, True, False]


def _check_two_altitudes() -> bool:
    # Acute triangle A(1,4), B(0,0), C(5,0); D foot from B on AC, E foot from C on AB, H orthocentre.
    def foot(p, a, b):
        ax, ay = a
        bx, by = b
        t = ((p[0] - ax) * (bx - ax) + (p[1] - ay) * (by - ay)) / ((bx - ax) ** 2 + (by - ay) ** 2)
        return (ax + t * (bx - ax), ay + t * (by - ay))

    A, B, C = (1.0, 4.0), (0.0, 0.0), (5.0, 0.0)
    D, E = foot(B, A, C), foot(C, A, B)
    # H = intersection of BD and CE.
    (x1, y1), (x2, y2) = B, D
    (x3, y3), (x4, y4) = C, E
    den = (x1 - x2) * (y3 - y4) - (y1 - y2) * (x3 - x4)
    px = ((x1 * y2 - y1 * x2) * (x3 - x4) - (x1 - x2) * (x3 * y4 - y3 * x4)) / den
    py = ((x1 * y2 - y1 * x2) * (y3 - y4) - (y1 - y2) * (x3 * y4 - y3 * x4)) / den
    H = (px, py)
    points = {"A": A, "B": B, "C": C, "D": D, "E": E, "H": H}

    def collinear(p, q, r):
        return abs((q[0] - p[0]) * (r[1] - p[1]) - (q[1] - p[1]) * (r[0] - p[0])) < 1e-9

    def concyclic(p, q, r, s):
        rows = [[x * x + y * y, x, y, 1.0] for x, y in (p, q, r, s)]

        def det(m):
            if len(m) == 1:
                return m[0][0]
            return sum((-1) ** j * m[0][j] * det([row[:j] + row[j + 1:] for row in m[1:]]) for j in range(len(m)))

        return abs(det(rows)) < 1e-6

    count = 0
    for four in itertools.combinations(points, 4):
        pts = [points[n] for n in four]
        if any(collinear(*three) for three in itertools.combinations(pts, 3)):
            continue
        if concyclic(*pts):
            count += 1
    return count == 2


QUESTIONS: list[Question] = [
    # ── Chương 1: Phương trình và hệ hai phương trình bậc nhất hai ẩn ──
    Question(
        "ch01.b01.k03",
        r"Phương trình $3x + 5y = 52$ có bao nhiêu nghiệm $(x; y)$ với $x, y$ là các số nguyên dương?",
        ["3", "2", "4", "5"],
        r"$x = \frac{52 - 5y}{3}$ nguyên dương nên $y < 10{,}4$ và $52 - 5y$ chia hết cho 3, tức $y \in \{2; 5; 8\}$, "
        r"cho các nghiệm $(14; 2), (9; 5), (4; 8)$. Có 3 nghiệm.",
        lambda: sum(1 for x in range(1, 60) for y in range(1, 60) if 3 * x + 5 * y == 52) == 3,
    ),
    Question(
        "ch01.b02.k01",
        r"Với giá trị nào của $m$ thì hệ phương trình $\left\{\begin{array}{l}mx + y = 3\\4x + my = 6\end{array}\right.$ "
        r"có vô số nghiệm?",
        [r"$m = 2$", r"$m = -2$", r"$m = \pm 2$", r"Không có giá trị nào của $m$"],
        r"Hệ không có nghiệm duy nhất khi $m^2 - 4 = 0$, tức $m = \pm 2$. Với $m = 2$ hai phương trình là $2x + y = 3$ "
        r"và $4x + 2y = 6$ (tương đương): vô số nghiệm. Với $m = -2$ ta có $-2x + y = 3$ và $-2x + y = -3$: vô nghiệm.",
        lambda: _system_kind(F(2)) == "many" and _system_kind(F(-2)) == "none"
        and all(_system_kind(F(m)) == "one" for m in range(-10, 11) if m not in (2, -2)),
    ),
    Question(
        "ch01.b02.k01",
        r"Biết hệ phương trình $\left\{\begin{array}{l}2x + by = -4\\bx - ay = -5\end{array}\right.$ có nghiệm "
        r"$(x; y) = (1; -2)$. Giá trị của $a + b$ là",
        ["$-1$", "$1$", "$7$", "$-7$"],
        r"Thay $x = 1, y = -2$: $2 - 2b = -4 \Rightarrow b = 3$; $b + 2a = -5 \Rightarrow 2a = -8 \Rightarrow a = -4$. "
        r"Vậy $a + b = -1$.",
        lambda: (lambda b: (lambda a: 2 * 1 + b * -2 == -4 and b * 1 - a * -2 == -5 and a + b == -1)(F(-5 - b, 2)))(F(3)),
    ),
    Question(
        "ch01.b02.k01",
        r"Cho $(x; y)$ là nghiệm của hệ $\left\{\begin{array}{l}\frac{2}{x-1} + \frac{3}{y+1} = 2\\"
        r"\frac{4}{x-1} - \frac{3}{y+1} = 1\end{array}\right.$. Giá trị của $xy$ là",
        ["$6$", "$5$", "$3$", r"$\frac{3}{2}$"],
        r"Đặt $u = \frac{1}{x-1}, v = \frac{1}{y+1}$: $2u + 3v = 2$, $4u - 3v = 1$, nên $u = \frac{1}{2}$, "
        r"$v = \frac{1}{3}$. Suy ra $x = 3$, $y = 2$ và $xy = 6$.",
        lambda: (lambda s: s == (F(1, 2), F(1, 3)) and (1 / s[0] + 1) * (1 / s[1] - 1) == 6)(solve2(2, 3, 2, 4, -3, 1)),
    ),
    Question(
        "ch01.b04.k01",
        r"Một số tự nhiên có hai chữ số, tổng hai chữ số bằng 11. Nếu đổi chỗ hai chữ số thì được số mới lớn hơn số ban "
        r"đầu 27 đơn vị. Số ban đầu là",
        ["47", "74", "38", "56"],
        r"Gọi số là $\overline{ab}$: $a + b = 11$ và $(10b + a) - (10a + b) = 27 \Rightarrow b - a = 3$. "
        r"Suy ra $a = 4, b = 7$: số 47.",
        lambda: [n for n in range(10, 100) if n // 10 + n % 10 == 11 and (n % 10) * 10 + n // 10 - n == 27] == [47],
    ),
    Question(
        "ch01.b04.k01",
        r"Hai vòi nước cùng chảy vào một bể cạn thì sau 4 giờ 48 phút đầy bể. Nếu mở vòi thứ nhất trong 4 giờ và vòi thứ "
        r"hai trong 3 giờ thì được $\frac{3}{4}$ bể. Nếu chảy một mình, vòi thứ nhất chảy đầy bể trong bao lâu?",
        ["8 giờ", "12 giờ", "10 giờ", "6 giờ"],
        r"Mỗi giờ vòi 1 chảy $u$ bể, vòi 2 chảy $v$ bể: $u + v = \frac{5}{24}$, $4u + 3v = \frac{3}{4}$. "
        r"Giải ra $u = \frac{1}{8}$, $v = \frac{1}{12}$: vòi 1 chảy một mình đầy bể trong 8 giờ.",
        lambda: solve2(1, 1, F(5, 24), 4, 3, F(3, 4)) == (F(1, 8), F(1, 12)),
    ),
    Question(
        "ch01.b04.k01",
        r"Mua 3 kg táo và 2 kg cam hết 190 nghìn đồng. Khi giá táo tăng 10% và giá cam giảm 20% thì mua 3 kg táo và "
        r"2 kg cam hết 188 nghìn đồng. Giá 1 kg táo lúc đầu là",
        ["40 nghìn đồng", "35 nghìn đồng", "45 nghìn đồng", "30 nghìn đồng"],
        r"Gọi giá táo, cam là $x, y$ (nghìn đồng): $3x + 2y = 190$ và $3{,}3x + 1{,}6y = 188$. "
        r"Giải ra $x = 40$, $y = 35$.",
        lambda: solve2(3, 2, 190, F(33, 10), F(16, 10), 188) == (40, 35),
    ),
    Question(
        "ch01.b05.k01",
        r"Có bao nhiêu giá trị của $m$ để hệ $\left\{\begin{array}{l}x + my = 1\\mx + y = 1\end{array}\right.$ có "
        r"nghiệm duy nhất $(x; y)$ thỏa mãn $x + y = 1$?",
        [r"Không có giá trị nào", "1 giá trị", "2 giá trị", "Vô số giá trị"],
        r"Hệ có nghiệm duy nhất khi $m \ne \pm 1$, khi đó $x = y = \frac{1}{m + 1}$. Điều kiện $x + y = 1$ cho "
        r"$m = 1$, bị loại. Không có giá trị nào của $m$.",
        lambda: all(
            (s := solve2(1, m, 1, m, 1, 1)) is None or s[0] + s[1] != 1
            for m in [F(k, 4) for k in range(-40, 41)]
        ),
    ),
    Question(
        "ch01.b05.k01",
        r"Cho hệ $\left\{\begin{array}{l}x + y = m + 1\\x - y = 3m - 1\end{array}\right.$ có nghiệm $(x; y)$. "
        r"Giá trị của $m$ để $x^2 + y^2$ nhỏ nhất là",
        [r"$m = \frac{1}{5}$", r"$m = \frac{1}{4}$", r"$m = -\frac{1}{5}$", "$m = 0$"],
        r"Giải hệ: $x = 2m$, $y = 1 - m$. Khi đó $x^2 + y^2 = 5m^2 - 2m + 1 = 5\left(m - \frac{1}{5}\right)^2 + "
        r"\frac{4}{5}$, nhỏ nhất khi $m = \frac{1}{5}$.",
        lambda: min((F(k, 100) for k in range(-200, 201)),
                    key=lambda m: (lambda s: s[0] ** 2 + s[1] ** 2)(solve2(1, 1, m + 1, 1, -1, 3 * m - 1))) == F(1, 5),
    ),
    # ── Chương 2: Phương trình và bất phương trình bậc nhất một ẩn ──
    Question(
        "ch02.b01.k01",
        r"Tổng các nghiệm của phương trình $(2x - 1)^2 - (x + 3)^2 = 0$ là",
        [r"$\frac{10}{3}$", r"$\frac{14}{3}$", "$4$", r"$-\frac{10}{3}$"],
        r"$(2x - 1 - x - 3)(2x - 1 + x + 3) = 0 \Leftrightarrow (x - 4)(3x + 2) = 0$, nghiệm $x = 4$, "
        r"$x = -\frac{2}{3}$. Tổng bằng $\frac{10}{3}$.",
        lambda: all((2 * x - 1) ** 2 - (x + 3) ** 2 == 0 for x in (F(4), F(-2, 3))) and F(4) + F(-2, 3) == F(10, 3),
    ),
    Question(
        "ch02.b01.k02",
        r"Số nghiệm của phương trình $\frac{x + 2}{x - 2} - \frac{1}{x} = \frac{2}{x(x - 2)}$ là",
        ["1", "0", "2", "3"],
        r"Điều kiện $x \ne 0, x \ne 2$. Quy đồng: $x(x + 2) - (x - 2) = 2 \Leftrightarrow x(x + 1) = 0$, "
        r"nên $x = 0$ (loại) hoặc $x = -1$ (nhận). Phương trình có 1 nghiệm.",
        lambda: [x for x in (F(k, 2) for k in range(-40, 41)) if x not in (0, 2)
                 and (x + 2) / (x - 2) - 1 / x == 2 / (x * (x - 2))] == [-1],
    ),
    Question(
        "ch02.b01.k02",
        r"Với giá trị nào của $m$ thì phương trình $\frac{x + m}{x - 1} = 2$ vô nghiệm?",
        ["$m = -1$", "$m = 1$", "$m = -2$", "$m = 2$"],
        r"Điều kiện $x \ne 1$. Phương trình tương đương $x = m + 2$; vô nghiệm khi $m + 2 = 1$, tức $m = -1$.",
        lambda: all((m + 2 == 1) == (m == -1) for m in range(-10, 11)),
    ),
    Question(
        "ch02.b02.k04",
        r"Cho hai số thực $a, b$ thỏa mãn $a + b = 2$. Giá trị nhỏ nhất của $a^2 + b^2$ là",
        ["$2$", "$4$", "$1$", "$0$"],
        r"$2(a^2 + b^2) - (a + b)^2 = (a - b)^2 \ge 0$ nên $a^2 + b^2 \ge \frac{(a + b)^2}{2} = 2$, "
        r"dấu bằng khi $a = b = 1$.",
        lambda: min(F(k, 100) ** 2 + (2 - F(k, 100)) ** 2 for k in range(-300, 301)) == 2,
    ),
    Question(
        "ch02.b02.k04",
        r"Với $x > 0$, giá trị nhỏ nhất của biểu thức $x + \frac{4}{x}$ là",
        ["$4$", "$2$", "$5$", "$8$"],
        r"$x + \frac{4}{x} - 4 = \frac{(x - 2)^2}{x} \ge 0$ nên $x + \frac{4}{x} \ge 4$, dấu bằng khi $x = 2$.",
        lambda: min(F(k, 100) + 4 / F(k, 100) for k in range(1, 1000)) == 4,
    ),
    Question(
        "ch02.b02.k04",
        r"Cho $a > b$. Xét các khẳng định: (i) $-3a + 1 < -3b + 1$; (ii) $a^2 > b^2$; (iii) $2a - 5 > 2b - 7$; "
        r"(iv) $\frac{a}{-2} > \frac{b}{-2}$. Số khẳng định luôn đúng là",
        ["2", "1", "3", "4"],
        r"(i) đúng (nhân với $-3$ đổi chiều rồi cộng 1). (ii) sai, ví dụ $a = 1, b = -2$. "
        r"(iii) đúng vì $2a - 5 > 2b - 5 > 2b - 7$. (iv) sai vì chia cho số âm phải đổi chiều. Có 2 khẳng định đúng.",
        _check_ch02_inequality_claims,
    ),
    Question(
        "ch02.b04.k03",
        r"Bất phương trình $\frac{x - 1}{3} - \frac{2x + 1}{2} \ge -3$ có bao nhiêu nghiệm nguyên dương?",
        ["3", "4", "2", "5"],
        r"Nhân hai vế với 6: $2x - 2 - 6x - 3 \ge -18 \Leftrightarrow -4x \ge -13 \Leftrightarrow x \le \frac{13}{4}$. "
        r"Các nghiệm nguyên dương là 1, 2, 3.",
        lambda: sum(1 for x in range(1, 100) if F(x - 1, 3) - F(2 * x + 1, 2) >= -3) == 3,
    ),
    Question(
        "ch02.b04.k03",
        r"Giá trị lớn nhất của $m$ để $x = 2$ là một nghiệm của bất phương trình $3x - m \ge 2m - 3$ là",
        ["$m = 3$", "$m = 1$", "$m = 9$", "$m = -3$"],
        r"Thay $x = 2$: $6 - m \ge 2m - 3 \Leftrightarrow m \le 3$. Giá trị lớn nhất là $m = 3$.",
        lambda: max(m for m in (F(k, 10) for k in range(-100, 101)) if 6 - m >= 2 * m - 3) == 3,
    ),
    Question(
        "ch02.b04.k03",
        r"Giá cước taxi: 12 nghìn đồng cho 1 km đầu tiên và 9 nghìn đồng cho mỗi km tiếp theo. Với 120 nghìn đồng, "
        r"hành khách đi được nhiều nhất bao nhiêu ki-lô-mét (số nguyên)?",
        ["13 km", "12 km", "14 km", "11 km"],
        r"Đi $x$ km ($x \ge 1$) hết $12 + 9(x - 1)$ nghìn đồng. $12 + 9(x - 1) \le 120 \Leftrightarrow x \le 13$.",
        lambda: max(x for x in range(1, 50) if 12 + 9 * (x - 1) <= 120) == 13,
    ),
    Question(
        "ch02.b05.k02",
        r"Có bao nhiêu số nguyên $x$ thỏa mãn đồng thời $2x - 3 < x + 5$ và $3(x + 1) \ge x - 7$?",
        ["13", "12", "14", "15"],
        r"$2x - 3 < x + 5 \Leftrightarrow x < 8$; $3(x + 1) \ge x - 7 \Leftrightarrow x \ge -5$. "
        r"Các số nguyên từ $-5$ đến $7$: 13 số.",
        lambda: sum(1 for x in range(-50, 50) if 2 * x - 3 < x + 5 and 3 * (x + 1) >= x - 7) == 13,
    ),
    # ── Chương 3: Căn bậc hai và căn bậc ba ──
    Question(
        "ch03.b01.k03",
        r"Với $x < 3$, biểu thức $\sqrt{x^2 - 6x + 9} + x - 1$ bằng",
        ["$2$", "$2x - 4$", "$-2$", "$4 - 2x$"],
        r"$\sqrt{x^2 - 6x + 9} = |x - 3| = 3 - x$ khi $x < 3$, nên biểu thức bằng $3 - x + x - 1 = 2$.",
        lambda: all(close(math.sqrt(x * x - 6 * x + 9) + x - 1, 2) for x in (-5.5, -1, 0, 1.2, 2.9)),
    ),
    Question(
        "ch03.b01.k03",
        r"Có bao nhiêu số nguyên $x$ thỏa mãn $\sqrt{(x - 1)^2} + \sqrt{(x - 5)^2} = 4$?",
        ["5", "4", "3", "Vô số"],
        r"Phương trình là $|x - 1| + |x - 5| = 4$. Vì $|x - 1| + |5 - x| \ge |x - 1 + 5 - x| = 4$, dấu bằng khi "
        r"$1 \le x \le 5$. Có 5 số nguyên: 1, 2, 3, 4, 5.",
        lambda: sum(1 for x in range(-100, 100) if abs(x - 1) + abs(x - 5) == 4) == 5,
    ),
    Question(
        "ch03.b02.k03",
        r"Giá trị của biểu thức $\sqrt{7 + 4\sqrt{3}} - \sqrt{7 - 4\sqrt{3}}$ là",
        [r"$2\sqrt{3}$", "$4$", "$2$", r"$4\sqrt{3}$"],
        r"$7 \pm 4\sqrt{3} = (2 \pm \sqrt{3})^2$ nên biểu thức bằng $(2 + \sqrt{3}) - (2 - \sqrt{3}) = 2\sqrt{3}$.",
        lambda: close(math.sqrt(7 + 4 * math.sqrt(3)) - math.sqrt(7 - 4 * math.sqrt(3)), 2 * math.sqrt(3)),
    ),
    Question(
        "ch03.b02.k03",
        r"Giá trị của biểu thức $\sqrt{6 + 2\sqrt{5}} \cdot \left(\sqrt{5} - 1\right)$ là",
        ["$4$", "$6$", r"$2\sqrt{5}$", "$5$"],
        r"$6 + 2\sqrt{5} = (\sqrt{5} + 1)^2$ nên biểu thức bằng $(\sqrt{5} + 1)(\sqrt{5} - 1) = 5 - 1 = 4$.",
        lambda: close(math.sqrt(6 + 2 * math.sqrt(5)) * (math.sqrt(5) - 1), 4),
    ),
    Question(
        "ch03.b04.k02",
        r"Giá trị của tổng $S = \frac{1}{\sqrt{1} + \sqrt{2}} + \frac{1}{\sqrt{2} + \sqrt{3}} + \ldots + "
        r"\frac{1}{\sqrt{99} + \sqrt{100}}$ là",
        ["$9$", "$10$", "$99$", r"$\sqrt{99}$"],
        r"Trục căn thức ở mẫu: $\frac{1}{\sqrt{k} + \sqrt{k + 1}} = \sqrt{k + 1} - \sqrt{k}$. Cộng lại: "
        r"$S = \sqrt{100} - \sqrt{1} = 9$.",
        lambda: close(sum(1 / (math.sqrt(k) + math.sqrt(k + 1)) for k in range(1, 100)), 9),
    ),
    Question(
        "ch03.b04.k03",
        r"Cho $P = \left(\frac{\sqrt{x}}{\sqrt{x} - 1} - \frac{1}{x - \sqrt{x}}\right) : \left(\frac{1}{\sqrt{x} + 1} + "
        r"\frac{2}{x - 1}\right)$ với $x > 0, x \ne 1$. Giá trị của $P$ khi $x = 4$ là",
        [r"$\frac{3}{2}$", "$3$", r"$\frac{5}{2}$", "$2$"],
        r"Ngoặc thứ nhất bằng $\frac{x - 1}{\sqrt{x}(\sqrt{x} - 1)} = \frac{\sqrt{x} + 1}{\sqrt{x}}$, ngoặc thứ hai bằng "
        r"$\frac{\sqrt{x} + 1}{x - 1} = \frac{1}{\sqrt{x} - 1}$. Vậy $P = \frac{x - 1}{\sqrt{x}}$; với $x = 4$, "
        r"$P = \frac{3}{2}$.",
        lambda: (lambda s, x: close((s / (s - 1) - 1 / (x - s)) / (1 / (s + 1) + 2 / (x - 1)), 1.5))(2.0, 4.0),
    ),
    Question(
        "ch03.b04.k03",
        r"Có bao nhiêu số nguyên $x$ để biểu thức $A = \frac{\sqrt{x} + 3}{\sqrt{x} - 2}$ có giá trị nguyên?",
        ["3", "4", "2", "6"],
        r"$A = 1 + \frac{5}{\sqrt{x} - 2}$. Nếu $\sqrt{x}$ vô tỉ thì $A$ vô tỉ, nên $\sqrt{x} = n$ nguyên và "
        r"$n - 2 \in \{\pm 1; \pm 5\}$, $n \ge 0$: $n \in \{1; 3; 7\}$, tức $x \in \{1; 9; 49\}$.",
        lambda: [x for x in range(0, 10000) if (n := _isqrt_exact(x)) is not None and n != 2
                 and (n + 3) % (n - 2) == 0] == [1, 9, 49],
    ),
    Question(
        "ch03.b05.k04",
        r"Giá trị của biểu thức $\sqrt[3]{2 + \sqrt{5}} + \sqrt[3]{2 - \sqrt{5}}$ là",
        ["$1$", "$2$", r"$\sqrt[3]{4}$", "$0$"],
        r"Đặt $s$ là giá trị cần tìm, $a = \sqrt[3]{2 + \sqrt{5}}$, $b = \sqrt[3]{2 - \sqrt{5}}$: $a^3 + b^3 = 4$, "
        r"$ab = \sqrt[3]{4 - 5} = -1$. Từ $s^3 = a^3 + b^3 + 3abs$ có $s^3 + 3s - 4 = 0 \Leftrightarrow (s - 1)(s^2 + s "
        r"+ 4) = 0$, nên $s = 1$.",
        lambda: close(cbrt(2 + math.sqrt(5)) + cbrt(2 - math.sqrt(5)), 1),
    ),
    Question(
        "ch03.b05.k04",
        r"Số nghiệm của phương trình $\sqrt[3]{x + 1} = x + 1$ là",
        ["3", "2", "1", "0"],
        r"Đặt $t = \sqrt[3]{x + 1}$: $t = t^3 \Leftrightarrow t(t - 1)(t + 1) = 0$, nên $x + 1 \in \{0; 1; -1\}$, "
        r"tức $x \in \{-1; 0; -2\}$: 3 nghiệm.",
        lambda: [x for x in range(-50, 50) if close(cbrt(x + 1), x + 1)] == [-2, -1, 0],
    ),
    Question(
        "ch03.b07.k02",
        r"Cho $x = \sqrt{3 + 2\sqrt{2}} - \sqrt{3 - 2\sqrt{2}}$. Giá trị của $x^2 + 2x$ là",
        ["$8$", "$4$", "$6$", "$2$"],
        r"$3 \pm 2\sqrt{2} = (\sqrt{2} \pm 1)^2$ nên $x = (\sqrt{2} + 1) - (\sqrt{2} - 1) = 2$ và $x^2 + 2x = 8$.",
        lambda: (lambda x: close(x * x + 2 * x, 8))(math.sqrt(3 + 2 * math.sqrt(2)) - math.sqrt(3 - 2 * math.sqrt(2))),
    ),
    # ── Chương 4: Hệ thức lượng trong tam giác vuông ──
    Question(
        "ch04.b01.k03",
        r"Giá trị của $A = \sin^2 10^\circ + \sin^2 20^\circ + \sin^2 30^\circ + \ldots + \sin^2 80^\circ$ là",
        ["$4$", "$8$", r"$\frac{9}{2}$", r"$\frac{7}{2}$"],
        r"$\sin(90^\circ - \alpha) = \cos\alpha$ nên ghép $\sin^2 10^\circ + \sin^2 80^\circ = \sin^2 10^\circ + "
        r"\cos^2 10^\circ = 1$, tương tự các cặp $(20^\circ, 70^\circ), (30^\circ, 60^\circ), (40^\circ, 50^\circ)$. "
        r"Vậy $A = 4$.",
        lambda: close(sum(math.sin(math.radians(10 * k)) ** 2 for k in range(1, 9)), 4),
    ),
    Question(
        "ch04.b01.k03",
        r"Cho góc nhọn $\alpha$ có $\tan\alpha = 2$. Giá trị của $\frac{\sin\alpha + \cos\alpha}{\sin\alpha - "
        r"\cos\alpha}$ là",
        ["$3$", r"$\frac{1}{3}$", "$-3$", "$2$"],
        r"Chia tử và mẫu cho $\cos\alpha > 0$: $\frac{\tan\alpha + 1}{\tan\alpha - 1} = \frac{3}{1} = 3$.",
        lambda: (lambda a: close((math.sin(a) + math.cos(a)) / (math.sin(a) - math.cos(a)), 3))(math.atan(2)),
    ),
    Question(
        "ch04.b02.k03",
        r"Hai bạn đứng cùng phía của một tòa nhà, trên cùng một đường thẳng đi qua chân tòa nhà, cách nhau 20 m. Bạn ở "
        r"xa nhìn đỉnh tòa nhà dưới góc $30^\circ$, bạn ở gần nhìn dưới góc $45^\circ$ so với phương ngang (bỏ qua chiều "
        r"cao của mắt). Chiều cao của tòa nhà xấp xỉ",
        ["27,3 m", "20,0 m", "34,6 m", "14,6 m"],
        r"Gọi chiều cao là $h$: khoảng cách đến chân nhà là $\frac{h}{\tan 30^\circ} = h\sqrt{3}$ và "
        r"$\frac{h}{\tan 45^\circ} = h$. Do đó $h\sqrt{3} - h = 20$, $h = \frac{20}{\sqrt{3} - 1} = 10(\sqrt{3} + 1) "
        r"\approx 27{,}3$ m.",
        lambda: (lambda h: close(h / math.tan(math.radians(30)) - h / math.tan(math.radians(45)), 20)
                 and round(h, 1) == 27.3)(10 * (math.sqrt(3) + 1)),
    ),
    Question(
        "ch04.b02.k03",
        r"Một chiếc thang dài 4 m được coi là an toàn khi góc giữa thang và mặt đất từ $60^\circ$ đến $70^\circ$. "
        r"Khoảng cách nào sau đây từ chân thang đến chân tường là an toàn?",
        ["1,5 m", "1,2 m", "2,2 m", "2,5 m"],
        r"Khoảng cách là $4\cos\alpha$ với $60^\circ \le \alpha \le 70^\circ$, tức từ $4\cos 70^\circ \approx 1{,}37$ m "
        r"đến $4\cos 60^\circ = 2$ m. Chỉ 1,5 m nằm trong khoảng này.",
        lambda: [d for d in (1.5, 1.2, 2.2, 2.5)
                 if 4 * math.cos(math.radians(70)) <= d <= 4 * math.cos(math.radians(60)) + 1e-12] == [1.5],
    ),
    Question(
        "ch04.b04.k02",
        r"Cho tam giác $ABC$ vuông tại $A$, đường cao $AH$ với $BH = 4$ cm, $CH = 9$ cm. Giá trị của $\tan B$ là",
        [r"$\frac{3}{2}$", r"$\frac{2}{3}$", r"$\frac{6}{13}$", r"$\frac{4}{9}$"],
        r"$\widehat{BAH} = \widehat{C}$ (cùng phụ $\widehat{B}$) nên $\tan B = \frac{AH}{BH}$ và $\tan C = \frac{AH}{CH}$; "
        r"$\tan B \cdot \tan C = 1$ cho $AH^2 = BH \cdot CH = 36$, $AH = 6$. Vậy $\tan B = \frac{6}{4} = \frac{3}{2}$.",
        lambda: (lambda ah: close(ah / 4 * (ah / 9), 1) and close(ah / 4, 1.5))(math.sqrt(36)),
    ),
    Question(
        "ch04.b04.k02",
        r"Cho tam giác $ABC$ có $AB = 6$ cm, $\widehat{B} = 60^\circ$, $\widehat{C} = 45^\circ$. Độ dài cạnh $AC$ là",
        [r"$3\sqrt{6}$ cm", r"$3\sqrt{2}$ cm", r"$6\sqrt{2}$ cm", r"$2\sqrt{6}$ cm"],
        r"Kẻ đường cao $AH$: $AH = AB\sin 60^\circ = 3\sqrt{3}$ cm. Trong tam giác $AHC$ vuông tại $H$: "
        r"$AC = \frac{AH}{\sin 45^\circ} = 3\sqrt{3} \cdot \sqrt{2} = 3\sqrt{6}$ cm.",
        lambda: close(6 * math.sin(math.radians(60)) / math.sin(math.radians(45)), 3 * math.sqrt(6)),
    ),
    # ── Chương 5: Đường tròn ──
    Question(
        "ch05.b03.k01",
        r"Đường tròn $(O; 6\text{ cm})$ có dây $AB = 6\sqrt{3}$ cm. Độ dài cung nhỏ $AB$ là",
        [r"$4\pi$ cm", r"$2\pi$ cm", r"$8\pi$ cm", r"$6\pi$ cm"],
        r"Gọi $H$ là trung điểm $AB$: $\sin\widehat{AOH} = \frac{3\sqrt{3}}{6} = \frac{\sqrt{3}}{2}$, nên "
        r"$\widehat{AOB} = 120^\circ$. Độ dài cung nhỏ $AB$ là $\frac{\pi \cdot 6 \cdot 120}{180} = 4\pi$ cm.",
        lambda: (lambda t: close(t, 2 * math.pi / 3) and close(6 * t, 4 * math.pi))(2 * math.asin(3 * math.sqrt(3) / 6)),
    ),
    Question(
        "ch05.b03.k02",
        r"Cho hai đường tròn đồng tâm. Một dây của đường tròn lớn tiếp xúc với đường tròn nhỏ và có độ dài 10 cm. "
        r"Diện tích hình vành khuyên giới hạn bởi hai đường tròn là",
        [r"$25\pi$ cm²", r"$100\pi$ cm²", r"$50\pi$ cm²", r"$10\pi$ cm²"],
        r"Bán kính nhỏ $r$ vuông góc với dây tại trung điểm, nên $R^2 = r^2 + 5^2$. Diện tích vành khuyên "
        r"$\pi(R^2 - r^2) = 25\pi$ cm², không phụ thuộc $r$.",
        lambda: all(close(math.pi * ((r * r + 25) - r * r), 25 * math.pi) for r in (1, 2.5, 7)),
    ),
    Question(
        "ch05.b03.k02",
        r"Một hình quạt tròn có bán kính 12 cm và diện tích $24\pi$ cm². Độ dài cung của hình quạt đó là",
        [r"$4\pi$ cm", r"$2\pi$ cm", r"$6\pi$ cm", r"$8\pi$ cm"],
        r"$S = \frac{\pi R^2 n}{360} = 24\pi$ cho $n = 60^\circ$; độ dài cung $l = \frac{\pi R n}{180} = 4\pi$ cm "
        r"(hoặc dùng $S = \frac{lR}{2}$).",
        lambda: (lambda n: close(math.pi * 144 * n / 360, 24 * math.pi) and close(math.pi * 12 * n / 180, 4 * math.pi))(60),
    ),
    Question(
        "ch05.b05.k03",
        r"Từ điểm $A$ nằm ngoài đường tròn $(O; 3\text{ cm})$ với $OA = 5$ cm, kẻ hai tiếp tuyến $AB, AC$ ($B, C$ là "
        r"tiếp điểm). Độ dài $BC$ là",
        [r"$\frac{24}{5}$ cm", r"$\frac{12}{5}$ cm", "4 cm", "6 cm"],
        r"$AB = \sqrt{5^2 - 3^2} = 4$ cm. $OA$ là trung trực của $BC$; gọi $H = OA \cap BC$ thì "
        r"$BH = \frac{AB \cdot OB}{OA} = \frac{12}{5}$, nên $BC = \frac{24}{5}$ cm.",
        lambda: (lambda ab: close(2 * ab * 3 / 5, 24 / 5))(math.sqrt(25 - 9)),
    ),
    Question(
        "ch05.b05.k03",
        r"Từ điểm $M$ nằm ngoài đường tròn $(O; 5\text{ cm})$ kẻ hai tiếp tuyến $MA, MB$ với $\widehat{AMB} = 60^\circ$. "
        r"Chu vi tam giác $MAB$ là",
        [r"$15\sqrt{3}$ cm", r"$10\sqrt{3}$ cm", "15 cm", r"$5\sqrt{3}$ cm"],
        r"$MA = MB$ và $\widehat{AMB} = 60^\circ$ nên tam giác $MAB$ đều. $MO$ là phân giác: "
        r"$MA = \frac{OA}{\tan 30^\circ} = 5\sqrt{3}$ cm. Chu vi $15\sqrt{3}$ cm.",
        lambda: close(3 * 5 / math.tan(math.radians(30)), 15 * math.sqrt(3)),
    ),
    Question(
        "ch05.b06.k01",
        r"Hai đường tròn $(O; 5\text{ cm})$ và $(O'; 3\text{ cm})$ cắt nhau tại $A$ và $B$ với $AB = 6$ cm. "
        r"Độ dài $OO'$ là",
        ["4 cm", "8 cm", "7 cm", "5 cm"],
        r"$OO'$ là trung trực của $AB$, cắt $AB$ tại trung điểm $H$, $AH = 3$ cm. $OH = \sqrt{25 - 9} = 4$ cm, "
        r"$O'H = \sqrt{9 - 9} = 0$ (tức $O' \equiv H$). Vậy $OO' = 4$ cm.",
        lambda: close(math.sqrt(25 - 9) + math.sqrt(9 - 9), 4),
    ),
    Question(
        "ch05.b06.k01",
        r"Hai đường tròn $(O; 4\text{ cm})$ và $(O'; 1\text{ cm})$ tiếp xúc ngoài. Một tiếp tuyến chung ngoài tiếp xúc "
        r"với hai đường tròn tại $A$ và $B$. Độ dài $AB$ là",
        ["4 cm", "5 cm", "3 cm", r"$2\sqrt{5}$ cm"],
        r"$OO' = 4 + 1 = 5$ cm. $OA$ và $O'B$ cùng vuông góc với $AB$ nên $AB^2 = OO'^2 - (OA - O'B)^2 = 25 - 9 = 16$, "
        r"$AB = 4$ cm.",
        lambda: close(math.sqrt(5 ** 2 - (4 - 1) ** 2), 4),
    ),
    Question(
        "ch05.b08.k03",
        r"Cho tam giác đều cạnh 6 cm nội tiếp một đường tròn. Diện tích phần hình tròn nằm ngoài tam giác là",
        [r"$12\pi - 9\sqrt{3}$ cm²", r"$12\pi - 18\sqrt{3}$ cm²", r"$36\pi - 9\sqrt{3}$ cm²", r"$9\pi - 9\sqrt{3}$ cm²"],
        r"Bán kính đường tròn ngoại tiếp tam giác đều cạnh $a$ là $\frac{a\sqrt{3}}{3} = 2\sqrt{3}$ cm, diện tích hình "
        r"tròn $12\pi$ cm². Diện tích tam giác $\frac{36\sqrt{3}}{4} = 9\sqrt{3}$ cm². Phần cần tìm: $12\pi - 9\sqrt{3}$ cm².",
        lambda: close(math.pi * (6 * math.sqrt(3) / 3) ** 2 - 36 * math.sqrt(3) / 4, 12 * math.pi - 9 * math.sqrt(3)),
    ),
    # ── Chương 6: Hàm số y = ax² (a ≠ 0). Phương trình bậc hai một ẩn ──
    Question(
        "ch07.b01.k04",
        r"Quãng đường rơi tự do của một vật được tính bởi $s = 5t^2$ ($s$ tính bằng mét, $t$ tính bằng giây). Thả một "
        r"vật từ độ cao 180 m. Trong giây cuối cùng trước khi chạm đất, vật rơi được",
        ["55 m", "45 m", "5 m", "125 m"],
        r"$5t^2 = 180 \Rightarrow t = 6$ s. Sau 5 s vật rơi được $5 \cdot 25 = 125$ m, nên trong giây cuối vật rơi "
        r"$180 - 125 = 55$ m.",
        lambda: math.sqrt(180 / 5) == 6 and 180 - 5 * 5 ** 2 == 55,
    ),
    Question(
        "ch07.b01.k02",
        r"Đường thẳng $y = 2x + 3$ cắt parabol $y = x^2$ tại hai điểm $A$ và $B$. Diện tích tam giác $OAB$ ($O$ là gốc "
        r"tọa độ) là",
        ["6", "12", "3", "8"],
        r"$x^2 = 2x + 3 \Leftrightarrow x = -1$ hoặc $x = 3$, nên $A(-1; 1)$, $B(3; 9)$. Đường thẳng cắt $Oy$ tại "
        r"$(0; 3)$, nên $S = \frac{1}{2} \cdot 3 \cdot (1 + 3) = 6$.",
        lambda: (lambda xs: close(abs(xs[0] * xs[1] ** 2 - xs[1] * xs[0] ** 2) / 2, 6))(roots2(1, -2, -3)),
    ),
    Question(
        "ch07.b02.k02",
        r"Biết phương trình $x^2 - 2(m + 1)x + m^2 + 3 = 0$ có nghiệm kép. Nghiệm kép đó bằng",
        ["$2$", "$1$", "$-2$", "$4$"],
        r"$\Delta' = (m + 1)^2 - (m^2 + 3) = 2m - 2 = 0 \Leftrightarrow m = 1$. Nghiệm kép $x = m + 1 = 2$.",
        lambda: [m for m in range(-20, 21) if (m + 1) ** 2 - (m * m + 3) == 0] == [1] and roots2(1, -4, 4) == [2],
    ),
    Question(
        "ch07.b02.k02",
        r"Số nghiệm của phương trình $(x^2 - 2x)^2 - 2(x^2 - 2x) - 3 = 0$ là",
        ["3", "4", "2", "1"],
        r"Đặt $t = x^2 - 2x$: $t^2 - 2t - 3 = 0 \Leftrightarrow t = 3$ hoặc $t = -1$. $x^2 - 2x = 3$ cho $x = 3$, "
        r"$x = -1$; $x^2 - 2x = -1$ cho $x = 1$. Có 3 nghiệm.",
        lambda: sorted({round(x, 9) for t in roots2(1, -2, -3) for x in roots2(1, -2, -t)}) == [-1, 1, 3],
    ),
    Question(
        "ch07.b02.k04",
        r"Một mảnh đất hình chữ nhật có diện tích 360 m². Nếu tăng chiều rộng 2 m và giảm chiều dài 6 m thì diện tích "
        r"không đổi. Chu vi mảnh đất là",
        ["92 m", "76 m", "84 m", "100 m"],
        r"Gọi chiều rộng $x$, chiều dài $\frac{360}{x}$: $(x + 2)\left(\frac{360}{x} - 6\right) = 360 "
        r"\Leftrightarrow x^2 + 2x - 120 = 0$, $x = 10$. Chiều dài 36 m, chu vi $2(10 + 36) = 92$ m.",
        lambda: [w for w in range(1, 361) if 360 % w == 0 and (w + 2) * (360 // w - 6) == 360] == [10],
    ),
    Question(
        "ch07.b04.k02",
        r"Gọi $x_1, x_2$ là hai nghiệm của phương trình $x^2 - 5x + 3 = 0$. Giá trị của $x_1^3 + x_2^3$ là",
        ["80", "125", "98", "35"],
        r"Theo định lí Viète: $x_1 + x_2 = 5$, $x_1x_2 = 3$. $x_1^3 + x_2^3 = (x_1 + x_2)^3 - 3x_1x_2(x_1 + x_2) = "
        r"125 - 45 = 80$.",
        lambda: close(sum(x ** 3 for x in roots2(1, -5, 3)), 80),
    ),
    Question(
        "ch07.b04.k02",
        r"Giá trị của $m$ để phương trình $x^2 - 2x + m - 1 = 0$ có hai nghiệm $x_1, x_2$ thỏa mãn $x_1^2 + x_2^2 = 10$ là",
        ["$m = -2$", "$m = 2$", "$m = -3$", "$m = 3$"],
        r"Cần $\Delta' = 2 - m \ge 0$. Viète: $x_1 + x_2 = 2$, $x_1x_2 = m - 1$, nên $4 - 2(m - 1) = 10 "
        r"\Leftrightarrow m = -2$ (thỏa mãn).",
        lambda: [m for m in range(-20, 21) if len(r := roots2(1, -2, m - 1)) == 2 and close(sum(x * x for x in r), 10)]
        == [-2],
    ),
    Question(
        "ch07.b04.k02",
        r"Tổng các giá trị của $m$ để phương trình $x^2 - (m + 2)x + m + 1 = 0$ có hai nghiệm phân biệt $x_1, x_2$ "
        r"thỏa mãn $x_1 = 2x_2$ là",
        [r"$\frac{1}{2}$", "$1$", r"$-\frac{1}{2}$", r"$\frac{3}{2}$"],
        r"$a + b + c = 0$ nên hai nghiệm là $1$ và $m + 1$, phân biệt khi $m \ne 0$. $1 = 2(m + 1)$ cho "
        r"$m = -\frac{1}{2}$; $m + 1 = 2$ cho $m = 1$. Tổng $\frac{1}{2}$.",
        lambda: sum(m for m in (F(k, 4) for k in range(-40, 41))
                    if m != 0 and (1 == 2 * (m + 1) or m + 1 == 2)) == F(1, 2),
    ),
    Question(
        "ch07.b05.k01",
        r"Một ô tô đi quãng đường 120 km với vận tốc dự định. Đi được nửa quãng đường, xe nghỉ 12 phút; để đến đúng giờ, "
        r"xe tăng vận tốc thêm 10 km/h trên nửa quãng đường còn lại. Vận tốc dự định là",
        ["50 km/h", "60 km/h", "40 km/h", "45 km/h"],
        r"$\frac{60}{v} - \frac{60}{v + 10} = \frac{1}{5} \Leftrightarrow v^2 + 10v - 3000 = 0$, nghiệm dương "
        r"$v = 50$ km/h.",
        lambda: [v for v in range(1, 200) if F(60, v) - F(60, v + 10) == F(1, 5)] == [50],
    ),
    Question(
        "ch07.b05.k01",
        r"Một nhóm bạn dự định chia đều 360 cuốn vở. Do có 4 bạn vắng nên mỗi bạn có mặt nhận thêm 3 cuốn. "
        r"Số bạn trong nhóm lúc đầu là",
        ["24", "20", "30", "28"],
        r"$\frac{360}{n - 4} - \frac{360}{n} = 3 \Leftrightarrow n^2 - 4n - 480 = 0$, nghiệm dương $n = 24$.",
        lambda: [n for n in range(5, 400) if F(360, n - 4) - F(360, n) == 3] == [24],
    ),
    Question(
        "ch07.b07.k03",
        r"Đường thẳng $y = mx + 1$ cắt parabol $y = x^2$ tại hai điểm có hoành độ $x_1, x_2$ thỏa mãn "
        r"$|x_1 - x_2| = 2\sqrt{2}$ khi",
        [r"$m = \pm 2$", "$m = 2$", "$m = 4$", r"$m = \pm 4$"],
        r"$x^2 - mx - 1 = 0$ luôn có hai nghiệm ($ac < 0$). $(x_1 - x_2)^2 = (x_1 + x_2)^2 - 4x_1x_2 = m^2 + 4 = 8$, "
        r"nên $m = \pm 2$.",
        lambda: [m for m in range(-10, 11) if close(abs(r[1] - r[0]) if len(r := roots2(1, -m, -1)) == 2 else -1,
                                                    2 * math.sqrt(2))] == [-2, 2],
    ),
    Question(
        "ch07.b07.k03",
        r"Gọi $x_1, x_2$ là hai nghiệm của phương trình $x^2 - mx + m - 2 = 0$. Giá trị nhỏ nhất của $x_1^2 + x_2^2$ là",
        ["$3$", "$4$", "$2$", "$0$"],
        r"$\Delta = m^2 - 4m + 8 = (m - 2)^2 + 4 > 0$ với mọi $m$. $x_1^2 + x_2^2 = m^2 - 2(m - 2) = (m - 1)^2 + 3 \ge 3$, "
        r"dấu bằng khi $m = 1$.",
        lambda: close(min(sum(x * x for x in roots2(1, -m, m - 2)) for m in (k / 100 for k in range(-500, 501))), 3),
    ),
    # ── Chương 7: Tần số và tần số tương đối ──
    Question(
        "ch08.b02.k01",
        r"Khảo sát 40 học sinh về số anh chị em ruột, tần số tương đối của các giá trị 0, 1, 2, 3 lần lượt là 15%, 45%, "
        r"30%, 10%. Khảo sát thêm 10 học sinh, ai cũng có đúng 1 anh chị em. Tần số tương đối của giá trị 1 trong cả "
        r"50 học sinh là",
        ["56%", "55%", "45%", "50%"],
        r"Lúc đầu có $40 \cdot 45\% = 18$ học sinh có 1 anh chị em; sau khi thêm là $28$ trên $50$ học sinh, "
        r"tức $\frac{28}{50} = 56\%$.",
        lambda: F(40 * 45, 100) == 18 and F(18 + 10, 50) == F(56, 100),
    ),
    Question(
        "ch08.b04.k01",
        r"Thời gian tự học (phút) của một nhóm học sinh được ghép nhóm: $[0; 10)$ có 5 bạn, $[10; 20)$ có 13 bạn, "
        r"$[20; 30)$ có $x$ bạn, $[30; 40)$ có 7 bạn. Biết tần số tương đối của nhóm $[20; 30)$ là 37,5%. Giá trị của "
        r"$x$ là",
        ["15", "10", "12", "9"],
        r"$\frac{x}{25 + x} = \frac{3}{8} \Leftrightarrow 8x = 75 + 3x \Leftrightarrow x = 15$.",
        lambda: [x for x in range(0, 200) if F(x, 25 + x) == F(375, 1000)] == [15],
    ),
    # ── Chương 8: Xác suất ──
    Question(
        "ch09.b02.k01",
        r"Gieo đồng thời hai con xúc xắc cân đối. Xác suất để tổng số chấm xuất hiện là một số nguyên tố là",
        [r"$\frac{5}{12}$", r"$\frac{1}{3}$", r"$\frac{7}{18}$", r"$\frac{1}{2}$"],
        r"Có 36 kết quả. Tổng là 2, 3, 5, 7, 11 lần lượt có 1, 2, 4, 6, 2 kết quả: 15 kết quả thuận lợi. "
        r"Xác suất $\frac{15}{36} = \frac{5}{12}$.",
        lambda: F(sum(1 for a in range(1, 7) for b in range(1, 7) if a + b in (2, 3, 5, 7, 11)), 36) == F(5, 12),
    ),
    Question(
        "ch09.b02.k01",
        r"Chọn ngẫu nhiên một số tự nhiên có hai chữ số. Xác suất để số đó chia hết cho 3 nhưng không chia hết cho 9 là",
        [r"$\frac{2}{9}$", r"$\frac{1}{3}$", r"$\frac{1}{9}$", r"$\frac{1}{4}$"],
        r"Có 90 số. Số chia hết cho 3: 30 số (12 đến 99); chia hết cho 9: 10 số. Thuận lợi: 20 số, xác suất "
        r"$\frac{20}{90} = \frac{2}{9}$.",
        lambda: F(sum(1 for n in range(10, 100) if n % 3 == 0 and n % 9 != 0), 90) == F(2, 9),
    ),
    Question(
        "ch09.b04.k02",
        r"Một hộp có 3 viên bi đỏ và 2 viên bi xanh. Lấy lần lượt hai viên bi, không hoàn lại. Xác suất để hai viên bi "
        r"lấy ra khác màu là",
        [r"$\frac{3}{5}$", r"$\frac{2}{5}$", r"$\frac{6}{25}$", r"$\frac{12}{25}$"],
        r"Không gian mẫu có $5 \cdot 4 = 20$ kết quả. Khác màu: đỏ trước xanh sau $3 \cdot 2 = 6$, xanh trước đỏ sau "
        r"$2 \cdot 3 = 6$, tổng 12. Xác suất $\frac{12}{20} = \frac{3}{5}$.",
        lambda: F(sum(1 for a, b in itertools.permutations("DDDXX", 2) if a != b), 20) == F(3, 5),
    ),
    # ── Chương 9: Đường tròn ngoại tiếp và đường tròn nội tiếp ──
    Question(
        "ch10.b01.k03",
        r"Tam giác $ABC$ nội tiếp đường tròn $(O)$ có $\widehat{BAC} = 70^\circ$. Số đo góc $\widehat{OBC}$ là",
        [r"$20^\circ$", r"$30^\circ$", r"$40^\circ$", r"$10^\circ$"],
        r"Góc ở tâm $\widehat{BOC} = 2\widehat{BAC} = 140^\circ$ (tam giác nhọn tại $A$). Tam giác $OBC$ cân tại $O$ nên "
        r"$\widehat{OBC} = \frac{180^\circ - 140^\circ}{2} = 20^\circ$.",
        lambda: (180 - 2 * 70) / 2 == 20,
    ),
    Question(
        "ch10.b01.k03",
        r"Tam giác $ABC$ nội tiếp đường tròn $(O; 4\text{ cm})$ có $\widehat{BAC} = 30^\circ$. Độ dài $BC$ là",
        ["4 cm", r"$4\sqrt{3}$ cm", "2 cm", "8 cm"],
        r"$\widehat{BOC} = 2 \cdot 30^\circ = 60^\circ$, tam giác $OBC$ cân có góc $60^\circ$ nên đều: "
        r"$BC = OB = 4$ cm.",
        lambda: close(2 * 4 * math.sin(math.radians(60) / 2), 4),
    ),
    Question(
        "ch10.b02.k04",
        r"Tam giác vuông có hai cạnh góc vuông 6 cm và 8 cm. Bán kính đường tròn nội tiếp tam giác là",
        ["2 cm", "5 cm", "3 cm", "4 cm"],
        r"Cạnh huyền 10 cm, diện tích 24 cm², nửa chu vi 12 cm. $S = p \cdot r$ cho $r = \frac{24}{12} = 2$ cm.",
        lambda: F(6 * 8, 2) / F(6 + 8 + 10, 2) == 2,
    ),
    Question(
        "ch10.b02.k02",
        r"Một tam giác đều có bán kính đường tròn ngoại tiếp bằng 4 cm. Diện tích tam giác đó là",
        [r"$12\sqrt{3}$ cm²", r"$48\sqrt{3}$ cm²", r"$6\sqrt{3}$ cm²", r"$24\sqrt{3}$ cm²"],
        r"$R = \frac{a\sqrt{3}}{3} = 4$ cho $a = 4\sqrt{3}$ cm. Diện tích $\frac{a^2\sqrt{3}}{4} = \frac{48\sqrt{3}}{4} "
        r"= 12\sqrt{3}$ cm².",
        lambda: (lambda a: close(a * math.sqrt(3) / 3, 4) and close(a * a * math.sqrt(3) / 4, 12 * math.sqrt(3)))(
            4 * math.sqrt(3)),
    ),
    Question(
        "ch10.b04.k01",
        r"Tứ giác $ABCD$ nội tiếp đường tròn có $\widehat{A} - \widehat{C} = 40^\circ$ và $\widehat{B} = 2\widehat{D}$. "
        r"Số đo góc $\widehat{A}$ là",
        [r"$110^\circ$", r"$70^\circ$", r"$120^\circ$", r"$100^\circ$"],
        r"Tứ giác nội tiếp: $\widehat{A} + \widehat{C} = 180^\circ$, kết hợp $\widehat{A} - \widehat{C} = 40^\circ$ "
        r"cho $\widehat{A} = 110^\circ$ (và $\widehat{B} = 120^\circ$, $\widehat{D} = 60^\circ$).",
        lambda: solve2(1, 1, 180, 1, -1, 40) == (110, 70) and solve2(1, 1, 180, 1, -2, 0) == (120, 60),
    ),
    Question(
        "ch10.b04.k01",
        r"Cho tam giác nhọn $ABC$, các đường cao $BD$ và $CE$ cắt nhau tại $H$. Trong sáu điểm $A, B, C, D, E, H$ có "
        r"bao nhiêu bộ bốn điểm là bốn đỉnh của một tứ giác nội tiếp?",
        ["2", "1", "3", "4"],
        r"$ADHE$ nội tiếp vì $\widehat{ADH} + \widehat{AEH} = 180^\circ$; $BCDE$ nội tiếp vì $D, E$ cùng nhìn $BC$ dưới "
        r"góc vuông. Các bộ còn lại hoặc có ba điểm thẳng hàng ($A, E, B$; $A, D, C$; $B, H, D$; $C, H, E$) hoặc không "
        r"cùng nằm trên một đường tròn ($H$ nằm trong tam giác $ABC$).",
        _check_two_altitudes,
    ),
    Question(
        "ch10.b05.k01",
        r"Một đa giác đều có 20 đường chéo. Số đo mỗi góc trong của đa giác đó là",
        [r"$135^\circ$", r"$120^\circ$", r"$140^\circ$", r"$144^\circ$"],
        r"Đa giác $n$ cạnh có $\frac{n(n - 3)}{2}$ đường chéo: $n(n - 3) = 40 \Rightarrow n = 8$. Mỗi góc trong "
        r"$\frac{(8 - 2) \cdot 180^\circ}{8} = 135^\circ$.",
        lambda: [n for n in range(3, 100) if n * (n - 3) // 2 == 20] == [8] and (8 - 2) * 180 / 8 == 135,
    ),
    # ── Chương 10: Một số hình khối trong thực tiễn ──
    Question(
        "ch11.b01.k03",
        r"Một hình nón có bán kính đáy 3 cm và diện tích xung quanh $15\pi$ cm². Thể tích hình nón là",
        [r"$12\pi$ cm³", r"$15\pi$ cm³", r"$36\pi$ cm³", r"$45\pi$ cm³"],
        r"$S_{xq} = \pi r l = 15\pi$ cho $l = 5$ cm, chiều cao $h = \sqrt{25 - 9} = 4$ cm. "
        r"$V = \frac{1}{3}\pi r^2 h = 12\pi$ cm³.",
        lambda: close(math.pi * 9 * math.sqrt(5 ** 2 - 3 ** 2) / 3, 12 * math.pi) and close(math.pi * 3 * 5, 15 * math.pi),
    ),
    Question(
        "ch11.b01.k04",
        r"Quay tam giác vuông có hai cạnh góc vuông 3 cm và 4 cm một vòng quanh cạnh huyền. Thể tích hình tạo thành là",
        [r"$\frac{48\pi}{5}$ cm³", r"$12\pi$ cm³", r"$16\pi$ cm³", r"$\frac{96\pi}{5}$ cm³"],
        r"Hình tạo thành gồm hai hình nón chung đáy, bán kính đáy là đường cao ứng với cạnh huyền $r = \frac{3 \cdot 4}{5} "
        r"= \frac{12}{5}$ cm, tổng hai chiều cao bằng cạnh huyền 5 cm. $V = \frac{1}{3}\pi r^2 \cdot 5 = "
        r"\frac{48\pi}{5}$ cm³.",
        lambda: close(math.pi * (12 / 5) ** 2 * 5 / 3, 48 * math.pi / 5),
    ),
    Question(
        "ch11.b04.k03",
        r"Một cốc hình trụ có bán kính đáy 3 cm, chiều cao 12 cm, đang chứa nước cao 8 cm. Thả vào cốc 4 viên bi sắt "
        r"hình cầu bán kính 1,5 cm (chìm hoàn toàn). Mực nước trong cốc lúc này cao",
        ["10 cm", "9 cm", "12 cm", "11 cm"],
        r"Thể tích 4 viên bi: $4 \cdot \frac{4}{3}\pi \cdot 1{,}5^3 = 18\pi$ cm³. Nước dâng thêm "
        r"$\frac{18\pi}{\pi \cdot 3^2} = 2$ cm, mực nước cao 10 cm (chưa tràn cốc).",
        lambda: close(8 + 4 * 4 / 3 * math.pi * 1.5 ** 3 / (math.pi * 9), 10),
    ),
    Question(
        "ch11.b02.k04",
        r"Một quả bóng hình cầu đặt vừa khít trong một hộp hình lập phương cạnh 20 cm. Tỉ số giữa thể tích quả bóng và "
        r"thể tích hộp là",
        [r"$\frac{\pi}{6}$", r"$\frac{\pi}{4}$", r"$\frac{\pi}{3}$", r"$\frac{2\pi}{3}$"],
        r"Bán kính bóng bằng nửa cạnh hộp, $R = 10$ cm. $\frac{\frac{4}{3}\pi \cdot 10^3}{20^3} = \frac{\pi}{6}$.",
        lambda: close(4 / 3 * math.pi * 10 ** 3 / 20 ** 3, math.pi / 6),
    ),
    Question(
        "ch11.b02.k03",
        r"Một hình cầu nằm vừa khít trong một hình trụ (tiếp xúc hai đáy và mặt xung quanh). Tỉ số giữa diện tích mặt "
        r"cầu và diện tích xung quanh của hình trụ là",
        ["$1$", r"$\frac{2}{3}$", r"$\frac{1}{2}$", r"$\frac{3}{2}$"],
        r"Hình trụ có bán kính đáy $R$ và chiều cao $2R$: $S_{xq} = 2\pi R \cdot 2R = 4\pi R^2$, bằng diện tích mặt cầu. "
        r"Tỉ số bằng 1.",
        lambda: all(close(4 * math.pi * r * r / (2 * math.pi * r * 2 * r), 1) for r in (1, 2.5, 7)),
    ),
    # ── Ôn tập cuối năm ──
    Question(
        "ch13.b01.k02",
        r"Cho hai số dương $x, y$ thỏa mãn $x + y = 1$. Giá trị nhỏ nhất của $\left(1 + \frac{1}{x}\right)"
        r"\left(1 + \frac{1}{y}\right)$ là",
        ["$9$", "$8$", "$4$", "$5$"],
        r"Khai triển: $1 + \frac{x + y}{xy} + \frac{1}{xy} = 1 + \frac{2}{xy}$. Vì $xy \le \frac{(x + y)^2}{4} = "
        r"\frac{1}{4}$ nên biểu thức $\ge 1 + 8 = 9$, dấu bằng khi $x = y = \frac{1}{2}$.",
        lambda: min((1 + 1 / F(k, 100)) * (1 + 1 / (1 - F(k, 100))) for k in range(1, 100)) == 9,
    ),
    Question(
        "ch13.b01.k02",
        r"Trên parabol $y = x^2$ lấy hai điểm $A, B$ có hoành độ lần lượt là $-1$ và $2$. Điểm $C(0; c)$ thẳng hàng với "
        r"$A$ và $B$ khi",
        ["$c = 2$", "$c = 1$", "$c = 3$", "$c = -2$"],
        r"$A(-1; 1)$, $B(2; 4)$. Đường thẳng $AB$: $y = ax + b$ với $-a + b = 1$, $2a + b = 4$, nên $a = 1, b = 2$. "
        r"$C$ thuộc $AB$ khi $c = 2$.",
        lambda: solve2(-1, 1, 1, 2, 1, 4) == (1, 2),
    ),
]


def _chapters() -> dict[str, str]:
    data = json.loads(CURRICULUM.read_text(encoding="utf-8"))
    return {f"ch{i:02}": chapter["name"] for i, chapter in enumerate(data["chapters"], 1)}


def _knowledge() -> dict[str, str]:
    data = json.loads(CURRICULUM.read_text(encoding="utf-8"))
    result = {}
    for ci, chapter in enumerate(data["chapters"], 1):
        for li, lesson in enumerate(chapter.get("lessons") or [], 1):
            for ki, item in enumerate(lesson.get("knowledge") or [], 1):
                index = item.get("index") or ki
                result[f"ch{ci:02}.b{li:02}.k{index:02}"] = (lesson["name"], item["name"])
    return result


def check() -> None:
    knowledge = _knowledge()
    errors = []
    for number, q in enumerate(QUESTIONS, 1):
        if q.knowledge not in knowledge:
            errors.append(f"#{number}: unknown knowledge node {q.knowledge}")
        if len(q.options) != 4 or len(set(q.options)) != 4:
            errors.append(f"#{number}: needs four different options")
        try:
            ok = q.check()
        except Exception as error:  # noqa: BLE001 - report every failing check
            errors.append(f"#{number}: check raised {error!r}")
            continue
        if not ok:
            errors.append(f"#{number} ({q.knowledge}): answer check failed")
    if errors:
        raise SystemExit("\n".join(errors))
    print(f"{len(QUESTIONS)} questions checked")


def _numbered() -> list[tuple[str, int, Question, list[dict]]]:
    """(chapter, number in chapter, question, options with the key moved to A/B/C/D in turn)."""
    result = []
    counters: dict[str, int] = {}
    for index, q in enumerate(QUESTIONS):
        chapter = q.knowledge.split(".")[0]
        counters[chapter] = counters.get(chapter, 0) + 1
        shift = index % 4
        order = q.options[1:]
        order.insert(shift, q.options[0])
        options = [{"label": "ABCD"[i], "content": text, "isCorrect": text == q.options[0]}
                   for i, text in enumerate(order)]
        result.append((chapter, counters[chapter], q, options))
    return result


def build() -> None:
    chapters = _chapters()
    sources: dict[str, dict] = {}
    for chapter, number, q, options in _numbered():
        source = sources.setdefault(chapter, {
            "code": f"tuteclass.toan.9.vdc.{chapter}",
            "title": SOURCE_TITLE.format(chapter=chapters[chapter].split(":")[0]),
            "chapter": chapters[chapter],
            "url": None,
            "questions": [],
        })
        source["questions"].append({
            "key": f"tuteclass.toan.9.vdc.{chapter}.q{number:02}",
            "knowledgeCode": f"kntt.toan.9.{q.knowledge}",
            "level": "ApplyHigh",
            "type": "MCQ",
            "content": q.content,
            "options": options,
            "solution": q.solution,
        })
    data = {"series": "kntt", "subject": "toan", "grade": 9, "sources": list(sources.values())}
    OUTPUT.write_text(json.dumps(data, ensure_ascii=False, indent=1) + "\n", encoding="utf-8")
    print(f"{OUTPUT.name}: {len(sources)} sources, {len(QUESTIONS)} questions")


def rubrics(out_dir: Path) -> None:
    chapters = _chapters()
    knowledge = _knowledge()
    out_dir.mkdir(parents=True, exist_ok=True)
    by_chapter: dict[str, list[dict]] = {}
    for chapter, number, q, options in _numbered():
        lesson, requirement = knowledge[q.knowledge]
        right = next(o for o in options if o["isCorrect"])
        by_chapter.setdefault(chapter, []).append({
            "$schema_version": "1.1.0",
            "id": f"TOAN_9_TUTECLASS_VDC_{chapter.upper()}_Q{number:03d}",
            "metadata": {
                "subject": "Toán",
                "grade": 9,
                "topic": chapters[chapter],
                "sub_topic": lesson,
                "difficulty_level": "Vận dụng cao",
                "question_type": "mcq",
                "source_type": "TN",
                "source_url": None,
                "source_provider": "TuteClass",
            },
            "search_context": {
                "keywords": [requirement, lesson.split(": ", 1)[-1], "Vận dụng cao"],
                "embedding_text": f"Môn: Toán 9. {lesson}. {requirement}. Vận dụng cao",
            },
            "raw_data": {
                "raw_problem": q.content,
                "options": {o["label"]: o["content"] for o in options},
                "official_solution": q.solution,
            },
            "distilled_rubric": {
                "core_concept": requirement,
                "final_answer": f"Đáp án {right['label']}: {right['content']}",
                "correct_option": right["label"],
                "explanation": q.solution,
                "common_pitfalls": [],
            },
        })
    for stale in out_dir.glob("vdc_*.json"):
        stale.unlink()
    for chapter, items in by_chapter.items():
        (out_dir / f"vdc_{chapter}.json").write_text(json.dumps(items, ensure_ascii=False, indent=1) + "\n",
                                                     encoding="utf-8")
    print(f"{out_dir}: {len(by_chapter)} files, {sum(map(len, by_chapter.values()))} documents")


def main() -> None:
    sys.stdout.reconfigure(encoding="utf-8")
    parser = argparse.ArgumentParser()
    parser.add_argument("--check", action="store_true", help="check the answers only")
    parser.add_argument("--rubrics-out", default=None, help="AI seed rubrics folder (default: AI_Services)")
    args = parser.parse_args()
    check()
    if args.check:
        return
    build()
    rubrics(Path(args.rubrics_out) if args.rubrics_out else RUBRICS_OUT)


if __name__ == "__main__":
    main()
