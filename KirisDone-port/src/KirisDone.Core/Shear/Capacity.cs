using KirisDone.Core.Design;
using KirisDone.Core.Model;

namespace KirisDone.Core.Shear;

/// <summary>Bir kiris icin TBDY 7.4.5 kapasite kesmesi sonucu.</summary>
public sealed class KapasiteSonucu
{
    public string Story = "";
    public string Beam = "";
    public string Section = "";
    public double LnM = double.NaN;

    public double MpINeg = double.NaN, MpIPos = double.NaN;
    public double MpJNeg = double.NaN, MpJPos = double.NaN;
    public double MpToplamKNm = double.NaN;

    public double VdyKN = double.NaN;
    public double VeKapasiteKN = double.NaN;
    public double VeElastikKN = double.NaN;
    public double VeOrani = double.NaN;
    public string KapasiteKontrol = "";
    public double VrSaglananKN = double.NaN;
    public string KesmeYeterli = "";
    public string KapasiteFlag = "";

    /// <summary>
    /// TASARIMA ESAS kesme kuvveti (kN) - D ile artirilmis kombinasyondan.
    /// Kombinasyon secilmemisse Ve(kapasite) kullanilir.
    /// </summary>
    public double VeTasarimKN = double.NaN;

    /// <summary>Tasarim kesmesinin kaynagi - ciktida acikca yazilir.</summary>
    public string VeKaynagi = "";
}

/// <summary>
/// TBDY 2018 Madde 7.4.5 - kirislerde KAPASITE TASARIMI kesme kuvveti
/// (capacity.py portu).
///
///     Ve = Vdy + (Mpi + Mpj) / ln
///
/// Deprem iki yonde de etkiyebildiginden iki kombinasyon denenir, buyugu alinir.
///
/// KABULLER (Excel'in Parametreler sayfasinda da yazar):
/// 1) Mp ~= MpMr x Mr (varsayilan 1.4, arayuzden degistirilebilir).
/// 2) Kesit DIKDORTGEN ve TEK DONATILI kabul edilir; basinc donatisi ve
///    tabliye katkisi ihmal edilir - bu kontrol emniyetli tarafta DEGIL,
///    hafif iyimserdir.
/// 3) Vdy secilen dusey yuk kombinasyonundan alinir; secilmezse Vdy=0 ve
///    Ve eksik cikar - bu durum bayraklanir.
/// </summary>
public static class Capacity
{
    // Malzeme katsayilari, Mp/Mr orani ve sira araligi artik burada sabit
    // degil - Design.Yonetmelik profilinden gelir.

    /// <summary>TBDY/DBYBHY yaklasik bagintisi: Mp ~= 1.4 x Mr. Varsayilan deger.</summary>
    public static double MpMrOrani => Yonetmelik.TS500.MpMrOrani;

    // Parantez ONEMLI - bkz. Bars.BarArea.
    private static double BarArea(double dMm) => Math.PI / 4.0 * (dMm * dMm);

    /// <summary>Cekme donatisinin agirlik merkezine gore faydali yukseklik d (mm).</summary>
    public static double FaydaliYukseklik(double hMm, double paspayiMm, double etriyeCapMm,
                                          double barCapMm, double sira = 1,
                                          Yonetmelik? y = null)
    {
        double ic = paspayiMm + etriyeCapMm + barCapMm / 2.0;
        if (sira >= 2) ic += (barCapMm + (y ?? Yonetmelik.TS500).SiraArasiMm) / 2.0;
        return Math.Max(hMm - ic, 1.0);
    }

    /// <summary>
    /// Dikdortgen, tek donatili kesitin tasima gucu momenti Mr (kNm).
    /// a = As*fyd / (0.85*fcd*b);  Mr = As*fyd*(d - a/2)
    /// </summary>
    public static double MomentTasimaGucu(double asMm2, double bMm, double dMm,
                                          double fck, double fyk, Yonetmelik? y = null)
    {
        var yn = y ?? Yonetmelik.TS500;
        double m = MomentCekirdegi(asMm2, bMm, dMm, yn.Fcd(fck), yn.Fyd(fyk));

        // ACI nominal kapasiteyi hesaplayip SONUNDA phi ile azaltir; TS 500
        // azaltmayi zaten malzeme dayaniminda yapmistir.
        return yn.Format == GuvenlikFormati.DayanimAzaltma ? yn.PhiEgilme * m : m;
    }

    /// <summary>
    /// Olasi (probable) moment kapasitesi Mpr (kNm). ACI 318 18.6.5.1:
    /// nominal kapasite, akma dayanimi 1.25 fy alinarak ve phi UYGULANMADAN
    /// hesaplanir. Carpan 0 ise bu yol kullanilmaz.
    /// </summary>
    public static double MomentOlasi(double asMm2, double bMm, double dMm,
                                     double fck, double fyk, Yonetmelik yn)
    {
        double fy = yn.MprAkmaCarpani * fyk;
        return MomentCekirdegi(asMm2, bMm, dMm, yn.Fcd(fck), fy);
    }

    /// <summary>Ortak cekirdek: a = As*fy/(0.85*fc*b), M = As*fy*(d - a/2).</summary>
    private static double MomentCekirdegi(double asMm2, double bMm, double dMm,
                                          double fc, double fy)
    {
        if (asMm2 <= 0 || dMm <= 0 || bMm <= 0) return 0.0;

        double a = asMm2 * fy / (0.85 * fc * bMm);
        // Asiri donatili kesitte a>d cikabilir; fiziksel degil, kesit zaten
        // gevrek demektir. Kolu sinirlayip devam ediliyor.
        a = Math.Min(a, 0.85 * dMm);

        return asMm2 * fy * (dMm - a / 2.0) / 1.0e6;
    }

    /// <summary>Mesnet ustu FIILI donati alani (montaj + o uctaki ilave), mm2.</summary>
    private static (double Alan, double Cap) UstAlan(DoneRow r, string uc)
    {
        if (double.IsNaN(r.MontajAdet)) return (0.0, 0.0);

        double alan = r.MontajAdet * BarArea(r.MontajCap);
        double cap = r.MontajCap;

        double ad = uc == "I" ? r.IlaveAdetI : r.IlaveAdetJ;
        double ic = uc == "I" ? r.IlaveCapI : r.IlaveCapJ;

        if (!double.IsNaN(ad) && !double.IsNaN(ic))
        {
            alan += ad * BarArea(ic);
            cap = Math.Max(cap, ic);
        }

        return (alan, cap);
    }

    /// <summary>
    /// Bir kiris icin uclardaki plastik momentler (kNm).
    /// neg = mesnet ustu donati akar, pos = alt donati akar.
    /// </summary>
    public static (double INeg, double IPos, double JNeg, double JPos) PlastikMomentler(
        DoneRow r, DesignParams p, double mpMr)
    {
        double fck = p.Fck, fyk = p.Fyk;
        double pas = p.PaspayiMm, etr = p.EtriyeCapMm;
        double bw = r.BwMm, h = r.HMm;

        double ustSira = double.IsNaN(r.MesnetUstSira) ? 1 : (int)r.MesnetUstSira;
        double altSira = double.IsNaN(r.AltSira) ? 1 : (int)r.AltSira;

        double iNeg = 0, iPos = 0, jNeg = 0, jPos = 0;

        // Iki yonetmelik plastik momente iki ayri yoldan gidiyor:
        //   TBDY 7.4.5   Mp ~= 1.4 x Mr        (tasarim momentinin katsayisi)
        //   ACI 18.6.5.1 Mpr, 1.25 fy ile      (nominal, phi yok)
        var yn = p.Yonetmelik;
        double Plastik(double asMm2, double b, double d)
            => yn.MprAkmaCarpani > 0
                ? MomentOlasi(asMm2, b, d, fck, fyk, yn)
                : mpMr * MomentTasimaGucu(asMm2, b, d, fck, fyk, yn);

        foreach (var uc in new[] { "I", "J" })
        {
            var (asUst, capUst) = UstAlan(r, uc);
            // Python: "cap_ust or 16.0" - 0 ise 16 kullanilir
            double dUst = FaydaliYukseklik(h, pas, etr, capUst != 0.0 ? capUst : 16.0,
                ustSira, p.Yonetmelik);
            double neg = Plastik(asUst, bw, dUst);

            double asAlt = double.IsNaN(r.AltAdet) ? 0.0 : r.AltAdet * BarArea(r.AltCap);
            double dAlt = FaydaliYukseklik(h, pas, etr,
                double.IsNaN(r.AltCap) ? 16.0 : r.AltCap, altSira, p.Yonetmelik);
            double pos = Plastik(asAlt, bw, dAlt);

            if (uc == "I") { iNeg = neg; iPos = pos; }
            else { jNeg = neg; jPos = pos; }
        }

        return (iNeg, iPos, jNeg, jPos);
    }

    /// <summary>
    /// Kombinasyon kutusundaki metin -> ad kumesi. Birden cok kombinasyon ';' ile ayrilir
    /// (2026-11-04: kullanici kesme icin listeden BIRDEN COK kombinasyon secebiliyor; tasarim
    /// kesmesi hepsinin en buyugu). Buyuk/kucuk harf ayrilmaz.
    /// </summary>
    public static HashSet<string> KombinasyonKumesi(string? metin)
        => new((metin ?? "").Split(';').Select(x => x.Trim()).Where(x => x.Length > 0),
               StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Secilen kombinasyon(lar)dan kiris basina |V2| (kN). Birden cok kombinasyon verilmisse
    /// (';' ile) HEPSININ en buyugu - zarf secilmis gibi.
    /// </summary>
    public static Dictionary<(string, string), double> DuseyYukKesmesi(
        IReadOnlyList<ForceRow>? forces, string? duseyKombinasyon)
    {
        var outp = new Dictionary<(string, string), double>();
        var hedef = KombinasyonKumesi(duseyKombinasyon);
        if (forces == null || hedef.Count == 0) return outp;

        foreach (var f in forces)
        {
            if (!hedef.Contains(f.OutputCase.Trim())) continue;

            double a = Math.Abs(f.V2);
            var key = (f.Story, f.Beam);
            outp[key] = outp.TryGetValue(key, out double v) ? Math.Max(v, a) : a;
        }

        return outp;
    }

    /// <summary>Kuvvet tablosundaki benzersiz OutputCase adlari (arayuz secimi icin).</summary>
    public static List<string> KombinasyonListesi(IReadOnlyList<ForceRow>? forces)
    {
        if (forces == null || forces.Count == 0) return new List<string>();

        return forces
            .Select(f => f.OutputCase.Trim())
            .Distinct(StringComparer.Ordinal)
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Kesme tahkiki satirlarindan kiris basina SAGLANAN en kucuk uc Vr'si (kN).
    ///
    /// SARILMA bolgelerinin (i / j) en kucugu alinir, orta bolge DAHIL DEGIL.
    /// Sebebi: kapasite kesmesi plastik mafsallarin olustugu UCLARDA en
    /// buyuktur ve orada sarilma araligi (sik etriye) gecerlidir. Butun
    /// bolgelerin minimumu alinsaydi, ortadaki seyrek etriyenin Vr'si
    /// uclardaki talebe karsi kullanilir ve kiris haksiz yere kalirdi.
    /// </summary>
    public static Dictionary<(string, string), double> VrByBeam(List<ShearRow> summary)
    {
        var outp = new Dictionary<(string, string), double>();

        foreach (var r in summary)
        {
            if (r.Zone == "middle") continue;

            var key = (r.Story, r.Beam);
            double v = r.V2VrKN;
            outp[key] = outp.TryGetValue(key, out double eski) ? Math.Min(eski, v) : v;
        }

        // Uc bolgesi hic yoksa (beklenmez) orta bolgeye dus.
        foreach (var r in summary)
        {
            var key = (r.Story, r.Beam);
            if (!outp.ContainsKey(key)) outp[key] = r.V2VrKN;
        }

        return outp;
    }

    /// <summary>
    /// Kiris basina, TASARIM kesmesinin (en buyuk |V2|) KENDI satirindaki Vr (kN).
    ///
    /// Vc istasyona gore degisebilir (TBDY 7.4.5.3): yuzde sayilip biraz iceride sifir olabilir.
    /// En buyuk kesme baska istasyonun Vr'siyle karsilastirilirsa yeterli kiris "KESME YETERSIZ"
    /// gorunurdu. Oteki istasyonlari kesme tahkiki kendi satirinda zaten denetliyor.
    /// </summary>
    public static Dictionary<(string, string), double> VrTasarim(List<ShearRow> detay)
        => detay.GroupBy(r => (r.Story, r.Beam)).ToDictionary(
            g => g.Key,
            g => g.OrderByDescending(r => r.V2VeKN).ThenBy(r => r.V2VrKN).First().V2VrKN);

    /// <summary>
    /// Her kiris icin Ve(kapasite) hesaplar ve iki karsilastirma yapar:
    /// 1) Ve(kapasite) &lt;= Ve(lineer elastik) - tasarimin TEMELI dogru mu?
    /// 2) Ve(kapasite) &lt;= Vr(saglanan)       - ASIL guvenlik sorusu.
    /// </summary>
    public static List<KapasiteSonucu> KapasiteKontrolu(
        List<DoneRow> done, IReadOnlyList<ForceRow>? forces, DesignParams p,
        string? duseyKombinasyon, double mpMr,
        Dictionary<(string, string), double>? vr = null)
    {
        vr ??= new Dictionary<(string, string), double>();
        var vdy = DuseyYukKesmesi(forces, duseyKombinasyon);

        // D ile artirilmis kombinasyondan gelen kesme - TASARIMA ESAS olan bu.
        // Bos ise sozluk bos doner ve asagida Ve(kapasite)'ye dusulur.
        var vD = DuseyYukKesmesi(forces, p.KesmeKombinasyonu);
        bool dVar = p.KesmeKombinasyonu.Trim().Length > 0 && vD.Count > 0;

        var elastik = new Dictionary<(string, string), double>();
        if (forces is { Count: > 0 })
        {
            foreach (var f in forces)
            {
                double a = Math.Abs(f.V2);
                var key = (f.Story, f.Beam);
                elastik[key] = elastik.TryGetValue(key, out double v) ? Math.Max(v, a) : a;
            }
        }

        var kayit = new List<KapasiteSonucu>(done.Count);

        foreach (var r in done)
        {
            double ln = double.IsNaN(r.LnM) ? 0.0 : r.LnM;

            if (double.IsNaN(r.BwMm) || double.IsNaN(r.MontajAdet) || ln <= 0)
            {
                kayit.Add(new KapasiteSonucu
                {
                    Story = r.Story, Beam = r.Beam, Section = r.Section,
                    LnM = ln > 0 ? ln : double.NaN,
                    KapasiteKontrol = "HESAPLANAMADI",
                    KesmeYeterli = "HESAPLANAMADI",
                    KapasiteFlag = "KAPASITE KONTROLU YAPILAMADI - kesit/donati " +
                                   "veya net aciklik belirlenemedi",
                });
                continue;
            }

            var (iNeg, iPos, jNeg, jPos) = PlastikMomentler(r, p, mpMr);
            double toplam = Math.Max(iNeg + jPos, iPos + jNeg);

            vdy.TryGetValue((r.Story, r.Beam), out double vDusey);
            double veKap = vDusey + toplam / ln;

            double veEl = elastik.TryGetValue((r.Story, r.Beam), out double e) ? e : double.NaN;

            string durum;
            double oran;
            string flag;

            if (double.IsNaN(veEl) || veEl <= 0)
            {
                durum = "HESAPLANAMADI";
                oran = double.NaN;
                flag = "KAPASITE KONTROLU YAPILAMADI - kirise ait V2 kuvveti yok";
            }
            else
            {
                oran = veKap / veEl;
                durum = veEl + 1e-9 >= veKap ? "OK!" : "NOT OK!";
                // Tasarim TEMELI uyarisi tek basina bayrak uretmez.
                flag = "";
            }

            // --- TASARIMA ESAS kesme kuvveti ---
            // TBDY 7.4.5, kapasite kesmesinin D'li birlesimden cikan degerden
            // buyuk alinmasini gerektirmiyor. Kullanici karari: D'li
            // kombinasyon secilmisse tasarim ondan yurur, Mp'den gelen Ve
            // yalnizca BILGI olarak raporlanir.
            double veTasarim;
            string veKaynagi;

            if (dVar && vD.TryGetValue((r.Story, r.Beam), out double vd))
            {
                veTasarim = vd;
                veKaynagi = p.KesmeKombinasyonu;
            }
            else
            {
                veTasarim = veKap;
                veKaynagi = $"Mp ({p.Yonetmelik.Madde.KapasiteKesmesi})";
            }

            // --- asil guvenlik sorusu: saglanan Vr, tasarim kesmesini tasiyor mu?
            bool vrVar = vr.TryGetValue((r.Story, r.Beam), out double vR);
            string kesmeDurum;

            if (!vrVar)
            {
                kesmeDurum = "HESAPLANMADI";
            }
            else if (vR + 1e-9 >= veTasarim)
            {
                kesmeDurum = "OK!";
            }
            else
            {
                kesmeDurum = "NOT OK!";
                flag = $"KESME YETERSIZ: Ve={Py.F(veTasarim, 0)} kN ({veKaynagi}) > " +
                       $"saglanan Vr={Py.F(vR, 0)} kN - etriye araligi kucultulmeli veya " +
                       "ciroz/kol sayisi artirilmali";
            }

            if (durum == "NOT OK!" && kesmeDurum == "OK!")
                // DIKKAT: bayrak metninde ';' KULLANILMAZ - flags alaninda
                // bayraklar '; ' ile ayriliyor.
                flag = $"BILGI - kapasite kesmesi Ve={Py.F(veKap, 0)} kN, cozumden gelen " +
                       $"Ve={Py.F(veEl, 0)} kN'un x{Py.F(oran, 2)} kati, ancak secilen enine " +
                       $"donati (Vr={Py.F(vR, 0)} kN) yine de YETERLI";

            if (vdy.Count == 0)
                flag = string.Join("; ", new[]
                {
                    flag,
                    "KAPASITE KESMESI: dusey yuk kombinasyonu secilmedi, Vdy=0 " +
                    "alindi - Ve OLDUGUNDAN KUCUK",
                }.Where(x => x.Length > 0));

            kayit.Add(new KapasiteSonucu
            {
                Story = r.Story, Beam = r.Beam, Section = r.Section,
                LnM = Py.Round(ln, 3),
                MpINeg = Py.Round(iNeg, 1),
                MpIPos = Py.Round(iPos, 1),
                MpJNeg = Py.Round(jNeg, 1),
                MpJPos = Py.Round(jPos, 1),
                MpToplamKNm = Py.Round(toplam, 1),
                VdyKN = Py.Round(vDusey, 1),
                VeKapasiteKN = Py.Round(veKap, 1),
                VeElastikKN = double.IsNaN(veEl) ? double.NaN : Py.Round(veEl, 1),
                VeOrani = double.IsNaN(oran) ? double.NaN : Py.Round(oran, 3),
                KapasiteKontrol = durum,
                VrSaglananKN = vrVar ? Py.Round(vR, 1) : double.NaN,
                KesmeYeterli = kesmeDurum,
                KapasiteFlag = flag,
                VeTasarimKN = Py.Round(veTasarim, 1),
                VeKaynagi = veKaynagi,
            });
        }

        return kayit;
    }

    /// <summary>Kapasite bayraklarini done satirlarinin flags alanina ekler.</summary>
    public static void FlagleriIsle(List<DoneRow> done, List<KapasiteSonucu> kap)
    {
        if (kap.Count == 0 || done.Count == 0) return;

        var esle = new Dictionary<(string, string), string>();
        foreach (var k in kap) esle[(k.Story, k.Beam)] = k.KapasiteFlag;

        foreach (var r in done)
        {
            if (!esle.TryGetValue((r.Story, r.Beam), out string? ek) || ek.Length == 0) continue;
            r.Flags = string.Join("; ", new[] { r.Flags, ek }.Where(x => x.Length > 0));
        }
    }

    /// <summary>
    /// flags icinde kapasite kontrolunden gelen bayraklarin oneki. Uyarilar
    /// sayfasi bunlari TEK BASINA uyari saymaz; aksi halde her kiris uyarili
    /// gorunur ve sayfa Done'nin kopyasi olur.
    /// </summary>
    public static readonly string[] FlagOnekleri =
    {
        "KAPASITE KESMESI", "BILGI - kapasite kesmesi", "KAPASITE KONTROLU YAPILAMADI",
    };

    /// <summary>Bir flags metni SADECE kapasite kontrolunden mi geliyor?</summary>
    public static bool SadeceKapasiteBayragi(string? flag)
    {
        if (string.IsNullOrEmpty(flag)) return true;

        foreach (var parca in flag.Split("; "))
        {
            string p = parca.Trim();
            if (p.Length > 0 && !FlagOnekleri.Any(o => p.StartsWith(o, StringComparison.Ordinal)))
                return false;
        }

        return true;
    }
}
