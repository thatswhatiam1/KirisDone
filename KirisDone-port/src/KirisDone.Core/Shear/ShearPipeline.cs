using KirisDone.Core.Model;

using KirisDone.Core.Design;

namespace KirisDone.Core.Shear;

/// <summary>Kesit boyutlari (design._prepare ciktisindan turetilir).</summary>
public sealed class SectionDim
{
    public string Story = "";
    public string Beam = "";
    public string SectionProperty = "";
    public double BwMm = double.NaN;
    public double HMm = double.NaN;
}

/// <summary>Bir kirisin enine donati duzeni.</summary>
public sealed class BeamProps
{
    public string Story = "";
    public string Beam = "";
    public double PhiMm;
    public double EtriyeKolSayisi;
    public double DisEtriyeAdedi;
    public double CirozAdedi;

    /// <summary>
    /// Kiristeki EN KUCUK boyuna donati capi (mm). ACI 318 18.6.4.4'un
    /// "s &lt;= 6 db" kolu bunu ister; 0 ise o kol uygulanamaz.
    /// </summary>
    public double BoyunaCapMinMm;

    /// <summary>Orta bolge etriye araligi (mm).</summary>
    public double SMm;

    /// <summary>Sarilma bolgesi etriye araligi (mm).</summary>
    public double SarilmaSMm;

    public double GovdeCapMm;
    public double GovdeAdet;

    /// <summary>
    /// Bu kirise govde donatisi KONACAK mi? Konmayacaksa kesme tahkiki de
    /// govde alani ISTEMEZ - aksi halde bilerek govdesiz biraktigimiz her
    /// kiris "govde yetersiz" diye bayraklanir.
    /// </summary>
    public bool GovdeGerekli = true;

    /// <summary>Bolgeye gore gecerli aralik.</summary>
    public double SFor(string zone) => zone == "middle" ? SMm : SarilmaSMm;
}

/// <summary>
/// Detay/ozet tablosunun bir satiri: kuvvet + kesit + donati + hesaplananlar.
/// (Python'da bunlarin hepsi ayni DataFrame'in sutunlariydi.)
/// </summary>
public sealed class ShearRow
{
    // kuvvet tablosundan
    public string Story = "";
    public string Beam = "";
    public string OutputCase = "";
    public double Station;
    public double V2;

    public string Zone = "";

    // kesit
    public string SectionProperty = "";
    public double BwMm, HMm;

    // donati
    public double PhiMm, SMm, EtriyeKolSayisi, DisEtriyeAdedi, CirozAdedi;
    public double GovdeCapMm, GovdeAdet;
    public double BoyunaCapMinMm;

    // hesaplananlar
    public double V2VeKN, V2VcrKN, V2VcKN, V2VwKN, V2VrKN, V2VmaxKN, V2AwS, V2AwSMin;
    public bool V2UstSinirOk, V2KapasiteOk, V2AsgariDonatiOk;
    public string V2Durum = "";
    public double V2KolEfektif;
    public double V2SLimitMm;
    public bool V2AralikUstSinirOk;
    public string Durum = "";
    public double CirozMinGerekli;
    public bool CirozAralikOk;
    public double GovdeGerekliMm2, GovdeVerilenMm2;
    public bool GovdeOk;
    public double OnerilenKolSayisi, OnerilenGovdeAdet;
    public double KritiklikOrani;
    public int GevrekFlag;

    public bool GovdeGerekli = true;

    /// <summary>Bu satirda betonun kesme katkisi sifir alindi (sarilma bolgesi, deprem kesmesi baskin).</summary>
    public bool VcSifir;

    /// <summary>Vmax'i belirleyen madde (uyari metni icin).</summary>
    public string VmaxMadde = "";
}

/// <summary>
/// Kuvvet + kesit + donati tablolarini birlestirip TS500/TBDY kontrollerini
/// uygulayan katman (kesme/pipeline.py portu).
///
/// Tek eksen modeli: kapasite kontrolu yalnizca V2 icin. Etriye, dis etriye
/// (2x katki) ve ciroz (1x katki) birlikte V2 efektif kol sayisini olusturur.
/// </summary>
public static class ShearPipeline
{
    private static readonly string[] ZoneOrder = { "i", "middle", "j" };

    private static int ZoneRank(string z) => Array.IndexOf(ZoneOrder, z);

    /// <summary>
    /// Onerilen toplam efektif kol sayisi: kapasite + asgari donati VE
    /// genislige bagli zorunlu asgari ciroz kuralinin gerektirdiginin buyugu.
    /// Vmax asiliyorsa sonsuz oldugu gibi yansitilir.
    /// </summary>
    public static double CombinedRequiredKol(double veKN, double fck, double fyk,
        double bwMm, double dMm, double phiMm, double sMm,
        double etriyeKol, double disEtriye, double minKol = 2, Yonetmelik? y = null,
        bool vcSifir = false, Func<double, double>? genislikCiroz = null)
    {
        double nCapacity = ShearCore.RequiredKolSayisi(
            veKN, fck, fyk, bwMm, dMm, phiMm, sMm, minKol, y, vcSifir);
        // DUZELTME (2026-10-10): genislik kurali kullanicinin cirozu tablosundan
        // gelir (Ayarlar.ZorunluCiroz). Eskiden burada gomulu kural SABITTI;
        // tablo 70 cm'e 2 dese de kesme tarafi 4 getiriyor, tik etkisiz
        // gorunuyor ve yanlis "CIROZ KESMEDEN GELDI" bayragi cikiyordu.
        double nWidthMin = etriyeKol + 2.0 * disEtriye
                           + (genislikCiroz ?? ShearCore.MinCirozByWidth)(bwMm);

        return double.IsInfinity(nCapacity) ? nCapacity : Math.Max(nCapacity, nWidthMin);
    }

    /// <summary>Detay ve ozet tablolarini uretir.</summary>
    public static (List<ShearRow> Detail, List<ShearRow> Summary) RunPipeline(
        IReadOnlyList<ForceRow> forces,
        IReadOnlyList<SectionDim> sectionDims,
        IReadOnlyList<BeamProps> props,
        double fck, double fyk, double paspayiMm,
        double sarilmaKatsayi = 2.0, Yonetmelik? y = null,
        Func<double, double>? genislikCiroz = null, DepremPayi? pay = null)
    {
        var genislik = genislikCiroz ?? ShearCore.MinCirozByWidth;
        // --- bolge referansi: kiris basina min/max Station ---
        var zoneRef = new Dictionary<(string, string), (double Min, double Max)>();
        foreach (var f in forces)
        {
            var key = (f.Story, f.Beam);
            if (zoneRef.TryGetValue(key, out var mm))
                zoneRef[key] = (Math.Min(mm.Min, f.Station), Math.Max(mm.Max, f.Station));
            else
                zoneRef[key] = (f.Station, f.Station);
        }

        var secByKey = new Dictionary<(string, string), SectionDim>();
        foreach (var s in sectionDims) secByKey.TryAdd((s.Story, s.Beam), s);

        var propsByKey = new Dictionary<(string, string), BeamProps>();
        foreach (var p in props) propsByKey.TryAdd((p.Story, p.Beam), p);

        // --- kullanilabilir satirlar: kesit VE donati eslesmis, bw/h dolu ---
        var used = new List<ShearRow>();

        foreach (var f in forces)
        {
            var key = (f.Story, f.Beam);

            if (!secByKey.TryGetValue(key, out var sec)) continue;      // missing_section
            if (!propsByKey.TryGetValue(key, out var pr)) continue;     // missing_props
            if (double.IsNaN(sec.BwMm) || double.IsNaN(sec.HMm)) continue;

            var mmr = zoneRef[key];

            string bolge = ShearCore.ClassifyZone(f.Station, mmr.Min, mmr.Max,
                                                  sarilmaKatsayi * sec.HMm / 1000.0);

            used.Add(new ShearRow
            {
                Story = f.Story,
                Beam = f.Beam,
                OutputCase = f.OutputCase,
                Station = f.Station,
                V2 = f.V2,
                Zone = bolge,
                VcSifir = DepremPayi.VcSifirMi(y ?? Yonetmelik.TS500, bolge != "middle", f, pay),
                SectionProperty = sec.SectionProperty,
                BwMm = sec.BwMm,
                HMm = sec.HMm,
                PhiMm = pr.PhiMm,
                // Aralik BOLGEYE gore: uclarda sarilma araligi, ortada normal.
                SMm = pr.SFor(bolge),
                EtriyeKolSayisi = pr.EtriyeKolSayisi,
                DisEtriyeAdedi = pr.DisEtriyeAdedi,
                CirozAdedi = pr.CirozAdedi,
                BoyunaCapMinMm = pr.BoyunaCapMinMm,
                GovdeCapMm = pr.GovdeCapMm,
                GovdeAdet = pr.GovdeAdet,
                GovdeGerekli = pr.GovdeGerekli,
            });
        }

        if (used.Count == 0) return (new List<ShearRow>(), new List<ShearRow>());

        ComputeChecks(used, fck, fyk, paspayiMm, y, genislik);

        // --- detay sirasi: Story, Beam, Zone(kategorik), Station, OutputCase ---
        var detail = used
            .OrderBy(r => r.Story, StringComparer.Ordinal)
            .ThenBy(r => r.Beam, StringComparer.Ordinal)
            .ThenBy(r => ZoneRank(r.Zone))
            .ThenBy(r => r.Station)
            .ThenBy(r => r.OutputCase, StringComparer.Ordinal)
            .ToList();

        // --- ozet: her (Story, Beam, Zone) icin EN KRITIK satir ---
        // Once gevrek olanlar, sonra kritiklik orani buyuk olanlar.
        // pandas sort_values kararlidir ve NaN'lari (ascending'den bagimsiz)
        // SONA koyar - burada da oyle.
        var ranked = detail
            .OrderBy(r => r.Story, StringComparer.Ordinal)
            .ThenBy(r => r.Beam, StringComparer.Ordinal)
            .ThenBy(r => ZoneRank(r.Zone))
            .ThenByDescending(r => r.GevrekFlag)
            .ThenBy(r => r.KritiklikOrani, NanSonDesc.Instance)
            .ToList();

        var gorulen = new HashSet<(string, string, string)>();
        var summary = new List<ShearRow>();

        foreach (var r in ranked)
            if (gorulen.Add((r.Story, r.Beam, r.Zone))) summary.Add(r);

        summary = summary
            .OrderBy(r => r.Story, StringComparer.Ordinal)
            .ThenBy(r => r.Beam, StringComparer.Ordinal)
            .ThenBy(r => ZoneRank(r.Zone))
            .ToList();

        return (detail, summary);
    }

    /// <summary>
    /// AZALAN siralama icin karsilastirici; NaN her zaman SONA gider.
    /// (pandas na_position="last" varsayilani ascending'den bagimsizdir.)
    /// OrderBy ile kullanildigindan buyukten kucuge siralar.
    /// </summary>
    private sealed class NanSonDesc : IComparer<double>
    {
        public static readonly NanSonDesc Instance = new();

        public int Compare(double a, double b)
        {
            bool na = double.IsNaN(a), nb = double.IsNaN(b);
            if (na && nb) return 0;
            if (na) return 1;       // NaN sona
            if (nb) return -1;
            return b.CompareTo(a);  // azalan
        }
    }

    /// <summary>Tum TS500/TBDY kontrollerini satirlara isler.</summary>
    public static void ComputeChecks(List<ShearRow> used, double fck, double fyk,
                                     double paspayiMm, Yonetmelik? y = null,
                                     Func<double, double>? genislikCiroz = null)
    {
        var genislik = genislikCiroz ?? ShearCore.MinCirozByWidth;
        foreach (var r in used)
        {
            double n2Eff = r.EtriyeKolSayisi + 2.0 * r.DisEtriyeAdedi + 1.0 * r.CirozAdedi;
            double d2 = r.HMm - paspayiMm - 2.0 * r.PhiMm;

            bool sarilma = r.Zone != "middle";
            var a = ShearCore.AxisCheck(r.V2, fck, fyk, r.BwMm, d2, r.PhiMm, n2Eff, r.SMm,
                                        y, r.VcSifir);

            r.V2VeKN = a.VeKN;
            r.V2VcrKN = a.VcrKN;
            r.V2VcKN = a.VcKN;
            r.V2VwKN = a.VwKN;
            r.V2VrKN = a.VrKN;
            r.V2VmaxKN = a.VmaxKN;
            r.VmaxMadde = a.VmaxMadde;
            r.V2AwS = a.AwS;
            r.V2AwSMin = a.AwSMin;
            r.V2UstSinirOk = a.UstSinirOk;
            r.V2KapasiteOk = a.KapasiteOk;
            r.V2AsgariDonatiOk = a.AsgariDonatiOk;
            r.V2Durum = a.Durum;
            r.V2KolEfektif = n2Eff;

            // TS500 8.1.6 azami aralik - Durum'a DAHIL edilir: aralik cok
            // acilirsa hesaplanan Vw fiilen mobilize olmayabilir.
            var (sLimit, aralikOk) = ShearCore.MaxSpacingCheck(
                a.VeKN, a.VcrKN, d2, r.SMm, y, sarilma, r.BoyunaCapMinMm, r.HMm);
            r.V2SLimitMm = sLimit;
            r.V2AralikUstSinirOk = aralikOk;

            r.Durum = (a.Durum == "GEVREK" || !aralikOk) ? "GEVREK" : "SUNEK";

            // Genislige bagli zorunlu asgari ciroz - metraj/detaylandirma
            // kuralidir, sunek/gevrek kararini ETKILEMEZ.
            r.CirozMinGerekli = genislik(r.BwMm);
            r.CirozAralikOk = r.CirozAdedi >= r.CirozMinGerekli;

            if (r.GovdeGerekli)
            {
                var (gGerekli, gVerilen, gOk) =
                    ShearCore.GovdeDonatisiCheck(r.BwMm, r.HMm, r.GovdeCapMm, r.GovdeAdet, y);
                r.GovdeGerekliMm2 = gGerekli;
                r.GovdeVerilenMm2 = gVerilen;
                r.GovdeOk = gOk;
            }
            else
            {
                // Govde donatisi BILEREK konmadi (h esigin altinda ya da
                // kullanici kapatti) - talep de yok.
                r.GovdeGerekliMm2 = 0.0;
                r.GovdeVerilenMm2 = 0.0;
                r.GovdeOk = true;
            }

            r.OnerilenKolSayisi = CombinedRequiredKol(
                r.V2, fck, fyk, r.BwMm, d2, r.PhiMm, r.SMm,
                r.EtriyeKolSayisi, r.DisEtriyeAdedi, minKol: 2, y: y, vcSifir: r.VcSifir,
                genislikCiroz: genislik);
            r.OnerilenGovdeAdet = ShearCore.RequiredGovdeAdet(r.BwMm, r.HMm, r.GovdeCapMm, y: y);

            // .replace(0, nan) - sifira bolme yerine NaN
            r.KritiklikOrani = r.V2VrKN == 0.0 ? double.NaN : r.V2VeKN / r.V2VrKN;
            r.GevrekFlag = r.Durum == "GEVREK" ? 1 : 0;
        }
    }

    /// <summary>
    /// Sabit phi/s/etriye/dis_etriye icin gereken en kucuk ciroz adedi.
    /// Vmax asilan (kesit yetersiz) satirlarda NaN doner.
    /// </summary>
    public static (double Ciroz, double GovdeAdet, double NTotal) SuggestCirozAndGovde(
        double veKN, double fck, double fyk, double paspayiMm,
        double bwMm, double hMm, double phiMm, double sMm,
        double etriyeKol, double disEtriye, double govdeCapMm, Yonetmelik? y = null,
        bool vcSifir = false, Func<double, double>? genislikCiroz = null)
    {
        double d2 = hMm - paspayiMm - 2.0 * phiMm;

        double nTotal = CombinedRequiredKol(veKN, fck, fyk, bwMm, d2, phiMm, sMm,
            etriyeKol, disEtriye, minKol: 2, y: y, vcSifir: vcSifir,
            genislikCiroz: genislikCiroz);

        double ciroz = Math.Ceiling(Math.Max(0.0, nTotal - etriyeKol - 2.0 * disEtriye));
        if (double.IsInfinity(nTotal)) ciroz = double.NaN;

        double govdeAdet = ShearCore.RequiredGovdeAdet(bwMm, hMm, govdeCapMm, y: y);

        return (ciroz, govdeAdet, nTotal);
    }
}
