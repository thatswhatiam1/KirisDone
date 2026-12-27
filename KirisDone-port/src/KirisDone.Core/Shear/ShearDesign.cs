using KirisDone.Core.Design;
using KirisDone.Core.Model;

namespace KirisDone.Core.Shear;

/// <summary>Bir kiris icin kesmeden gelen ciroz ihtiyaci.</summary>
public sealed class CirozSonucu
{
    public string Story = "";
    public string Beam = "";
    public double V2ZarfKN;
    public double CirozKesme = double.NaN;   // NaN = kesit yetersiz
    public bool KesitYetersiz;
}

/// <summary>
/// Kesme tahkiki ile boyuna done arasindaki kopru (shear_design.py portu).
///
/// Neden gerekli: boyuna donati ADEDI ciroz adedine bagli (adet >= 2 + ciroz,
/// cunku her ciroz kancasi ustte ve altta bir cubuk bulmali). Ciroz adedi iki
/// kaynaktan gelir: genislik kurali (santiye pratigi) ve KESME KAPASITESI
/// ihtiyaci. Ikincisi hesaba katilmazsa kesmesi yuksek kirislerde boyuna
/// donati adedi eksik kalir.
///
/// NOT: Python'daki kesme_senkron_kontrol() BURAYA PORTLANMADI - o, vendor
/// kopyasinin (kesme/) kaynakla (../kesme-tahkik/) ayni kalip kalmadigini AST
/// ile karsilastiran bir GELISTIRME araci. C# tarafinda vendor kopyasi diye
/// bir sey yok; tek kaynak var.
/// </summary>
public static class ShearDesign
{
    /// <summary>design._prepare ciktisindan kesme tarafinin bekledigi kesit tablosu.</summary>
    public static List<SectionDim> SectionDimsTable(List<PreparedBeam> merged)
    {
        var gorulen = new HashSet<(string, string)>();
        var outp = new List<SectionDim>();

        foreach (var m in merged)
        {
            if (!gorulen.Add((m.Story, m.Beam))) continue;   // drop_duplicates
            outp.Add(new SectionDim
            {
                Story = m.Story,
                Beam = m.Beam,
                SectionProperty = m.Section,
                BwMm = m.BwMm,
                HMm = m.HMm,
            });
        }

        return outp;
    }

    /// <summary>Her (Story, Beam) icin tum kombinasyon/istasyonlardaki en buyuk |V2|.</summary>
    public static List<(string Story, string Beam, double V2)> V2Envelope(
        IReadOnlyList<ForceRow> forces)
    {
        var env = new Dictionary<(string, string), double>();

        foreach (var f in forces)
        {
            double a = Math.Abs(f.V2);
            var key = (f.Story, f.Beam);
            env[key] = env.TryGetValue(key, out double v) ? Math.Max(v, a) : a;
        }

        // groupby(...) anahtarlari SIRALI doner
        return env
            .OrderBy(kv => kv.Key.Item1, StringComparer.Ordinal)
            .ThenBy(kv => kv.Key.Item2, StringComparer.Ordinal)
            .Select(kv => (kv.Key.Item1, kv.Key.Item2, kv.Value))
            .ToList();
    }

    /// <summary>
    /// Sarilma bolgesinde Vc = 0 alinan satirlarin kiris basina en buyuk |V2|'si (TBDY 7.4.5.3).
    /// Deprem payi sorulmayan profilde (ACI) butun zarf boyle sayilir.
    /// </summary>
    private static Dictionary<(string, string), double> VcSifirZarfi(
        IReadOnlyList<ForceRow> forces, IReadOnlyDictionary<(string, string), SectionDim> kesit,
        DesignParams p, DepremPayi? pay)
    {
        var yn = p.Yonetmelik;
        var zarf = new Dictionary<(string, string), double>();
        if (!yn.DepremdeVcSifir) return zarf;

        foreach (var kiris in forces.GroupBy(f => (f.Story, f.Beam)))
        {
            if (!kesit.TryGetValue(kiris.Key, out var sec)) continue;
            double min = kiris.Min(f => f.Station), max = kiris.Max(f => f.Station);
            double boy = p.SarilmaKatsayi * sec.HMm / 1000.0;

            foreach (var f in kiris)
            {
                bool sarilma = yn.VcSifirDepremPayi <= 0
                               || ShearCore.ClassifyZone(f.Station, min, max, boy) != "middle";
                if (!DepremPayi.VcSifirMi(yn, sarilma, f, pay)) continue;
                zarf[kiris.Key] = Math.Max(zarf.GetValueOrDefault(kiris.Key), Math.Abs(f.V2));
            }
        }
        return zarf;
    }

    /// <summary>
    /// Her kiris icin gerekli ciroz adedini kesme kapasitesine gore tasarlar.
    /// KesitYetersiz=true olanlarda Vmax asilmistir; hicbir ciroz sayisi yetmez.
    /// </summary>
    public static List<CirozSonucu> DesignCiroz(
        IReadOnlyList<ForceRow> forces, List<SectionDim> sectionDims, DesignParams p,
        DepremPayi? pay = null)
    {
        var secByKey = new Dictionary<(string, string), SectionDim>();
        foreach (var s in sectionDims) secByKey.TryAdd((s.Story, s.Beam), s);

        double govdeCap = p.GovdeCaplar.Count > 0 ? p.GovdeCaplar.Min() : 12.0;

        var outp = new List<CirozSonucu>();
        var vcSifirZarf = VcSifirZarfi(forces, secByKey, p, pay);

        foreach (var (story, beam, v2) in V2Envelope(forces))
        {
            if (!secByKey.TryGetValue((story, beam), out var sec)) continue;
            if (double.IsNaN(sec.BwMm) || double.IsNaN(sec.HMm)) continue;

            // V2 zarfi kirisin EN BUYUK kesmesidir ve o da uclarda, yani
            // SARILMA bolgesinde olusur. Ciroz ihtiyaci bu yuzden sarilma
            // araligiyla hesaplanir - eskiden orta bolge araligi (150)
            // kullaniliyordu ve gereginden fazla ciroz cikiyordu.
            double Ciroz(double ve, bool vcSifir) => ShearPipeline.SuggestCirozAndGovde(
                ve, p.Fck, p.Fyk, p.PaspayiMm,
                sec.BwMm, sec.HMm, p.EtriyeCapMm, p.SarilmaSMm,
                p.EtriyeKolSayisi, p.DisEtriyeAdedi, govdeCap, p.Yonetmelik,
                vcSifir: vcSifir, genislikCiroz: p.Ayarlar.ZorunluCiroz).Ciroz;

            // Deprem kesmesinin baskin oldugu istasyonlarda beton katkisi yok (TBDY 7.4.5.3 /
            // ACI 18.6.5.2); otekilerde var. En buyuk kesme ile Vc = 0'li en buyuk kesme ayri
            // istasyonlarda olabilir - ikisinin de istedigi ciroz verilir.
            double v0 = vcSifirZarf.GetValueOrDefault((story, beam));
            double ciroz = v0 >= v2 ? Ciroz(v0, true)
                         : v0 > 0 ? NanBuyuk(Ciroz(v2, false), Ciroz(v0, true))
                         : Ciroz(v2, false);

            outp.Add(new CirozSonucu
            {
                Story = story,
                Beam = beam,
                V2ZarfKN = v2,
                CirozKesme = ciroz,
                KesitYetersiz = double.IsNaN(ciroz),
            });
        }

        return outp;
    }

    /// <summary>Buyugu; biri NaN ise (Vmax asildi, kesit yetersiz) NaN.</summary>
    private static double NanBuyuk(double a, double b)
        => double.IsNaN(a) || double.IsNaN(b) ? double.NaN : Math.Max(a, b);

    /// <summary>DesignCiroz sonucunu DesignRunner'in bekledigi bicime cevirir.</summary>
    public static Dictionary<(string, string), (double? Ciroz, bool KesitYetersiz)>
        CirozByBeam(List<CirozSonucu> ciroz)
    {
        var outp = new Dictionary<(string, string), (double?, bool)>();
        foreach (var c in ciroz)
            outp[(c.Story, c.Beam)] = (c.CirozKesme, c.KesitYetersiz);
        return outp;
    }

    /// <summary>
    /// Done secimi bittikten sonra, FIILEN secilen ciroz ve govde donatisiyla
    /// tam kesme tahkikini kosar.
    /// </summary>
    /// <summary>
    /// Kiristeki en kucuk boyuna donati capi (mm). ACI 318 18.6.4.4'un
    /// "s &lt;= 6 db" kolu icin gerekir; hicbir cap bilinmiyorsa 0 doner ve
    /// o kol uygulanmaz.
    /// </summary>
    private static double EnKucukBoyunaCap(DoneRow r)
    {
        double en = double.PositiveInfinity;
        foreach (double c in new[] { r.MontajCap, r.AltCap, r.IlaveCapI, r.IlaveCapJ })
            if (!double.IsNaN(c) && c > 0) en = Math.Min(en, c);
        return double.IsInfinity(en) ? 0.0 : en;
    }

    public static (List<ShearRow> Detail, List<ShearRow> Summary, List<BeamProps> Props)
        CheckShear(IReadOnlyList<ForceRow> forces, List<SectionDim> sectionDims,
                   List<DoneRow> done, DesignParams p, DepremPayi? pay = null)
    {
        double govdeVarsayilan = p.GovdeCaplar.Count > 0 ? p.GovdeCaplar.Min() : 12.0;

        var props = new List<BeamProps>();

        foreach (var r in done)
        {
            if (double.IsNaN(r.CirozAdedi)) continue;      // ciroz_adedi.notna()

            props.Add(new BeamProps
            {
                Story = r.Story,
                Beam = r.Beam,
                PhiMm = p.EtriyeCapMm,
                SMm = p.SMm,
                SarilmaSMm = p.SarilmaSMm,
                EtriyeKolSayisi = p.EtriyeKolSayisi,
                DisEtriyeAdedi = p.DisEtriyeAdedi,
                CirozAdedi = r.CirozAdedi,
                BoyunaCapMinMm = EnKucukBoyunaCap(r),
                GovdeCapMm = double.IsNaN(r.GovdeCap) || r.GovdeCap == 0
                    ? govdeVarsayilan : r.GovdeCap,
                GovdeAdet = double.IsNaN(r.GovdeAdet) ? 0.0 : r.GovdeAdet,
                // Tasarim tarafiyla AYNI kural - ikisi ayrisirsa bilerek
                // govdesiz biraktigimiz kiris "govde yetersiz" bayragi alir.
                GovdeGerekli = r.KisaKiris
                    || (!p.GovdeKapali && (p.GovdeHEsigiMm <= 0 || r.HMm >= p.GovdeHEsigiMm)),
            });
        }

        var (detail, summary) = ShearPipeline.RunPipeline(
            forces, sectionDims, props, p.Fck, p.Fyk, p.PaspayiMm,
            p.SarilmaKatsayi, p.Yonetmelik, p.Ayarlar.ZorunluCiroz, pay);

        return (detail, summary, props);
    }

    /// <summary>
    /// Kesme tahkikinde kalan sorunlari kiris bazinda ozetler.
    ///
    /// Ciroz adedini kesmeye gore tasarlamak her sorunu cozmez: Vmax asilmissa
    /// hicbir enine donati duzeni yetmez; AZAMI ARALIK kurali ise ciroz
    /// EKLEYEREK saglanamaz. Bu iki durum done tarafina tasinmazsa Excel'de
    /// "Done" sayfasi sorunsuz gorunur, oysa kiris gevrektir.
    /// </summary>
    public static Dictionary<(string, string), List<string>> KesmeUyarilari(
        List<ShearRow> summary, double sMm, Yonetmelik? y = null)
    {
        var yn = y ?? Yonetmelik.TS500;
        var outp = new Dictionary<(string, string), List<string>>();
        if (summary.Count == 0) return outp;

        foreach (var r in summary)
        {
            var u = new List<string>();

            if (!r.V2UstSinirOk)
                u.Add($"KESME: Vmax ASILDI ({r.Zone} bolgesi, Ve={Py.F(Math.Abs(r.V2), 0)} kN > " +
                      $"Vmax={Py.F(r.V2VmaxKN, 0)} kN, {(r.VmaxMadde.Length > 0 ? r.VmaxMadde : yn.Madde.KesmeUstSinir)}) - " +
                      "KESIT BUYUTULMELI, " +
                      "enine donati eklemek cozmez");
            else if (!r.V2KapasiteOk)
                u.Add($"KESME: kapasite yetersiz ({r.Zone}, Ve={Py.F(Math.Abs(r.V2), 0)} kN > " +
                      $"Vr={Py.F(r.V2VrKN, 0)} kN)");

            if (!r.V2AralikUstSinirOk)
                u.Add($"KESME: etriye araligi s={Py.F(r.SMm > 0 ? r.SMm : sMm, 0)} mm > azami " +
                      $"{Py.F(r.V2SLimitMm, 0)} mm ({r.Zone}, azami etriye araligi) - CIROZ EKLEMEK " +
                      "BUNU COZMEZ, aralik kucultulmeli");

            if (!r.GovdeOk)
                u.Add($"KESME: govde donatisi yetersiz ({r.Zone})");

            if (u.Count == 0) continue;

            var key = (r.Story, r.Beam);
            if (!outp.TryGetValue(key, out var liste)) outp[key] = liste = new List<string>();

            foreach (var x in u)
                if (!liste.Contains(x)) liste.Add(x);     // tekrar edenler eklenmez
        }

        return outp;
    }

    /// <summary>Kesme uyarilarini done satirlarinin flags alanina ekler.</summary>
    public static void UyarilariIsle(List<DoneRow> done,
        Dictionary<(string, string), List<string>> uyarilar)
    {
        if (uyarilar.Count == 0 || done.Count == 0) return;

        foreach (var r in done)
        {
            if (!uyarilar.TryGetValue((r.Story, r.Beam), out var liste)) continue;

            string ek = string.Join("; ", liste);
            if (ek.Length == 0) continue;

            r.Flags = string.Join("; ", new[] { r.Flags, ek }.Where(x => x.Length > 0));
        }
    }
}
