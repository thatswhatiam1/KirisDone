using System.Reflection;
using KirisDone.Core;
using KirisDone.Core.Design;
using KirisDone.Core.Io;
using KirisDone.Core.Model;
using KirisDone.Ui;

// ======================================================================
//  AYAR ÇAPRAZ SINAMASI
//
//  Ayar sekmesindeki sekiz tikin BÜTÜN bileşimlerini (2^8 = 256) koşturur
//  ve her koşumda programın kırmızı çizgilerini tek tek sınar.
//
//  Aranan şey: bir tikin başka bir kuralın üstüne basması. Tek tek
//  bakıldığında her ayar doğru çalışıyor olabilir; birlikte açıldıklarında
//  biri diğerinin sağladığı koşulu bozabiliyor.
//
//  Model: araclar\ayar-sinav-modeli.xlsx - bilerek zorlu kuruldu
//  (daralan sürekli kiriş, geniş kesit, dar ve ağır kiriş, değişken talep).
//
//  SESSİZ İHLAL en ağır bulgudur: kural bozulmuş ama kiriş bayraksız.
// ======================================================================

const BindingFlags OZEL = BindingFlags.NonPublic | BindingFlags.Instance;

// Girdi yolu argumanla verilebilir; "--" ile baslayanlar secenek.
// Depo koku, bu dosyanin derlendigi yerden: tests\<ad>\Program.cs -> ..\..\..
// (Yol sabit yazilmaz; depo kokunden bulunur.)
static string DepoKoku([System.Runtime.CompilerServices.CallerFilePath] string f = "")
    => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(f)!, "..", "..", ".."));

string girdiYolu = args.FirstOrDefault(x => !x.StartsWith("--"))
    ?? Path.Combine(DepoKoku(), "araclar", "ayar-sinav-modeli.xlsx");

if (!File.Exists(girdiYolu))
{
    Console.WriteLine($"Girdi bulunamadi: {girdiYolu}");
    return 2;
}

ApplicationConfiguration.Initialize();

var kaynak = new DosyaGirdisi { Yol = girdiYolu };
// Gelistiricinin kendi kayitli ayarlari teste sizmasin - sonuc
// makineden makineye degismeli degil.
AnaPencere.ProfilOtomatikYuklensin = false;

using var pencere = new AnaPencere(kaynak);
pencere.Show();

var tPencere = typeof(AnaPencere);
var tablolar = kaynak.Yukle(_ => { });

DesignParams Taze()
{
    object tuple = tPencere.GetMethod("AyarlariOku", OZEL)!.Invoke(pencere, null)!;
    return (DesignParams)tuple.GetType().GetField("Item1")!.GetValue(tuple)!;
}

// ---------------------------------------------------------------- tikler
var tikler = new (string Ad, Action<Ayarlar> Ac)[]
{
    ("adetListesi", a => a.MontajTabaniAcik = true),
    ("esitlikKapali", a => a.MontajAltEsit = false),
    ("tekSira", a => a.IkinciSiraYasak = true),
    ("ciftAdet", a => a.AdetCiftOlsun = true),
    ("altSurekli", a => a.AltDonatiSurekli = true),
    ("montajSurekli", a => a.MontajSurekli = true),
    ("cirozTablosu", a => a.CirozTablosuAcik = true),
    ("ilaveAzAdetKapali", a => a.IlaveAzAdetTercihi = false),
};

// Buyuk modellerde 256 kosum uzun surer; "--ikili" yalniz tekli ve IKILI
// bilesimleri kosturur (1 + 8 + 28 = 37). Etkilesimler ikililerde ciktigi
// icin uclu ve ustu nadiren yeni bir sey gosteriyor.
bool yalnizIkili = args.Contains("--ikili");

static int BitSayisi(int x)
{
    int n = 0;
    while (x != 0) { n += x & 1; x >>= 1; }
    return n;
}

// Bilesim basina BASARI: kac kiriste donati tamamlanamadi?
// "Kural ihlali yok" ile "isini yapabildi" ayni sey degil.
var basari = new List<(string Ad, int Toplam, int Donatisiz, int Ilavesiz)>();

int bilesim = 1 << tikler.Length;
var toplamIhlal = new Dictionary<string, int>();
var sessizIhlal = new Dictionary<string, int>();
var ilkOrnek = new Dictionary<string, string>();
int kosum = 0, sorunluKosum = 0;

for (int maske = 0; maske < bilesim; maske++)
{
    if (yalnizIkili && BitSayisi(maske) > 2) continue;

    var p = Taze();
    var acik = new List<string>();

    for (int i = 0; i < tikler.Length; i++)
        if ((maske & (1 << i)) != 0)
        {
            tikler[i].Ac(p.Ayarlar);
            acik.Add(tikler[i].Ad);
        }

    PipelineSonucu sonuc;
    try
    {
        sonuc = Pipeline.Calistir(tablolar, p, new SessizKarar());
    }
    catch (Exception ex)
    {
        Bul("KOSUM PATLADI", string.Join("+", acik), ex.Message, false);
        sorunluKosum++;
        continue;
    }

    kosum++;
    string etiketBilesim = string.Join("+", acik) is { Length: > 0 } s ? s : "(hicbiri)";

    int oncekiToplam = toplamIhlal.Values.Sum();
    Denetle(sonuc.Done, p, etiketBilesim);
    SozKontrolu(sonuc.Done, p, etiketBilesim);
    if (toplamIhlal.Values.Sum() > oncekiToplam) sorunluKosum++;

    int donatisiz = sonuc.Done.Count(r => double.IsNaN(r.MontajAdet)
                                       || double.IsNaN(r.AltAdet));
    int ilavesiz = sonuc.Done.Count(r => (r.NeedIMm2 > 0 && double.IsNaN(r.IlaveAdetI))
                                      || (r.NeedJMm2 > 0 && double.IsNaN(r.IlaveAdetJ)));

    basari.Add((etiketBilesim, sonuc.Done.Count, donatisiz, ilavesiz));
}

// ======================================================================
//  2. ASAMA - BOZUK / MANTIK DISI KULLANICI GIRDISI
//
//  Kullanici tabloya yanlis sayi yazabilir: ters bant, sifir adet, cakisan
//  bantlar, bosluk birakan bantlar, azalan ciroz tablosu... Program bunlarin
//  hicbirinde ne PATLAMALI ne de sessizce sacma bir done uretmeli.
//
//  Her bozuk girdi, tikleri de degistirerek uc ayri bilesimde denenir.
// ======================================================================

/// <summary>Modeldeki her genislige ayni adeti yazar.</summary>
static List<MontajAdetKurali> TumGenislikler(int adet)
    => new[] { 25.0, 30, 35, 40, 50, 70, 90 }
        .Select(bw => new MontajAdetKurali { BwCm = bw, Adet = adet })
        .ToList();

var bozuklar = new (string Ad, Action<Ayarlar> Kur)[]
{
    // Genislik artik ARALIK degil, projede bulunan TAM deger. "Ters bant",
    // "cakisan bant" ve "bosluk birakan bant" diye bir sey kalmadi; yerine
    // bu duzende hala mumkun olan bozukluklar sinaniyor.
    //
    // Modelin genislikleri: 25, 30, 35, 40, 50, 70, 90 cm.

    ("genislik NEGATIF", a =>
    {
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = new List<MontajAdetKurali>
            { new() { BwCm = -40, Adet = 6 } };
    }),

    ("genislik SIFIR", a =>
    {
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = new List<MontajAdetKurali>
            { new() { BwCm = 0, Adet = 6 } };
    }),

    ("genislik projede YOK (45 cm)", a =>
    {
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = new List<MontajAdetKurali>
            { new() { BwCm = 45, Adet = 6 } };
    }),

    ("adet NEGATIF", a =>
    {
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = TumGenislikler(-4);
    }),

    ("adet SIFIR", a =>
    {
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = TumGenislikler(0);
    }),

    ("adet ASIRI (40)", a =>
    {
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = TumGenislikler(40);
    }),

    ("adet 3 (kullanilmayan duzen)", a =>
    {
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = TumGenislikler(3);
    }),

    ("ayni satir IKI KEZ", a =>
    {
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = new List<MontajAdetKurali>
        {
            new() { BwCm = 40, Adet = 6 },
            new() { BwCm = 40, Adet = 6 },
        };
    }),

    ("ayni genislige CELISKILI cok adet", a =>
    {
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = new List<MontajAdetKurali>
        {
            new() { BwCm = 40, Adet = 4 },
            new() { BwCm = 40, Adet = 5 },
            new() { BwCm = 40, Adet = 6 },
            new() { BwCm = 40, Adet = 20 },
        };
    }),

    ("KISMI kapsama - yalniz 25 ve 40 cm yazili", a =>
    {
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = new List<MontajAdetKurali>
        {
            new() { BwCm = 25, Adet = 4 },
            new() { BwCm = 40, Adet = 6 },
        };
    }),

    ("ONDALIKLI genislik (40.02 cm)", a =>
    {
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = new List<MontajAdetKurali>
            { new() { BwCm = 40.02, Adet = 6 } };
    }),

    ("tablo ACIK ama BOS", a =>
    {
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = new List<MontajAdetKurali>();
    }),

    ("ciroz tablosu AZALIYOR", a =>
    {
        a.CirozTablosuAcik = true;
        a.CirozTablosu = new List<CirozBandi>
        {
            new() { BwCm = 70, Adet = 6 },
            new() { BwCm = 80, Adet = 3 },
            new() { BwCm = 90, Adet = 1 },
        };
    }),

    ("ciroz NEGATIF", a =>
    {
        a.CirozTablosuAcik = true;
        a.CirozTablosu = new List<CirozBandi>
            { new() { BwCm = 25, Adet = -3 } };
    }),

    ("ciroz ASIRI (25'ten itibaren 20)", a =>
    {
        a.CirozTablosuAcik = true;
        a.CirozTablosu = new List<CirozBandi>
            { new() { BwCm = 25, Adet = 20 } };
    }),

    ("ciroz tablosu ACIK ama BOS", a =>
    {
        a.CirozTablosuAcik = true;
        a.CirozTablosu = new List<CirozBandi>();
    }),

    ("adet farki SIFIR", a => a.AltUstAdetFarkiEnCok = 0),
    ("adet farki ASIRI (20)", a => a.AltUstAdetFarkiEnCok = 20),
    ("adet farki NEGATIF", a => a.AltUstAdetFarkiEnCok = -5),

    ("sarilma adimi ASIRI (200 mm)", a =>
    {
        a.SarilmaAraligiOtomatik = true;
        a.SarilmaAralikAdimiMm = 200;
    }),

    ("sarilma adimi SIFIR", a =>
    {
        a.SarilmaAraligiOtomatik = true;
        a.SarilmaAralikAdimiMm = 0;
    }),
};

var tikSetleri = new (string Ad, Action<Ayarlar> Kur)[]
{
    ("tik yok", _ => { }),
    ("esitlik kapali + cift adet",
        a => { a.MontajAltEsit = false; a.AdetCiftOlsun = true; }),
    ("ikisi surekli",
        a => { a.AltDonatiSurekli = true; a.MontajSurekli = true; }),
};

Console.WriteLine();
Console.WriteLine("======================================================================");
Console.WriteLine("2. ASAMA - BOZUK / MANTIK DISI GIRDI");
Console.WriteLine("======================================================================");

int bozukKosum = 0;

foreach (var (bAd, bKur) in bozuklar)
{
    foreach (var (tAd, tKur) in tikSetleri)
    {
        var p = Taze();
        tKur(p.Ayarlar);
        bKur(p.Ayarlar);

        string etiket = $"{bAd} | {tAd}";

        try
        {
            var sonuc = Pipeline.Calistir(tablolar, p, new SessizKarar());
            bozukKosum++;

            // Donatisiz kalan kiris olabilir (ornegin adet asiri), ama
            // PATLAMAMALI ve kural ihlali uretmemeli.
            Denetle(sonuc.Done, p, etiket);

            // Tik ne soz verdiyse onu tutuyor mu?
            SozKontrolu(sonuc.Done, p, etiket);
        }
        catch (Exception ex)
        {
            Bul("BOZUK GIRDI PATLATTI", etiket, ex.GetType().Name + ": " + ex.Message, false);
        }
    }
}

Console.WriteLine($"bozuk girdi kosumu: {bozukKosum} / {bozuklar.Length * tikSetleri.Length}");

// ---------------------------------------------------------------- rapor
Console.WriteLine();
Console.WriteLine("======================================================================");
Console.WriteLine($"AYAR CAPRAZ SINAMASI - {kosum} bilesim kosturuldu");
Console.WriteLine($"girdi: {Path.GetFileName(girdiYolu)}");
Console.WriteLine("======================================================================");

if (toplamIhlal.Count == 0)
{
    Console.WriteLine();
    Console.WriteLine("   Hicbir bilesimde kural ihlali bulunamadi.");
    pencere.Close();
    return 0;
}

Console.WriteLine();
Console.WriteLine($"{"kural",-46}{"ihlal",8}{"sessiz",9}");
Console.WriteLine(new string('-', 70));

foreach (var kv in toplamIhlal.OrderByDescending(x => x.Value))
{
    sessizIhlal.TryGetValue(kv.Key, out int sessiz);
    Console.WriteLine($"{kv.Key,-46}{kv.Value,8}{sessiz,9}");
}

Console.WriteLine();
Console.WriteLine("ILK ORNEKLER");
foreach (var kv in ilkOrnek.OrderBy(x => x.Key))
    Console.WriteLine($"  {kv.Key}\n      {kv.Value}");

// ---------------------------------------------------------------- basari
Console.WriteLine();
Console.WriteLine("======================================================================");
Console.WriteLine("BASARI - her bilesim donatiyi TAMAMLAYABILDI mi?");
Console.WriteLine("======================================================================");

var eksikli = basari.Where(x => x.Donatisiz > 0 || x.Ilavesiz > 0)
                    .OrderByDescending(x => x.Donatisiz + x.Ilavesiz)
                    .ToList();

Console.WriteLine();
Console.WriteLine($"  tam basarili bilesim : {basari.Count - eksikli.Count} / {basari.Count}");
Console.WriteLine($"  eksik kalan bilesim  : {eksikli.Count}");

if (eksikli.Count > 0)
{
    Console.WriteLine();
    Console.WriteLine($"{"bilesim",-56}{"donatisiz",11}{"ilavesiz",10}");
    Console.WriteLine(new string('-', 78));

    foreach (var x in eksikli.Take(20))
        Console.WriteLine($"{Kirp2(x.Ad),-56}{x.Donatisiz,11}{x.Ilavesiz,10}");

    if (eksikli.Count > 20)
        Console.WriteLine($"   ... ve {eksikli.Count - 20} bilesim daha");

    // En cok gecen tik disarida birakilinca geriye ne kaliyor?
    // "Su tik yuzunden" demek ancak bu kalinti bosalirsa dogru olur.
    var baskin = tikler.OrderByDescending(t => eksikli.Count(x => x.Ad.Contains(t.Ad)))
                       .First().Ad;
    var kalinti = eksikli.Where(x => !x.Ad.Contains(baskin)).ToList();

    Console.WriteLine();
    Console.WriteLine($"'{baskin}' ICERMEYEN eksikli bilesim: {kalinti.Count}");
    foreach (var x in kalinti.Take(12))
        Console.WriteLine($"   {Kirp2(x.Ad),-56}{x.Donatisiz,6}{x.Ilavesiz,6}");

    // Hangi TIK eksige sebep oluyor? Bilesimlerde gecme sikligi.
    Console.WriteLine();
    Console.WriteLine("eksik kalan bilesimlerde tiklerin gecme sikligi:");
    foreach (var t in tikler)
    {
        int gecen = eksikli.Count(x => x.Ad.Contains(t.Ad));
        Console.WriteLine($"   {t.Ad,-22}{gecen,5} / {eksikli.Count}");
    }
}

Console.WriteLine();
Console.WriteLine($"sorunlu bilesim: {sorunluKosum} / {kosum}");
Console.WriteLine("SESSIZ = kural bozulmus ama kiris bayraksiz - en agir bulgu budur.");

pencere.Close();
return toplamIhlal.Count > 0 ? 1 : 0;

// ======================================================================
//  denetim
// ======================================================================

static string Kirp(string x) => x.Length <= 110 ? x : x[..110] + "...";
static string Kirp2(string x) => x.Length <= 54 ? x : x[..54] + "..";

void Bul(string kural, string ayar, string ayrinti, bool bayrakli)
{
    toplamIhlal[kural] = toplamIhlal.GetValueOrDefault(kural) + 1;
    if (!bayrakli) sessizIhlal[kural] = sessizIhlal.GetValueOrDefault(kural) + 1;
    ilkOrnek.TryAdd(kural, $"[{ayar}] {ayrinti}");
}

/// <summary>
/// TIK NE SOZ VERDIYSE ONU TUTUYOR MU?
///
/// Denetle() kural IHLALINE bakiyor; bu ise sozun TUTULUP tutulmadigina.
/// Ikisi ayni sey degil: program hicbir kurali cignemeden kullanicinin
/// istedigini yapmamis da olabilir.
/// </summary>
void SozKontrolu(List<DoneRow> done, DesignParams p, string ayar)
{
    var a = p.Ayarlar;

    // Bir kiris hic donatilanmadiysa soz tutulamaz; o ayri bayrakli.
    var cozulen = done.Where(r => !double.IsNaN(r.MontajAdet)
                               && !double.IsNaN(r.AltAdet)).ToList();
    if (cozulen.Count == 0) return;

    if (a.MontajAltEsit)
    {
        int bozuk = cozulen.Count(r => r.MontajAdet != r.AltAdet
                                    && !r.Flags.Contains("ESITLIK SAGLANAMADI"));
        if (bozuk > 0)
            Bul("SOZ TUTULMADI: esitlik", ayar, $"{bozuk} kiriste adetler esit degil", false);
    }

    if (a.AdetCiftOlsun && !a.MontajTabaniAcik)
    {
        int bozuk = cozulen.Count(r => (int)r.MontajAdet % 2 == 1
                                    || (int)r.AltAdet % 2 == 1);
        if (bozuk > 0)
            Bul("SOZ TUTULMADI: cift adet", ayar, $"{bozuk} kiriste tek adet", false);
    }

    if (a.IkinciSiraYasak)
    {
        int bozuk = cozulen.Count(r => r.Flags.Contains("IKI SIRA"));
        if (bozuk > 0)
            Bul("SOZ TUTULMADI: ikinci sira yasak", ayar,
                $"{bozuk} kiriste iki sira var", false);
    }

    if (a.MontajTabaniAcik)
    {
        int bozuk = cozulen.Count(r => a.TabloKapsiyor(r.BwMm)
                                    && !r.Flags.Contains("ADET TABLOSU KULLANILAMADI")
                                    && !a.IzinliAdetler(r.BwMm).Contains((int)r.MontajAdet));
        if (bozuk > 0)
            Bul("SOZ TUTULMADI: adet listesi", ayar,
                $"{bozuk} kiriste adet listede yok", false);
    }
}

void Denetle(List<DoneRow> done, DesignParams p, string ayar)
{
    var kural = p.YerlesimKurali();
    var a = p.Ayarlar;
    int enCokFark = Math.Max(a.AltUstAdetFarkiEnCok, 0);

    foreach (var r in done)
    {
        // --- 0a) DONATISIZ kalan kiris SEBEBINI soylemeli ---
        // "Ya su ya bu" diyen mesaj kullaniciyi yalniz birakiyor: hangi
        // kutuyu duzeltecegini bilemiyor. Sebep somut olmali: hangi cap
        // gerekiyordu, hangi liste yetmedi, ya da ilave mi yerlesmedi.
        if (double.IsNaN(r.MontajAdet) || double.IsNaN(r.AltAdet))
        {
            bool somut = r.Flags.Contains("en az Ø")
                      || r.Flags.Contains("sigmiyor")
                      || r.Flags.Contains("yerlesmiyor")
                      || r.Flags.Contains("izin verme");

            if (!somut)
                Bul("donatisiz kiris, sebep somut degil", ayar,
                    $"{r.Story}/{r.Beam} {r.Section}: {Kirp(r.Flags)}", false);

            continue;
        }

        string kim = $"{r.Story}/{r.Beam} {r.Section} bw={Py.F(r.BwMm, 0)}";
        bool bayrak = r.Flags.Length > 0;

        // --- 0) ESITLIK tiki acikken adetler GERCEKTEN esit mi ---
        // Bu kural sinamada YOKTU; kullanici 2026-09-11'de bozuldugunu
        // bildirdi. Secim adimi esitligi sagliyor, sonraki gecisler
        // bozabiliyor - o yuzden SAGLANAN donati uzerinden bakilir.
        if (a.MontajAltEsit && Math.Abs(r.AltAdet - r.MontajAdet) > 1e-9)
            Bul("esitlik tiki acik ama adetler esit degil", ayar,
                $"{kim}: montaj {(int)r.MontajAdet}, alt {(int)r.AltAdet}",
                r.Flags.Contains("ESITLIK"));

        // --- 0b) ILAVESIZ kalan mesnet BAYRAKLI olmali ---
        // Talebi olup ilavesi konulamamis mesnet, kirisin donatisini eksik
        // birakir. Sessiz gecilemez.
        foreach (var (uc, need, adet) in new[]
                 { ("I", r.NeedIMm2, r.IlaveAdetI), ("J", r.NeedJMm2, r.IlaveAdetJ) })
        {
            if (need <= 0 || !double.IsNaN(adet)) continue;

            // TALI KIRIS'te mesnet ilavesi BILEREK kaldiriliyor ve bu
            // satirda yaziyor. Bayrak metni kucuk harfli oldugu icin
            // asagidaki iki arama onu yakalamiyordu; gercek bir modelde
            // (LOJISTIK-CIKTI, 795 tali kiris) sinama on binlerce sahte
            // bulgu uretti.
            bool bayrakli = r.Flags.Contains("MESNET ILAVESI")
                         || r.Flags.Contains("SIGMIYOR")
                         || r.Flags.Contains("mesnet ilavesi KALDIRILDI");
            if (!bayrakli)
                Bul("ilavesiz mesnet, bayrak yok", ayar,
                    $"{kim}: {uc} ucu, gereken {Py.F(need / 100, 2)} cm2", false);
        }

        // --- 1) adet farki, IKI YONLU ---
        if (Math.Abs(r.AltAdet - r.MontajAdet) > enCokFark + 1e-9)
            Bul("adet farki (|alt-montaj| <= N)", ayar,
                $"{kim}: montaj {(int)r.MontajAdet}, alt {(int)r.AltAdet}",
                r.Flags.Contains("ADET FARKI"));

        // --- 2) cubuklar kesite siginiyor mu ---
        int? mSira = Bars.RowsFor((int)r.MontajAdet, r.MontajCap,
                                  r.BwMm, p.PaspayiMm, p.EtriyeCapMm, 2, kural);
        int? aSira = Bars.RowsFor((int)r.AltAdet, r.AltCap,
                                  r.BwMm, p.PaspayiMm, p.EtriyeCapMm, 2, kural);

        if (mSira == null)
            Bul("montaj kesite sigmiyor", ayar,
                $"{kim}: {(int)r.MontajAdet}O{(int)r.MontajCap}",
                r.Flags.Contains("SIGMIYOR") || r.Flags.Contains("KISITLI"));
        if (aSira == null)
            Bul("alt donati kesite sigmiyor", ayar,
                $"{kim}: {(int)r.AltAdet}O{(int)r.AltCap}",
                r.Flags.Contains("SIGMIYOR") || r.Flags.Contains("KISITLI"));

        // --- 3) ikinci sira yasagi ---
        if (a.IkinciSiraYasak)
        {
            if (mSira is >= 2 || aSira is >= 2)
                Bul("ikinci sira yasak ama iki sira var", ayar,
                    $"{kim}: montaj sira {mSira}, alt sira {aSira}",
                    r.Flags.Contains("IKI SIRA"));

            if (r.MesnetUstSira >= 2)
                Bul("ikinci sira yasak ama mesnet ustu iki sira", ayar,
                    $"{kim}: mesnet ust sira {r.MesnetUstSira}",
                    r.Flags.Contains("IKI SIRA"));
        }

        // --- 4) cift sayi kurali ---
        //
        // IZIN VERILEN ADET LISTESI bu tikin USTUNDEDIR (kullanici kurali,
        // 2026-09-11): kullanici 5 yazdiysa adet 5 kalir. O yuzden montaj ve
        // alt icin tablo kapsayan genislikte tek sayi IHLAL DEGILDIR.
        // Mesnet ilavesini tablo yonetmiyor, orada kural aynen gecerli.
        if (a.AdetCiftOlsun)
        {
            var izinliAdet = a.IzinliAdetler(r.BwMm);

            foreach (var (ad, deger, tabloyaTabi) in new[]
                     {
                         ("montaj", r.MontajAdet, true), ("alt", r.AltAdet, true),
                         ("ilave I", r.IlaveAdetI, false), ("ilave J", r.IlaveAdetJ, false),
                     })
            {
                if (double.IsNaN(deger) || deger <= 0) continue;
                if ((int)deger % 2 == 0) continue;

                if (tabloyaTabi && izinliAdet.Contains((int)deger)) continue;

                Bul("cift sayi kurali bozuldu", ayar,
                    $"{kim}: {ad} {(int)deger} adet", false);
            }
        }

        // --- 5) adet tabani: max(4, 2+ciroz) ---
        double ciroz = double.IsNaN(r.CirozAdedi) ? 0 : r.CirozAdedi;
        int taban = Math.Max(Bars.MinMontajAltAdet, (int)(2 + ciroz));

        // Izin verilen adet tablosu acikken CIFT SAYI tercihi tabani
        // yukseltmez - liste kesindir ve cift sayiyi EZER.
        if (a.AdetCiftOlsun && !a.TabloKapsiyor(r.BwMm) && taban % 2 == 1) taban++;

        // --- 5b) IZIN VERILEN ADET TABLOSU ---
        // Tablo bu genisligi kapsiyorsa adet listenin DISINDA olamaz.
        // Listedeki hicbir adet tutmadiysa kiris zaten donatisiz kalir ve
        // ayri bayrak alir; o satirlar bu kontrole girmez.
        // Tablodaki adetlerin HICBIRI gecerli degilse (kullanici eksi ya da
        // 3 yazmis olabilir) program tabloyu kullanamaz, bunu yazar ve
        // serbest secime doner. Bu bir ihlal degil, bildirilmis bir geri
        // cekilme.
        if (a.TabloKapsiyor(r.BwMm) && !r.Flags.Contains("ADET TABLOSU KULLANILAMADI"))
        {
            var izinli = a.IzinliAdetler(r.BwMm);

            foreach (var (ad, deger) in new[]
                     { ("montaj", r.MontajAdet), ("alt", r.AltAdet) })
            {
                if (izinli.Contains((int)deger)) continue;

                Bul("adet izin verilen listede yok", ayar,
                    $"{kim}: {ad} {(int)deger}; izinli {string.Join(",", izinli)}",
                    r.Flags.Contains("IZIN VERILEN") || r.Flags.Contains("ADET TABLOSU")
                    || r.Flags.Contains("YETMIYOR"));
            }
        }

        // Adet tabani ve cift sayi kurallari icin programda ozel bir bayrak
        // YOK - bozulursa sessiz kalir. O yuzden bayrakli=false veriliyor.
        if (r.MontajAdet + 1e-9 < taban)
            Bul("montaj adedi tabanin altinda", ayar,
                $"{kim}: montaj {(int)r.MontajAdet} < taban {taban}", false);
        if (r.AltAdet + 1e-9 < taban)
            Bul("alt adedi tabanin altinda", ayar,
                $"{kim}: alt {(int)r.AltAdet} < taban {taban}", false);

        // --- 6) cap ust siniri bw / bolen --- KALDIRILDI
        // Kural 2026-09-12'de yazilimdan tamamen cikarildi.

        // --- 7) ilave capi montaj capini gecmesin ---
        if (p.IlaveCapiMontajiGecmesin)
            foreach (var (ad, cap) in new[] { ("I", r.IlaveCapI), ("J", r.IlaveCapJ) })
            {
                if (double.IsNaN(cap) || cap <= 0) continue;
                if (cap > r.MontajCap + 1e-9)
                    Bul("ilave capi montaj capini gecti", ayar,
                        $"{kim}: ilave {ad} O{(int)cap} > montaj O{(int)r.MontajCap}",
                        r.Flags.Contains("CAPI MONTAJDAN"));
            }

        // --- 8) saglanan alan talebi karsiliyor mu ---
        double montajAlan = r.MontajAdet * Bars.BarArea(r.MontajCap);
        double altAlan = r.AltAdet * Bars.BarArea(r.AltCap);

        // "Gerekli alan" sutunu Excel'e IKI ONDALIKLA yaziliyor; 6.1575 cm2
        // orada 6.16 goruluyor. Yarim yuvarlama birimi (0.005 cm2) tolerans
        // birakilmazsa bu yuvarlama ihlal sayilir - olculdu, gercek modelde
        // en kotu sapma %0.04 ve tamami bu yuvarlamadan.
        const double YuvarlamaCm2 = 0.005;

        static bool Eksik(double saglananMm2, double gerekCm2)
            => !double.IsNaN(gerekCm2) && gerekCm2 > 0
               && saglananMm2 / 100.0 < gerekCm2 - YuvarlamaCm2;

        if (Eksik(montajAlan, r.MontajGerekCm2))
            Bul("montaj alani talebin altinda", ayar,
                $"{kim}: {Py.F(montajAlan / 100, 3)} < {Py.F(r.MontajGerekCm2, 3)} cm2", bayrak);

        if (Eksik(altAlan, r.AltGerekCm2))
            Bul("alt alani talebin altinda", ayar,
                $"{kim}: {Py.F(altAlan / 100, 3)} < {Py.F(r.AltGerekCm2, 3)} cm2", bayrak);

        // --- 9) genislige bagli zorunlu ciroz ---
        double cirozTaban = a.CirozTablodan(r.BwMm);
        if (double.IsNaN(cirozTaban)) cirozTaban = Bars.MinCirozByWidth(r.BwMm);
        if (!double.IsNaN(r.CirozAdedi) && r.CirozAdedi + 1e-9 < cirozTaban)
            Bul("ciroz adedi tabanin altinda", ayar,
                $"{kim}: ciroz {(int)r.CirozAdedi} < taban {Py.F(cirozTaban, 0)}", false);
    }

    // --- 10) sarilma araligi yonetmelik ust sinirini asmasin ---
    if (a.SarilmaAraligiOtomatik)
    {
        foreach (var r in done)
        {
            if (double.IsNaN(r.HMm) || r.HMm <= 0) continue;
            double dbMin = new[] { r.MontajCap, r.AltCap }
                .Where(x => !double.IsNaN(x) && x > 0).DefaultIfEmpty(0).Min();
            double d = r.HMm - p.PaspayiMm - p.EtriyeCapMm - dbMin / 2.0;
            double sinir = p.Yonetmelik.SarilmaAralikSiniri(d, dbMin, r.HMm);

            if (!double.IsInfinity(sinir) && p.SarilmaSMm > sinir + 1e-9)
                Bul("sarilma araligi yonetmelik sinirini asti", ayar,
                    $"{r.Story}/{r.Beam}: s={Py.F(p.SarilmaSMm, 0)} > {Py.F(sinir, 0)} mm",
                    r.Flags.Length > 0);
        }
    }

    // --- 11) sureklilik tiki gercekten tuttu mu ---
    if (a.AltDonatiSurekli || a.MontajSurekli)
    {
        foreach (var dizi in BarLayout.KirisDizileri(done))
        {
            var ac = dizi.Aciklik;
            if (ac.Count < 2) continue;

            foreach (var (ad, acik, adetSec, capSec) in new (string, bool,
                     Func<DoneRow, double>, Func<DoneRow, double>)[]
                     {
                         ("alt", a.AltDonatiSurekli, x => x.AltAdet, x => x.AltCap),
                         ("montaj", a.MontajSurekli, x => x.MontajAdet, x => x.MontajCap),
                     })
            {
                if (!acik) continue;

                var takim = ac.Select(x => ((int)adetSec(x.Row), (int)capSec(x.Row)))
                              .Distinct().ToList();
                if (takim.Count <= 1) continue;

                // Farklilik, KESIT farkindan geliyorsa mesru - ama o zaman
                // "KISITLI" bayragi bulunmali.
                // Esitlemenin tutmamasi MESRU olabilir; ama sebebi yazili
                // olmali. Uc mesru sebep: kesit dar kaldi, aciklik tabani
                // elvermedi, ya da adet farki kurali esitlemeyi bozdu.
                bool kisitliVar = ac.Any(x => x.Row.Flags.Contains("DIZIDEN KISITLI")
                                           || x.Row.Flags.Contains("DIZIDEN UYGULANAMADI")
                                           || x.Row.Flags.Contains("DIZI ESITLEMESI BOZULDU"));
                bool kesitDegisiyor = ac.Select(x => x.Row.BwMm).Distinct().Count() > 1;

                if (!kisitliVar && !kesitDegisiyor)
                    Bul($"sureklilik tutmadi ({ad})", ayar,
                        $"{ac[0].Row.Story}/{ac[0].Row.Beam} dizisi: " +
                        string.Join(", ", takim.Select(x => $"{x.Item1}O{x.Item2}")),
                        kisitliVar);
            }
        }
    }
}

// Altin kosumdaki kabullerin aynisi: her sey KABUL.
internal sealed class SessizKarar : IKararlar
{
    public void Log(string mesaj) { }

    public bool MontajOnerileriniKabulEt(IReadOnlyList<(int Cap, int Adet, string Neden)> oneriler,
                                         IReadOnlyList<int> mevcutCaplar) => true;

    public bool InceCaplariKabulEt(double mevcutKg, double altKg, double kazanc,
                                   IReadOnlyDictionary<string, List<int>> adaylar,
                                   int etkilenenKiris, int uyariMevcut, int uyariAlt) => true;

    public string? KombinasyonSec(IReadOnlyList<string> adlar, string girilen, string amac)
        => girilen;
}
