using KirisDone.Core.Design;
using KirisDone.Core.Model;

namespace KirisDone.Core.Dxf;

/// <summary>
/// KIRIS KESITI (enkesit) cizimi - her kirisin I ve J ucunda (2026-11-06).
///
/// Cizilenler: beton konturu, dis etriye, ic kapali etriyeler, dusey cirozlar, kolon gibi
/// kiriste yatay cirozlar, montaj + o ucun ilavesi, alt donati, govde / yan yuz donatisi.
/// Duzen <see cref="EnineDuzen"/>'den gelir; cizim kendi hesap yapmaz.
///
/// Olcek: acilim gercek boyutta (m). Kesitler <see cref="Olcek"/> kat buyutulur - acilim 1/50
/// basildiginda kesit 1/20 okunur. Yazilar olceklenmez.
/// </summary>
public static class KesitCizimi
{
    public const double Olcek = 2.5;
    public const double YaziH = 0.085;           // m (cizimde)
    public const double SatirAdim = 0.16;
    public const double YaziBosluk = 0.18;       // kesit ile yazilar arasi
    public const double YaziEn = 2.55;           // yazi blogunun eni (yaklasik)
    public const int SatirSayisi = 9;

    public static readonly (string Ad, int Renk)[] Katmanlar =
    {
        ("KESIT_BETON", 7), ("KESIT_DONATI", 1), ("KESIT_ETRIYE", 30), ("KESIT_YAZI", 2),
    };

    /// <summary>Bir kesitin cizimde kapladigi en (m).</summary>
    public static double En(DoneRow r) => (double.IsNaN(r.BwMm) ? 300 : r.BwMm) / 1000.0 * Olcek + YaziBosluk + YaziEn;

    /// <summary>Kesit seridinin yuksekligi (m) - en yuksek kesit ya da yazi blogu.</summary>
    public static double SeritYukseklik(double hMaxM)
        => Math.Max(hMaxM * Olcek, SatirSayisi * SatirAdim) + 0.45;

    /// <summary>
    /// Kesiti sol-alt kosesi (x0, y0) olacak sekilde cizer. uc: "I" | "J".
    /// </summary>
    public static void Ciz(DxfWriter w, DoneRow r, string uc, string harf, string ad,
                           double x0, double y0, DesignParams p)
    {
        if (double.IsNaN(r.BwMm) || double.IsNaN(r.HMm) || double.IsNaN(r.MontajAdet)) return;

        double b = r.BwMm, h = r.HMm, c = p.PaspayiMm, det = p.EtriyeCapMm;
        double K = Olcek / 1000.0;                       // mm -> cizim m
        (double, double) P(double xm, double ym) => (x0 + xm * K, y0 + ym * K);

        void Dikdortgen(double xa, double ya, double xb, double yb, string kat)
            => w.AddLwPolyline(new[] { P(xa, ya), P(xb, ya), P(xb, yb), P(xa, yb) }, true, kat);

        void Cubuk(double xm, double ym, double d)
            => w.AddCircle(x0 + xm * K, y0 + ym * K, Math.Max(d / 2.0, 4.0) * K, "KESIT_DONATI");

        // --- beton ---
        Dikdortgen(0, 0, b, h, "KESIT_BETON");

        // --- dis etriye (eksen cizgisi) + 135 derece kanca isareti ---
        double e = c + det / 2.0;
        Dikdortgen(e, e, b - e, h - e, "KESIT_ETRIYE");
        Kanca(w, P, e, h - e, +1);

        int nm = (int)r.MontajAdet;
        double dm = r.MontajCap, da = double.IsNaN(r.AltCap) ? dm : r.AltCap;
        double yUstMm = h - (c + det + dm / 2.0);                // cizim y'si alttan
        double yAltMm = c + det + da / 2.0;

        // --- ic etriyeler: iki cubugu saran kapali etriye ---
        foreach (var (xa, xb) in r.IcEtriyeler)
        {
            double pay = dm / 2.0 + det / 2.0;
            Dikdortgen(xa - pay, e, xb + pay, h - e, "KESIT_ETRIYE");
            Kanca(w, P, xa - pay, h - e, +1);
        }

        // --- dusey cirozlar ---
        foreach (double x in r.DikeyCirozX)
        {
            double xx = x + dm / 2.0 + det / 2.0;
            w.AddLine(P(xx, e).Item1, P(xx, e).Item2, P(xx, h - e).Item1, P(xx, h - e).Item2, "KESIT_ETRIYE");
            Kanca(w, P, xx, h - e, -1);
            Kanca(w, P, xx, e, -1, asagi: true);
        }

        // --- yan yuz (govde) cubuklari ve yatay cirozlar ---
        int sira = double.IsNaN(r.GovdeAdet) ? 0 : (int)r.GovdeAdet / 2;
        double dg = double.IsNaN(r.GovdeCap) ? 12 : r.GovdeCap;
        var yanY = new List<double>();
        if (r.YanSiraY.Count == sira && sira > 0)
            yanY.AddRange(r.YanSiraY.Select(yy => h - yy));
        else
            for (int i = 1; i <= sira; i++) yanY.Add(yAltMm + (yUstMm - yAltMm) * i / (sira + 1));
        double xg = c + det + dg / 2.0;
        foreach (double yy in yanY)
        {
            Cubuk(xg, yy, dg);
            Cubuk(b - xg, yy, dg);
        }
        foreach (double yy in r.YatayCirozY.Select(v => h - v))
        {
            double yc = yy + dg / 2.0 + det / 2.0;
            w.AddLine(P(e, yc).Item1, P(e, yc).Item2, P(b - e, yc).Item1, P(b - e, yc).Item2, "KESIT_ETRIYE");
        }

        // --- montaj, alt: sira kapasitesini asan cubuklar ikinci siraya (25 mm net) ---
        int nm1 = EnineDuzen.IlkSiraAdet(b, p, nm, dm);
        var xm = EnineDuzen.CubukX(b, c, det, nm1, dm);
        foreach (double x in xm) Cubuk(x, yUstMm, dm);
        foreach (double x in EnineDuzen.CubukX(b, c, det, nm - nm1, dm)) Cubuk(x, yUstMm - dm - 25.0, dm);
        int na = double.IsNaN(r.AltAdet) ? 0 : (int)r.AltAdet;
        int na1 = EnineDuzen.IlkSiraAdet(b, p, na, da);
        foreach (double x in EnineDuzen.CubukX(b, c, det, na1, da)) Cubuk(x, yAltMm, da);
        foreach (double x in EnineDuzen.CubukX(b, c, det, na - na1, da)) Cubuk(x, yAltMm + da + 25.0, da);

        // --- bu ucun ilavesi: montaj aralarina, sigmazsa ikinci siraya ---
        double ni = uc == "I" ? Nz(r.IlaveAdetI) : Nz(r.IlaveAdetJ);
        double di = uc == "I" ? Nz(r.IlaveCapI) : Nz(r.IlaveCapJ);
        double siraI = uc == "I" ? r.IlaveSiraI : r.IlaveSiraJ;
        if (ni > 0 && di > 0)
        {
            int k = (int)ni, g = xm.Count - 1;
            // montaj zaten iki siraysa ilk sirada bosluk yok: ilave alttaki siraya
            bool tek = (double.IsNaN(siraI) || siraI <= 1) && k <= g && g > 0 && nm == nm1;
            if (tek)
            {
                foreach (int gi in BoslukSec(g, k))
                    Cubuk((xm[gi] + xm[gi + 1]) / 2.0, yUstMm, di);
            }
            else
            {
                double y2 = yUstMm - dm / 2.0 - 25.0 - di / 2.0 - (nm > nm1 ? dm + 25.0 : 0.0);
                foreach (double x in EnineDuzen.CubukX(b, c, det, k, di)) Cubuk(x, y2, di);
            }
        }

        // --- yazilar ---
        double tx = x0 + b * K + YaziBosluk;
        double ty = y0 + Math.Max(h * K, (SatirSayisi - 1) * SatirAdim);
        int s = 0;
        void Yaz(string t) => w.AddText(t, tx, ty - SatirAdim * s++, YaziH, 0.0, "KESIT_YAZI", TextAlign.MiddleLeft);

        Yaz($"{harf}-{harf}  {ad} ({Py.F(b / 10, 0)}/{Py.F(h / 10, 0)})  {uc} ucu");
        Yaz($"Ust : {nm}%%c{Py.F(dm, 0)}" + (ni > 0 ? $" + {Py.F(ni, 0)}%%c{Py.F(di, 0)} ilave" : ""));
        Yaz($"Alt : {na}%%c{Py.F(da, 0)}");
        if (sira > 0) Yaz($"{(r.KolonGibi ? "Yan yuz" : "Govde")}: 2x{sira}%%c{Py.F(dg, 0)}");

        double sS = !double.IsNaN(r.SSarilmaMm) ? r.SSarilmaMm : p.SarilmaSMm;
        string enine = $"Etriye %%c{Py.F(det, 0)}/{Py.G(Math.Round(sS / 10, 1))} (sarilma)";
        if (r.IcEtriyeler.Count > 0) enine += $" + {r.IcEtriyeler.Count} ic etriye";
        if (r.DikeyCirozX.Count > 0) enine += $" + {r.DikeyCirozX.Count} ciroz";
        Yaz(enine);
        Yaz($"Dusey kol: {Math.Max(2, r.DikeyKolX.Count)}");

        if (r.KolonGibi)
        {
            Yaz($"KOLON GIBI  N/(Ac fck) = {Py.F(r.NOrani, 2)}");
            Yaz($"Yatay ciroz {r.YatayCirozY.Count}, oran %{Py.F(100 * r.RhoToplam, 2)}");
            if (!double.IsNaN(r.PMOran)) Yaz($"P-M3 kullanim orani {Py.F(r.PMOran, 2)}" + (r.PMOran > 1 ? "  YETERSIZ" : ""));
        }
    }

    /// <summary>k ilave cubugu g montaj boslugu arasina simetrik dagitir.</summary>
    public static List<int> BoslukSec(int g, int k)
    {
        var sec = new List<int>();
        if (k <= 0 || g <= 0) return sec;
        if (k >= g) return Enumerable.Range(0, g).ToList();
        for (int i = 0; i < k; i++)
        {
            int gi = (int)Math.Floor((i + 0.5) * g / k);
            if (!sec.Contains(gi)) sec.Add(gi);
        }
        return sec;
    }

    /// <summary>Etriye/ciroz ucuna 135 derecelik kanca isareti (kisa egik cizgi).</summary>
    private static void Kanca(DxfWriter w, Func<double, double, (double, double)> P,
                              double xm, double ym, int yon, bool asagi = false)
    {
        const double L = 60.0;   // mm (cizimde olceklenir)
        double dy = asagi ? +L * 0.7 : -L * 0.7;
        var a = P(xm, ym);
        var b2 = P(xm + yon * L * 0.7, ym + dy);
        w.AddLine(a.Item1, a.Item2, b2.Item1, b2.Item2, "KESIT_ETRIYE");
    }

    private static double Nz(double v) => double.IsNaN(v) ? 0 : v;
}
