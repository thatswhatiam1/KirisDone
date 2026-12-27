using System.Text.RegularExpressions;

namespace KirisDone.Core.Io;

/// <summary>
/// Kesit adindan bw/h ayristirir (flex_io.parse_section_dims portu).
///
/// ETABS kesit adinda ayrac projeden projeye degisiyor: B30X40, B30*40,
/// K30/60. Yalnizca 'X' kabul edildiginde '*' kullanan bir projede kirislerin
/// TAMAMI cozulemedi ve program sessizce bos Excel + bos DXF uretti.
///
/// '-' KASITLI OLARAK YOK: 'B40-2' gibi numaralandirma eklerini 40x2 diye
/// okurdu.
/// </summary>
public static class SectionName
{
    private static readonly Regex Kalip =
        new(@"(\d{2,4})\s*[xX*/×]\s*(\d{2,4})", RegexOptions.Compiled);

    /// <summary>Ad yanlis okunduysa anlasilsin diye makullük araligi (mm).</summary>
    public const double MinOlcuMm = 100.0;
    public const double MaxOlcuMm = 3000.0;

    /// <summary>Doner: (bw_mm, h_mm). Cozulemezse ikisi de NaN.</summary>
    public static (double Bw, double H) Parse(string? sectionName)
    {
        if (sectionName == null) return (double.NaN, double.NaN);

        var m = Kalip.Match(sectionName);
        if (!m.Success) return (double.NaN, double.NaN);

        // Olculer cm kabul edilir -> mm'ye cevrilir.
        double bw = int.Parse(m.Groups[1].Value) * 10.0;
        double h = int.Parse(m.Groups[2].Value) * 10.0;

        if (bw < MinOlcuMm || bw > MaxOlcuMm || h < MinOlcuMm || h > MaxOlcuMm)
            return (double.NaN, double.NaN);

        return (bw, h);
    }
}
