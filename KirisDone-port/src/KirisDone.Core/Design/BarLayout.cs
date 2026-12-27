using KirisDone.Core.Model;

namespace KirisDone.Core.Design;

/// <summary>Bir dizideki tek aciklik.</summary>
public sealed class Aciklik
{
    public required DoneRow Row { get; init; }

    /// <summary>Kirisin I/J uclari dizi yonunun TERSINE mi?</summary>
    public bool Ters { get; init; }

    public double La { get; init; }    // aks uzunlugu
    public double Ln { get; init; }    // net aciklik
    public double X0 { get; init; }
    public double X1 { get; init; }
}

/// <summary>Surekli kiris dizisi.</summary>
public sealed class Dizi
{
    public string Story = "";
    public string Ad = "";
    public List<string> Kirisler = new();
    public List<Aciklik> Aciklik = new();
    public List<double> Dugumler = new();
    public double Boy;
}

/// <summary>Yerlestirilmis tek bir boyuna cubuk (veya parcasi).</summary>
public sealed class Cubuk
{
    public string Rol = "";           // montaj | alt | ilave | govde
    public int Adet;
    public int Cap;
    public double XBas, XSon, Boy;
    public int Parca = 1;
    public int ParcaSayisi = 1;
    public string Grup = "A";
    public string KancaBas = "";
    public string KancaSon = "";
    public int Sira = 1;
    public string AciklikAd = "";
    public string Aciklama = "";

    /// <summary>
    /// Uclardaki 90 derece kancanin DUSEY KUYRUK boyu (mm); kanca yoksa 0.
    ///
    /// <see cref="XBas"/>/<see cref="XSon"/> yalnizca cubugun DUZ govdesini
    /// kapsar - kuyruk boya dahil degildir. Acilim listesi toplam boyu
    /// (govde + iki kuyruk) buradan hesaplar.
    /// </summary>
    public double KancaBasMm;
    public double KancaSonMm;

    /// <summary>Duz govde + iki kanca kuyrugu (mm).</summary>
    public double ToplamMm => Boy * 1000.0 + KancaBasMm + KancaSonMm;
}

/// <summary>
/// Bir acikligin TEK etriye bolgesi: sarilma-i / orta / sarilma-j.
/// Sinir, kesme tahkikindeki <c>ShearCore.ClassifyZone</c> ile AYNI olmak
/// zorunda - aksi halde cizilen etriye ile tahkik edilen etriye ayrisir.
/// </summary>
public sealed class EtriyeBolgesi
{
    public string AciklikAd = "";
    public double XBas, XSon;
    public int Cap;
    public int AralikMm;
    public int Ciroz;

    /// <summary>Ic kapali etriyelerin dis genislikleri (mm) - enine duzen kurulduysa.</summary>
    public List<double> IcEtriyeEnMm = new();

    /// <summary>Tek kollu dusey ciroz ve (kolon gibi kiriste) yatay ciroz adedi.</summary>
    public int DikeyCiroz, YatayCiroz;

    /// <summary>Enine duzen kuruldu mu (yoksa eski hesap: Ciroz kadar tek ciroz).</summary>
    public bool Duzenli;

    /// <summary>"sarilma-i" | "orta" | "sarilma-j"</summary>
    public string Bolge = "";

    /// <summary>Bu bolgeye konacak etriye adedi.</summary>
    public int Adet;

    /// <summary>
    /// Bolgenin BASLANGICINDAN ilk etriyeye mesafe (mm). Sarilma bolgesinde
    /// mesnet yuzunden <see cref="IlkEtriyeMm"/>; orta bolgede aralik kadar
    /// (ilk etriye komsu bolgenin sonuncusundan s kadar sonra gelir).
    /// </summary>
    public double IlkMm;

    public double Boy => XSon - XBas;
    public bool Sarilma => Bolge != "orta";
}

/// <summary>
/// Surekli kiris DIZILERI ve cubuk yerlesimi - bar_layout.py portu.
///
/// Kiris acilimi tekil aciklik uzerinden cizilemez: mesnet ilavesi iki komsu
/// acikligin ORTAK cubugudur, montaj ve alt donatilar mesnetlerin uzerinden
/// gecerek devam eder. Once es dogrultulu ve mesnet paylasan kirisler bir
/// DIZIYE toplanir, cubuk yerlesimi dizi uzerinde hesaplanir.
/// </summary>
public static class BarLayout
{
    /// <summary>
    /// Es dogrultuluk esigi - DesignRunner ile AYNI olmali; iki modul ayni
    /// sureklilik tanimini kullanmazsa mesnet ilavesi ile acilim celisir.
    /// </summary>
    private static readonly double CollinearCos = Math.Cos(20.0 * Math.PI / 180.0);

    public const double IlaveOrani = 0.25;      // mesnet yuzunden her iki yana ln/4
    // Varsayilanlar; kullanici arayuzden degistirebilir, bkz. DesignParams.
    public static double KenetlenmeCap => Yonetmelik.TS500.KenetlenmeCap;
    public static double BindirmeCap => Yonetmelik.TS500.BindirmeCap;

    public const double StokBoyM = 12.0;        // santiyede donati 12 m boy gelir

    /// <summary>
    /// 90 derece kancanin dusey kuyrugunun ASGARISI (x cap) - TS500'un
    /// istedigi alt sinir. Kuyruk bundan uzun olabilir; bkz.
    /// <see cref="KenetlenmeDetayi"/>.
    /// </summary>
    public static double KancaKuyrukCap => Yonetmelik.TS500.KancaKuyrukCap;

    public static double SarilmaKatsayi => Yonetmelik.TS500.SarilmaKatsayi;   // sarilma bolgesi = 2h
    public const double PaspayiUcMm = 30.0;     // mesnet icinde cubugun dis yuze paspayi

    /// <summary>Mesnet YUZUNDEN ilk etriyeye mesafe (mm) - TBDY 7.4.4.</summary>
    public static double IlkEtriyeMm => Yonetmelik.TS500.IlkEtriyeMm;

    /// <summary>Sarilma bolgesi uzunlugu (m) - mesnet YUZUNDEN iceri.</summary>
    public static double SarilmaBoyu(double hMm) => SarilmaKatsayi * hMm / 1000.0;

    // ==================================================================
    //  kenetlenme
    // ==================================================================

    /// <summary>
    /// Kenar mesnette duz kenetlenme yeter mi, yoksa 90 derece kanca mi?
    /// Mesnet boyutu bilinmiyorsa "bilinmiyor" doner (duz VARSAYILIR).
    ///
    /// Kanca gerekiyorsa kuyruk, kenetlenme ACIGINI KAPATACAK kadar uzatilir:
    /// mesnete giren duz kisim 40&#216;'ye ne kadar yetmiyorsa kuyruk o kadar
    /// olur, ve hicbir halde TS500'un asgarisi olan 12&#216;'nin altina inmez.
    ///
    /// Kullanici karari (2026-08-17): sabit 12&#216; kuyruk kod asgarisidir,
    /// konservatif degildir - dar kolonda kenetlenme acigi kapanmadan kalir.
    /// Bu kural acigi kuyruga yikliyor; 40 cm kolonda &#216;20 icin ~43 cm
    /// kuyruk cikiyor (sabit kuralda 24 cm olurdu).
    /// </summary>
    public static (string Tip, double DuzBoyMm, double KuyrukMm) KenetlenmeDetayi(
        double capMm, double? derinlikMm, DesignParams p, bool ustDonati = false)
    {
        double gerekli = p.KenetlenmeCapEtkin(capMm, ustDonati) * capMm;
        double asgariKuyruk = p.Yonetmelik.KancaKuyrukCap * capMm;

        if (derinlikMm is not { } d || double.IsNaN(d))
            return ("bilinmiyor", gerekli, 0.0);

        double mevcut = d - PaspayiUcMm;
        if (mevcut + 1e-6 >= gerekli) return ("duz", gerekli, 0.0);

        double duz = Math.Max(mevcut, 0.0);
        return ("kanca", duz, Math.Max(asgariKuyruk, gerekli - duz));
    }

    // ==================================================================
    //  dizi cikarma
    // ==================================================================

    private static ((double X, double Y)? U, double L) Yon(double xi, double yi, double xj, double yj)
    {
        double dx = xj - xi, dy = yj - yi;
        double L = Py.Hypot(dx, dy);
        if (L < 1e-9) return (null, 0.0);
        return ((dx / L, dy / L), L);
    }

    /// <summary>Es dogrultulu ve mesnet paylasan kirisleri surekli dizilere ayirir.</summary>
    public static List<Dizi> KirisDizileri(List<DoneRow> done)
    {
        var diziler = new List<Dizi>();

        // groupby("Story", sort=False): gruplar ILK GORULME sirasiyla gezilir
        var storyOrder = new List<string>();
        var byStory = new Dictionary<string, List<DoneRow>>(StringComparer.Ordinal);

        foreach (var r in done)
        {
            if (!byStory.TryGetValue(r.Story, out var liste))
            {
                byStory[r.Story] = liste = new List<DoneRow>();
                storyOrder.Add(r.Story);
            }
            liste.Add(r);
        }

        foreach (var story in storyOrder)
        {
            var kayit = new List<(DoneRow Row, (double X, double Y) U, double La, string Pi, string Pj)>();

            foreach (var r in byStory[story])
            {
                if (double.IsNaN(r.Xi) || double.IsNaN(r.Xj) || double.IsNaN(r.MontajAdet)) continue;

                var (u, la) = Yon(r.Xi, r.Yi, r.Xj, r.Yj);
                if (u == null) continue;

                kayit.Add((r, u.Value, la, r.UniquePtI, r.UniquePtJ));
            }

            if (kayit.Count == 0) continue;

            // dugum -> o dugumde biten kiris uclari (dis vektorleriyle)
            var dugumde = new Dictionary<string, List<(int I, string Uc, (double X, double Y) W)>>(
                StringComparer.Ordinal);

            for (int i = 0; i < kayit.Count; i++)
            {
                var k = kayit[i];
                foreach (var (uc, pt) in new[] { ("I", k.Pi), ("J", k.Pj) })
                {
                    // dis vektor: dugumden kirisin GOVDESINE dogru
                    var w = uc == "I" ? k.U : (-k.U.X, -k.U.Y);

                    if (!dugumde.TryGetValue(pt, out var liste))
                        dugumde[pt] = liste = new List<(int, string, (double, double))>();
                    liste.Add((i, uc, w));
                }
            }

            // her (kiris, uc) icin surekli ortagi: dis vektorleri ZIT olan
            var ortak = new Dictionary<(int, string), (int, string)>();

            foreach (var uclar in dugumde.Values)
            {
                for (int a = 0; a < uclar.Count; a++)
                {
                    var (ia, uca, wa) = uclar[a];
                    (int, string)? enIyi = null;
                    double enIyiSkor = -CollinearCos;

                    for (int b = 0; b < uclar.Count; b++)
                    {
                        if (a == b) continue;
                        var (ib, ucb, wb) = uclar[b];

                        double skor = wa.X * wb.X + wa.Y * wb.Y;
                        // Python'da "<=" - esit skorda SONUNCU kazanir.
                        if (skor <= enIyiSkor)
                        {
                            enIyi = (ib, ucb);
                            enIyiSkor = skor;
                        }
                    }

                    if (enIyi != null) ortak[(ia, uca)] = enIyi.Value;
                }
            }

            // zincirleri cikar
            var gorulen = new HashSet<int>();

            for (int bas = 0; bas < kayit.Count; bas++)
            {
                if (gorulen.Contains(bas)) continue;

                // dizinin BASINA yuru
                int i = bas;
                string uc = "I";
                var ziyaret = new HashSet<int> { bas };

                while (ortak.TryGetValue((i, uc), out var sonraki))
                {
                    var (j, ucj) = sonraki;
                    if (ziyaret.Contains(j)) break;      // halka - kirilir
                    ziyaret.Add(j);
                    i = j;
                    uc = ucj == "I" ? "J" : "I";
                }

                // oradan ileri dogru zinciri kur
                var zincir = new List<(int Idx, bool Duz)>();
                string ileriUc = uc == "I" ? "J" : "I";
                var gorulenZincir = new HashSet<int>();

                while (true)
                {
                    if (gorulenZincir.Contains(i)) break;
                    gorulenZincir.Add(i);
                    zincir.Add((i, ileriUc == "J"));

                    if (!ortak.TryGetValue((i, ileriUc), out var sonraki)) break;

                    var (j, ucj) = sonraki;
                    if (gorulenZincir.Contains(j)) break;

                    i = j;
                    ileriUc = ucj == "I" ? "J" : "I";
                }

                gorulen.UnionWith(gorulenZincir);

                var aciklik = new List<Aciklik>();
                var dugumler = new List<double> { 0.0 };
                double x = 0.0;

                foreach (var (idx, duz) in zincir)
                {
                    var k = kayit[idx];
                    double ln = double.IsNaN(k.Row.LnM) ? k.La : k.Row.LnM;

                    aciklik.Add(new Aciklik
                    {
                        Row = k.Row,
                        Ters = !duz,
                        La = k.La,
                        Ln = Math.Max(ln, 0.0),
                        X0 = x,
                        X1 = x + k.La,
                    });

                    x += k.La;
                    dugumler.Add(x);
                }

                var adlar = aciklik.Select(a => a.Row.Beam).ToList();

                diziler.Add(new Dizi
                {
                    Story = story,
                    Ad = adlar.Count == 1 ? adlar[0] : $"{adlar[0]}...{adlar[^1]}",
                    Kirisler = adlar,
                    Aciklik = aciklik,
                    Dugumler = dugumler,
                    Boy = x,
                });
            }
        }

        return diziler;
    }

    // ==================================================================
    //  ilave yardimcilari
    // ==================================================================

    /// <summary>Dizi yonune gore SOL/SAG ucun, kirisin KENDI I/J karsiligi.</summary>
    private static string GercekUc(bool ters, string uc)
        => !ters ? uc : (uc == "I" ? "J" : "I");

    /// <summary>
    /// Kirisin dizi yonune gore SOL ("I") veya SAG ("J") ucundaki ilave.
    /// Kiris dizi yonunun tersineyse I/J takas edilir; aksi halde mesnet
    /// ilavesi yanlis uca cizilir.
    /// </summary>
    private static (int Adet, int Cap)? Ilave(DoneRow r, bool ters, string uc)
    {
        string gercek = GercekUc(ters, uc);
        double ad = gercek == "I" ? r.IlaveAdetI : r.IlaveAdetJ;
        double cap = gercek == "I" ? r.IlaveCapI : r.IlaveCapJ;

        if (double.IsNaN(ad) || double.IsNaN(cap)) return null;
        return ((int)ad, (int)cap);
    }

    /// <summary>max(s1, s2, key=lambda t: t[0]*t[1]**2) - esitlikte ILKI.</summary>
    private static (int Adet, int Cap) Buyuk((int Adet, int Cap) a, (int Adet, int Cap) b)
    {
        double ka = a.Adet * (double)a.Cap * a.Cap;
        double kb = b.Adet * (double)b.Cap * b.Cap;
        return kb > ka ? b : a;
    }

    /// <summary>
    /// Dizi ic dugumlerinde SOL/SAG komsu kirislerin mesnet ilavesini KANONIK
    /// tek degere (buyugune) indirger ve done satirlarina GERI YAZAR.
    ///
    /// design es dogrultulu uclari (Story, point) bazinda kumeleyip ortak ilave
    /// seciyor, ama KirisDizileri'nin surekli-dizi tanimi (dis vektorlerin ZIT
    /// olmasi) farkli dugum eslestirmesi uretebildiginden iki komsu ucun ilavesi
    /// nadiren farkli kalabiliyor. Acilim cizimi buyugunu ciziyor; Excel'in de
    /// AYNI degeri gostermesi icin ayni kural burada uygulanir.
    /// </summary>
    /// <summary>
    /// <summary>
    /// SUREKLI DIZIDE BOYUNA DONATIYI ESITLER (kullanici tercihi).
    ///
    /// Yan yana acikliklarda donati farkliysa cubuklar mesnette kesilip
    /// yenisi baslar. Kullanici "devam etsin" derse dizideki en agir secim
    /// butun acikliklara yazilir; boylece cubuklar mesnetten kesilmeden
    /// gecer.
    ///
    /// KESIT DARALIYORSA zorla esitlenmez (kullanici karari, 2026-09-11):
    /// hedef adet o acikliga sigmiyorsa, SIGABILEN en yakin adet secilir.
    /// Amac, dizideki adetten EN AZ SAPMA. Hicbir aciklik kendi mevcut
    /// donatisinin altina inmez, dolayisiyla yonetmelik sinirlari bozulmaz.
    ///
    /// <paramref name="alt"/> true ise ALT donati, false ise MONTAJ
    /// esitlenir.
    ///
    /// Doner: (degistirilen aciklik, tam esitlenemeyen aciklik).
    /// </summary>
    public static (int Degisen, int Kisitli) BoyunaDonatiyiSurdur(
        List<DoneRow> done, bool alt, DesignParams p)
    {
        int degisen = 0, kisitli = 0;
        string rolAd = alt ? "ALT DONATI" : "MONTAJ";
        var kural = p.YerlesimKurali();

        foreach (var dizi in KirisDizileri(done))
        {
            var ac = dizi.Aciklik;
            if (ac.Count < 2) continue;

            // Dizideki en buyuk alan kazanir; esitlikte kalin cap.
            double enAlan = -1.0;
            (double Adet, double Cap) hedef = (double.NaN, double.NaN);
            string kaynak = "";

            foreach (var a in ac)
            {
                var r = a.Row;
                double adet = alt ? r.AltAdet : r.MontajAdet;
                double cap = alt ? r.AltCap : r.MontajCap;
                if (double.IsNaN(adet) || double.IsNaN(cap)) continue;

                double alan = adet * Bars.BarArea(cap);
                if (alan > enAlan + 1e-9 ||
                    (Math.Abs(alan - enAlan) <= 1e-9 && cap > hedef.Cap))
                {
                    enAlan = alan;
                    hedef = (adet, cap);
                    kaynak = r.Beam;
                }
            }

            if (double.IsNaN(hedef.Adet)) continue;

            foreach (var a in ac)
            {
                var r = a.Row;
                double mevcutAdet = alt ? r.AltAdet : r.MontajAdet;
                double mevcutCap = alt ? r.AltCap : r.MontajCap;
                if (double.IsNaN(mevcutAdet) || double.IsNaN(mevcutCap)) continue;
                if (mevcutAdet == hedef.Adet && mevcutCap == hedef.Cap) continue;

                // Hedef adet bu kesite sigiyor mu? Sigmiyorsa, dizideki
                // adetten EN AZ SAPAN sigabilir adet aranir.
                // Adet tabani bu acikligin KENDI tabani: max(4, 2+ciroz) ve
                // varsa kullanicinin genislik bandi. Dizi daha KALIN capla
                // daha AZ cubuk getirebiliyor; alan buyuse bile ciroz
                // tabaninin altina inilemez, cunku her ciroz ustte ve altta
                // birer cubuk ister.
                int enAz = double.IsNaN(r.NMin) ? Bars.MinMontajAltAdetFor(r.BwMm) : (int)r.NMin;

                int secAdet = SigacakAdet((int)hedef.Adet, (int)hedef.Cap, r.BwMm,
                                          enAz, p, kural, out bool tam);

                // Izin verilen adet tablosu acikken dizi de listenin disina
                // cikamaz; sigan adet listede yoksa bu aciklik esitlenmez.
                if (secAdet > 0 && p.Ayarlar.TabloKapsiyor(r.BwMm)
                    && !p.Ayarlar.IzinliAdetler(r.BwMm).Contains(secAdet))
                {
                    r.Flags = (r.Flags.Length > 0 ? r.Flags + " | " : "") +
                              $"{rolAd} DIZIDEN UYGULANAMADI - dizi " +
                              $"{(int)hedef.Adet}Ø{(int)hedef.Cap} istiyordu; " +
                              $"{secAdet} adet izin verilen adet tablosunda yok";
                    kisitli++;
                    continue;
                }

                // Uygulanamadi. Sessiz gecilemez: kullanici "devam etsin"
                // dedi, program etmedi; paftada cubuk mesnette kesilecek ve
                // sebebi hicbir yerde yazmayacakti.
                if (secAdet <= 0)
                {
                    r.Flags = (r.Flags.Length > 0 ? r.Flags + " | " : "") +
                              $"{rolAd} DIZIDEN UYGULANAMADI - dizi " +
                              $"{(int)hedef.Adet}Ø{(int)hedef.Cap} istiyordu; bu " +
                              $"acikligin adet tabani {enAz} ya da kesit " +
                              $"({Py.F(r.BwMm, 0)} mm) elvermedi, kendi secimi kaldi";
                    kisitli++;
                    continue;
                }

                double yeniAlan = secAdet * Bars.BarArea(hedef.Cap);
                double eskiAlan = mevcutAdet * Bars.BarArea(mevcutCap);

                // ARTIRMAYAN degisiklik yapilmaz - aciklik kendi talebinin
                // altina inemez. Bu da sessiz gecilemez: kullanici "devam
                // etsin" dedi ve etmedik.
                if (yeniAlan + 1e-9 < eskiAlan)
                {
                    r.Flags = (r.Flags.Length > 0 ? r.Flags + " | " : "") +
                              $"{rolAd} DIZIDEN UYGULANAMADI - dizi " +
                              $"{(int)hedef.Adet}Ø{(int)hedef.Cap} istiyordu; kesite " +
                              $"ancak {secAdet}Ø{(int)hedef.Cap} sigiyor ve bu, " +
                              $"acikligin kendi {(int)mevcutAdet}Ø{(int)mevcutCap} " +
                              "seciminden AZ kalirdi";
                    kisitli++;
                    continue;
                }

                if (alt) { r.AltAdet = secAdet; r.AltCap = hedef.Cap; }
                else { r.MontajAdet = secAdet; r.MontajCap = hedef.Cap; }

                string not = tam
                    ? $"{rolAd} DIZIDEN - {secAdet}Ø{(int)hedef.Cap} ({kaynak} kirisinden; " +
                      $"kendi secimi {(int)mevcutAdet}Ø{(int)mevcutCap} idi; surekli kiriste kesilmeden devam etsin tercihi)"
                    : $"{rolAd} DIZIDEN KISITLI - dizi ({kaynak}) {(int)hedef.Adet}Ø{(int)hedef.Cap} " +
                      $"istiyordu, kesit genisligi {Py.F(r.BwMm, 0)} mm oldugu icin " +
                      $"{secAdet}Ø{(int)hedef.Cap} konuldu";

                r.Flags = (r.Flags.Length > 0 ? r.Flags + " | " : "") + not;
                if (!tam) kisitli++;
                degisen++;
            }
        }

        return (degisen, kisitli);
    }

    /// <summary>
    /// Hedef adet bu genislige sigiyorsa hedefi, sigmiyorsa sigabilen EN
    /// YAKIN (daha kucuk) adedi dondurur. Hicbiri sigmazsa 0.
    /// </summary>
    private static int SigacakAdet(int hedefAdet, int cap, double bw, int enAzAdet,
                                   DesignParams p, YerlesimKurali kural, out bool tam)
    {
        int adim = kural.CiftAdet ? 2 : 1;
        int taban = Math.Max(enAzAdet, Bars.MinMontajAltAdetFor(bw));
        if (kural.CiftAdet && taban % 2 == 1) taban++;

        if (hedefAdet < taban) { tam = false; return 0; }

        for (int n = hedefAdet; n >= taban; n -= adim)
        {
            int? sira = Bars.RowsFor(n, cap, bw, p.PaspayiMm, p.EtriyeCapMm, 2, kural);
            if (sira == null) continue;
            if (kural.TekSira && sira >= 2) continue;

            tam = n == hedefAdet;
            return n;
        }

        tam = false;
        return 0;
    }

    /// <summary>
    /// SUREKLI DIZIDE BOYUNA DONATIYI ESITLER (kullanici tercihi).
    ///
    /// Yan yana acikliklarda donati farkliysa cubuklar mesnette kesilip
    /// yenisi baslar. Kullanici "devam etsin" derse dizideki en agir secim
    /// butun acikliklara yazilir; boylece cubuklar mesnetten kesilmeden
    /// gecer.
    ///
    /// Yalnizca ARTIRIR. Hicbir acikligin donatisi kendi talebinin altina
    /// inmez, dolayisiyla yonetmelik sinirlari bozulmaz.
    ///
    /// <paramref name="alt"/> true ise ALT donati, false ise MONTAJ
    /// esitlenir. Ikisi arayuzde ayri tik oldugu icin ayri cagriliyor.
    ///
    /// Doner: degistirilen aciklik sayisi.
    /// </summary>
    public static int BoyunaDonatiyiSurdur(List<DoneRow> done, bool alt)
    {
        int degisen = 0;
        string rolAd = alt ? "ALT DONATI" : "MONTAJ";

        foreach (var dizi in KirisDizileri(done))
        {
            var ac = dizi.Aciklik;
            if (ac.Count < 2) continue;

            // Dizideki en buyuk alan kazanir; esitlikte kalin cap.
            double enAlan = -1.0;
            (double Adet, double Cap) en = (double.NaN, double.NaN);

            foreach (var a in ac)
            {
                var r = a.Row;
                double adet = alt ? r.AltAdet : r.MontajAdet;
                double cap = alt ? r.AltCap : r.MontajCap;
                if (double.IsNaN(adet) || double.IsNaN(cap)) continue;

                double alan = adet * Bars.BarArea(cap);
                if (alan > enAlan + 1e-9 || (Math.Abs(alan - enAlan) <= 1e-9 && cap > en.Cap))
                {
                    enAlan = alan;
                    en = (adet, cap);
                }
            }

            if (double.IsNaN(en.Adet)) continue;

            foreach (var a in ac)
            {
                var r = a.Row;
                double adet = alt ? r.AltAdet : r.MontajAdet;
                double cap = alt ? r.AltCap : r.MontajCap;
                if (double.IsNaN(adet) || double.IsNaN(cap)) continue;
                if (adet == en.Adet && cap == en.Cap) continue;

                if (alt) { r.AltAdet = en.Adet; r.AltCap = en.Cap; }
                else { r.MontajAdet = en.Adet; r.MontajCap = en.Cap; }

                r.Flags = (r.Flags.Length > 0 ? r.Flags + " | " : "") +
                          $"{rolAd} DIZIDEN - {(int)en.Adet}Ø{(int)en.Cap} " +
                          "(surekli kiriste kesilmeden devam etsin tercihi)";
                degisen++;
            }
        }

        return degisen;
    }

    public static void ReconcileIlave(List<DoneRow> done)
    {
        var duzeltme = new Dictionary<(string, string, string), (int Adet, int Cap)>();

        foreach (var dizi in KirisDizileri(done))
        {
            var ac = dizi.Aciklik;
            for (int d = 1; d < ac.Count; d++)
            {
                var sol = ac[d - 1];
                var sag = ac[d];

                var s1 = Ilave(sol.Row, sol.Ters, "J");
                var s2 = Ilave(sag.Row, sag.Ters, "I");

                if (s1 == null || s2 == null || s1.Value == s2.Value) continue;

                var buyuk = Buyuk(s1.Value, s2.Value);
                duzeltme[(sol.Row.Story, sol.Row.Beam, GercekUc(sol.Ters, "J"))] = buyuk;
                duzeltme[(sag.Row.Story, sag.Row.Beam, GercekUc(sag.Ters, "I"))] = buyuk;
            }
        }

        if (duzeltme.Count == 0) return;

        foreach (var r in done)
        {
            if (duzeltme.TryGetValue((r.Story, r.Beam, "I"), out var vi))
            {
                r.IlaveAdetI = vi.Adet;
                r.IlaveCapI = vi.Cap;
                r.IlaveI = $"{vi.Adet}Ø{vi.Cap}";
            }
            if (duzeltme.TryGetValue((r.Story, r.Beam, "J"), out var vj))
            {
                r.IlaveAdetJ = vj.Adet;
                r.IlaveCapJ = vj.Cap;
                r.IlaveJ = $"{vj.Adet}Ø{vj.Cap}";
            }
        }
    }

    // ==================================================================
    //  stok boyu bolme
    // ==================================================================

    /// <summary>
    /// Bindirme YAPILAMAZ bolgeler: kolon-kiris birlesimi + sarilma bolgeleri.
    /// TBDY sunek cercevede bindirmeli ek bu bolgelerde yapilamaz.
    /// </summary>
    private static List<(double A, double B)> YasakBolgeler(List<Aciklik> ac, double[] yarim)
    {
        var yasak = new List<(double, double)>();

        for (int k = 0; k < ac.Count; k++)
        {
            double s = SarilmaBoyu(ac[k].Row.HMm);
            yasak.Add((ac[k].X0 - yarim[k], ac[k].X0 + yarim[k] + s));
            yasak.Add((ac[k].X1 - yarim[k] - s, ac[k].X1 + yarim[k]));
        }

        return yasak;
    }

    private static bool Izinli(double x, List<(double A, double B)> yasak)
        => yasak.All(z => !(z.A <= x && x <= z.B));

    /// <summary>
    /// Ek (bindirme) yapilabilecek aday noktalar - role gore.
    /// montaj: aciklik ORTASI (ust moment orada en kucuk)
    /// alt   : sarilma bolgesinin hemen disi (alt moment orada kucuk)
    /// </summary>
    private static List<double> EkAdaylari(string rol, List<Aciklik> ac, double[] yarim)
    {
        var aday = new List<double>();

        for (int k = 0; k < ac.Count; k++)
        {
            double s = SarilmaBoyu(ac[k].Row.HMm);
            if (rol == "montaj")
            {
                aday.Add((ac[k].X0 + ac[k].X1) / 2.0);
            }
            else
            {
                aday.Add(ac[k].X0 + yarim[k] + s * 1.05);
                aday.Add(ac[k].X1 - yarim[k] - s * 1.05);
            }
        }

        aday.Sort();
        return aday;
    }

    /// <summary>
    /// Cubugu 12 m stok boyuna gore boler ve ek yerlerini secer.
    /// Doner: (parcalar, ek noktalari, sorunlu_mu)
    /// </summary>
    private static (List<(double X0, double X1)> Parcalar, List<double> Ekler, bool Sorun)
        StokBol(double xBas, double xSon, double capMm, string rol,
                List<Aciklik> ac, double[] yarim, DesignParams p,
                List<double>? kacinilacak = null)
    {
        double stok = StokBoyM;
        double bindirme = p.BindirmeCapEtkin(capMm, rol == "montaj" || rol == "ilave")
                          * capMm / 1000.0;
        double toplam = xSon - xBas;

        if (toplam <= stok + 1e-9)
            return (new List<(double, double)> { (xBas, xSon) }, new List<double>(), false);

        var yasak = YasakBolgeler(ac, yarim);
        var aday = EkAdaylari(rol, ac, yarim)
            .Where(x => xBas < x && x < xSon && Izinli(x, yasak))
            .ToList();

        // %50 sasirtma: ikinci grup, birinci grubun ek yerlerinden kacinir
        if (kacinilacak is { Count: > 0 })
        {
            // DUZELTME (2026-10-10, proje-B: "ekler sasirtmali" yaziyor ama A ve B ayni
            // yerdeydi): montajda aciklik basina TEK aday (orta) vardi; A her acikligi
            // kullaninca B'ye kacacak yer kalmiyordu. B icin ortanin iki yanina bir bindirme
            // kaydirilmis adaylar acilir - bindirmenin TAMAMI mesnet yuzunden ln/4 icinde
            // kalmak sartiyla (ust donatida mesnede yakin ek yok - kullanici kurali).
            if (rol == "montaj")
            {
                for (int k = 0; k < ac.Count; k++)
                {
                    double f0 = ac[k].X0 + yarim[k], f1 = ac[k].X1 - yarim[k];
                    double ln4 = (f1 - f0) / 4.0, orta = (ac[k].X0 + ac[k].X1) / 2.0;
                    foreach (double x in new[] { orta - 1.05 * bindirme, orta + 1.05 * bindirme })
                        if (x - bindirme >= f0 + ln4 - 1e-9 && x <= f1 - ln4 + 1e-9
                            && xBas < x && x < xSon && Izinli(x, yasak))
                            aday.Add(x);
                }
                aday.Sort();
            }

            var uzak = aday.Where(x => kacinilacak.All(k => Math.Abs(x - k) > bindirme)).ToList();
            if (uzak.Count > 0) aday = uzak;
        }

        var parcalar = new List<(double, double)>();
        var ekler = new List<double>();
        double bas = xBas;
        bool sorun = false;

        while (xSon - bas > stok + 1e-9)
        {
            double sinir = bas + stok;
            var uygun = aday.Where(x => bas + bindirme < x && x <= sinir).ToList();

            double ek;
            if (uygun.Count > 0)
            {
                ek = uygun.Max();
            }
            else
            {
                // izinli aday yok - zorunlu olarak sinirda kesilir, bayraklanir
                ek = sinir;
                sorun = true;
            }

            parcalar.Add((bas, ek));
            ekler.Add(ek);
            bas = ek - bindirme;                 // sonraki parca bindirme kadar geri baslar
            aday = aday.Where(x => x > ek).ToList();
        }

        parcalar.Add((bas, xSon));
        return (parcalar, ekler, sorun);
    }

    // ==================================================================
    //  cubuk yerlesimi
    // ==================================================================

    /// <summary>Dizinin bas/son ucu konsolun SERBEST ucu mu (Konsol tespiti: Konsol.cs)?</summary>
    public static bool SerbestUcMu(Aciklik a, string hangi)
    {
        string uc = hangi == "bas" ? "I" : "J";
        if (a.Ters) uc = uc == "I" ? "J" : "I";
        return a.Row.Konsol == uc || a.Row.Konsol == "IKI UC SERBEST"
               || (uc == "I" ? a.Row.UcTipiI : a.Row.UcTipiJ) == "serbest";
    }

    private static double? DisUcDerinligi(Dizi dizi, string hangi,
        Dictionary<(string, string, string), (double Derinlik, string Tip, string Ad)>? derinlikler)
    {
        if (derinlikler == null || derinlikler.Count == 0) return null;

        var a = hangi == "bas" ? dizi.Aciklik[0] : dizi.Aciklik[^1];
        string uc = hangi == "bas" ? "I" : "J";
        if (a.Ters) uc = uc == "I" ? "J" : "I";

        return derinlikler.TryGetValue((a.Row.Story, a.Row.Beam, uc), out var v)
            ? v.Derinlik
            : null;
    }

    /// <summary>
    /// Bir dizi icin tum boyuna cubuklari yerel eksende yerlestirir.
    /// 12 m stok boyunu asan cubuklar bolunur, ek yerleri role gore izinli
    /// bolgelerden secilir ve cubuklarin yarisi kaydirilarak SASIRTILIR.
    /// </summary>
    public static List<Cubuk> Cubuklar(Dizi dizi, DesignParams p,
        Dictionary<(string, string, string), (double Derinlik, string Tip, string Ad)>? derinlikler = null)
    {
        var outp = new List<Cubuk>();
        var ac = dizi.Aciklik;
        if (ac.Count == 0) return outp;

        int n = ac.Count;
        double oran = p.IlaveOrani;

        // mesnet yarim genislikleri: (La - ln)/2, offset tablosu yoksa 0
        var yarim = ac.Select(a => Math.Max((a.La - a.Ln) / 2.0, 0.0)).ToArray();

        double? dBas = DisUcDerinligi(dizi, "bas", derinlikler);
        double? dSon = DisUcDerinligi(dizi, "son", derinlikler);

        // KONSOL SERBEST UCU (2026-11-09, sentetik sinama): serbest uca mesnet yok, derinlik "bilinmiyor"
        // sayilip cubuk 40Ø DUZ uzatiliyordu - beton ucundan DISARI tasiyordu (2.5 m konsolda O16 icin
        // 64 cm). Artik cubuk serbest uc yuzunden paspayi kadar iceride biter; UST donati 90 derece
        // asagi kanca ile kivrilir (kuyruk kesit yuksekligi boyunca, en az 12Ø), ALT donati duz biter.
        bool serbestBas = SerbestUcMu(ac[0], "bas"), serbestSon = SerbestUcMu(ac[^1], "son");
        (string Tip, double DuzBoyMm, double KuyrukMm) Uc(int cap, bool ust, bool bas)
        {
            if (bas ? serbestBas : serbestSon)
            {
                var r = (bas ? ac[0] : ac[^1]).Row;
                double kuyruk = ust ? Math.Max(p.Yonetmelik.KancaKuyrukCap * cap,
                                               r.HMm - 2 * (p.PaspayiMm + p.EtriyeCapMm) - cap) : 0.0;
                return (ust ? "kanca" : "duz", -PaspayiUcMm, kuyruk);
            }
            return KenetlenmeDetayi(cap, bas ? dBas : dSon, p, ust);
        }

        // --- montaj ve alt: ayni (adet, cap) olan ARDISIK acikliklar birlestirilir
        foreach (var (rol, adetSec, capSec) in new (string, Func<DoneRow, double>, Func<DoneRow, double>)[]
                 {
                     ("montaj", r => r.MontajAdet, r => r.MontajCap),
                     ("alt", r => r.AltAdet, r => r.AltCap),
                 })
        {
            int i = 0;
            while (i < n)
            {
                var r0 = ac[i].Row;
                var anahtar = ((int)adetSec(r0), (int)capSec(r0));

                int j = i;
                while (j + 1 < n)
                {
                    var r1 = ac[j + 1].Row;
                    if (((int)adetSec(r1), (int)capSec(r1)) != anahtar) break;
                    j++;
                }

                var (adet, cap) = anahtar;
                // ACI 25.4.2.5: altinda 300 mm'den fazla taze beton kalan
                // cubuk "ust donati"dir ve kenetlenmesi %30 uzar.
                bool ust = rol == "montaj";
                double bindirme = p.BindirmeCapEtkin(cap, ust) * cap / 1000.0;

                // --- uclar: dis ucta kenetlenme, ic ucta bindirmenin yarisi ---
                string kancaBas = "", kancaSon = "";
                double kuyrukBas = 0.0, kuyrukSon = 0.0;
                double bas, son;

                if (i == 0)
                {
                    var (tip, duz, kuyruk) = Uc(cap, ust, bas: true);
                    bas = ac[i].X0 - duz / 1000.0;
                    kancaBas = tip != "duz" ? tip : "";
                    kuyrukBas = kuyruk;
                }
                else
                {
                    bas = ac[i].X0 - bindirme / 2.0;
                }

                if (j == n - 1)
                {
                    var (tip, duz, kuyruk) = Uc(cap, ust, bas: false);
                    son = ac[j].X1 + duz / 1000.0;
                    kancaSon = tip != "duz" ? tip : "";
                    kuyrukSon = kuyruk;
                }
                else
                {
                    son = ac[j].X1 + bindirme / 2.0;
                }

                string ad = j > i ? $"{ac[i].Row.Beam}..{ac[j].Row.Beam}" : ac[i].Row.Beam;

                // --- 12 m stok boyuna gore bolme + %50 sasirtma ---
                var (parcaA, ekA, sorun) = StokBol(bas, son, cap, rol, ac, yarim, p);

                // %50 sasirtma YALNIZCA cubuk bolundugunde anlamlidir: ek
                // yerleri sasirtilsin diye cubuklar iki gruba ayrilir.
                // Cubuk tek parcaysa ek yoktur, sasirtacak bir sey de yoktur -
                // o zaman TEK grup ve adedin TAMAMI.
                //
                // Burada eskiden bolunmeyen cubuk da ceil(adet/2) ile
                // yaziliyordu: 6%%c16 bir kiris cizimde ve metrajda 3%%c16
                // gorunuyordu, done listesi ise dogru 6%%c16 diyordu.
                var gruplar = new List<(string Grup, int Adet, List<(double X0, double X1)> Parcalar)>
                {
                    ("A", adet, parcaA),
                };

                if (parcaA.Count > 1 && adet >= 2)
                {
                    var (parcaB, _, sorunB) = StokBol(bas, son, cap, rol, ac, yarim, p, ekA);
                    gruplar = new List<(string, int, List<(double, double)>)>
                    {
                        ("A", (int)Math.Ceiling(adet / 2.0), parcaA),
                        ("B", adet - (int)Math.Ceiling(adet / 2.0), parcaB),
                    };
                    sorun = sorun || sorunB;
                }

                foreach (var (grup, gAdet, parcalar) in gruplar)
                {
                    if (gAdet == 0) continue;

                    for (int k = 1; k <= parcalar.Count; k++)
                    {
                        var (x0, x1) = parcalar[k - 1];
                        var aciklama = new List<string>();

                        if (parcalar.Count > 1)
                        {
                            aciklama.Add($"{k}/{parcalar.Count} parca, stok {Py.G(StokBoyM)} m");
                            if (gruplar.Count > 1) aciklama.Add($"grup {grup} (ekler sasirtmali)");
                        }
                        if (k == 1 && kancaBas.Length > 0) aciklama.Add("bas ucta 90 derece kanca");
                        if (k == parcalar.Count && kancaSon.Length > 0) aciklama.Add("son ucta 90 derece kanca");
                        if (sorun) aciklama.Add("DIKKAT ek yeri izinli bolgeye yerlestirilemedi");

                        outp.Add(new Cubuk
                        {
                            Rol = rol, Adet = gAdet, Cap = cap,
                            XBas = Py.Round(x0, 3), XSon = Py.Round(x1, 3),
                            Boy = Py.Round(x1 - x0, 3),
                            Parca = k, ParcaSayisi = parcalar.Count, Grup = grup,
                            KancaBas = k == 1 ? kancaBas : "",
                            KancaSon = k == parcalar.Count ? kancaSon : "",
                            KancaBasMm = k == 1 ? kuyrukBas : 0.0,
                            KancaSonMm = k == parcalar.Count ? kuyrukSon : 0.0,
                            Sira = 1, AciklikAd = ad,
                            Aciklama = aciklama.Count > 0 ? string.Join("; ", aciklama) : "tek parca",
                        });
                    }
                }

                i = j + 1;
            }
        }

        // --- mesnet ilaveleri: her dugumde TEK cubuk grubu ---
        for (int d = 0; d <= n; d++)
        {
            (int Adet, int Cap)? sel;
            double bas, son;

            if (d == 0)
            {
                sel = Ilave(ac[0].Row, ac[0].Ters, "I");
                if (sel == null) continue;
                bas = ac[0].X0;
                son = ac[0].X0 + yarim[0] + oran * ac[0].Ln;
            }
            else if (d == n)
            {
                sel = Ilave(ac[^1].Row, ac[^1].Ters, "J");
                if (sel == null) continue;
                bas = ac[^1].X1 - yarim[^1] - oran * ac[^1].Ln;
                son = ac[^1].X1;
            }
            else
            {
                var sol = ac[d - 1];
                var sag = ac[d];
                var s1 = Ilave(sol.Row, sol.Ters, "J");
                var s2 = Ilave(sag.Row, sag.Ters, "I");

                sel = s1 ?? s2;
                if (sel == null) continue;

                // Ortak ilave: iki kiris ayni degeri almis olmali. Farkliysa buyugu.
                if (s1 != null && s2 != null && s1.Value != s2.Value)
                    sel = Buyuk(s1.Value, s2.Value);

                double xMesnet = sol.X1;
                bas = xMesnet - yarim[d - 1] - oran * sol.Ln;
                son = xMesnet + yarim[d] + oran * sag.Ln;
            }

            var (adet, cap) = sel.Value;

            // dis mesnetlerde ilave de kenetlenir - kanca gerekebilir
            string kb = "", ks = "";
            double kbMm = 0.0, ksMm = 0.0;

            if (d == 0)
            {
                var (tip, duz, kuyruk) = Uc(cap, true, bas: true);
                bas = ac[0].X0 - duz / 1000.0;
                kb = tip != "duz" ? tip : "";
                kbMm = kuyruk;
            }
            else if (d == n)
            {
                var (tip, duz, kuyruk) = Uc(cap, true, bas: false);
                son = ac[^1].X1 + duz / 1000.0;
                ks = tip != "duz" ? tip : "";
                ksMm = kuyruk;
            }

            // KONSOL (2026-11-09): konsolda moment serbest uca dogru parabolik azalir; ln/4'te kesilen
            // ilave orada mesnet momentinin ~%56'sini montaja birakir, montaj %45 olabiliyor. Konsol
            // tarafindaki ilave SERBEST UCA kadar uzatilir ve ust donati gibi asagi kivrilir.
            bool konsolaUzar = false;
            if (serbestSon && d == n - 1 && d < n)
            {
                var (tip, duz, kuyruk) = Uc(cap, true, bas: false);
                son = ac[^1].X1 + duz / 1000.0; ks = tip; ksMm = kuyruk; konsolaUzar = true;
            }
            if (serbestBas && d == 1 && d > 0)
            {
                var (tip, duz, kuyruk) = Uc(cap, true, bas: true);
                bas = ac[0].X0 - duz / 1000.0; kb = tip; kbMm = kuyruk; konsolaUzar = true;
            }

            outp.Add(new Cubuk
            {
                Rol = "ilave", Adet = adet, Cap = cap,
                XBas = Py.Round(bas, 3), XSon = Py.Round(son, 3),
                Boy = Py.Round(son - bas, 3), Sira = 1,
                Parca = 1, ParcaSayisi = 1, Grup = "A",
                KancaBas = kb, KancaSon = ks,
                KancaBasMm = kbMm, KancaSonMm = ksMm,
                AciklikAd = $"mesnet {d + 1}",
                Aciklama = konsolaUzar ? "konsol tarafinda serbest uca kadar, asagi kanca"
                                       : $"mesnet yuzunden her iki yana ln/{Py.G(1.0 / oran)}",
            });
        }

        // --- govde donatisi: aciklik basina ---
        for (int k = 0; k < ac.Count; k++)
        {
            var r = ac[k].Row;
            if (double.IsNaN(r.GovdeAdet) || (int)r.GovdeAdet == 0) continue;

            outp.Add(new Cubuk
            {
                Rol = "govde", Adet = (int)r.GovdeAdet, Cap = (int)r.GovdeCap,
                XBas = Py.Round(ac[k].X0 + yarim[k], 3),
                XSon = Py.Round(ac[k].X1 - yarim[k], 3),
                Boy = Py.Round(ac[k].Ln, 3), Sira = 1,
                Parca = 1, ParcaSayisi = 1, Grup = "A",
                KancaBas = "", KancaSon = "",
                AciklikAd = r.Beam, Aciklama = "iki yuze esit paylastirilir",
            });
        }

        return outp;
    }

    /// <summary>
    /// Aciklik basina etriye bolgeleri: sarilma-i / orta / sarilma-j.
    ///
    /// Bolgeler MESNET YUZUNDEN olculur (aks-aks degil): kolonun icinde etriye
    /// dagilimi kirise ait degildir. Sarilma boyu 2h'tir (TBDY 7.4.4) ve
    /// net acikligin YARISINI asamaz - cok kisa kirislerde orta bolge kalmaz,
    /// kiris bastan sona sarilma sayilir. Bu sinir, kesme tahkikindeki
    /// <see cref="Shear.ShearCore.ClassifyZone"/> ile ayni.
    ///
    /// v6'ya kadar aciklik basina TEK satir ("kiris boyunca") donuyordu;
    /// acilim paftasi bolgeleri ayri ayri yazamiyordu.
    /// </summary>
    public static List<EtriyeBolgesi> EtriyeBolgeleri(Dizi dizi, DesignParams p)
    {
        var outp = new List<EtriyeBolgesi>();

        foreach (var a in dizi.Aciklik)
        {
            // mesnet yuzleri: aks-aks bolgeden mesnetin yarim genisligi dusulur
            double yarim = Math.Max((a.La - a.Ln) / 2.0, 0.0);
            double yuz0 = a.X0 + yarim;
            double yuz1 = a.X1 - yarim;
            double ln = yuz1 - yuz0;

            // offset tablosu yoksa ln = La cikar ve yuzler akslara oturur
            if (ln <= 1e-9) { yuz0 = a.X0; yuz1 = a.X1; ln = a.X1 - a.X0; }
            if (ln <= 1e-9) continue;

            double h = a.Row.HMm;
            double sarilma = double.IsNaN(h) ? ln / 2.0 : p.SarilmaKatsayi * h / 1000.0;

            // KOLON GIBI kiris: sarilma boyu ve araliklar kolon kuralindan (EnineDuzen)
            var rw = a.Row;
            if (rw.KolonGibi && !double.IsNaN(rw.SarilmaBoyM)) sarilma = rw.SarilmaBoyM;
            double sSar = rw.KolonGibi && !double.IsNaN(rw.SSarilmaMm) ? rw.SSarilmaMm : p.SarilmaSMm;
            double sOrta = rw.KolonGibi && !double.IsNaN(rw.SOrtaMm) ? rw.SOrtaMm : p.SMm;
            sarilma = Math.Min(sarilma, ln / 2.0);

            int cap = (int)p.EtriyeCapMm;
            int ciroz = double.IsNaN(a.Row.CirozAdedi) ? 0 : (int)a.Row.CirozAdedi;

            void Ekle(string bolge, double x0, double x1, double sMm, double ilkMm)
            {
                if (x1 - x0 <= 1e-9) return;

                outp.Add(new EtriyeBolgesi
                {
                    AciklikAd = a.Row.Beam,
                    XBas = Py.Round(x0, 3),
                    XSon = Py.Round(x1, 3),
                    Cap = cap,
                    AralikMm = (int)sMm,
                    Ciroz = ciroz,
                    Bolge = bolge,
                    Adet = EtriyeAdedi(x1 - x0, sMm, ilkMm),
                    IlkMm = ilkMm,
                    Duzenli = rw.DikeyKolX.Count >= 2,
                    IcEtriyeEnMm = rw.IcEtriyeler.Select(e => e.X1 - e.X0).ToList(),
                    DikeyCiroz = rw.DikeyCirozX.Count,
                    YatayCiroz = rw.YatayCirozY.Count,
                });
            }

            Ekle("sarilma-i", yuz0, yuz0 + sarilma, sSar, p.Yonetmelik.IlkEtriyeMm);
            Ekle("orta", yuz0 + sarilma, yuz1 - sarilma, sOrta, sOrta);
            Ekle("sarilma-j", yuz1 - sarilma, yuz1, sSar, p.Yonetmelik.IlkEtriyeMm);
        }

        return outp;
    }

    /// <summary>
    /// Bir bolgeye sigan etriye adedi: ilk etriye <paramref name="ilkMm"/>
    /// sonra, kalani <paramref name="sMm"/> araliklarla.
    /// </summary>
    private static int EtriyeAdedi(double boyM, double sMm, double ilkMm)
    {
        double boyMm = boyM * 1000.0;
        if (boyMm <= 1e-9 || sMm <= 0.0) return 0;

        double ilk = ilkMm > 0.0 ? ilkMm : sMm;
        double kalan = boyMm - ilk;
        if (kalan <= 1e-9) return 1;

        return 1 + (int)Math.Ceiling(kalan / sMm - 1e-9);
    }
}
