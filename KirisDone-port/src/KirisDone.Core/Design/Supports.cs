using KirisDone.Core.Io;
using KirisDone.Core.Model;

namespace KirisDone.Core.Design;

/// <summary>
/// Bir dugumdeki mesnet: tip, plan boyutlari ve dogrultusu
/// (supports_io.MesnetBilgisi portu).
/// </summary>
public sealed class MesnetBilgisi
{
    public string Tip = "yok";          // "kolon" | "perde" | "yok"
    public string Ad = "";
    public double B1 = double.NaN;      // yerel 2 yonu boyutu (mm)
    public double B2 = double.NaN;      // yerel 3 yonu boyutu (mm)
    public double Aci;                  // derece
    public (double X, double Y)? Dogrultu;   // perde icin birim vektor
    public double Kalinlik = double.NaN;     // perde kalinligi (mm)

    /// <summary>
    /// Kiris dogrultusunda (ux, uy) mesnedin PLAN boyutu (mm).
    ///
    /// Kolon: donmus dikdortgenin bu dogrultudaki izdusum genisligi -
    /// 60x40 bir kolon 90 derece donukse kiris dogrultusunda 40 degil 60 verir.
    /// Perde: kirise dik geliyorsa kalinlik, dogrultusundaysa pratikte
    /// sinirsiz (kenetlenme her zaman saglanir).
    /// </summary>
    public double Derinlik(double ux, double uy)
    {
        if (Tip == "kolon")
        {
            if (double.IsNaN(B1) || double.IsNaN(B2)) return double.NaN;

            double a = Aci * Math.PI / 180.0;
            var e2 = (X: Math.Cos(a), Y: Math.Sin(a));
            var e3 = (X: -Math.Sin(a), Y: Math.Cos(a));

            return Math.Abs(B1 * (ux * e2.X + uy * e2.Y))
                 + Math.Abs(B2 * (ux * e3.X + uy * e3.Y));
        }

        if (Tip == "perde")
        {
            if (Dogrultu is not { } w || double.IsNaN(Kalinlik)) return double.NaN;

            double paralel = Math.Abs(ux * w.X + uy * w.Y);   // 1 = perde boyunca
            if (paralel > Math.Cos(30.0 * Math.PI / 180.0)) return 1.0e6;
            return Kalinlik;
        }

        return double.NaN;
    }

    /// <summary>
    /// Mesnedin CIZIME giren plan genisligi (mm) - kirdet'in "Mesnet Boyu"
    /// sutunu bunu ister.
    ///
    /// <see cref="Derinlik"/> donmus dikdortgenin izdusum genisligini verir;
    /// kenetlenme icin dogrudur ama bir OLCU degildir: 70x70 bir kolon 25
    /// derece donukse 93 cikar. Kirdet oraya bir kesit olcusu bekler, o yuzden
    /// burada kirise EN YAKIN kesit kenari donuyor (70x70 -> her acida 70).
    /// </summary>
    public double PlanGenisligi(double ux, double uy)
    {
        if (Tip == "kolon")
        {
            if (double.IsNaN(B1) || double.IsNaN(B2)) return double.NaN;

            double a = Aci * Math.PI / 180.0;
            double p2 = Math.Abs(ux * Math.Cos(a) + uy * Math.Sin(a));
            double p3 = Math.Abs(-ux * Math.Sin(a) + uy * Math.Cos(a));

            // kiris hangi yerel eksene daha paralelse o eksenin boyutu
            return p2 >= p3 ? B1 : B2;
        }

        if (Tip == "perde") return Kalinlik;

        return double.NaN;
    }

    public override string ToString() => $"<{Tip} {Ad}>";
}

/// <summary>
/// Mesnet (kolon / perde) geometrisi - supports_io.py portu.
///
/// Kiris donatisinin kenetlenmesi icin mesnedin KIRIS DOGRULTUSUNDAKI boyutu
/// gerekir: duz kenetlenme ancak gomme derinligi yetiyorsa yapilabilir.
/// Okunan tablolarin hepsi OPSIYONEL; yoksa ne kaybedildigini soyleyen uyari
/// uretilir (proje-A export'unda bunlarin hicbiri yok).
/// </summary>
public static class Supports
{
    public static (Dictionary<(string Story, string Point), MesnetBilgisi> Mesnetler,
                   List<string> Uyarilar)
        MesnetleriKur(EtabsTables tables)
    {
        var uyari = new List<string>();
        var outp = new Dictionary<(string, string), MesnetBilgisi>();

        // kesit adlari Frame Assignments - Section Properties'ten gelir
        var kesitAd = new Dictionary<(string, string), string>();
        foreach (var s in tables.Sections) kesitAd[(s.Story, s.Beam)] = s.SectionProperty;

        var aciIle = new Dictionary<(string, string), double>();
        if (tables.LocalAxes != null)
            foreach (var a in tables.LocalAxes) aciIle[(a.Story, a.Label)] = a.Angle;

        // --- kolonlar ---
        if (tables.Columns == null || tables.Columns.Count == 0)
        {
            uyari.Add(
                "DIKKAT: 'Column Object Connectivity' tablosu yok. Mesnetlerdeki " +
                "kolon boyutlari bilinemiyor; kenetlenme icin gomme derinligi " +
                "hesaplanamaz ve duz kenetlenme VARSAYILIR. ETABS export'una bu " +
                "tabloyu ve 'Frame Assignments - Local Axes' tablosunu ekleyin.");
        }
        else
        {
            int eksikKesit = 0;

            foreach (var c in tables.Columns)
            {
                kesitAd.TryGetValue((c.Story, c.Label), out string? ad);

                // Kolon olcusu de ONCE kesit tanim tablosundan; ad
                // ayristirmasi yalnizca yedek (kullanici kurali, 2026-09-12).
                double b1 = double.NaN, b2 = double.NaN;
                if (!string.IsNullOrEmpty(ad))
                {
                    var o = Io.KesitOlcusu.Coz(ad, tables.FrameSections);
                    (b1, b2) = (o.BwMm, o.HMm);
                }

                if (double.IsNaN(b1)) eksikKesit++;

                aciIle.TryGetValue((c.Story, c.Label), out double aci);

                var bilgi = new MesnetBilgisi
                {
                    Tip = "kolon", Ad = c.Label, B1 = b1, B2 = b2, Aci = aci,
                };

                // kolonun ALT dugumu, o kattaki kirislerin bulustugu noktadir
                foreach (var pt in new[] { c.UniquePtI, c.UniquePtJ })
                    outp.TryAdd((c.Story, pt), bilgi);   // setdefault
            }

            if (eksikKesit > 0)
                uyari.Add($"{eksikKesit} kolonun kesit adi cozulemedi - o dugumlerde " +
                          "gomme derinligi bilinmiyor.");

            if (aciIle.Count == 0)
                uyari.Add("'Frame Assignments - Local Axes' tablosu yok - kolonlarin " +
                          "donme acisi 0 kabul edildi. Donuk dikdortgen kolonlarda " +
                          "gomme derinligi yanlis hesaplanir.");
        }

        // --- perdeler ---
        if (tables.Areas is { Count: > 0 } alanlar)
        {
            var koord = new Dictionary<string, (double X, double Y)>(StringComparer.Ordinal);
            foreach (var pt in tables.Points) koord[pt.Point] = (pt.X, pt.Y);
            var katNoktalari = tables.Points.GroupBy(pt => pt.Story).ToDictionary(g => g.Key, g => g.ToList());
            var kotlar = new Dictionary<string, double>(StringComparer.Ordinal);
            foreach (var pt in tables.Points) kotlar[pt.Point] = pt.Z;
            int araDugum = 0;

            foreach (var a in alanlar)
            {
                kesitAd.TryGetValue((a.Story, a.Label), out string? ad);
                double t = ad != null && tables.AreaSections.TryGetValue(ad, out double kal)
                    ? kal : double.NaN;

                var noktalar = new[] { a.UniquePt1, a.UniquePt2, a.UniquePt3, a.UniquePt4 };
                var xy = noktalar.Where(koord.ContainsKey).Select(pt => koord[pt]).ToList();
                if (xy.Count < 2) continue;

                // perdenin plan dogrultusu: en uzak iki nokta
                double enUzak = -1.0;
                (double X, double Y)? dgr = null;

                for (int i = 0; i < xy.Count; i++)
                {
                    for (int j = i + 1; j < xy.Count; j++)
                    {
                        double dx = xy[j].X - xy[i].X, dy = xy[j].Y - xy[i].Y;
                        double L = Py.Hypot(dx, dy);
                        if (L > enUzak)
                        {
                            enUzak = L;
                            dgr = L > 1e-9 ? (dx / L, dy / L) : null;
                        }
                    }
                }

                if (dgr == null) continue;

                var bilgi = new MesnetBilgisi
                {
                    Tip = "perde", Ad = a.Label, Dogrultu = dgr, Kalinlik = t,
                };

                foreach (var pt in noktalar)
                    if (koord.ContainsKey(pt))
                        outp[(a.Story, pt)] = bilgi;      // perde kolonu EZER

                // DUZELTME (proje-B, 2026-10-10): kiris perdenin KOSESINE degil ORTASINA saplanabilir
                // (10 m'lik perdeye dik gelen kiris). Uc dugumu perdenin dort kose noktasindan biri olmadigi
                // icin "yok" sayiliyor, kiris TALI sanilip ihtiyac varken mesnet ilavesi siliniyordu (Story1'de
                // B124, B45, B75, B128, B46 ...). Perdenin UST kenarinin plan izdusumu uzerindeki (1 cm) ayni
                // kattaki her dugum de bu perdeye oturur. Kolon ezilmez (TryAdd).
                if (katNoktalari.TryGetValue(a.Story, out var kn) && xy.Count >= 2)
                {
                    double ustZ = noktalar.Where(kotlar.ContainsKey).Select(pt => kotlar[pt]).DefaultIfEmpty(double.NaN).Max();
                    var (p0, p1) = EnUzakIki(xy);
                    double ex = p1.X - p0.X, ey = p1.Y - p0.Y, L = Py.Hypot(ex, ey);
                    if (L > 1e-9)
                        foreach (var pt in kn)
                        {
                            if (!double.IsNaN(ustZ) && !double.IsNaN(pt.Z) && Math.Abs(pt.Z - ustZ) > 0.01) continue;
                            double s = ((pt.X - p0.X) * ex + (pt.Y - p0.Y) * ey) / L;
                            double d = Math.Abs(-(pt.X - p0.X) * ey + (pt.Y - p0.Y) * ex) / L;
                            if (s < -0.01 || s > L + 0.01 || d > 0.01) continue;
                            if (outp.TryAdd((a.Story, pt.Point), bilgi)) araDugum++;
                        }
                }
            }
            if (araDugum > 0)
                uyari.Add($"{araDugum} kiris ucu perdenin kosesine degil ust kenarina saplaniyor; perde mesnedi sayildi.");

            if (tables.AreaSections.Count == 0)
                uyari.Add("Perde kalinliklari okunamadi ('Area Section Property " +
                          "Definitions' tablosu yok) - perdeye saplanan kirislerde " +
                          "gomme derinligi bilinmiyor.");
        }
        else if (tables.Areas == null)
        {
            uyari.Add("'Area Object Connectivity' tablosu yok - perdeler islenmedi. " +
                      "Perdeye saplanan kiris uclari kolon gibi degerlendirilir veya " +
                      "mesnetsiz kalir.");
        }

        return (outp, uyari);
    }

    private static ((double X, double Y), (double X, double Y)) EnUzakIki(List<(double X, double Y)> xy)
    {
        double en = -1; var c = (xy[0], xy[0]);
        for (int i = 0; i < xy.Count; i++)
            for (int j = i + 1; j < xy.Count; j++)
            {
                double L = Py.Hypot(xy[j].X - xy[i].X, xy[j].Y - xy[i].Y);
                if (L > en) { en = L; c = (xy[i], xy[j]); }
            }
        return c;
    }

    /// <summary>
    /// Her kiris ucu icin gomme derinligi (mm).
    /// Doner: {(Story, Beam, "I"|"J") -> (derinlik_mm, tip, ad)}
    /// </summary>
    public static Dictionary<(string, string, string), (double Derinlik, string Tip, string Ad)>
        DugumDerinlikleri(List<DoneRow> done,
                          Dictionary<(string Story, string Point), MesnetBilgisi> mesnetler)
    {
        var outp = new Dictionary<(string, string, string), (double, string, string)>();

        foreach (var r in done)
        {
            if (double.IsNaN(r.Xi) || double.IsNaN(r.Xj)) continue;

            double dx = r.Xj - r.Xi, dy = r.Yj - r.Yi;
            double L = Py.Hypot(dx, dy);
            if (L < 1e-9) continue;

            double ux = dx / L, uy = dy / L;

            foreach (var (uc, pt, yx, yy) in new[]
                     {
                         ("I", r.UniquePtI, ux, uy),
                         ("J", r.UniquePtJ, -ux, -uy),
                     })
            {
                if (mesnetler.TryGetValue((r.Story, pt), out var m))
                    outp[(r.Story, r.Beam, uc)] = (m.Derinlik(yx, yy), m.Tip, m.Ad);
                else
                    outp[(r.Story, r.Beam, uc)] = (double.NaN, "yok", "");
            }
        }

        return outp;
    }
}
