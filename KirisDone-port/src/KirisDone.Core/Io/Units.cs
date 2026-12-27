using System.Globalization;
using System.Text.RegularExpressions;

namespace KirisDone.Core.Io;

/// <summary>
/// Birim metnini carpana cevirir (flex_io._length_factor / _force_factor portu).
///
/// ETABS export'unda her tablonun kendi birim satiri var ve bunlar AYNI dosyada
/// bile farkli olabiliyor: proje-A export'unda uzunluklar "m", uc offsetleri
/// "mm", donati alani "mm²". Bu yuzden birim tablo basina okunur, varsayilmaz.
/// </summary>
public static class Units
{
    public const string DefaultLengthUnit = "m";
    public const string DefaultForceUnit = "kn";

    private static readonly Dictionary<string, double> LengthToM = new(StringComparer.Ordinal)
    {
        ["m"] = 1.0,
        ["mm"] = 0.001,
        ["cm"] = 0.01,
        ["in"] = 0.0254,
        ["ft"] = 0.3048,
    };

    private static readonly Dictionary<string, double> ForceToKn = new(StringComparer.Ordinal)
    {
        ["kn"] = 1.0,
        ["n"] = 0.001,
        ["mn"] = 1000.0,
        ["kgf"] = 0.00980665,
        ["kg"] = 0.00980665,
        ["tonf"] = 9.80665,
        ["ton"] = 9.80665,
        ["tf"] = 9.80665,
        ["lb"] = 0.00444822,
        ["kip"] = 4.44822,
    };

    private static readonly Regex HarfDisi = new("[^a-zA-Z]", RegexOptions.Compiled);

    /// <summary>
    /// DONATI ALANI carpani - hedef cm². Doner: (carpan, birim tanindi mi).
    ///
    /// Onceden yalnizca "mm" araniyor, baska her sey cm² sayiliyordu.
    /// ETABS "m²" yazan bir export verdiginde (LOJISTIK-CIKTI, 2026-09-12)
    /// 0.002511 m² = 25.11 cm² degeri 0.0025 cm² olarak okunuyor ve butun
    /// kirisler SIFIRA YAKIN talep goruyordu. Sessiz ve olumcul bir hataydi.
    /// </summary>
    public static (double Factor, bool Known) Area(string? text)
    {
        string u = AlanBirimi(text);
        if (u.Length == 0) return (1.0, false);          // varsayilan cm²

        return AreaToCm2.TryGetValue(u, out double f) ? (f, true) : (1.0, false);
    }

    /// <summary>
    /// ALAN / UZUNLUK carpani - hedef cm²/m ("cm²/m", "m²/m", "mm²/mm").
    /// Pay alan, payda uzunluk olarak ayri ayri cozulur.
    /// </summary>
    public static (double Factor, bool Known) AreaPerLength(string? text)
    {
        if (text == null) return (1.0, false);

        var parca = text.Split('/');
        var (alan, alanBilindi) = Area(parca[0]);

        if (parca.Length < 2) return (alan, alanBilindi);

        string boy = HarfDisi.Replace(parca[1], "").ToLowerInvariant();
        if (!LengthToM.TryGetValue(boy, out double bf)) return (alan, false);

        return (alan / bf, alanBilindi);
    }

    /// <summary>"m²" -> "m", "cm2" -> "cm", "cm²/m" -> "cm". Bos = bilinmiyor.</summary>
    private static string AlanBirimi(string? text)
    {
        if (text == null) return "";

        string pay = text.Split('/')[0];
        return HarfDisi.Replace(pay, "").ToLowerInvariant();
    }

    private static readonly Dictionary<string, double> AreaToCm2 = new(StringComparer.Ordinal)
    {
        ["m"] = 10000.0,
        ["cm"] = 1.0,
        ["mm"] = 0.01,
        ["in"] = 6.4516,
        ["ft"] = 929.0304,
    };

    /// <summary>Metre carpani. Doner: (carpan, birim tanindi mi).</summary>
    public static (double Factor, bool Known) Length(string? text)
    {
        if (text == null) return (LengthToM[DefaultLengthUnit], false);

        string u = HarfDisi.Replace(text, "").ToLowerInvariant();
        if (LengthToM.TryGetValue(u, out double f)) return (f, true);
        return (LengthToM[DefaultLengthUnit], false);
    }

    /// <summary>kN carpani. Doner: (carpan, birim tanindi mi).</summary>
    public static (double Factor, bool Known) Force(string? text)
    {
        if (text == null) return (ForceToKn[DefaultForceUnit], false);

        string u = HarfDisi.Replace(text, "").ToLowerInvariant();
        if (ForceToKn.TryGetValue(u, out double f)) return (f, true);
        return (ForceToKn[DefaultForceUnit], false);
    }

    /// <summary>
    /// Moment birimi -> kN.m carpani ("kN-m", "kN-mm", "tonf-m", "N-mm" ...). 2026-11-06 (P-M3 kontrolu).
    /// </summary>
    public static (double Factor, bool Known) Moment(string? text)
    {
        if (text == null) return (1.0, false);
        var p = text.Replace("·", "-").Replace("*", "-").Split('-', StringSplitOptions.RemoveEmptyEntries);
        if (p.Length != 2) return (1.0, false);
        var (f, fk) = Force(p[0]);
        var (l, lk) = Length(p[1]);
        return (f * l, fk && lk);
    }

    /// <summary>
    /// Metni sayiya cevirir; cevrilemezse NaN (pandas to_numeric(errors="coerce")
    /// karsiligi). Bos hucre de NaN doner - yokluk sifir DEGILDIR.
    /// </summary>
    public static double Number(string? text)
    {
        if (string.IsNullOrWhiteSpace(text)) return double.NaN;

        return double.TryParse(text.Trim(), NumberStyles.Float | NumberStyles.AllowThousands,
                               CultureInfo.InvariantCulture, out double v)
            ? v
            : double.NaN;
    }
}
