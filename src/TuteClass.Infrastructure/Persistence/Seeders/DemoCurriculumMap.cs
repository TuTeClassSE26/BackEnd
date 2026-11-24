namespace TuteClass.Infrastructure.Persistence.Seeders;

/// <summary>
/// The Toán 9A demo data (graded exams, published exam, taxonomy essay) was written against Cánh Diều codes. The class
/// now uses Kết nối tri thức, so every demo question is tagged with the matching KNTT knowledge node ("yêu cầu cần
/// đạt"). Seeders keep the Cánh Diều code in their specs: the personas' strong/weak topics are computed from it, so the
/// answers (and therefore each student's strengths and weaknesses) stay exactly the same, only the tag moves to KNTT.
/// </summary>
public static class DemoCurriculumMap
{
    private static readonly IReadOnlyDictionary<string, string> CanhDieuToKntt = new Dictionary<string, string>
    {
        // CD Chương 1 Bài 1: Phương trình quy về PT bậc nhất một ẩn → KNTT Bài 4 (ch02.b01)
        ["cd.toan.9.ch01.b01.k01"] = "kntt.toan.9.ch02.b01.k01",
        ["cd.toan.9.ch01.b01.k02"] = "kntt.toan.9.ch02.b01.k02",
        ["cd.toan.9.ch01.b01.k03"] = "kntt.toan.9.ch02.b01.k01",
        ["cd.toan.9.ch01.b01.k04"] = "kntt.toan.9.ch02.b01.k02",
        // CD Chương 1 Bài 2: PT, hệ PT bậc nhất hai ẩn → KNTT Bài 1 (ch01.b01)
        ["cd.toan.9.ch01.b02.k01"] = "kntt.toan.9.ch01.b01.k01",
        ["cd.toan.9.ch01.b02.k02"] = "kntt.toan.9.ch01.b01.k02",
        ["cd.toan.9.ch01.b02.k03"] = "kntt.toan.9.ch01.b01.k03",
        // CD Chương 1 Bài 3: Giải hệ → KNTT Bài 2 (ch01.b02) và Bài 3 (ch01.b04)
        ["cd.toan.9.ch01.b03.k01"] = "kntt.toan.9.ch01.b02.k01",
        ["cd.toan.9.ch01.b03.k02"] = "kntt.toan.9.ch01.b02.k02",
        ["cd.toan.9.ch01.b03.k03"] = "kntt.toan.9.ch01.b04.k01",
        // CD Chương 2 Bài 1: Bất đẳng thức → KNTT Bài 5 (ch02.b02)
        ["cd.toan.9.ch02.b01.k01"] = "kntt.toan.9.ch02.b02.k01",
        ["cd.toan.9.ch02.b01.k02"] = "kntt.toan.9.ch02.b02.k03",
        // CD Chương 2 Bài 2: Bất phương trình bậc nhất một ẩn → KNTT Bài 6 (ch02.b04)
        ["cd.toan.9.ch02.b02.k01"] = "kntt.toan.9.ch02.b04.k01",
        ["cd.toan.9.ch02.b02.k02"] = "kntt.toan.9.ch02.b04.k03",
        // CD Chương Căn thức (ch05) → KNTT Chương 3 (Bài 7, 8)
        ["cd.toan.9.ch05.b01.k01"] = "kntt.toan.9.ch03.b01.k01",
        ["cd.toan.9.ch05.b01.k02"] = "kntt.toan.9.ch03.b01.k01",
        ["cd.toan.9.ch05.b02.k01"] = "kntt.toan.9.ch03.b02.k03",
        // CD Tỉ số lượng giác (ch06) → KNTT Bài 11 (ch04.b01)
        ["cd.toan.9.ch06.b01.k01"] = "kntt.toan.9.ch04.b01.k01",
        ["cd.toan.9.ch06.b01.k02"] = "kntt.toan.9.ch04.b01.k02",
        ["cd.toan.9.ch06.b01.k03"] = "kntt.toan.9.ch04.b01.k04",
        // CD Đường tròn (ch07) → KNTT Bài 13, 14, 17
        ["cd.toan.9.ch07.b01.k01"] = "kntt.toan.9.ch05.b01.k03",
        ["cd.toan.9.ch07.b01.k02"] = "kntt.toan.9.ch05.b02.k01",
        ["cd.toan.9.ch07.b01.k03"] = "kntt.toan.9.ch05.b06.k01"
    };

    /// <summary>Demo exam questions whose content fits another KNTT lesson better than the default mapping.</summary>
    private static readonly IReadOnlyDictionary<string, string> QuestionOverrides = new Dictionary<string, string>
    {
        ["a4.q2"] = "kntt.toan.9.ch02.b02.k02", // "Bất đẳng thức là quan hệ…"
        ["a4.q3"] = "kntt.toan.9.ch02.b02.k04", // bắc cầu
        ["a6.q8"] = "kntt.toan.9.ch02.b02.k04", // bắc cầu
        ["a7.q3"] = "kntt.toan.9.ch03.b05.k01", // căn bậc ba
        ["a8.q1"] = "kntt.toan.9.ch03.b01.k03", // √(a²)
        ["a8.q4"] = "kntt.toan.9.ch03.b04.k01", // đưa thừa số ra ngoài
        ["a8.q5"] = "kntt.toan.9.ch03.b04.k01", // đưa thừa số vào trong
        ["a8.q6"] = "kntt.toan.9.ch03.b04.k01"  // rút gọn √50
    };

    public static IEnumerable<string> CanhDieuCodes => CanhDieuToKntt.Keys;

    public static IEnumerable<string> KnttCodes => CanhDieuToKntt.Values.Concat(QuestionOverrides.Values).Distinct();

    /// <summary>KNTT code for a Cánh Diều code (codes of other series are returned unchanged).</summary>
    public static string ToKntt(string code) => CanhDieuToKntt.TryGetValue(code, out var kntt) ? kntt : code;

    /// <summary>KNTT code of one demo exam question (exam key + question index), overrides first.</summary>
    public static string ForDemoQuestion(string examKey, int index, string canhDieuCode) =>
        QuestionOverrides.TryGetValue($"{examKey}.q{index}", out var kntt) ? kntt : ToKntt(canhDieuCode);
}
