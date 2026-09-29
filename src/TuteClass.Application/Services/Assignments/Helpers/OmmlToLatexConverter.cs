using System.Text;
using System.Xml.Linq;

namespace TuteClass.Application.Services.Assignments.Helpers;

/// <summary>
/// Đổi Office Math (OMML trong Word: m:oMath / m:oMathPara) sang LaTeX để FE render bằng KaTeX.
/// Đệ quy theo tag: phân số, chỉ số, căn, ngoặc, sigma/tích phân, hàm, hệ phương trình.
/// Tag lạ thì nối con lại (best-effort), không fail cả công thức. Thiếu num/den/e thì trả null.
/// </summary>
internal static class OmmlToLatexConverter
{
    internal const string MathNamespace = "http://schemas.openxmlformats.org/officeDocument/2006/math";
    /// <summary>Chữ thay thế khi convert thất bại — FE vẫn hiện được một placeholder.</summary>
    internal const string FallbackLatex = @"\text{công thức}";

    private static readonly Dictionary<char, string> LatexEscapes = new()
    {
        ['\\'] = @"\backslash{}",
        ['{'] = @"\{",
        ['}'] = @"\}",
        ['%'] = @"\%",
        ['$'] = @"\$",
        ['&'] = @"\&",
        ['#'] = @"\#",
        ['_'] = @"\_",
    };

    private static readonly Dictionary<string, string> NaryLatex = new()
    {
        ["∑"] = @"\sum",
        ["∏"] = @"\prod",
        ["∫"] = @"\int",
        ["∮"] = @"\oint",
        ["⋃"] = @"\bigcup",
        ["⋂"] = @"\bigcap",
    };

    private static readonly HashSet<string> SkipTags = new(StringComparer.OrdinalIgnoreCase)
    {
        "degHide",
    };

    /// <summary>True nếu node là công thức Word: m:oMath (trong dòng) hoặc m:oMathPara (cả đoạn, căn giữa).</summary>
    public static bool IsMathElement(XElement element)
    {
        var name = element.Name.LocalName;
        return name.Equals("oMath", StringComparison.OrdinalIgnoreCase)
            || name.Equals("oMathPara", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Convert OMML → LaTeX. Trả null khi rỗng hoặc thiếu thành phần bắt buộc (ví dụ phân số không có mẫu).
    /// </summary>
    public static string? TryConvert(XElement element)
    {
        try
        {
            var latex = Convert(element).Trim();
            return string.IsNullOrEmpty(latex) ? null : latex;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>
    /// Nhánh theo LocalName. Tag *Pr là thuộc tính Word (font, ẩn bậc căn…) — bỏ, không ra LaTeX.
    /// Tag không biết → JoinChildren để vẫn lấy được chữ bên trong.
    /// </summary>
    private static string Convert(XElement element)
    {
        var name = element.Name.LocalName;
        if (name.EndsWith("Pr", StringComparison.Ordinal) || SkipTags.Contains(name))
        {
            return string.Empty;
        }

        return name.ToLowerInvariant() switch
        {
            "r" => ConvertRun(element),
            "t" => TextOf(element),
            "f" => ConvertFraction(element),
            "ssub" => ConvertSub(element),
            "ssup" => ConvertSup(element),
            "ssubsup" => ConvertSubSup(element),
            "spre" => ConvertPre(element),
            "rad" => ConvertRad(element),
            "d" => ConvertDelimiter(element),
            "nary" => ConvertNary(element),
            "func" => ConvertFunc(element),
            "eqarr" => ConvertEqArr(element),
            _ => JoinChildren(element),
        };
    }

    /// <summary>Nối LaTeX của mọi con — dùng cho oMath, e, num/den và tag chưa hỗ trợ riêng.</summary>
    private static string JoinChildren(XElement element)
    {
        var builder = new StringBuilder();
        foreach (var child in element.Elements())
        {
            builder.Append(Convert(child));
        }

        return builder.ToString();
    }

    /// <summary>m:t: chữ trong công thức. Escape \, {, }, _, … để KaTeX không hiểu nhầm lệnh.</summary>
    private static string TextOf(XElement element)
    {
        var builder = new StringBuilder();
        if (!string.IsNullOrEmpty(element.Value) && !element.HasElements)
        {
            return EscapeText(element.Value);
        }

        if (element.Nodes().OfType<XText>().Any() && !element.HasElements)
        {
            return EscapeText(string.Concat(element.Nodes().OfType<XText>().Select(node => node.Value)));
        }

        foreach (var node in element.Nodes())
        {
            if (node is XText text)
            {
                builder.Append(EscapeText(text.Value));
                continue;
            }

            if (node is not XElement child)
            {
                continue;
            }

            builder.Append(child.Name.LocalName.Equals("t", StringComparison.OrdinalIgnoreCase)
                ? EscapeText(child.Value)
                : Convert(child));
        }

        return builder.Length > 0 ? builder.ToString() : EscapeText(element.Value);
    }

    /// <summary>Escape ký tự đặc biệt LaTeX trong chữ thường (không phải cấu trúc toán).</summary>
    private static string EscapeText(string value)
    {
        var builder = new StringBuilder(value.Length);
        foreach (var character in value)
        {
            builder.Append(LatexEscapes.TryGetValue(character, out var escaped) ? escaped : character);
        }

        return builder.ToString();
    }

    /// <summary>m:r = một "run" toán: thường chứa m:t.</summary>
    private static string ConvertRun(XElement element)
    {
        var text = Find(element, "t");
        return text is null ? JoinChildren(element) : EscapeText(text.Value);
    }

    /// <summary>m:f → \frac{tử}{mẫu}. Thiếu num hoặc den thì throw → TryConvert trả null.</summary>
    private static string ConvertFraction(XElement element)
    {
        var num = Require(element, "num");
        var den = Require(element, "den");
        return $@"\frac{{{Convert(num)}}}{{{Convert(den)}}}";
    }

    /// <summary>m:sSub → {cơ sở}_{chỉ số}, ví dụ u_20.</summary>
    private static string ConvertSub(XElement element)
    {
        var baseValue = Convert(Require(element, "e"));
        var sub = Convert(Require(element, "sub"));
        return $"{{{baseValue}}}_{{{sub}}}";
    }

    /// <summary>m:sSup → {cơ sở}^{số mũ}.</summary>
    private static string ConvertSup(XElement element)
    {
        var baseValue = Convert(Require(element, "e"));
        var sup = Convert(Require(element, "sup"));
        return $"{{{baseValue}}}^{{{sup}}}";
    }

    /// <summary>m:sSubSup → vừa chỉ số vừa số mũ, ví dụ x_i^2.</summary>
    private static string ConvertSubSup(XElement element)
    {
        var baseValue = Convert(Require(element, "e"));
        var sub = Find(element, "sub");
        var sup = Find(element, "sup");
        if (sub is null && sup is null)
        {
            throw new InvalidOperationException("sSubSup is missing sub and sup.");
        }

        var latex = $"{{{baseValue}}}";
        if (sub is not null)
        {
            latex += $"_{{{Convert(sub)}}}";
        }

        if (sup is not null)
        {
            latex += $"^{{{Convert(sup)}}}";
        }

        return latex;
    }

    /// <summary>m:sPre → chỉ số/số mũ đứng trước cơ sở (kiểu _n C_k).</summary>
    private static string ConvertPre(XElement element)
    {
        var baseValue = Convert(Require(element, "e"));
        var sub = Find(element, "sub");
        var sup = Find(element, "sup");
        var latex = string.Empty;
        if (sub is not null)
        {
            latex += $"_{{{Convert(sub)}}}";
        }

        if (sup is not null)
        {
            latex += $"^{{{Convert(sup)}}}";
        }

        return $"{{{latex}{baseValue}}}";
    }

    /// <summary>m:rad → căn: \sqrt{…} hoặc \sqrt[n]{…} nếu có m:deg.</summary>
    private static string ConvertRad(XElement element)
    {
        var inner = Convert(Require(element, "e"));
        var degree = Find(element, "deg");
        if (degree is null || string.IsNullOrWhiteSpace(Convert(degree)))
        {
            return $@"\sqrt{{{inner}}}";
        }

        return $@"\sqrt[{Convert(degree)}]{{{inner}}}";
    }

    /// <summary>m:d → ngoặc \left( … \right); ký tự mở/đóng lấy từ dPr (begChr/endChr).</summary>
    private static string ConvertDelimiter(XElement element)
    {
        var props = Find(element, "dPr");
        var begin = WrapDelimiter(Chr(props, "begChr", "("));
        var end = WrapDelimiter(Chr(props, "endChr", ")"));
        var inner = string.Concat(element.Elements().Where(child => LocalEquals(child, "e")).Select(Convert));
        return $@"\left{begin}{inner}\right{end}";
    }

    /// <summary>m:nary → tổng/tích/tích phân: \sum_{}^{} biểu thức.</summary>
    private static string ConvertNary(XElement element)
    {
        var props = Find(element, "naryPr");
        var symbol = Chr(props, "chr", "∑");
        var op = NaryLatex.GetValueOrDefault(symbol, symbol);
        var latex = op;
        var sub = Find(element, "sub");
        var sup = Find(element, "sup");
        if (sub is not null)
        {
            latex += $"_{{{Convert(sub)}}}";
        }

        if (sup is not null)
        {
            latex += $"^{{{Convert(sup)}}}";
        }

        return $"{latex} {Convert(Require(element, "e"))}";
    }

    /// <summary>m:func → tên hàm + đối số, ví dụ sin x, C(8,2).</summary>
    private static string ConvertFunc(XElement element)
    {
        var name = Find(element, "fName");
        var arg = Find(element, "e");
        return $"{(name is null ? string.Empty : Convert(name))}{(arg is null ? string.Empty : Convert(arg))}";
    }

    /// <summary>m:eqArr → nhiều dòng công thức, nối bằng \\.</summary>
    private static string ConvertEqArr(XElement element)
    {
        var rows = element.Elements().Where(child => LocalEquals(child, "e")).Select(Convert).ToList();
        return string.Join(@" \\ ", rows);
    }

    /// <summary>Ký tự ngoặc { } \ phải escape trước khi gắn vào \left \right.</summary>
    private static string WrapDelimiter(string value) => value switch
    {
        "{" => @"\{",
        "}" => @"\}",
        "\\" => @"\backslash",
        _ => value,
    };

    /// <summary>Đọc thuộc tính val trên node OMML (begChr, chr, …), có fallback.</summary>
    private static string Chr(XElement? props, string name, string fallback)
    {
        if (props is null)
        {
            return fallback;
        }

        var node = Find(props, name);
        var value = AttributeVal(node);
        return string.IsNullOrEmpty(value) ? fallback : value;
    }

    private static string? AttributeVal(XElement? element)
    {
        if (element is null)
        {
            return null;
        }

        return element.Attribute(XName.Get("val", MathNamespace))?.Value
            ?? element.Attribute("val")?.Value;
    }

    /// <summary>Tìm con trực tiếp theo LocalName, bỏ qua namespace (m:num hay num đều được).</summary>
    private static XElement? Find(XElement element, string localName)
        => element.Elements().FirstOrDefault(child => LocalEquals(child, localName));

    /// <summary>Giống Find nhưng bắt buộc có — thiếu thì convert cả công thức thất bại.</summary>
    private static XElement Require(XElement element, string localName)
        => Find(element, localName)
            ?? throw new InvalidOperationException($"OMML element {element.Name.LocalName} is missing {localName}.");

    private static bool LocalEquals(XElement element, string localName)
        => element.Name.LocalName.Equals(localName, StringComparison.OrdinalIgnoreCase);
}
