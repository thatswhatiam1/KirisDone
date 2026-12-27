using KirisDone.Core.Design;
using KirisDone.Core.Model;

namespace KirisDone.Core.Shear;

/// <summary>Tek bir kesme dogrultusu icin TS500 kontrol sonucu.</summary>
public sealed class AxisResult
{
    public double VeKN, VcrKN, VcKN, VwKN, VrKN, VmaxKN, AwS, AwSMin;
    public bool UstSinirOk, KapasiteOk, AsgariDonatiOk;
    public string Durum = "";

    /// <summary>Vmax'i belirleyen madde (iki ust sinirin kucugu).</summary>
    public string VmaxMadde = "";
}

/// <summary>
/// TBDY 2018 / TS500 kiris kesme tahkiki - hesap cekirdegi (kesme/core.py portu).
///
/// Kaynak: TS 500 (Subat 2000), Madde 8.1.3 - 8.1.6.
///     Vcr = 0.65 * fctd * bw * d          (Denklem 8.1, kirislerde Nd=0)
///     Vc  = 0.8 * Vcr                     (8.4)
///     Vw  = Aw * fywd * d / s             (8.5)
///     Vr  = Vc + Vw                       (8.2/8.3)
///     Asw/s >= 0.3 * (fctd/fywd) * bw     (asgari kesme donatisi, 8.6)
///     Vd <= 0.22 * fcd * bw * d           (ust sinir, 8.7)
/// TBDY 2018 (2026-12-27):
///     Ve <= 0.85 * bw * d * kok(fck)      (ikinci ust sinir, 7.4.5.2 - kucugu gecerli)
///     sarilma bolgesinde deprem kesmesi baskinsa Vc = 0   (7.4.5.3, bkz. DepremPayi)
///
/// Python tarafi numpy ile vektorel calisiyor; burada satir satir - sonuc
/// ayni, ara dizi tutmaya gerek yok.
/// </summary>
public static class ShearCore
{
    // Malzeme katsayilari, kesme katsayilari ve govde orani artik burada
    // sabit degil - Design.Yonetmelik profilinden gelir. Parametre
    // verilmezse TS 500 profili kullanilir; sayilar eskisiyle AYNIDIR.

    /// <summary>Beton tasarim eksenel cekme dayanimi (MPa).</summary>
    public static double FctdFromFck(double fck, Yonetmelik? y = null)
        => (y ?? Yonetmelik.TS500).Fctd(fck);

    /// <summary>Beton tasarim basinc dayanimi (MPa).</summary>
    public static double FcdFromFck(double fck, Yonetmelik? y = null)
        => (y ?? Yonetmelik.TS500).Fcd(fck);

    /// <summary>Enine donati tasarim akma dayanimi (MPa).</summary>
    public static double FywdFromFyk(double fyk, Yonetmelik? y = null)
        => (y ?? Yonetmelik.TS500).Fyd(fyk);

    /// <summary>
    /// Bir kesme dogrultusu icin TS500 kontrolu. Ve mutlak deger alinir,
    /// kolSayisi zaten efektif TOPLAM kol sayisi olmalidir. vcSifir: bu kesitte betonun kesme
    /// katkisi sayilmaz (karari cagiran verir: DepremPayi.VcSifirMi).
    /// </summary>
    public static AxisResult AxisCheck(double veKN, double fck, double fyk,
        double bwMm, double dMm, double phiMm, double kolSayisi, double sMm,
        Yonetmelik? y = null, bool vcSifir = false)
    {
        var yn = y ?? Yonetmelik.TS500;
        bool aci = yn.KesmeBicimi == KesmeFormu.Aci318;
        double ve = Math.Abs(veKN);

        double fctd = FctdFromFck(fck, yn);
        double fcd = FcdFromFck(fck, yn);
        double fywd = FywdFromFyk(fyk, yn);

        // Vcr TS 500'e ozgu bir ara buyuk; ACI'de karsiligi yok, Vc
        // dogrudan hesaplanir ve rapor sutunu Vc ile ayni doldurulur.
        double vcrN, vcN;
        if (aci)
        {
            // ACI 318 22.5.5.1: Vc = 0.17 lambda sqrt(f'c) bw d
            vcrN = yn.AciVcKatsayi * yn.Lambda * Math.Sqrt(fck) * bwMm * dMm;
            // 18.6.5.2: sarilma bolgesinde deprem kesmesi baskinsa Vc = 0
            vcN = vcSifir ? 0.0 : vcrN;
        }
        else
        {
            vcrN = yn.VcrKatsayi * fctd * bwMm * dMm;
            vcN = vcSifir ? 0.0 : yn.VcVcrOrani * vcrN;
        }

        // Parantez ONEMLI: Python "n * (pi/4) * phi**2" once kareyi alir.
        // Carpma sirasi degisirse sonuc son bitte kayar - gercek veride
        // Vw'de yakalandi (334.64791309978233 / ...24).
        double awMm2 = kolSayisi * (Math.PI / 4.0) * (phiMm * phiMm);

        // np.where(s > 0, ..., np.nan)
        double awS = sMm > 0 ? awMm2 / sMm : double.NaN;
        double vwN = sMm > 0 ? awMm2 * fywd * dMm / sMm : double.NaN;

        double vrN, vmaxN, awSMin;
        string vmaxMadde = yn.Madde.KesmeUstSinir;
        if (aci)
        {
            // Nominal kapasite once, azaltma SONRA - ACI 21.2.1.
            vrN = yn.PhiKesme * (vcN + vwN);
            // 22.5.1.2: Vn <= Vc + 0.66 sqrt(f'c) bw d.
            // Vc burada TASARIMDA kullanilan hali - sarilma bolgesinde
            // 18.6.5.2 ile sifirlanmissa ust sinir da o kadar iner. Once
            // sifirlanmamis vcrN yazilmisti; o EMNIYETSIZ taraftaydi.
            vmaxN = yn.PhiKesme
                * (vcN + yn.AciVsUstSinirKatsayi * Math.Sqrt(fck) * bwMm * dMm);
            // 9.6.3.4: (Av/s)min = max(0.062 sqrt(f'c), 0.35) * bw / fyt
            awSMin = Math.Max(yn.AciAvMinKokKatsayi * Math.Sqrt(fck),
                              yn.AciAvMinTabanKatsayi) * bwMm / fywd;
        }
        else
        {
            vrN = vcN + vwN;
            (vmaxN, vmaxMadde) = UstSinir(yn, fck, fcd, bwMm, dMm);
            awSMin = yn.AsgariKesmeDonatiKatsayi * (fctd / fywd) * bwMm;
        }

        double veN = ve * 1000.0;

        bool ustSinirOk = veN <= vmaxN;
        bool kapasiteOk = vrN >= veN;
        bool asgariOk = awS >= awSMin;

        return new AxisResult
        {
            VeKN = ve,
            VcrKN = vcrN / 1000.0,
            VcKN = vcN / 1000.0,
            VwKN = vwN / 1000.0,
            VrKN = vrN / 1000.0,
            VmaxKN = vmaxN / 1000.0,
            AwS = awS,
            AwSMin = awSMin,
            UstSinirOk = ustSinirOk,
            KapasiteOk = kapasiteOk,
            AsgariDonatiOk = asgariOk,
            Durum = ustSinirOk && kapasiteOk ? "SUNEK" : "GEVREK",
            VmaxMadde = vmaxMadde,
        };
    }

    /// <summary>
    /// TS 500 / TBDY kesme ust siniri (N): 0.22 fcd bw d ile 0.85 kok(fck) bw d'nin KUCUGU ve
    /// onu belirleyen madde. C30'da ilki, C35 ve ustunde ikincisi.
    /// </summary>
    private static (double VmaxN, string Madde) UstSinir(
        Yonetmelik yn, double fck, double fcd, double bwMm, double dMm)
    {
        double ezilme = yn.VmaxKatsayi * fcd * bwMm * dMm;
        double kok = yn.VmaxKokKatsayi * Math.Sqrt(fck) * bwMm * dMm;
        return yn.VmaxKokKatsayi > 0 && kok < ezilme
            ? (kok, yn.Madde.KesmeUstSinirKok)
            : (ezilme, yn.Madde.KesmeUstSinir);
    }

    /// <summary>
    /// s ve phi sabit tutularak Vr>=Ve ve asgari donatiyi saglayan en kucuk
    /// tam sayi kol sayisi. Vmax asilmissa hicbir kol sayisi yetmez -
    /// sonsuz doner (kesit buyutulmeli).
    /// </summary>
    public static double RequiredKolSayisi(double veKN, double fck, double fyk,
        double bwMm, double dMm, double phiMm, double sMm, double minKol = 1,
        Yonetmelik? y = null, bool vcSifir = false)
    {
        var yn = y ?? Yonetmelik.TS500;
        bool aci = yn.KesmeBicimi == KesmeFormu.Aci318;
        double ve = Math.Abs(veKN);

        double fctd = FctdFromFck(fck, yn);
        double fcd = FcdFromFck(fck, yn);
        double fywd = FywdFromFyk(fyk, yn);

        double vcrN, vcN, vmaxN;
        if (aci)
        {
            vcrN = yn.AciVcKatsayi * yn.Lambda * Math.Sqrt(fck) * bwMm * dMm;
            vcN = vcSifir ? 0.0 : vcrN;
            vmaxN = yn.PhiKesme
                * (vcN + yn.AciVsUstSinirKatsayi * Math.Sqrt(fck) * bwMm * dMm);
        }
        else
        {
            vcrN = yn.VcrKatsayi * fctd * bwMm * dMm;
            vcN = vcSifir ? 0.0 : yn.VcVcrOrani * vcrN;
            vmaxN = UstSinir(yn, fck, fcd, bwMm, dMm).VmaxN;
        }
        double veN = ve * 1000.0;

        double barArea = (Math.PI / 4.0) * (phiMm * phiMm);

        // ACI'de gereken Vs = Ve/phi - Vc  (once azaltmayi geri al)
        double gerekenVsN = aci
            ? Math.Max(0.0, veN / yn.PhiKesme - vcN)
            : Math.Max(0.0, veN - vcN);

        double awSMin = aci
            ? Math.Max(yn.AciAvMinKokKatsayi * Math.Sqrt(fck),
                       yn.AciAvMinTabanKatsayi) * bwMm / fywd
            : yn.AsgariKesmeDonatiKatsayi * (fctd / fywd) * bwMm;

        double nKapasite = barArea > 0
            ? gerekenVsN * sMm / (barArea * fywd * dMm)
            : 0.0;
        double nAsgari = barArea > 0
            ? awSMin * sMm / barArea
            : 0.0;

        double n = Math.Ceiling(Math.Max(Math.Max(nKapasite, nAsgari), minKol));

        return veN > vmaxN ? double.PositiveInfinity : n;
    }
    /// <summary>
    /// BOLGE SINIRI NOKTALARI (2026-11-09, sentetik sinama). Orta bolgenin kesme talebi, bolgenin
    /// sarilma sinirindaki (yuzden k·h) kesmedir. ETABS istasyonlari bu sinira denk gelmeyebilir; orta
    /// bolgede HIC istasyon yoksa orta bolge (s = 150 mm) ne kesme ne azami aralik yonunden kontrol
    /// ediliyordu. Her kiris ve kombinasyon icin iki sinira, komsu istasyonlardan DOGRUSAL ara degerle
    /// V2 (ve P, M3) noktasi eklenir; nokta orta bolgeye siniflanir.
    ///
    /// Ara deger yalniz tabloda PES PESE gelen iki satir arasinda alinir (2026-12-27). Zarf / spektrum
    /// kombinasyonunda Max ve Min ayni adla yazilir; eskiden satirlar istasyona gore siralandigi icin
    /// bir Max ile bir Min satiri eslesebiliyor, sinirdaki kesme kucuk cikiyordu.
    /// </summary>
    public static List<ForceRow> BolgeSiniriEkle(IReadOnlyList<ForceRow> forces,
        IReadOnlyList<SectionDim> dims, double sarilmaKatsayi)
    {
        var h = new Dictionary<(string, string), double>();
        foreach (var d in dims) h.TryAdd((d.Story, d.Beam), d.HMm);

        var sonuc = new List<ForceRow>(forces);
        foreach (var kiris in forces.GroupBy(f => (f.Story, f.Beam)))
        {
            if (!h.TryGetValue(kiris.Key, out double hMm) || double.IsNaN(hMm)) continue;
            double min = kiris.Min(f => f.Station), max = kiris.Max(f => f.Station);
            double boy = Math.Min(sarilmaKatsayi * hMm / 1000.0, (max - min) / 2.0);
            if (max - min - 2 * boy < 1e-3) continue;               // orta bolge yok
            const double pay = 1e-4;                                // siniri orta tarafa al
            foreach (var komb in kiris.GroupBy(f => f.OutputCase))
            {
                var l = komb.ToList();
                foreach (double x in new[] { min + boy + pay, max - boy - pay })
                for (int k = 1; k < l.Count; k++)
                {
                    // Max'tan Min'e gecerken istasyon geri doner: o cift siniri asla aralamaz.
                    var a = l[k - 1]; var b = l[k];
                    if (!(a.Station < x && b.Station > x)) continue;
                    double t = (x - a.Station) / (b.Station - a.Station);
                    double Ara(double u, double v) => double.IsNaN(u) || double.IsNaN(v) ? double.NaN : u + t * (v - u);
                    sonuc.Add(new ForceRow
                    {
                        Story = a.Story, Beam = a.Beam, OutputCase = a.OutputCase, Station = x,
                        P = Ara(a.P, b.P), V2 = Ara(a.V2, b.V2), V3 = Ara(a.V3, b.V3), M3 = Ara(a.M3, b.M3),
                    });
                }
            }
        }
        return sonuc;
    }


    /// <summary>
    /// Station degerini kirisin i / middle / j bolgesine atar.
    ///
    /// Bolge siniri artik kirisi UCE BOLMEK degil, mesnet yuzunden
    /// SARILMA BOYU (TBDY 7.4.4: 2h) kadar iceri gitmektir. Eskisi geometrik
    /// bir yaklasimdi; sik etriye gercekte 2h boyunca konuyor ve kesme
    /// tahkiki de o bolgeyi kendi araligiyla gormeli.
    ///
    /// Sarilma boylari acikligin yarisini asarsa (cok kisa kirisler) orta
    /// bolge kalmaz - tum kiris sarilma sayilir.
    /// </summary>
    public static string ClassifyZone(double station, double stationMin, double stationMax,
                                      double sarilmaBoyu)
    {
        double length = stationMax - stationMin;
        if (length <= 0) return "i";

        double boy = Math.Min(sarilmaBoyu, length / 2.0);

        if (station <= stationMin + boy) return "i";
        if (station >= stationMax - boy) return "j";
        return "middle";
    }

    /// <summary>
    /// Genislige bagli, kesme kapasitesinden BAGIMSIZ zorunlu asgari ciroz
    /// (santiye pratigi): 70cm->4, 80->5, ... her +10 cm'de +1; 70 cm alti 0.
    /// </summary>
    public static double MinCirozByWidth(double bwMm)
    {
        double bwCm = bwMm / 10.0;
        double n = Math.Ceiling((bwCm - 60.0) / 10.0) + 3.0;
        return bwCm < 70.0 ? 0.0 : Math.Max(n, 0.0);
    }

    /// <summary>
    /// TS500 8.1.6 azami etriye araligi: s &lt;= d/2 genel durumda,
    /// Ve &gt; 3*Vcr olan yuksek kesmeli kesitlerde s &lt;= d/4.
    ///
    /// Aralik bu sinirin uzerindeyse hesaplanan Vw'nin fiilen mobilize olacagi
    /// (etriyenin egik catlagi yakalayacagi) garanti edilemez.
    /// </summary>
    public static (double SLimit, bool Ok) MaxSpacingCheck(
        double veKN, double vcrKN, double dMm, double sMm,
        Yonetmelik? y = null, bool sarilmaBolgesi = false,
        double enKucukBoyunaCapMm = 0.0, double hMm = 0.0)
    {
        var yn = y ?? Yonetmelik.TS500;
        double ve = Math.Abs(veKN);
        double sLimit = ve > 3.0 * vcrKN ? dMm / 4.0 : dMm / 2.0;

        // Sarilma bolgesinin kendi ust siniri varsa (ACI 18.6.4.4) o da
        // gecerlidir. Kural tanimli degilse sonsuz doner ve etkisizdir.
        if (sarilmaBolgesi)
            sLimit = Math.Min(sLimit, yn.SarilmaAralikSiniri(dMm, enKucukBoyunaCapMm, hMm));

        return (sLimit, sMm <= sLimit);
    }

    /// <summary>
    /// Sabit govde capi icin gerekli (cift sayiya yuvarlanmis, en az minAdet)
    /// govde donatisi adedi.
    /// </summary>
    public static double RequiredGovdeAdet(double bwMm, double hMm, double capMm,
                                           double minAdet = 2, Yonetmelik? y = null)
    {
        double gerekliAlan = (y ?? Yonetmelik.TS500).GovdeOran * bwMm * hMm;
        double barArea = (Math.PI / 4.0) * (capMm * capMm);

        double n = barArea > 0 ? Math.Ceiling(gerekliAlan / barArea) : minAdet;
        n = Math.Ceiling(n / 2.0) * 2.0;         // simetrik yerlesim icin cift sayi
        return Math.Max(n, minAdet);
    }

    /// <summary>Govde (yan yuzey) donatisi kontrolu: verilen alan >= 0.001*bw*h.</summary>
    public static (double Gerekli, double Verilen, bool Ok) GovdeDonatisiCheck(
        double bwMm, double hMm, double govdeCapMm, double govdeAdet,
        Yonetmelik? y = null)
    {
        double gerekli = (y ?? Yonetmelik.TS500).GovdeOran * bwMm * hMm;
        double verilen = govdeAdet * (Math.PI / 4.0) * (govdeCapMm * govdeCapMm);
        return (gerekli, verilen, verilen >= gerekli);
    }
}
