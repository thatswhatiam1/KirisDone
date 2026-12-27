namespace KirisDone.Core.Design;

/// <summary>
/// Govde (yan yuz) donatisi secimi - design._sec_govde portu.
///
/// Aralik bir BANT: cubuklar birbirine 150 mm'den YAKIN, 250 mm'den UZAK
/// olmayacak (merkezden merkeze).
///   - MAX (250) asgari cubuk ADEDINI belirler (seyrekse cubuk eklenir).
///   - MIN (150) cubuk adedine TAVAN koyar; sikisiklik cubuk ATARAK degil
///     CAP BUYUTEREK cozulur (buyuk cap -> ayni alan daha az cubukla).
/// MIN "mumkunse" saglanir: O30'da bile saglanamazsa alt donati capina donulur.
/// </summary>
public static class GovdeSecim
{
    // Oran ve aralik sinirlari artik Yonetmelik profilinden gelir;
    // asagidakiler yalnizca varsayilan (TS 500) degerlerdir.
    public static double GovdeOran => Yonetmelik.TS500.GovdeOran;
    public static double AralikMinMm => Yonetmelik.TS500.GovdeAralikMinMm;
    public static double AralikMaxMm => Yonetmelik.TS500.GovdeAralikMaxMm;

    /// <summary>Govde capi tavani - santiye pratigi, yonetmelik degil.</summary>
    public const double CapTavanMm = 30.0;

    /// <summary>
    /// Cap buyutme merdiveni - arayuzdeki secili govde cap listesinden
    /// BAGIMSIZ (kullanici karari: liste disina cikilabilir).
    /// </summary>
    public static readonly int[] CapMerdiveni = { 12, 14, 16, 18, 20, 22, 25, 26, 28, 30, 32, 36, 40 };

    /// <summary>Kisa kiriste mesnet (ust+alt) alan toplaminin orani.</summary>
    public static double KisaKirisGovdeOran => Yonetmelik.TS500.KisaKirisGovdeOran;

    /// <summary>
    /// Bir cap icin YUZ BASINA govde cubugu adedi.
    /// Iki talep birlikte: alan ve AZAMI aralik.
    /// </summary>
    public static int YuzAdedi(double govdeNeed, double cap, double yayilmaMm,
                               Yonetmelik? y = null)
    {
        int nAlan = (int)Math.Ceiling(govdeNeed / 2.0 / Bars.BarArea(cap));
        int nSeyreklik = Math.Max(0,
            (int)Math.Ceiling(yayilmaMm / (y ?? Yonetmelik.TS500).GovdeAralikMaxMm) - 1);
        return Math.Max(Math.Max(nAlan, nSeyreklik), 1);
    }

    /// <summary>
    /// n adet cubuk yayilma boyunca esit dagitildiginda merkezden merkeze
    /// aralik. n cubuk, ust ve alt donati arasinda n+1 bosluk yaratir.
    /// </summary>
    public static double Aralik(int nFace, double yayilmaMm) => yayilmaMm / (nFace + 1.0);

    /// <summary>Doner: ((adet, cap), bayrak_metni). Adet iki yuzun TOPLAMI.</summary>
    public static ((int Adet, int Cap) Secim, string Bayrak) Sec(
        double govdeNeed, double h, double pas, double altCap,
        IReadOnlyList<int> govdeCaplar, int? preferGovde, Yonetmelik? y = null)
    {
        var yn = y ?? Yonetmelik.TS500;
        double asgariAralik = yn.GovdeAralikMinMm;
        double yayilma = Math.Max(h - 2.0 * pas, 1.0);

        // --- 1) secili listeden normal secim (en az toplam celik) ---
        double[]? bestKey = null;
        int nFace = 0, cap = 0;

        foreach (int d in govdeCaplar.OrderBy(x => x))
        {
            int nf = YuzAdedi(govdeNeed, d, yayilma, yn);
            double tot = 2 * nf * Bars.BarArea(d);

            // Python: key = (pen, tot) if prefer_govde else (tot,)
            double[] key = preferGovde is { } pg
                ? new[] { d == pg ? 0.0 : 1.0, tot }
                : new[] { tot };

            if (bestKey == null || Py.Compare(key, bestKey) < 0)
            {
                bestKey = key;
                nFace = nf;
                cap = d;
            }
        }

        if (bestKey == null) return ((0, 0), "");   // cap listesi bos

        // --- 2) aralik yeterliyse veya alt donati capi bilinmiyorsa biter ---
        if (Aralik(nFace, yayilma) >= asgariAralik) return ((2 * nFace, cap), "");
        if (double.IsNaN(altCap)) return ((2 * nFace, cap), "");

        // --- 3/4) alt donati capindan basla, tavana kadar buyut ---
        int taban = (int)altCap;
        var merdiven = new List<int> { taban };
        merdiven.AddRange(CapMerdiveni.Where(d => taban < d && d <= CapTavanMm));

        foreach (int d in merdiven)
        {
            int nf = YuzAdedi(govdeNeed, d, yayilma, yn);
            if (Aralik(nf, yayilma) >= asgariAralik)
            {
                string bayrak = d != taban
                    ? $"GOVDE ARALIGI - cubuklar {Py.F(asgariAralik, 0)} mm'den " +
                      $"yakin kaliyordu, cap alt donatidan (Ø{taban}) Ø{d}'e buyutuldu"
                    : "";
                return ((2 * nf, d), bayrak);
            }
        }

        // --- 5) tavanda bile saglanamadi: alt donati capina don ---
        int nfSon = YuzAdedi(govdeNeed, taban, yayilma, yn);
        double ar = Aralik(nfSon, yayilma);

        string son =
            $"GOVDE ARALIGI SAGLANAMADI - Ø{(int)CapTavanMm} tavaninda bile " +
            $"cubuklar {Py.F(asgariAralik, 0)} mm'den yakin; alt donati capi " +
            $"Ø{taban} ile donatilandirildi (aralik {Py.F(ar, 0)} mm)";

        return ((2 * nfSon, taban), son);
    }
}
