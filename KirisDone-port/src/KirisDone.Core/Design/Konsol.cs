using KirisDone.Core.Io;
using KirisDone.Core.Model;

namespace KirisDone.Core.Design;

/// <summary>
/// Konsol tespiti ve modelleme hatasi adaylari (kullanici istegi, 2026-10-13: "program kirisin konsol
/// calisip calismadigini tespit etmeli, modelleme hatalari boyle yakalanabilir, bu bilgiyi barindirmali").
///
/// Her kiris ucu dort siniftan birine girer:
///   kolon / perde : uc dugumu dogrudan dusey tasiyiciya oturuyor (mesnet tablolarindan)
///   kiris         : tasiyici yok ama dugume baska kiris baglaniyor (tali mesnet)
///   serbest       : dugume baska HICBIR eleman baglanmiyor
///
/// Konsol = tam olarak bir ucu serbest kiris. Modelleme hatasi ADAYLARI (karar muhendisin):
///   - iki ucu da serbest kiris (hicbir seye bagli degil);
///   - serbest ucun YakinDugumM icinde baglanmamis bir kolon/perde/kiris ucu var (dugum birlesmemis);
///   - konsolun ankastre ucu tasiyici degil kiris ("kirise saplanan konsol");
///   - dusey yukte serbest uctaki kesme ankastre uca gore buyuk (uc bir yere dayaniyor olabilir).
/// </summary>
public static class KonsolTespit
{
    public const double YakinDugumM = 0.50;
    public const double AciklikToleransM = 0.03;
    public const double SerbestKesmeOrani = 0.30;
    public const double SerbestKesmeEsikKN = 5.0;

    public sealed class Sonuc
    {
        public int Konsol, IkiUcSerbest, YakinDugum, KiriseSaplanan, SerbestUctaKesme;
        public int Toplam => IkiUcSerbest + YakinDugum + KiriseSaplanan + SerbestUctaKesme;
    }

    /// <summary>
    /// TASARIMDAN ONCE konsol tespiti (2026-11-09): kisa kiris kurali (TBDY 7.4.1.1c) konsola
    /// UYGULANMAZ - kullanici karari. Asil tespit (<see cref="Isle"/>) tasarimdan sonra calisiyor;
    /// burada ayni olcutle (kolon/perde yok, baska kiris ucu yok, baska kirisin acikligina oturmuyor)
    /// serbest ucu olan kirisler bulunur. Mesnet tablolari yoksa bos doner (Isle ile ayni).
    /// </summary>
    public static HashSet<(string Story, string Beam)> OnTespit(EtabsTables tables)
    {
        var sonuc = new HashSet<(string, string)>();
        var (mesnetler, _) = Supports.MesnetleriKur(tables);
        if (mesnetler.Count == 0) return sonuc;

        var derece = new Dictionary<(string, string), int>();
        foreach (var b in tables.Beams)
            foreach (var pt in new[] { b.UniquePtI, b.UniquePtJ })
                if (pt.Length > 0) derece[(b.Story, pt)] = derece.TryGetValue((b.Story, pt), out int v) ? v + 1 : 1;

        var xy = new Dictionary<(string, string), (double X, double Y)>();
        foreach (var p in tables.Points)
            if (!double.IsNaN(p.X) && !double.IsNaN(p.Y)) xy.TryAdd((p.Story, p.Point), (p.X, p.Y));

        bool AciklikUzerinde(BeamRow kendi, double x, double y)
        {
            foreach (var d in tables.Beams)
            {
                if (d.Story != kendi.Story || d.Beam == kendi.Beam) continue;
                if (!xy.TryGetValue((d.Story, d.UniquePtI), out var a) || !xy.TryGetValue((d.Story, d.UniquePtJ), out var c)) continue;
                double dx = c.X - a.X, dy = c.Y - a.Y, L2 = dx * dx + dy * dy;
                if (L2 < 1e-9) continue;
                double t = ((x - a.X) * dx + (y - a.Y) * dy) / L2;
                if (t > 0.0 && t < 1.0 && Py.Hypot(x - (a.X + t * dx), y - (a.Y + t * dy)) <= AciklikToleransM) return true;
            }
            return false;
        }

        foreach (var b in tables.Beams)
            foreach (var pt in new[] { b.UniquePtI, b.UniquePtJ })
            {
                if (pt.Length == 0 || mesnetler.ContainsKey((b.Story, pt))) continue;
                if (derece.TryGetValue((b.Story, pt), out int c) && c > 1) continue;
                if (xy.TryGetValue((b.Story, pt), out var p) && AciklikUzerinde(b, p.X, p.Y)) continue;
                sonuc.Add((b.Story, b.Beam));
            }
        return sonuc;
    }

    public static Sonuc Isle(
        List<DoneRow> done,
        IReadOnlyDictionary<(string, string, string), (double Derinlik, string Tip, string Ad)> derinlikler,
        IReadOnlyDictionary<(string Story, string Point), MesnetBilgisi> mesnetler,
        EtabsTables tables, string duseyKombinasyon)
    {
        var son = new Sonuc();
        bool mesnetVar = mesnetler.Count > 0;

        // dugume baglanan kiris sayisi
        var derece = new Dictionary<(string, string), int>();
        foreach (var r in done)
            foreach (var pt in new[] { r.UniquePtI, r.UniquePtJ })
                if (pt.Length > 0)
                    derece[(r.Story, pt)] = derece.TryGetValue((r.Story, pt), out int v) ? v + 1 : 1;

        // ETABS bir kiris ucunu baska kirisin ACIKLIGI uzerindeki bir dugume oturtabilir (auto-mesh); o dugum
        // oteki kirisin ucu olmadigi icin uc sayimi "serbest" sanar. proje-B'te "serbest" gorunen 42 ucun
        // 39'u boyleydi (2026-10-13). Kat basina kiris dogrulari:
        var dogrular = new Dictionary<string, List<(string Beam, double X1, double Y1, double X2, double Y2)>>();
        foreach (var r in done)
        {
            if (double.IsNaN(r.Xi) || double.IsNaN(r.Xj)) continue;
            if (!dogrular.TryGetValue(r.Story, out var l)) dogrular[r.Story] = l = new();
            l.Add((r.Beam, r.Xi, r.Yi, r.Xj, r.Yj));
        }
        string? AcikliktaKiris(string story, string beam, double x, double y)
        {
            if (double.IsNaN(x) || !dogrular.TryGetValue(story, out var l)) return null;
            foreach (var d in l)
            {
                if (d.Beam == beam) continue;
                double dx = d.X2 - d.X1, dy = d.Y2 - d.Y1, L2 = dx * dx + dy * dy;
                if (L2 < 1e-9) continue;
                double t = ((x - d.X1) * dx + (y - d.Y1) * dy) / L2;
                if (t > 0.0 && t < 1.0 && Py.Hypot(x - (d.X1 + t * dx), y - (d.Y1 + t * dy)) <= AciklikToleransM)
                    return d.Beam;
            }
            return null;
        }

        // yakin dugum aramasi icin: kat basina tasiyici noktalari + kiris uclari (koordinat METRE)
        var nokta = new Dictionary<(string, string), (double X, double Y)>();
        foreach (var p in tables.Points)
            if (!double.IsNaN(p.X) && !double.IsNaN(p.Y)) nokta.TryAdd((p.Story, p.Point), (p.X, p.Y));
        var adaylar = new Dictionary<string, List<(double X, double Y, string Pt, string Ne)>>();
        void Ekle(string story, double x, double y, string pt, string ne)
        {
            if (double.IsNaN(x) || double.IsNaN(y)) return;
            if (!adaylar.TryGetValue(story, out var l)) adaylar[story] = l = new();
            l.Add((x, y, pt, ne));
        }
        foreach (var kv in mesnetler)
            if (nokta.TryGetValue((kv.Key.Story, kv.Key.Point), out var xy))
                Ekle(kv.Key.Story, xy.X, xy.Y, kv.Key.Point, $"{kv.Value.Tip} {kv.Value.Ad}");
        foreach (var r in done)
        {
            Ekle(r.Story, r.Xi, r.Yi, r.UniquePtI, $"kiris {r.Beam} I ucu");
            Ekle(r.Story, r.Xj, r.Yj, r.UniquePtJ, $"kiris {r.Beam} J ucu");
        }

        // dusey yuk kesmesi: kiris basina istasyon -> en buyuk |V2|
        var kesme = new Dictionary<(string, string), List<(double St, double V)>>();
        if (tables.Forces != null && duseyKombinasyon.Trim().Length > 0)
            foreach (var f in tables.Forces)
                if (string.Equals(f.OutputCase.Trim(), duseyKombinasyon.Trim(), StringComparison.OrdinalIgnoreCase)
                    && !double.IsNaN(f.V2) && !double.IsNaN(f.Station))
                {
                    if (!kesme.TryGetValue((f.Story, f.Beam), out var l)) kesme[(f.Story, f.Beam)] = l = new();
                    l.Add((f.Station, Math.Abs(f.V2)));
                }

        foreach (var r in done)
        {
            string Tip(string uc, string pt)
            {
                if (derinlikler.TryGetValue((r.Story, r.Beam, uc), out var m) && (m.Tip == "kolon" || m.Tip == "perde"))
                    return m.Tip;
                if (pt.Length == 0) return "";
                if (derece.TryGetValue((r.Story, pt), out int c) && c > 1) return "kiris";
                var (x, y) = uc == "I" ? (r.Xi, r.Yi) : (r.Xj, r.Yj);
                return AcikliktaKiris(r.Story, r.Beam, x, y) != null ? "kiris" : "serbest";
            }

            r.UcTipiI = mesnetVar ? Tip("I", r.UniquePtI) : "";
            r.UcTipiJ = mesnetVar ? Tip("J", r.UniquePtJ) : "";
            if (!mesnetVar) continue;

            bool sI = r.UcTipiI == "serbest", sJ = r.UcTipiJ == "serbest";
            var f = new List<string>();

            if (sI && sJ)
            {
                r.Konsol = "IKI UC SERBEST";
                son.IkiUcSerbest++;
                f.Add("MODEL? IKI UCU DA SERBEST - kiris hicbir kolona/perdeye/kirise bagli degil");
            }
            else if (sI || sJ)
            {
                string uc = sI ? "I" : "J", ankUc = sI ? "J" : "I";
                string ankTip = sI ? r.UcTipiJ : r.UcTipiI;
                r.Konsol = uc;
                son.Konsol++;
                derinlikler.TryGetValue((r.Story, r.Beam, ankUc), out var ank);
                f.Add($"KONSOL - {uc} ucu serbest, ankastre uc {ankUc}: {ankTip}" + (ank.Ad.Length > 0 ? $" {ank.Ad}" : ""));
                if (ankTip == "kiris")
                {
                    son.KiriseSaplanan++;
                    f.Add("MODEL? KIRISE SAPLANAN KONSOL - ankastre ucu kolon/perde degil, tasiyici kirisin burulmasina guveniyor");
                }

                // dusey yukte serbest uctaki kesme
                if (kesme.TryGetValue((r.Story, r.Beam), out var l) && l.Count >= 2)
                {
                    double s0 = l.Min(x => x.St), s1 = l.Max(x => x.St), tol = 0.1 * Math.Max(s1 - s0, 1e-6);
                    double vI = l.Where(x => x.St <= s0 + tol).Max(x => x.V);
                    double vJ = l.Where(x => x.St >= s1 - tol).Max(x => x.V);
                    double vS = sI ? vI : vJ, vA = sI ? vJ : vI;
                    if (vS > SerbestKesmeEsikKN && vS > SerbestKesmeOrani * vA)
                    {
                        son.SerbestUctaKesme++;
                        f.Add($"MODEL? SERBEST UCTA KESME {Py.F(vS, 1)} kN (ankastre ucta {Py.F(vA, 1)} kN, " +
                              $"'{duseyKombinasyon}') - uc bir yere dayaniyor ya da ucta tekil yuk var");
                    }
                }
            }

            // serbest ucun yaninda baglanmamis eleman
            foreach (var (uc, pt, x, y, serbest) in new[] { ("I", r.UniquePtI, r.Xi, r.Yi, sI), ("J", r.UniquePtJ, r.Xj, r.Yj, sJ) })
            {
                if (!serbest || double.IsNaN(x) || !adaylar.TryGetValue(r.Story, out var l)) continue;
                var yakin = l.Where(a => a.Pt != pt && !a.Ne.StartsWith($"kiris {r.Beam} "))
                             .Select(a => (D: Py.Hypot(a.X - x, a.Y - y), a.Ne))
                             .Where(a => a.D <= YakinDugumM)
                             .OrderBy(a => a.D).FirstOrDefault();
                if (yakin.Ne != null)
                {
                    son.YakinDugum++;
                    f.Add($"MODEL? {uc} SERBEST UCUNA {Py.F(yakin.D * 100, 0)} cm mesafede BAGLI OLMAYAN {yakin.Ne} var - dugum birlesmemis olabilir");
                }
            }

            // eski genel uyari ("UCUNA BASKA KIRIS BAGLANMIYOR - konsol/serbest uc olabilir") yalniz uc dugumlerine
            // bakiyordu; aciklik ustundeki dugume oturan kiriste de cikiyordu. Yerini yukaridaki siniflama aldi.
            var eski = r.Flags.Split("; ", StringSplitOptions.RemoveEmptyEntries)
                              .Where(x => !x.Contains("UCUNA BASKA KIRIS BAGLANMIYOR"));
            r.Flags = string.Join("; ", f.Concat(eski));
        }

        return son;
    }
}
