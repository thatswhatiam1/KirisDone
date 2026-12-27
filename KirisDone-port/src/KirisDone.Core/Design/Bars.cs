namespace KirisDone.Core.Design;

/// <summary>Tek gruplu donati secimi sonucu.</summary>
public readonly record struct BarSel(int N, int D, int Rows, int TopRows);

/// <summary>Montaj + alt donati secimi sonucu (adet ORTAK).</summary>
public readonly record struct MontajAltSel(int N, int MontajCap, int AltCap, int? MontajSira, int? AltSira);

/// <summary>
/// Kullaniciya gosterilebilecek TEK bir montaj+alt secenegi.
///
/// Bu adaylar zaten <see cref="Bars.ChooseMontajAlt"/> icinde uretilip
/// siralaniyor ve BIRINCISI disinda hepsi atiliyordu; "Done duzenle"
/// sayfasi ayni listeyi gosterip secimi kullaniciya birakiyor.
/// </summary>
public readonly record struct MontajAltAdayi(
    int N,
    int MontajCap,
    int AltCap,
    int? MontajSira,
    int? AltSira,
    double ToplamAlanMm2,
    bool Secilen,
    bool ToleransIcinde,
    string Not)
{
    /// <summary>En az celikli adaya gore fazlalik (0.12 = %12 fazla).</summary>
    public double FazlaOran { get; init; }
}

/// <summary>
/// Donati yerlesimi ve secim matematigi (design.py'nin ust yarisi).
///
/// Siralama olcutlerinin SIRASI kritiktir: uygulanabilirlik (sira sayisi,
/// cubuk adedi) once, cap standartlastirmasi EN SON gelir. Tersi yapilirsa
/// tercih edilen cap ugruna cubuk sayisi artar ve done sahada sigmaz.
/// Python'daki tuple karsilastirmalari burada birebir korunmustur.
/// </summary>
/// <summary>
/// Cubuk yerlesimini yoneten UC kural. Uclu birlikte gezer; ayri ayri
/// parametre olarak tasinirsa bir cagri yerinde unutulup sessizce
/// varsayilana duser.
/// </summary>
// KALDIRILDI (kullanici karari, 2026-09-12): "bw siniri komple kalksin
// butun yazilimdan ve secenek olarak da gorunmesin."
//
// Cubuk capinin kesit genisligine bolunmesiyle bulunan bir ust sinir
// (cap <= bw/12 gibi) vardi. Bu bir YONETMELIK sarti degil, uygulama
// tercihiydi ve gercek bir kisit gibi davranip cozulebilir kirisleri
// "cap yetersiz" diye isaretliyordu. Cap secimini artik yalnizca GERCEK
// yerlesim sinirliyor: cubuklarin siraya sigmasi ve net aralik kurallari.
public readonly record struct YerlesimKurali(
    double AsgariAralik,      // iki cubuk arasi en az net aralik (mm)
    double AzamiAralik)       // en cok net aralik (mm) - 0 = kural yok
{
    /// <summary>
    /// Ikinci siraya gecmek yasak mi? Kullanici tercihi (Ayarlar sekmesi);
    /// acikken tek siraya sigmayan secenek aday listesine hic girmez.
    /// </summary>
    public bool TekSira { get; init; }

    /// <summary>Adetler cift sayi olsun mu? Kullanici tercihi.</summary>
    public bool CiftAdet { get; init; }

    /// <summary>
    /// Mesnet ilavesinde AZ ADET / YUKSEK CAP tercihi (kullanici ayari).
    /// 0 ise kapali; degilse kabul edilen fazla celik orani (orn. 1.35).
    /// </summary>
    public double AzAdetToleransi { get; init; }

    /// <summary>Puanli secim acik mi (null = kapali, eski sirali secim gecerli).</summary>
    public PuanAgirliklari? Puan { get; init; }

    /// <summary>Bu kural mesnet ILAVESI icin mi? (puanlamada tek cubuk cezasi)</summary>
    public bool IlaveGrubu { get; init; }

    /// <summary>
    /// Puanli montaj secimi icin mesnet ustu talebi (mm2, I/J'nin buyugu) ve ilave caplari. Verilirse her
    /// montaj adayinda mesnetteki ilave hesaplanir; montaj + ilave tek siraya sigmiyorsa YERLESIM puani duser
    /// (2026-10-13: bu olcut yokken puanli secim iki sirali mesnedi 237 -> 344'e cikariyordu).
    /// </summary>
    public double PuanMesnetUstMm2 { get; init; }
    public IReadOnlyList<int>? PuanIlaveCaplar { get; init; }
    public bool PuanIlaveCapSiniri { get; init; }

    /// <summary>TS500 tabani; azami aralik kurali kapali.</summary>
    public static readonly YerlesimKurali Varsayilan =
        new(Bars.MinClearSpacingMm, 0.0);
}

public static class Bars
{
    /// <summary>
    /// Iki cubuk arasindaki net araligin VARSAYILAN alt siniri (mm).
    /// TS500'un istedigi taban budur; net aralik ayrica cubuk capindan da
    /// kucuk olamaz, o yuzden her yerde max(cap, bu deger) kullaniliyor.
    ///
    /// Buro uygulamasi daha genis isteyebilir (orn. 50 mm); bu durumda
    /// <see cref="Model.DesignParams.AsgariCubukAraligiMm"/> uzerinden
    /// gecirilir ve butun yerlesim hesabi ona gore yapilir.
    /// </summary>
    public static double MinClearSpacingMm => Yonetmelik.TS500.AsgariNetAralikMm;

    /// <summary>
    /// Montaj/alt donati adedi tabani (30 cm ve ustu). 3 adet montaj/alt donatisi
    /// konulmaz - kesitin ortasindaki tek cubuk hem yerlesim hem uygulama acisindan
    /// istenmiyor. ISTISNA: 25 cm ve daha dar kiriste 3 (bkz. MinMontajAltAdetFor).
    /// </summary>
    public const int MinMontajAltAdet = 4;

    /// <summary>
    /// Genislige gore taban: 25 cm ve daha dar kiriste 3 (kullanici karari, 2026-11-09 - 4 adet 25 cm'de
    /// 5 cm net aralikla bir siraya sigmiyor, montaj ve alt hep iki siraya dusuyordu), digerlerinde 4.
    /// </summary>
    public static int MinMontajAltAdetFor(double bwMm) => bwMm <= 250.0 + 1e-6 ? 3 : MinMontajAltAdet;

    public const double PracticalityTolerance = 1.05;   // daha az cubuk icin kabul edilen fazla alan
    public const double StandardTolerance = 1.20;       // kat geneli cap standartlastirmasi

    /// <summary>Piyasada bulunan standart nervurlu donati caplari.</summary>
    public static readonly int[] StdCaplar = { 12, 14, 16, 18, 20, 22, 25, 26, 28, 30, 32, 36, 40 };

    /// <summary>
    /// Montaj ve alt donatida ONERILECEK en kucuk cap.
    ///
    /// Kullanici karari: Ø12 montaj/alt donatisi olarak teklif EDILMEZ.
    /// Bu yalnizca OTOMATIK ONERILERI (ince cap diyalogu, secenek tarayici)
    /// baglar; kullanici arayuzden elle isaretlerse yine kullanilir.
    /// </summary>
    public const int AsgariOnerilenMontajAltCap = 14;

    // Parantez ONEMLI: Python "pi/4 * d**2" once kareyi alir. "pi/4 * d * d"
    // yazilirsa carpma sirasi degisir ve sonuc son bitte kayabilir - gercek
    // veride Vw'de yakalandi.
    public static double BarArea(double dMm) => Math.PI / 4.0 * (dMm * dMm);

    /// <summary>
    /// Genislige bagli zorunlu asgari ciroz (kesme programindaki santiye
    /// kurali ile ayni): 70cm->4, 80->5, ... her +10cm'de +1; 70cm alti 0.
    /// </summary>
    public static int MinCirozByWidth(double bwMm)
    {
        double bwCm = bwMm / 10.0;
        if (bwCm < 70.0) return 0;
        return (int)Math.Max(0.0, Math.Ceiling((bwCm - 60.0) / 10.0) + 3.0);
    }

    /// <summary>
    /// Net aralik <paramref name="azamiAralik"/>'i asmasin diye bir sirada
    /// bulunmasi GEREKEN en az cubuk adedi.
    ///
    /// Genis kesitte az cubuk = acik aralik; bu fonksiyon adedi yukari iter,
    /// yani genislik dolayli olarak capi asagi ceker.
    /// azamiAralik &lt;= 0 ise kural kapali (1 doner).
    /// </summary>
    public static int SiraEnAzAdet(double bwMm, double paspayiMm, double etriyeCapMm,
                                   double barDMm, double azamiAralik)
    {
        if (azamiAralik <= 0) return 1;

        double net = bwMm - 2.0 * (paspayiMm + etriyeCapMm);
        if (net <= barDMm) return 1;

        // n cubuk -> (n-1) aralik;  net = n*d + (n-1)*a  =>  a <= azami
        int n = (int)Math.Ceiling((net + azamiAralik) / (barDMm + azamiAralik));
        return Math.Max(1, n);
    }

    /// <summary>Tek sirada yan yana sigabilecek donati adedi.</summary>
    public static int RowCapacity(double bwMm, double paspayiMm, double etriyeCapMm, double barDMm,
                                  YerlesimKurali? kural = null)
    {
        var k = kural ?? YerlesimKurali.Varsayilan;
        double clear = bwMm - 2.0 * (paspayiMm + etriyeCapMm);
        double a = Math.Max(barDMm, k.AsgariAralik);
        if (clear <= barDMm) return 0;
        return (int)Math.Floor((clear + a) / (barDMm + a));
    }

    /// <summary>n adet d capli donati kac siraya sigar; sigmazsa null.</summary>
    public static int? RowsFor(int n, double d, double bw, double pas, double etr, int maxRows = 2,
                               YerlesimKurali? kural = null)
    {
        var k = kural ?? YerlesimKurali.Varsayilan;

        int cap = RowCapacity(bw, pas, etr, d, k);
        if (cap <= 0 || n > cap * maxRows) return null;

        int sira = n <= cap ? 1 : 2;

        // Siradaki cubuk adedi, azami aralik kuralinin istediginden az olamaz.
        int enAz = SiraEnAzAdet(bw, pas, etr, d, k.AzamiAralik);
        int siradaki = (int)Math.Ceiling(n / (double)sira);
        if (siradaki < enAz) return null;

        return sira;
    }

    /// <summary>
    /// FARKLI capli gruplar yan yana TEK sirada sigiyor mu?
    /// Mesnet ustunde montaj + ilave birlikte durur.
    /// </summary>
    public static bool BarsFitOneRow(double bwMm, double paspayiMm, double etriyeCapMm,
                                     IEnumerable<(int Adet, double Cap)> bars,
                                     YerlesimKurali? kural = null)
    {
        var k = kural ?? YerlesimKurali.Varsayilan;

        // Python: [(a, d) for a, d in bars if a] - adedi 0 olan grup ELENIR
        var liste = bars.Where(b => b.Adet != 0).ToList();

        int n = liste.Sum(b => b.Adet);
        if (n <= 1) return true;

        double dmax = liste.Max(b => b.Cap);
        double clear = bwMm - 2.0 * (paspayiMm + etriyeCapMm);
        double need = liste.Sum(b => b.Adet * b.Cap)
                      + Math.Max(k.AsgariAralik, dmax) * (n - 1);
        return need <= clear + 1e-6;
    }

    /// <summary>
    /// Mesnet ustunde montaj+ilave kac SIRAYA yerlesir? (1, 2 veya 3+)
    ///
    /// Ilave donatisi tek basina degil, montaj cubuklariyla AYNI ust sirayi
    /// paylasir; secim yapilirken bu goz onune alinmazsa sahada sigmayan
    /// done ciker.
    /// </summary>
    public static int TopRowsNeeded(double bw, double pas, double etr,
                                    (int Adet, double Cap) montaj, (int Adet, double Cap)? ilave,
                                    YerlesimKurali? kural = null)
    {
        var k = kural ?? YerlesimKurali.Varsayilan;

        if (ilave is not { } il || il.Adet == 0) return 1;

        // DUZELTME (2026-11-09, sentetik sinama): montajin KENDISI iki siraysa ilave montajin
        // altina yeni sira(lar)a iner (kesit cizimi ve P-M kesiti de oyle kurar). Eskiden montaj
        // tek sira sayiliyordu: 25 cm'de 4O16 montaj (3+1) + 3O16 ilave "2 sira" yaziliyordu, 3 sira.
        int capM = RowCapacity(bw, pas, etr, montaj.Cap, k);
        int montajSira = capM <= 0 ? 2 : (int)Math.Ceiling(montaj.Adet / (double)capM);
        if (montajSira >= 2)
        {
            int capI = RowCapacity(bw, pas, etr, il.Cap, k);
            return montajSira + (capI <= 0 ? 2 : (int)Math.Ceiling(il.Adet / (double)capI));
        }

        if (BarsFitOneRow(bw, pas, etr, new[] { montaj, il }, k)) return 1;
        if (BarsFitOneRow(bw, pas, etr, new[] { il }, k)) return 2;
        return 3;
    }

    /// <summary>
    /// Ilave capinin TAVANI: montaj capindan EN COK BIR KADEME buyuk (kullanici kurali,
    /// 2026-11-04: "ilave capi montajdan 1 artsin"). Kademe, kullanicinin ilave icin
    /// ISARETLEDIGI listeden alinir: liste 14-16-20-22-25-28 ve montaj O16 ise tavan O20.
    /// Listede montajdan buyuk cap yoksa tavan montaj capinin kendisidir.
    /// </summary>
    public static double IlaveCapTavani(IEnumerable<int> ilaveCaplar, double montajCap)
    {
        var buyuk = ilaveCaplar.Where(d => d > montajCap + 1e-9).ToList();
        return buyuk.Count > 0 ? buyuk.Min() : montajCap;
    }

    /// <summary>Ilave cap listesinin tavana kadar olan kismi (bkz. <see cref="IlaveCapTavani"/>).</summary>
    public static List<int> IlaveCaplariSinirla(IReadOnlyList<int> ilaveCaplar, double montajCap)
    {
        double tavan = IlaveCapTavani(ilaveCaplar, montajCap);
        return ilaveCaplar.Where(d => d <= tavan + 1e-9).ToList();
    }

    /// <summary>n adet ile need alanini karsilayan ve sigan EN KUCUK cap.</summary>
    public static int? SmallestCapFor(double needMm2, int n, IEnumerable<int> caps,
                                      double bw, double pas, double etr,
                                      YerlesimKurali? kural = null)
    {
        var k = kural ?? YerlesimKurali.Varsayilan;

        foreach (int d in caps.OrderBy(x => x))
        {
            if (n * BarArea(d) + 1e-9 >= needMm2 &&
                RowsFor(n, d, bw, pas, etr, 2, k) != null)
                return d;
        }
        return null;
    }

    /// <summary>
    /// Tek gruplu (orn. ilave) donati secimi.
    ///
    /// contexts: ilave ORTAK secildiginden, mesnette bulusan her kirisin KENDI
    /// genisligi KENDI montaj cubuklariyla birlikte degerlendirilir. Bir kirisin
    /// montaji baska bir kirisin genisligiyle eslestirilirse yanlis alarm uretilir.
    /// </summary>
    public static BarSel? ChooseBars(
        double needMm2, IEnumerable<int> diameters, int nMin,
        double bwMm, double paspayiMm, double etriyeCapMm,
        int? prefer = null, int maxRows = 2,
        IReadOnlyList<(double Bw, (int Adet, double Cap) Montaj)>? contexts = null,
        YerlesimKurali? kural = null)
    {
        var k = kural ?? YerlesimKurali.Varsayilan;
        contexts ??= new[] { (bwMm, (0, 0.0)) };

        // (n, d, rows, total, trows)
        var candidates = new List<(int N, int D, int Rows, double Total, int TRows)>();

        foreach (int d in diameters.OrderBy(x => x))
        {
            int cap = RowCapacity(bwMm, paspayiMm, etriyeCapMm, d, k);
            if (cap <= 0) continue;

            int maxN = cap * maxRows;
            if (maxN < nMin) continue;

            double area = BarArea(d);
            int n = needMm2 > 0
                ? Math.Max(nMin, (int)Math.Ceiling(needMm2 / area))
                : nMin;

            // Kullanici tercihi: adetler cift sayi (simetrik yerlesim).
            if (k.CiftAdet && n % 2 == 1) n++;
            if (n > maxN) continue;

            int trows = contexts.Max(c =>
                TopRowsNeeded(c.Bw, paspayiMm, etriyeCapMm, c.Montaj, (n, d), k));

            // Ikinci sira yasaksa ne kendi icinde ne de montajla birlikte
            // iki siraya cikan secenek aday olmaz.
            if (k.TekSira && (n > cap || trows >= 2)) continue;

            candidates.Add((n, d, n <= cap ? 1 : 2, n * area, trows));
        }

        if (candidates.Count == 0) return null;

        // MESNET ILAVESI - TEK SIRA ONCELIKLI (kullanici kurali, 2026-11-04):
        //   "ilave, montajla ayni sirada sigabilecegi en cok adede ciksin; sigmiyorsa cap
        //    artsin; ikinci sira son care."
        // Her cap icin aday adet zaten GEREKEN EN AZ adettir. Caplar inceden kalina
        // gezildiginde montajla ayni siraya sigan ILK aday, siraya en cok cubugu koyan
        // en ince cap olur. Eskiden once "en az celik (%5 tolerans)" suzgeci geliyordu;
        // biraz daha fazla celikle tek siraya sigan secenek bu yuzden eleniyordu.
        // Puanli secim ACIKKEN de gecerli (2026-11-05): eskiden yalniz puansiz yolda vardi; puanli
        // secim 2 ve 3 sirayi ayni puanlayip 8O16 gibi kendi basina iki sira tutan ilave seciyordu.
        if (k.IlaveGrubu)
        {
            var tek = candidates.Where(c => c.TRows == 1).ToList();
            if (tek.Count > 0 && k.Puan is null)
            {
                double tekMin = tek.Min(c => c.Total);
                var secim = prefer is { } pt && tek.Any(c => c.D == pt && c.Total <= tekMin * StandardTolerance)
                    ? tek.First(c => c.D == pt)
                    : tek.OrderBy(c => c.D).ThenBy(c => c.Total).First();
                secim = AzCubukTercihi(secim, tek, k);
                return new BarSel(secim.N, secim.D, secim.Rows, secim.TRows);
            }

            // Tek sira varsa puan yalniz onlarin arasinda; yoksa (son care) once SIRA en aza
            // indirilir (3 yerine 2), celik/adet/puan tercihleri o sira sayisindakiler arasinda.
            int enAzSira = candidates.Min(c => c.TRows);
            candidates = candidates.Where(c => c.TRows == enAzSira).ToList();
        }

        double minTotal = candidates.Min(c => c.Total);

        (int N, int D, int Rows, double Total, int TRows) best;

        if (k.Puan is { } w)
        {
            int nRef = k.IlaveGrubu ? candidates.Min(c => c.N) : nMin;
            var puanlar = candidates
                .Select(c => (C: c, P: Puanlama.TekGrup(c.N, c.D, c.Rows, c.TRows, c.Total, minTotal,
                    nRef, bwMm, paspayiMm, etriyeCapMm, k, prefer, w, k.IlaveGrubu).Toplam))
                .ToList();
            double enIyi = puanlar.Max(x => x.P);
            var puanli = puanlar
                .Where(x => x.P >= enIyi - Puanlama.EsitlikPayi)
                .OrderBy(x => x.C.TRows).ThenBy(x => x.C.Rows).ThenBy(x => x.C.N).ThenBy(x => x.C.Total).ThenBy(x => x.C.D)
                .First();
            var pSec = k.IlaveGrubu ? AzCubukTercihi(puanli.C, candidates, k) : puanli.C;
            return new BarSel(pSec.N, pSec.D, pSec.Rows, pSec.TRows);
        }

        if (prefer is { } p)
        {
            var near = candidates.Where(c => c.Total <= minTotal * StandardTolerance);
            best = Py.MinBy(near, c => new[]
            {
                (double)c.TRows, c.Rows, c.N, c.D == p ? 0 : 1, c.Total, c.D,
            });
        }
        else
        {
            var near = candidates.Where(c => c.Total <= minTotal * PracticalityTolerance);
            best = Py.MinBy(near, c => new[]
            {
                (double)c.TRows, c.Rows, c.N, c.Total, c.D,
            });
        }

        // AZ ADET / YUKSEK CAP tercihi (kullanici ayari, yalniz ilavede).
        // Yukaridaki secim en az CELIGI arar; bu adim, bir miktar fazla
        // celige razi olup CUBUK SAYISINI dusuruyor. Tercih edilen secenek
        // yoksa yukaridaki secim aynen kalir.
        if (k.AzAdetToleransi > 1.0)
        {
            var genis = candidates.Where(c => c.Total <= minTotal * k.AzAdetToleransi).ToList();
            if (genis.Count > 0)
            {
                var azAdet = Py.MinBy(genis, c => new[]
                {
                    (double)c.TRows, c.Rows, c.N, -c.D, c.Total,
                });

                // Sira sayisini KOTULESTIRMEYECEKSE degistir.
                if (azAdet.N < best.N && azAdet.TRows <= best.TRows && azAdet.Rows <= best.Rows)
                    best = azAdet;
            }
        }

        return new BarSel(best.N, best.D, best.Rows, best.TRows);
    }

    /// <summary>
    /// ILAVE "AZ CUBUK / KALIN CAP" tercihi (Ayarlar: IlaveAzAdetTercihi + Toleransi).
    ///
    /// Secilen secenekten DAHA AZ cubuklu ve en az celikliden en cok tolerans kadar fazla
    /// celikli bir aday varsa o alinir: 2O14 (3.08) yerine 1O20 (3.14). Sira sayisi
    /// kotulesmez (yalniz ayni ya da daha az sirali adaylar), cap tavani (montaj + 1
    /// kademe) aday listesinde zaten uygulanmis.
    ///
    /// 2026-11-06: tek-sira kurali (11-04) ve puanli secim bu adimdan ONCE donuyordu;
    /// ayar acik gorunurken hic uygulanmiyordu (B75: 2O14).
    /// </summary>
    private static (int N, int D, int Rows, double Total, int TRows) AzCubukTercihi(
        (int N, int D, int Rows, double Total, int TRows) secim,
        IReadOnlyCollection<(int N, int D, int Rows, double Total, int TRows)> adaylar,
        YerlesimKurali k)
    {
        if (k.AzAdetToleransi <= 1.0) return secim;

        var uygun = adaylar.Where(c => c.TRows <= secim.TRows && c.Rows <= secim.Rows).ToList();
        if (uygun.Count == 0) return secim;

        double enAz = uygun.Min(c => c.Total);
        var az = uygun.Where(c => c.Total <= enAz * k.AzAdetToleransi + 1e-9)
                      .OrderBy(c => c.N).ThenBy(c => c.Total).ThenBy(c => c.D)
                      .First();
        return az.N < secim.N ? az : secim;
    }

    /// <summary>
    /// Montaj ve alt donatiyi AYNI ADET ile secer.
    ///
    /// Etriye ve ciroz kancalari ust ve altta ayni dusey hizada donati
    /// bulmalidir; farkli adet santiyede uygulanamaz.
    /// </summary>
    /// <summary>
    /// Bir yuzun donati adedini, capi SABIT tutarak kendi talebine kadar
    /// indirir. Hem montaj hem alt icin kullanilir.
    ///
    /// Yalnizca "montaj adedi = alt adedi" tercihi KAPALI iken cagrilir.
    /// Taban <paramref name="nMin"/>'dir ve altina inilmez: ciroz ustteki bir
    /// cubugu alttaki bir cubuga bagladigi icin (2 + ciroz) kurali HER IKI
    /// yuze de uygulanir.
    /// </summary>
    public static int EnAzAdet(double need, int cap, int nMevcut, int nMin,
                               double bw, double pas, double etr,
                               YerlesimKurali? kural = null,
                               IReadOnlyList<int>? izinliAdetler = null)
    {
        var k = kural ?? YerlesimKurali.Varsayilan;
        double alan = BarArea(cap);

        // Izin verilen adet tablosu acikken aday kume LISTEDIR; ara sayilar
        // denenmez ve cift sayi tercihi listeyi ezemez.
        IEnumerable<int> adaylar;
        if (izinliAdetler is { Count: > 0 })
        {
            adaylar = izinliAdetler.Where(x => x >= nMin && x < nMevcut).OrderBy(x => x);
        }
        else
        {
            int adim = k.CiftAdet ? 2 : 1;
            int bas = k.CiftAdet && nMin % 2 == 1 ? nMin + 1 : nMin;
            var liste = new List<int>();
            for (int n = bas; n < nMevcut; n += adim) liste.Add(n);
            adaylar = liste;
        }

        foreach (int n in adaylar)
        {
            if (n * alan + 1e-6 < need) continue;
            int? sira = RowsFor(n, cap, bw, pas, etr, 2, k);
            if (sira == null) continue;
            if (k.TekSira && sira >= 2) continue;
            return n;
        }

        return nMevcut;
    }

    /// <summary>
    /// BELIRLI bir adet icin montaj ve alt capini secer.
    ///
    /// "Izin verilen adet tablosu" acikken kullanilir: adet artik bir arama
    /// degiskeni degil, kullanicinin verdigi kesin bir sayidir; program
    /// yalnizca o adede uyan en ince caplari arar.
    ///
    /// Caplardan biri bile yetmiyorsa null doner - cagiran taraf listedeki
    /// bir sonraki adede gecer.
    /// </summary>
    /// <summary>Bir adedin neden tutmadigi.</summary>
    public enum AdetSonucu
    {
        Tutar,
        MontajCapiYetmez,
        AltCapiYetmez,
        Sigmaz,
        IkinciSiraYasak,
    }

    /// <summary>
    /// <see cref="AdetIcinSec"/> ile AYNI kararlari verir, ama tutmadiysa
    /// SEBEBINI de soyler.
    ///
    /// "Izin verilen adet tablosu" acikken kullanici tek bir adet
    /// yazabiliyor; o adet tutmazsa kiris donatisiz kaliyor. "Ya su ya bu"
    /// diyen bir mesaj kullaniciyi yalniz birakir - hangi kutuyu
    /// duzeltecegini bilmeli.
    /// </summary>
    public static AdetSonucu AdetiDene(
        int adet, double montajNeed, double altNeed, double bw, double pas, double etr,
        IReadOnlyList<int> montajCaplar, IReadOnlyList<int> altCaplar,
        YerlesimKurali? kural, out int gerekenMontajCap, out int gerekenAltCap)
    {
        var k = kural ?? YerlesimKurali.Varsayilan;
        gerekenMontajCap = GerekenCap(montajNeed, adet);
        gerekenAltCap = GerekenCap(altNeed, adet);

        int? dm = SmallestCapFor(montajNeed, adet, montajCaplar, bw, pas, etr, k);
        if (dm == null) return AdetSonucu.MontajCapiYetmez;

        int? da = SmallestCapFor(altNeed, adet, altCaplar, bw, pas, etr, k);
        if (da == null) return AdetSonucu.AltCapiYetmez;

        int? mSira = RowsFor(adet, dm.Value, bw, pas, etr, 2, k);
        int? aSira = RowsFor(adet, da.Value, bw, pas, etr, 2, k);
        if (mSira == null || aSira == null) return AdetSonucu.Sigmaz;
        if (k.TekSira && (mSira >= 2 || aSira >= 2)) return AdetSonucu.IkinciSiraYasak;

        return AdetSonucu.Tutar;
    }

    /// <summary>Bu adette talebi karsilayacak en ince STANDART cap; yoksa 0.</summary>
    private static int GerekenCap(double needMm2, int adet)
    {
        if (needMm2 <= 0 || adet <= 0) return 0;
        foreach (int d in StdCaplar)
            if (adet * BarArea(d) + 1e-9 >= needMm2) return d;
        return 0;
    }

    public static MontajAltSel? AdetIcinSec(
        int adet, double montajNeed, double altNeed, double bw, double pas, double etr,
        IReadOnlyList<int> montajCaplar, IReadOnlyList<int> altCaplar,
        YerlesimKurali? kural = null)
    {
        var k = kural ?? YerlesimKurali.Varsayilan;

        int? dm = SmallestCapFor(montajNeed, adet, montajCaplar, bw, pas, etr, k);
        if (dm == null) return null;

        int? da = SmallestCapFor(altNeed, adet, altCaplar, bw, pas, etr, k);
        if (da == null) return null;

        int? mSira = RowsFor(adet, dm.Value, bw, pas, etr, 2, k);
        int? aSira = RowsFor(adet, da.Value, bw, pas, etr, 2, k);
        if (mSira == null || aSira == null) return null;
        if (k.TekSira && (mSira >= 2 || aSira >= 2)) return null;

        return new MontajAltSel(adet, dm.Value, da.Value, mSira, aSira);
    }

    public static MontajAltSel? ChooseMontajAlt(
        double asTopM, double altNeed, int nMin, double bw, double pas, double etr,
        IReadOnlyList<int> montajCaplar, IReadOnlyList<int> altCaplar,
        IReadOnlyDictionary<string, int?>? prefer = null,
        YerlesimKurali? kural = null)
    {
        var k = kural ?? YerlesimKurali.Varsayilan;
        var allCaps = montajCaplar.Concat(altCaplar).ToList();
        if (allCaps.Count == 0) return null;

        var candidates = Adaylar(asTopM, altNeed, nMin, bw, pas, etr, montajCaplar, altCaplar,
                                 k);
        if (candidates.Count == 0) return null;

        double minTotal = candidates.Min(c => c.Total);

        (int N, int Dm, int Da, int? MSira, int? ASira, double Total) best;

        if (k.Puan != null)
        {
            var ilk = PuanliSirala(candidates, nMin, bw, pas, etr, prefer, k)[0];
            return new MontajAltSel(ilk.N, ilk.Dm, ilk.Da, ilk.MSira, ilk.ASira);
        }

        if (prefer != null && prefer.Count > 0)
        {
            var near = candidates.Where(c => c.Total <= minTotal * StandardTolerance);
            best = Py.MinBy(near, c =>
            {
                int pen = 0;
                if (Pref(prefer, "montaj") is { } pm && c.Dm != pm) pen += 1;
                if (Pref(prefer, "alt") is { } pa && c.Da != pa) pen += 1;
                return new[]
                {
                    (double)Math.Max(c.MSira ?? 1, c.ASira ?? 1), c.N, pen, c.Total, c.Dm, c.Da,
                };
            });
        }
        else
        {
            var near = candidates.Where(c => c.Total <= minTotal * PracticalityTolerance);
            best = Py.MinBy(near, c => new[]
            {
                (double)Math.Max(c.MSira ?? 1, c.ASira ?? 1), c.N, c.Total, c.Dm, c.Da,
            });
        }

        return new MontajAltSel(best.N, best.Dm, best.Da, best.MSira, best.ASira);
    }

    /// <summary>Montaj+alt adaylarini puana gore (yuksekten dusuge) siralar.</summary>
    private static List<(int N, int Dm, int Da, int? MSira, int? ASira, double Total, PuanDokumu Puan)>
        PuanliSirala(List<(int N, int Dm, int Da, int? MSira, int? ASira, double Total)> adaylar,
                     int nMin, double bw, double pas, double etr,
                     IReadOnlyDictionary<string, int?>? prefer, YerlesimKurali k)
    {
        var w = k.Puan ?? new PuanAgirliklari();
        double minTotal = adaylar.Min(c => c.Total);
        int? pm = prefer != null ? Pref(prefer, "montaj") : null;
        int? pa = prefer != null ? Pref(prefer, "alt") : null;
        var msu = new Dictionary<(int, int), int>();
        int Msu(int n, int dm) => msu.TryGetValue((n, dm), out int v) ? v : msu[(n, dm)] = MesnetUstSira(n, dm, bw, pas, etr, k);
        var puanli = adaylar
            .Select(c => (c.N, c.Dm, c.Da, c.MSira, c.ASira, c.Total,
                Puan: Puanlama.MontajAlt(c.N, c.Dm, c.Da, c.MSira, c.ASira, c.Total, minTotal, nMin,
                                         bw, pas, etr, k, pm, pa, w, Msu(c.N, c.Dm))))
            .ToList();

        // KULLANICI KURALI (2026-11-09): mesnet ustu 3+ sira olan aday, 1-2 sirali bir aday VARKEN
        // one cikmaz - puani ne olursa olsun onlarin arkasina gecer (proje-A B197: 6O14 montaj 3 sira
        // secilmisti). Hepsi 3+ siraysa puan sirasi aynen gecerli.
        // Montaji KENDISI iki sira olan aday da riskli: mesnette (komsudan gelen ortak ilave dahil)
        // herhangi bir ilave ucuncu siraya iner. Tek sira montajli ve mesnedi en cok 2 sira bir aday
        // varken o da geri gecer.
        bool ikiSiraVar = puanli.Any(x => Msu(x.N, x.Dm) <= 2);
        bool tekMontajVar = puanli.Any(x => (x.MSira ?? 1) <= 1 && Msu(x.N, x.Dm) <= 2);
        bool Geri((int N, int Dm, int Da, int? MSira, int? ASira, double Total, PuanDokumu Puan) x)
            => (ikiSiraVar && Msu(x.N, x.Dm) >= 3) || (tekMontajVar && (x.MSira ?? 1) >= 2);

        double enIyi = puanli.Where(x => !Geri(x)).Max(x => x.Puan.Toplam);
        // esitlik payi icindekiler once, aralarinda eski sirali kural; sonra kalanlar puana gore
        return puanli
            .OrderBy(x => Geri(x) ? 1 : 0)
            .ThenBy(x => x.Puan.Toplam >= enIyi - Puanlama.EsitlikPayi ? 0 : 1)
            .ThenBy(x => x.Puan.Toplam >= enIyi - Puanlama.EsitlikPayi ? Math.Max(x.MSira ?? 1, x.ASira ?? 1) : 0)
            .ThenBy(x => x.Puan.Toplam >= enIyi - Puanlama.EsitlikPayi ? x.N : 0)
            .ThenByDescending(x => x.Puan.Toplam)
            .ThenBy(x => x.Total).ThenBy(x => x.Dm).ThenBy(x => x.Da)
            .ToList();
    }

    /// <summary>
    /// Bu montajla mesnet ustunde (montaj + ilave) kac sira gerekir: 1, 2; sigmiyorsa 3. Mesnet talebi
    /// verilmemisse 1 (olcut devre disi).
    /// </summary>
    private static int MesnetUstSira(int n, int dm, double bw, double pas, double etr, YerlesimKurali k)
    {
        if (k.PuanMesnetUstMm2 <= 0 || k.PuanIlaveCaplar is not { Count: > 0 } caplar) return 1;
        double need = k.PuanMesnetUstMm2 - n * BarArea(dm);
        // montajin kendisi iki siraysa mesnet en az 2 sira; ilave gerekirse altina iner (3+)
        int capM = RowCapacity(bw, pas, etr, dm, k);
        int montajSira = capM <= 0 ? 2 : Math.Max(1, (int)Math.Ceiling(n / (double)capM));
        if (need <= 0.5) return montajSira;
        var sinirli = IlaveCaplariSinirla(caplar.ToList(), dm);
        var ic = k.PuanIlaveCapSiniri && sinirli.Count > 0 ? sinirli : caplar.ToList();
        var ik = k with { Puan = null, IlaveGrubu = true, PuanMesnetUstMm2 = 0, PuanIlaveCaplar = null };
        var bs = ChooseBars(need, ic, 1, bw, pas, etr, null, 2, new[] { (bw, (n, (double)dm)) }, ik);
        return bs is { } b ? Math.Max(1, b.TopRows) : 3;
    }

    /// <summary>
    /// Puanli secimin aciklamasi: secilen ve en yakin rakip(ler) puan dokumuyle.
    /// Puanlama kapaliysa ya da aday yoksa bos doner.
    /// </summary>
    public static string PuanAciklamasi(
        double asTopM, double altNeed, int nMin, double bw, double pas, double etr,
        IReadOnlyList<int> montajCaplar, IReadOnlyList<int> altCaplar,
        IReadOnlyDictionary<string, int?>? prefer, YerlesimKurali k, int rakip = 2)
    {
        if (k.Puan == null) return "";
        var ham = Adaylar(asTopM, altNeed, nMin, bw, pas, etr, montajCaplar, altCaplar, k);
        if (ham.Count == 0) return "";
        var s = PuanliSirala(ham, nMin, bw, pas, etr, prefer, k);
        static string Ad((int N, int Dm, int Da, int? MSira, int? ASira, double Total, PuanDokumu Puan) c)
            => c.Dm == c.Da ? $"{c.N}Ø{c.Dm}" : $"{c.N}Ø{c.Dm}/{c.N}Ø{c.Da}";
        var parca = new List<string> { $"secilen {Ad(s[0])} = {s[0].Puan}" };
        for (int i = 1; i <= rakip && i < s.Count; i++)
            parca.Add($"{i + 1}. {Ad(s[i])} = {s[i].Puan}");
        return $"PUANLI SECIM ({s.Count} aday): " + string.Join(" | ", parca);
    }

    /// <summary>
    /// Sigan ve talebi karsilayan (n, montaj cap, alt cap) uclulerinin hepsi.
    /// Hem secim hem de kullaniciya gosterilen liste bunu kullanir - ikisi
    /// ayrisirsa arayuzde gorunen ile uygulanan farklilasir.
    /// </summary>
    private static List<(int N, int Dm, int Da, int? MSira, int? ASira, double Total)> Adaylar(
        double asTopM, double altNeed, int nMin, double bw, double pas, double etr,
        IReadOnlyList<int> montajCaplar, IReadOnlyList<int> altCaplar,
        YerlesimKurali? kural = null)
    {
        var k = kural ?? YerlesimKurali.Varsayilan;
        var liste = new List<(int, int, int, int?, int?, double)>();
        var allCaps = montajCaplar.Concat(altCaplar).ToList();
        if (allCaps.Count == 0) return liste;

        int nMax = 2 * Math.Max(RowCapacity(bw, pas, etr, allCaps.Min(), k), 1);

        // Cift adet kurali: taban cift sayiya YUKARI yuvarlanir ve ikiser
        // ikiser artilir. Tek sayilari sonradan atmak yerine hic uretmemek,
        // secim sirasinin da dogru kalmasini sagliyor.
        int adim = k.CiftAdet ? 2 : 1;
        int nBas = k.CiftAdet && nMin % 2 == 1 ? nMin + 1 : nMin;

        for (int n = nBas; n <= nMax; n += adim)
        {
            int? dm = SmallestCapFor(asTopM, n, montajCaplar, bw, pas, etr, k);
            if (dm == null) continue;

            int? da = SmallestCapFor(altNeed, n, altCaplar, bw, pas, etr, k);
            if (da == null) continue;

            int? mSira = RowsFor(n, dm.Value, bw, pas, etr, 2, k);
            int? aSira = RowsFor(n, da.Value, bw, pas, etr, 2, k);

            // Ikinci sira yasaksa bu secenek hic aday olmaz; kiris
            // "sigmiyor" diye bayraklanir ve kesit buyutulmesi istenir.
            if (k.TekSira && (mSira is >= 2 || aSira is >= 2)) continue;

            liste.Add((n, dm.Value, da.Value, mSira, aSira,
                n * (BarArea(dm.Value) + BarArea(da.Value))));
        }

        return liste;
    }

    /// <summary>
    /// Bir kiris icin GECERLI butun montaj+alt seceneklerini, programin
    /// kullandigi sirayla dondurur.
    ///
    /// <see cref="ChooseMontajAlt"/> ile ayni adaylari uretir; fark, hepsini
    /// dondurmesi ve her birine neden secildigi/elendigi notunu eklemesi.
    /// Tolerans DISINDA kalanlar da listede - kullanici bilerek daha agir bir
    /// secenek isteyebilir; sadece isaretlenirler.
    /// </summary>
    public static List<MontajAltAdayi> MontajAltAdaylari(
        double asTopM, double altNeed, int nMin, double bw, double pas, double etr,
        IReadOnlyList<int> montajCaplar, IReadOnlyList<int> altCaplar,
        IReadOnlyDictionary<string, int?>? prefer = null,
        YerlesimKurali? kural = null)
    {
        var k = kural ?? YerlesimKurali.Varsayilan;
        var ham = Adaylar(asTopM, altNeed, nMin, bw, pas, etr, montajCaplar, altCaplar,
                          k);
        if (ham.Count == 0) return new List<MontajAltAdayi>();

        var secili = ChooseMontajAlt(asTopM, altNeed, nMin, bw, pas, etr,
                                     montajCaplar, altCaplar, prefer, k);

        double minTotal = ham.Min(c => c.Total);
        double tol = prefer is { Count: > 0 } ? StandardTolerance : PracticalityTolerance;

        var sonuc = new List<MontajAltAdayi>();

        foreach (var c in ham.OrderBy(c => Math.Max(c.MSira ?? 1, c.ASira ?? 1))
                             .ThenBy(c => c.N).ThenBy(c => c.Total))
        {
            bool bu = secili is { } sv && sv.N == c.N && sv.MontajCap == c.Dm && sv.AltCap == c.Da;
            bool icinde = c.Total <= minTotal * tol;
            double fazla = minTotal > 0 ? c.Total / minTotal - 1.0 : 0.0;

            string not = bu
                ? "programin secimi"
                : !icinde
                    ? $"tolerans disi (+%{Py.F(fazla * 100, 0)} celik)"
                    : Fark(c, secili);

            sonuc.Add(new MontajAltAdayi(
                c.N, c.Dm, c.Da, c.MSira, c.ASira, c.Total, bu, icinde, not)
            {
                FazlaOran = fazla,
            });
        }

        return sonuc;

        static string Fark(
            (int N, int Dm, int Da, int? MSira, int? ASira, double Total) c,
            MontajAltSel? s)
        {
            if (s is not { } sv) return "";

            int siraC = Math.Max(c.MSira ?? 1, c.ASira ?? 1);
            var parca = new List<string>();

            if (siraC > 1) parca.Add($"{siraC} sira");
            if (c.N != sv.N) parca.Add(c.N > sv.N ? $"{c.N - sv.N} cubuk fazla" : $"{sv.N - c.N} cubuk az");

            return parca.Count > 0 ? string.Join(", ", parca) : "esdeger";
        }
    }

    /// <summary>
    /// Montaj caplari yetersiz kaldiginda, alt donatinin da saglanabildigi bir
    /// adet ile calisabilecek EN KUCUK standart montaj capini onerir.
    /// </summary>
    public static int? SuggestMontajCap(double asTopM, double altNeed, int nMin,
                                        double bw, double pas, double etr,
                                        IReadOnlyList<int> altCaplar,
                                        YerlesimKurali? kural = null)
    {
        var k = kural ?? YerlesimKurali.Varsayilan;
        int nMax = 2 * Math.Max(RowCapacity(bw, pas, etr, StdCaplar.Min(), k), 1);
        int? best = null;

        for (int n = nMin; n <= nMax; n++)
        {
            int? da = SmallestCapFor(altNeed, n, altCaplar, bw, pas, etr, k);
            if (da == null) continue;

            int? dm = SmallestCapFor(asTopM, n, StdCaplar, bw, pas, etr, k);
            if (dm == null) continue;

            if (best == null || dm < best) best = dm;
        }

        return best;
    }

    /// <summary>prefer sozlugunden deger; yoksa veya 0 ise null (Python'da falsy).</summary>
    internal static int? Pref(IReadOnlyDictionary<string, int?>? prefer, string rol)
    {
        if (prefer == null) return null;
        if (!prefer.TryGetValue(rol, out int? v)) return null;
        return v is null or 0 ? null : v;
    }
}
