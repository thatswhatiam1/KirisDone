namespace KirisDone.Core.Design;

/// <summary>
/// Puanli secimin agirliklari (kullanici istegi, 2026-10-10: "donati-adet matrisinde
/// uygun olan adaylar yerlesim, geometrik rahatlik, metraj ve uygulanabilirlik gibi
/// konulara gore puanlanip en yuksek puani alan secilmeli").
///
/// Agirliklar goreli: toplamlari 100 olmak zorunda degil, toplam puan agirlikli
/// ortalamadir. Hepsi 0 ise puanlama kapali sayilir.
/// </summary>
public sealed record PuanAgirliklari(
    double Metraj = 35, double Yerlesim = 25, double Rahatlik = 20, double Uygulama = 20)
{
    public double Toplam => Metraj + Yerlesim + Rahatlik + Uygulama;

    /// <summary>
    /// Ofis ON AYARLARI (2026-10-13). Agirliklar kullanicinin tarif ettigi tercihlerden AHP (Saaty) ikili
    /// karsilastirmasiyla turetildi; ikisinin de tutarlilik orani 0.01'in altinda.
    ///   BUYUK PROJE: buyuk kesit ve cap, az cap cesidi -> yerlesim (tek sira, mesnet ustu sigma) ve geometrik
    ///     rahatlik (beton yerlesimi) onde. Yargilar: Y>M 2, Y>R 1.5, Y>U 4, M=R, M>U 2, R>U 2.
    ///   KONUT: metraj ve uygulanabilirlik baskin, iki sira istenmez. Yargilar: M>Y 2, M>R 4, M=U, U>Y 2,
    ///     U>R 4, Y>R 2. (Iki sira kesin istenmiyorsa ayrica "ikinci sira donatiya izin verme" tiki.)
    /// </summary>
    public static readonly PuanAgirliklari BuyukProje = new(23, 42, 24, 11);
    public static readonly PuanAgirliklari Konut = new(36, 18, 9, 36);

    public static PuanAgirliklari OnAyar(string profil) => profil == "konut" ? Konut : BuyukProje;
    public override string ToString() =>
        $"metraj {Metraj:0.#} | yerlesim {Yerlesim:0.#} | rahatlik {Rahatlik:0.#} | uygulama {Uygulama:0.#}";
}

/// <summary>Bir adayin puan dokumu; her bilesen 0..100.</summary>
public readonly record struct PuanDokumu(
    double Toplam, double Metraj, double Yerlesim, double Rahatlik, double Uygulama, string Notlar)
{
    public override string ToString() =>
        $"{Toplam:0} (M {Metraj:0} Y {Yerlesim:0} R {Rahatlik:0} U {Uygulama:0}" +
        (Notlar.Length > 0 ? "; " + Notlar : "") + ")";
}

/// <summary>
/// Donati adaylarini dort olcutle puanlar. Kurallar KASITLI olarak basit ve okunur:
/// her puanin nereden geldigi Excel'deki aciklamadan izlenebilsin.
///
///   METRAJ     en hafif adaya gore fazla celik: %0 -> 100, %30 ve ustu -> 0
///   YERLESIM   tek sira 100, iki sira 30; ilavede montaj+ilave ayni siraya
///              sigmiyorsa (ust sira 2) ayrica 30
///   RAHATLIK   siradaki net aralik: en az aralikta 0, iki katinda 100; azami
///              araliga yaklastikca (son %20) 100'den 50'ye iner
///   UYGULAMA   100'den dusulur: montaj/alt farkli cap -15, tercih edilen capa
///              uymayan her rol -20, tabandan fazla her cubuk -5, Ø28 ve ustu
///              -10, tek cubuklu ilave -25
/// </summary>
public static class Puanlama
{
    public const double MetrajSifirOrani = 0.30;

    /// <summary>
    /// En iyi puana bu kadar yakin adaylar ESIT sayilir; aralarinda eski sirali kural (sira, adet, celik)
    /// karar verir. proje-B'te 6O16 / 7O14 / 4O20 ucu de ~73 aldi ve secimi 0.05 puanlik fark belirliyordu
    /// (2026-10-10).
    /// </summary>
    public const double EsitlikPayi = 1.0;

    public static double MetrajPuani(double total, double minTotal)
    {
        if (minTotal <= 0) return 100;
        double fazla = total / minTotal - 1.0;
        return Kirp(100.0 * (1.0 - fazla / MetrajSifirOrani));
    }

    public static double YerlesimPuani(int sira, int ustSira = 1)
    {
        double p = sira <= 1 ? 100.0 : 30.0;
        if (ustSira >= 2) p = Math.Min(p, 30.0);
        // Uc sira (mesnet ustu sigmiyor) iki siradan KOTUDUR (2026-11-05): ayni puani aliyordu.
        if (ustSira >= 3 || sira >= 3) p = 0.0;
        return p;
    }

    /// <summary>n cubuk, sira sayisina esit dagitilmis; en kalabalik siradaki net aralik.</summary>
    public static double NetAralik(int n, int sira, double d, double bw, double pas, double etr)
    {
        int siradaki = (int)Math.Ceiling(n / (double)Math.Max(sira, 1));
        if (siradaki <= 1) return double.PositiveInfinity;
        double clear = bw - 2.0 * (pas + etr);
        return (clear - siradaki * d) / (siradaki - 1);
    }

    public static double RahatlikPuani(double netAralik, double d, YerlesimKurali k)
    {
        if (double.IsInfinity(netAralik)) return 100;
        double sMin = Math.Max(d, k.AsgariAralik);
        double p = Kirp(100.0 * (netAralik - sMin) / Math.Max(sMin, 1.0));
        if (k.AzamiAralik > 0 && netAralik > 0.8 * k.AzamiAralik)
        {
            double t = Math.Min(1.0, (netAralik - 0.8 * k.AzamiAralik) / (0.2 * k.AzamiAralik));
            p = Math.Min(p, 100.0 - 50.0 * t);
        }
        return p;
    }

    public static PuanDokumu Topla(PuanAgirliklari w, double m, double y, double r, double u, string notlar)
    {
        double top = w.Toplam > 0
            ? (w.Metraj * m + w.Yerlesim * y + w.Rahatlik * r + w.Uygulama * u) / w.Toplam
            : 0;
        return new PuanDokumu(top, m, y, r, u, notlar);
    }

    /// <summary>Montaj + alt adayi (ayni adet, iki cap).</summary>
    public static PuanDokumu MontajAlt(
        int n, int dm, int da, int? mSira, int? aSira, double total, double minTotal, int nMin,
        double bw, double pas, double etr, YerlesimKurali k, int? tercihMontaj, int? tercihAlt,
        PuanAgirliklari w, int mesnetUstSira = 1)
    {
        int ms = mSira ?? 1, als = aSira ?? 1;
        double m = MetrajPuani(total, minTotal);
        // mesnet ustu: montaj + ilave tek sira 100, iki sira 30, sigmiyor 0
        double y = Math.Min(Math.Min(YerlesimPuani(ms), YerlesimPuani(als)),
                            mesnetUstSira >= 3 ? 0.0 : YerlesimPuani(1, mesnetUstSira));
        double r = Math.Min(RahatlikPuani(NetAralik(n, ms, dm, bw, pas, etr), dm, k),
                            RahatlikPuani(NetAralik(n, als, da, bw, pas, etr), da, k));

        double u = 100;
        var not = new List<string>();
        if (mesnetUstSira == 2) not.Add("mesnet ustu 2 sira");
        if (mesnetUstSira >= 3) not.Add("mesnet ustu SIGMIYOR");
        if (dm != da) { u -= 15; not.Add("iki farkli cap"); }
        if (tercihMontaj is { } tm && dm != tm) { u -= 20; not.Add($"montaj tercih Ø{tm} degil"); }
        if (tercihAlt is { } ta && da != ta) { u -= 20; not.Add($"alt tercih Ø{ta} degil"); }
        if (n > nMin) { u -= 5 * (n - nMin); not.Add($"tabandan {n - nMin} fazla cubuk"); }
        if (Math.Max(dm, da) >= 28) { u -= 10; not.Add("Ø28+ agir cubuk"); }

        return Topla(w, m, y, r, Kirp(u), string.Join(", ", not));
    }

    /// <summary>Tek capli grup (mesnet ilavesi vb.).</summary>
    public static PuanDokumu TekGrup(
        int n, int d, int sira, int ustSira, double total, double minTotal, int nMin,
        double bw, double pas, double etr, YerlesimKurali k, int? tercih, PuanAgirliklari w,
        bool ilave)
    {
        double m = MetrajPuani(total, minTotal);
        double y = YerlesimPuani(sira, ustSira);
        // Ilave cubuklari montajin ARASINA girer; kendi aralarindaki uzaklik azami aralik
        // kuralina tabi degil (yalniz en az aralik anlamli).
        var kr = ilave ? k with { AzamiAralik = 0 } : k;
        double r = RahatlikPuani(NetAralik(n, sira, d, bw, pas, etr), d, kr);

        double u = 100;
        var not = new List<string>();
        if (tercih is { } t && d != t) { u -= 20; not.Add($"tercih Ø{t} degil"); }
        if (n > Math.Max(nMin, 1) && !ilave) { u -= 5 * (n - nMin); not.Add($"tabandan {n - nMin} fazla"); }
        if (d >= 28) { u -= 10; not.Add("Ø28+ agir cubuk"); }
        if (ilave && n == 1) { u -= 25; not.Add("tek cubuk ilave"); }

        return Topla(w, m, y, r, Kirp(u), string.Join(", ", not));
    }

    private static double Kirp(double x) => Math.Max(0.0, Math.Min(100.0, x));
}
