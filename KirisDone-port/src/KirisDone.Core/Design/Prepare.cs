using KirisDone.Core.Io;
using KirisDone.Core.Model;

namespace KirisDone.Core.Design;

/// <summary>Kiris basina tek satira indirgenmis girdi (design._prepare ciktisi).</summary>
public sealed class PreparedBeam
{
    public string Story = "";
    public string Beam = "";
    public string Section = "";

    public double AsTopI = double.NaN;
    public double AsTopMiddle = double.NaN;
    public double AsTopJ = double.NaN;
    public double AsBotI = double.NaN;
    public double AsBotMiddle = double.NaN;
    public double AsBotJ = double.NaN;

    public string UniqueName = "";
    public string UniquePtI = "";
    public string UniquePtJ = "";
    public double Length = double.NaN;

    public double OffsetI;
    public double OffsetJ;

    public double BwMm = double.NaN;
    public double HMm = double.NaN;

    // --- BURULMA ("Concrete Beam Design Summary" varsa doldurulur) ---
    //
    // Egilme zarfi yalnizca +/-M'den gelen As'i verir. Tasarim ozeti
    // tablosunda TOPLAM sutunlari (AsTopTotal / AsBotTotal) egilme+burulma
    // toplamini tasir; aradaki FARK burulmanin boyuna payidir. Ust/alt
    // dagitimini ETABS yapar, bu yuzden fark oldugu gibi alinir.

    /// <summary>
    /// Burulmanin UST boyuna donati artisi (cm2) - YALNIZCA BILGI ICIN.
    ///
    /// 2026-09-12'den once bu sayi talebe ayrica EKLENIYORDU. Artik talep
    /// dogrudan AsTopTotal'dan okundugu icin burulma zaten iceride; bu alan
    /// sadece "BURULMA - boyuna donatiya eklendi" bilgisini yazmak icin
    /// duruyor. Bir daha TOPLANMAZ.
    /// </summary>
    public double BurulmaUstCm2 = double.NaN;

    /// <summary>Burulmanin ALT boyuna donati artisi (cm2) - yalnizca bilgi.</summary>
    public double BurulmaAltCm2 = double.NaN;

    /// <summary>Burulmanin enine donati ihtiyaci (cm2/m) - TTrnRebar.</summary>
    public double BurulmaEnineCm2M = double.NaN;

    /// <summary>ETABS'in istedigi TOPLAM enine donati (cm2/m) - AtTrnTotal.</summary>
    public double EnineToplamCm2M = double.NaN;

    /// <summary>Bu kiriste herhangi bir istasyonda burulma donatisi isteniyor mu?</summary>
    public bool BurulmaVar =>
        (BurulmaUstCm2 > 0.005) || (BurulmaAltCm2 > 0.005) || (BurulmaEnineCm2M > 0.005);
}

/// <summary>
/// design._prepare portu: egilme zarfini kiris basina tek satira indirger,
/// geometriyi ve kesit olculerini ekler.
/// </summary>
public static class Prepare
{
    public static List<PreparedBeam> Run(EtabsTables tables)
    {
        // --- pivot_table(index=[Story,Beam,Section], columns=Location,
        //                 values=[AsTop,AsBot], aggfunc="max") ---
        //
        // Ayni (Story, Beam, Section, Location) birden fazla satirda geciyorsa
        // EN BUYUGU alinir. NaN'lar goz ardi edilir (pandas max davranisi).
        var gruplar = new Dictionary<(string, string, string), PreparedBeam>();
        var sira = new List<(string, string, string)>();

        // DUZELTME (2026-11-09, sentetik sinama): ayni kirisin zarf satirlarinda IKI FARKLI kesit adi
        // varsa (istasyonlardan biri baska tasarim kesitiyle) kiris iki satira bolunuyor, tasarimda
        // ayni (kat, kiris) anahtari iki kez gecip program COKUYORDU. Artik kiris tek satirdir; kesit
        // adi ilk satirdan alinir, cozulemezse asagida Frame Assignments'taki ada dusulur.
        foreach (var f in tables.Flex)
        {
            var key = (f.Story, f.Beam, "");
            if (!gruplar.TryGetValue(key, out var p))
            {
                p = new PreparedBeam { Story = f.Story, Beam = f.Beam, Section = f.Section };
                gruplar[key] = p;
                sira.Add(key);
            }

            switch (f.Location)
            {
                case "End-I":
                    p.AsTopI = NanMax(p.AsTopI, f.AsTop);
                    p.AsBotI = NanMax(p.AsBotI, f.AsBot);
                    break;
                case "Middle":
                    p.AsTopMiddle = NanMax(p.AsTopMiddle, f.AsTop);
                    p.AsBotMiddle = NanMax(p.AsBotMiddle, f.AsBot);
                    break;
                case "End-J":
                    p.AsTopJ = NanMax(p.AsTopJ, f.AsTop);
                    p.AsBotJ = NanMax(p.AsBotJ, f.AsBot);
                    break;
            }
        }

        // pivot_table indeksi SIRALI doner (sort=True varsayilani). Sonraki
        // butun ciktilarin satir sirasi buradan geliyor - Excel ve DXF dahil.
        // Python str karsilastirmasi kod noktasina gore; C#'ta Ordinal.
        var merged = sira
            .OrderBy(k => k.Item1, StringComparer.Ordinal)
            .ThenBy(k => k.Item2, StringComparer.Ordinal)
            .ThenBy(k => k.Item3, StringComparer.Ordinal)
            .Select(k => gruplar[k])
            .ToList();

        // --- merge(beams, on=[Story,Beam], how="left") ---
        var beamByKey = new Dictionary<(string, string), Model.BeamRow>();
        foreach (var b in tables.Beams) beamByKey.TryAdd((b.Story, b.Beam), b);

        foreach (var p in merged)
        {
            if (beamByKey.TryGetValue((p.Story, p.Beam), out var b))
            {
                p.UniqueName = b.UniqueName;
                p.UniquePtI = b.UniquePtI;
                p.UniquePtJ = b.UniquePtJ;
                p.Length = b.Length;
            }
        }

        // --- merge(offsets, ...) veya 0.0 ---
        if (tables.Offsets != null)
        {
            var offByKey = new Dictionary<(string, string), OffsetRow>();
            foreach (var o in tables.Offsets) offByKey.TryAdd((o.Story, o.Beam), o);

            foreach (var p in merged)
            {
                if (offByKey.TryGetValue((p.Story, p.Beam), out var o))
                {
                    // fillna(0.0) - eslesmeyen satirlar sifir olur
                    p.OffsetI = double.IsNaN(o.OffsetI) ? 0.0 : o.OffsetI;
                    p.OffsetJ = double.IsNaN(o.OffsetJ) ? 0.0 : o.OffsetJ;
                }
            }
        }

        // --- kesit olculeri ---
        //
        // ONCE ETABS'in kesit TANIM tablosu (gercek t2/t3), SONRA ad
        // ayristirmasi. Kullanici kurali: olcunun kaynagi ad degil kesittir.
        foreach (var p in merged)
        {
            var o = KesitOlcusu.Coz(p.Section, tables.FrameSections);
            p.BwMm = o.BwMm;
            p.HMm = o.HMm;
        }

        // Egilme zarfindaki kesit adi cozulemezse, Frame Assignments - Section
        // Properties tablosundaki ATANMIS kesit adi yedek olarak denenir.
        if (tables.Sections.Count > 0)
        {
            var sectByKey = new Dictionary<(string, string), SectionRow>();
            foreach (var s in tables.Sections) sectByKey.TryAdd((s.Story, s.Beam), s);

            foreach (var p in merged)
            {
                if (!double.IsNaN(p.BwMm)) continue;
                if (!sectByKey.TryGetValue((p.Story, p.Beam), out var s)) continue;

                var o = KesitOlcusu.Coz(s.SectionProperty, tables.FrameSections);
                p.BwMm = o.BwMm;
                p.HMm = o.HMm;

                // Kurtarilan satirda gorunen kesit adi da atanmis ad olur.
                if (!double.IsNaN(o.BwMm)) p.Section = s.SectionProperty;
            }
        }

        BurulmayiEkle(tables, merged);

        return merged;
    }

    /// <summary>
    /// "Concrete Beam Design Summary" varsa burulma paylarini kiris basina
    /// indirger ve <see cref="PreparedBeam"/>'e yazar.
    ///
    /// Zarf tablosu End-I / Middle / End-J verirken bu tablo ISTASYON
    /// bazlidir. Istasyonlar UC BOLGEYE ayrilir ve her bolgenin EN BUYUGU
    /// alinir (kullanici karari, 2026-09-12):
    ///
    ///     I ucu   : ilk ceyrek        [0, L/4]
    ///     orta    : orta yari         [L/4, 3L/4]
    ///     J ucu   : son ceyrek        [3L/4, L]
    ///
    /// Bu bolme OLCULDU: LOJISTIK-CIKTI'nin 1535 kirisinde UCLARDA zarfin
    /// End-I / End-J degerlerini BIREBIR veriyor, ortada 78 kiriste kucuk
    /// fark kaliyor. O yuzden sonuc hicbir zaman zarfin altina dusurulmez -
    /// iki kaynagin buyugu alinir (6 kiriste zarf kazaniyor, en fazla
    /// 2.12 cm2).
    ///
    /// Burulma ARTIK AYRICA EKLENMEZ: AsTopTotal / AsBotTotal zaten
    /// egilme + burulma toplamidir. Eskiden kiris boyunca en buyuk burulma
    /// payi bulunup her bolgeye ekleniyordu; modelde 32 burulmali kirisin
    /// 28'inde burulma yalniz TEK UCTA oldugu icin bu, olmadigi yere celik
    /// koyuyordu.
    ///
    /// Eslesme (Story, Beam) uzerinden: ozet tablosunda kesit adi
    /// "DesignSect" olarak geliyor ve zarftaki "Section" ile ayni
    /// yazilmayabiliyor.
    /// </summary>
    private static void BurulmayiEkle(EtabsTables tables, List<PreparedBeam> merged)
    {
        if (tables.TasarimOzeti is not { Count: > 0 } ozet) return;

        // Kiris basina istasyonlar
        var istasyon = new Dictionary<(string, string), List<TasarimOzetRow>>();

        foreach (var o in ozet)
        {
            var key = (o.Story, o.Beam);
            if (!istasyon.TryGetValue(key, out var liste))
                istasyon[key] = liste = new List<TasarimOzetRow>();
            liste.Add(o);
        }

        foreach (var pb in merged)
        {
            if (!istasyon.TryGetValue((pb.Story, pb.Beam), out var liste)) continue;

            // Enine donati ve burulma bilgisi: kiris boyunca en buyugu.
            pb.BurulmaUstCm2 = liste.Max(o => Fark(o.AsTopTotal, o.AsTop));
            pb.BurulmaAltCm2 = liste.Max(o => Fark(o.AsBotTotal, o.AsBot));
            pb.BurulmaEnineCm2M = liste.Max(
                o => double.IsNaN(o.TTrnRebar) ? 0.0 : o.TTrnRebar);
            pb.EnineToplamCm2M = liste.Max(
                o => double.IsNaN(o.AtTrnTotal) ? 0.0 : o.AtTrnTotal);

            // --- bolge bolge TOPLAM talep ---
            var sirali = liste.Where(o => !double.IsNaN(o.StationM))
                              .OrderBy(o => o.StationM)
                              .ToList();

            if (sirali.Count == 0) continue;

            double L = sirali[^1].StationM;
            if (L <= 0) continue;

            const double Tol = 1e-9;

            double? Bolge(Func<TasarimOzetRow, double> sec, double alt, double ust)
            {
                double enBuyuk = double.NaN;

                foreach (var o in sirali)
                {
                    if (o.StationM < alt - Tol || o.StationM > ust + Tol) continue;

                    double v = sec(o);
                    if (double.IsNaN(v)) continue;

                    enBuyuk = double.IsNaN(enBuyuk) ? v : Math.Max(enBuyuk, v);
                }

                return double.IsNaN(enBuyuk) ? null : enBuyuk;
            }

            // Zarfin ALTINA DUSURMEZ - iki kaynagin buyugu.
            static double Buyugu(double zarf, double? ozetDeger)
                => ozetDeger is not { } v ? zarf
                 : double.IsNaN(zarf) ? v
                 : Math.Max(zarf, v);

            pb.AsTopI = Buyugu(pb.AsTopI, Bolge(o => o.AsTopTotal, 0, L / 4));
            pb.AsTopMiddle = Buyugu(pb.AsTopMiddle, Bolge(o => o.AsTopTotal, L / 4, 3 * L / 4));
            pb.AsTopJ = Buyugu(pb.AsTopJ, Bolge(o => o.AsTopTotal, 3 * L / 4, L));

            pb.AsBotI = Buyugu(pb.AsBotI, Bolge(o => o.AsBotTotal, 0, L / 4));
            pb.AsBotMiddle = Buyugu(pb.AsBotMiddle, Bolge(o => o.AsBotTotal, L / 4, 3 * L / 4));
            pb.AsBotJ = Buyugu(pb.AsBotJ, Bolge(o => o.AsBotTotal, 3 * L / 4, L));
        }

        // Negatif fark beklenmez; olursa 0'a kirpilir (toplam < egilme olamaz).
        static double Fark(double toplam, double egilme)
            => double.IsNaN(toplam) || double.IsNaN(egilme)
                ? 0.0
                : Math.Max(toplam - egilme, 0.0);
    }

    /// <summary>pandas max: NaN goz ardi edilir, ikisi de NaN ise NaN.</summary>
    private static double NanMax(double a, double b)
    {
        if (double.IsNaN(a)) return b;
        if (double.IsNaN(b)) return a;
        return Math.Max(a, b);
    }
}
