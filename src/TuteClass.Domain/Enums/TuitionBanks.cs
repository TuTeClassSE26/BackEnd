namespace TuteClass.Domain.Enums;

public sealed record TuitionBank(string Bin, string Name);

/// <summary>Supported receiving banks, using the VietQR/NAPAS BIN rather than free text.</summary>
public static class TuitionBanks
{
    public static IReadOnlyList<TuitionBank> All { get; } = Array.AsReadOnly(new TuitionBank[]
    {
        new("970436", "Vietcombank"), new("970415", "VietinBank"),
        new("970418", "BIDV"), new("970405", "Agribank"),
        new("970422", "MB Bank"), new("970407", "Techcombank"),
        new("970416", "ACB"), new("970432", "VPBank"),
        new("970423", "TPBank"), new("970403", "Sacombank"),
        new("970437", "HDBank"), new("970441", "VIB"),
        new("970443", "SHB"), new("970426", "MSB"),
        new("970440", "SeABank"), new("970431", "Eximbank"),
        new("970448", "OCB"),
        new("970409", "Bac A Bank"), new("970425", "ABBank"),
        new("970454", "Viet Capital Bank"), new("970452", "KienlongBank"),
        new("970419", "NCB"), new("970427", "VietABank"),
        new("970433", "VietBank"), new("970438", "BaoViet Bank"),
        new("970429", "SCB"), new("970430", "PGBank"),
        new("970412", "PVcomBank"), new("970424", "Shinhan Bank"),
        new("970400", "SaigonBank"), new("970414", "MBV"), new("970428", "NamABank"),
        new("970446", "COOPBANK"), new("970449", "LPBank"), new("668888", "KBank"),
        new("546034", "CAKE"), new("546035", "Ubank"), new("422589", "CIMB"), new("970457", "Woori")
    });

    public static TuitionBank? Find(string? value)
    {
        var normalized = value?.Trim().ToUpperInvariant();
        var alias = normalized switch
        {
            "VCB" => "970436", "ICB" => "970415", "VBA" => "970405", "MB" or "MBBANK" => "970422",
            "TCB" => "970407", "VPB" => "970432", "TPB" => "970423", "STB" => "970403",
            "HDB" => "970437", "VCCB" or "VIETCAPITALBANK" => "970454", "BAB" or "BACABANK" => "970409",
            "EIB" => "970431", "ABB" => "970425", "BVB" or "BAOVIETBANK" => "970438", "SEAB" => "970440",
            "PVCB" => "970412", "SHBVN" or "SHINHANBANK" => "970424", "NAB" => "970428", "KLB" => "970452",
            _ => value
        };
        return All.FirstOrDefault(bank => bank.Bin == alias || string.Equals(bank.Name, alias?.Trim(), StringComparison.OrdinalIgnoreCase));
    }
}
