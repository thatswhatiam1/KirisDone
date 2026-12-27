using System.Reflection;
using System.Text;
using KirisDone.Core;
using KirisDone.Core.Design;
using KirisDone.Core.Io;
using KirisDone.Core.Model;
using KirisDone.Ui;

// ======================================================================
//  TİK SENARYOSU
//
//  Elle kurulmuş, üç açıklıklı tek bir sürekli kiriş üzerinde her tikin
//  AMACINA ulaşıp ulaşmadığını gösterir.
//
//  AyarSinamasi 256 bileşimi tarıyor ama sonucu sayı olarak veriyor.
//  Burası okunabilir olsun diye kuruldu: her varyasyonda üç açıklığın
//  donatısı yazılıyor ve tikin sözünü tutup tutmadığı ayrı satırda
//  söyleniyor. Sayılar elle de doğrulanabilsin diye model küçük.
//
//  Model: araclar\tik-senaryo.xlsx  (TIK-SENARYO-URET.py üretir)
//    kesit 40/60, üç açıklık, talepler bilerek farklı.
// ======================================================================

const BindingFlags OZEL = BindingFlags.NonPublic | BindingFlags.Instance;

// Depo koku, bu dosyanin derlendigi yerden: tests\<ad>\Program.cs -> ..\..\..
// (Yol sabit yazilmaz; depo kokunden bulunur.)
static string DepoKoku([System.Runtime.CompilerServices.CallerFilePath] string f = "")
    => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(f)!, "..", "..", ".."));

string girdi = args.FirstOrDefault()
    ?? Path.Combine(DepoKoku(), "araclar", "tik-senaryo.xlsx");

if (!File.Exists(girdi))
{
    Console.WriteLine($"Girdi bulunamadi: {girdi}");
    Console.WriteLine("Once: python araclar\\TIK-SENARYO-URET.py");
    return 2;
}

Console.OutputEncoding = Encoding.UTF8;
ApplicationConfiguration.Initialize();

var kaynak = new DosyaGirdisi { Yol = girdi };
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

// Sureklilik DIZI BAZLI calisir: her surekli kiris kendi icinde
// esitlenir, ayri diziler birbirine bakmaz. Modelde sekiz ayri hat var,
// o yuzden hukum de dizi dizi verilmeli.
static (int Esit, int Esitsiz, int Bildirilmis, string Ornek) DiziDurumu(
    List<DoneRow> d, bool alt)
{
    int esit = 0, esitsiz = 0, bildirilmis = 0;
    string ornek = "";

    foreach (var dizi in BarLayout.KirisDizileri(d))
    {
        var ac = dizi.Aciklik;
        if (ac.Count < 2) continue;

        var takim = ac.Select(a => alt
                ? ((int)a.Row.AltAdet, (int)a.Row.AltCap)
                : ((int)a.Row.MontajAdet, (int)a.Row.MontajCap))
            .Distinct().ToList();

        if (takim.Count == 1) { esit++; continue; }

        esitsiz++;
        if (ac.Any(a => a.Row.Flags.Contains("DIZIDEN UYGULANAMADI")
                     || a.Row.Flags.Contains("DIZIDEN KISITLI")))
            bildirilmis++;
        else if (ornek.Length == 0)
            ornek = $"{ac[0].Row.Beam}..{ac[^1].Row.Beam}: "
                  + string.Join(", ", takim.Select(x => $"{x.Item1}Ø{x.Item2}"));
    }

    return (esit, esitsiz, bildirilmis, ornek);
}

// Sureklilik bir acikliga uygulanamayabilir - kesit dar kalmis ya da
// adet tabani elvermemistir. Bu bir BASARISIZLIK degil, bildirilmis bir
// kisitlamadir; kiris o zaman sebebini tasiyan bayragi alir.
static bool KisitBildirilmis(List<DoneRow> d)
    => d.Any(r => r.Flags.Contains("DIZIDEN UYGULANAMADI")
               || r.Flags.Contains("DIZIDEN KISITLI"));

// ---------------------------------------------------------------- varyasyonlar
// Her varyasyon: ad, ayar, ve SOZUN ne oldugu (satirlara bakan bir kural).
var varyasyonlar = new (string Ad, Action<Ayarlar> Kur,
                        Func<List<DoneRow>, Ayarlar, (bool Tuttu, string Not)> Soz)[]
{
    ("1) VARSAYILAN - hicbir tik yok",
        _ => { },
        (d, _) => (true, "olcum tabani")),

    ("2) Montaj adedi = alt adedi  (varsayilan ACIK)",
        a => a.MontajAltEsit = true,
        (d, _) =>
        {
            var bozuk = d.Where(r => r.MontajAdet != r.AltAdet).ToList();
            return (bozuk.Count == 0,
                bozuk.Count == 0
                    ? "uc aciklikta da montaj adedi = alt adedi"
                    : $"{bozuk.Count} aciklikta esit degil");
        }),

    ("3) Esitlik KAPALI - her yuz kendi talebine insin",
        a => a.MontajAltEsit = false,
        (d, _) =>
        {
            var ayrilan = d.Where(r => r.MontajAdet != r.AltAdet).ToList();
            return (true, ayrilan.Count > 0
                ? $"{ayrilan.Count} aciklikta adetler AYRILDI (beklenen)"
                : "bu modelde ayrilacak yer cikmadi (montaj zaten tabanda)");
        }),

    ("4) Adetler CIFT sayi olsun",
        a => a.AdetCiftOlsun = true,
        (d, _) =>
        {
            var tek = d.Where(r => (int)r.MontajAdet % 2 == 1
                                || (int)r.AltAdet % 2 == 1).ToList();
            return (tek.Count == 0,
                tek.Count == 0 ? "butun adetler cift"
                               : $"{tek.Count} aciklikta tek adet kaldi");
        }),

    ("5) Surekli kiriste MONTAJ devam etsin",
        a => a.MontajSurekli = true,
        (d, _) =>
        {
            var (esit, esitsiz, bildirilmis, ornek) = DiziDurumu(d, alt: false);
            bool tuttu = esitsiz == bildirilmis;

            return (tuttu,
                $"{esit} dizide montaj dizi boyunca AYNI; "
                + $"{esitsiz} dizide degil, bunlarin {bildirilmis} tanesi SEBEBIYLE bildirildi"
                + (tuttu ? "" : $"  |  bildirilmeyen: {ornek}"));
        }),

    ("6) Surekli kiriste ALT donati devam etsin",
        a => a.AltDonatiSurekli = true,
        (d, _) =>
        {
            var (esit, esitsiz, bildirilmis, ornek) = DiziDurumu(d, alt: true);
            bool tuttu = esitsiz == bildirilmis;

            return (tuttu,
                $"{esit} dizide alt donati dizi boyunca AYNI; "
                + $"{esitsiz} dizide degil, bunlarin {bildirilmis} tanesi SEBEBIYLE bildirildi"
                + (tuttu ? "" : $"  |  bildirilmeyen: {ornek}"));
        }),

    ("7) Izin verilen adet listesi (yalniz 4 ve 6)",
        a =>
        {
            a.MontajTabaniAcik = true;
            // Modelde 25 ve 40 cm var; her ikisine de 4 ve 6 yazılıyor.
            a.MontajAdetleri = new List<MontajAdetKurali>
            {
                new() { BwCm = 25, Adet = 4 },
                new() { BwCm = 25, Adet = 6 },
                new() { BwCm = 40, Adet = 4 },
                new() { BwCm = 40, Adet = 6 },
            };
        },
        (d, a) =>
        {
            // Tablonun hicbir satiri o kirisin (2+ciroz) tabanini
            // saglamiyorsa program tabloyu KULLANAMAZ, bunu yazar ve serbest
            // secime doner. Bildirilmis bir geri cekilmedir, ihlal degil.
            var disarida = d.Where(r =>
                !r.Flags.Contains("ADET TABLOSU KULLANILAMADI")
                && (!a.IzinliAdetler(r.BwMm).Contains((int)r.MontajAdet)
                 || !a.IzinliAdetler(r.BwMm).Contains((int)r.AltAdet))).ToList();

            int bildirilen = d.Count(r => r.Flags.Contains("ADET TABLOSU KULLANILAMADI"));

            return (disarida.Count == 0,
                disarida.Count == 0
                    ? $"adetler listede (4 ya da 6)"
                      + (bildirilen > 0
                          ? $"; {bildirilen} kiriste tablo KULLANILAMADI ve sebebi yazildi"
                          : "")
                    : $"{disarida.Count} aciklikta adet listede yok");
        }),

    ("8) Ikinci sira donatiya IZIN VERME",
        a => a.IkinciSiraYasak = true,
        (d, _) =>
        {
            var ikiSira = d.Where(r => r.Flags.Contains("IKI SIRA")).ToList();
            var cozulemeyen = d.Where(r => double.IsNaN(r.MontajAdet)).ToList();

            // Ilavesiz kalan mesnet de bir BEDELDIR; "hepsi cozuldu" demek
            // yaniltici olur.
            int ilavesiz = d.Sum(r =>
                (r.NeedIMm2 > 0 && double.IsNaN(r.IlaveAdetI) ? 1 : 0) +
                (r.NeedJMm2 > 0 && double.IsNaN(r.IlaveAdetJ) ? 1 : 0));

            string bedel = cozulemeyen.Count > 0 || ilavesiz > 0
                ? $"BEDELI: {cozulemeyen.Count} aciklik montaj/alt alamadi, "
                  + $"{ilavesiz} mesnet ilavesiz kaldi"
                : "bedelsiz";

            return (ikiSira.Count == 0,
                ikiSira.Count > 0
                    ? $"{ikiSira.Count} aciklikta hala iki sira"
                    : $"iki sira kalmadi - {bedel}");
        }),

    ("9) Montaj surekli + esitlik + adet listesi (4,6)",
        a =>
        {
            a.MontajSurekli = true;
            a.MontajAltEsit = true;
            a.MontajTabaniAcik = true;
            // Modelde 25 ve 40 cm var; her ikisine de 4 ve 6 yazılıyor.
            a.MontajAdetleri = new List<MontajAdetKurali>
            {
                new() { BwCm = 25, Adet = 4 },
                new() { BwCm = 25, Adet = 6 },
                new() { BwCm = 40, Adet = 4 },
                new() { BwCm = 40, Adet = 6 },
            };
        },
        (d, a) =>
        {
            // "Esit olsun" ADET kuralidir; caplar farkli kalabilir ve bu
            // kasitlidir - her yuz kendi talebine gore capini secer.
            bool esit = d.All(r => r.MontajAdet == r.AltAdet);
            var capFarki = d.Count(r => r.MontajCap != r.AltCap);
            bool listede = d.All(r => r.Flags.Contains("ADET TABLOSU KULLANILAMADI")
                                   || a.IzinliAdetler(r.BwMm).Contains((int)r.MontajAdet));

            var (dEsit, dEsitsiz, dBildirilmis, _) = DiziDurumu(d, alt: false);

            var eksik = new List<string>();
            if (!esit) eksik.Add("esitlik");
            if (dEsitsiz != dBildirilmis) eksik.Add("montaj surekliligi");
            if (!listede) eksik.Add("adet listesi");

            return (eksik.Count == 0,
                eksik.Count == 0
                    ? $"adetler esit, adet listede; {dEsit} dizide montaj ayni, "
                      + $"{dEsitsiz} dizide degil ({dBildirilmis} tanesi bildirilmis)"
                      + (capFarki > 0
                          ? $"  (not: {capFarki} aciklikta CAP farkli - kural adet uzerinedir)"
                          : "")
                    : "tutulmayan: " + string.Join(", ", eksik));
        }),
};

// ---------------------------------------------------------------- kosum
Console.WriteLine("ELLE KURULMUS TIK SENARYOSU");
Console.WriteLine($"model: {Path.GetFileName(girdi)}");
Console.WriteLine();

int basarisiz = 0;

foreach (var (ad, kur, soz) in varyasyonlar)
{
    var p = Taze();
    kur(p.Ayarlar);

    var sonuc = Pipeline.Calistir(tablolar, p, new SessizKarar());
    var satir = sonuc.Done.OrderBy(r => r.Beam, StringComparer.Ordinal).ToList();

    Console.WriteLine(new string('-', 78));
    Console.WriteLine(ad);
    Console.WriteLine(new string('-', 78));
    Console.WriteLine($"  {"aciklik",-8}{"ciroz",7}{"montaj",12}{"alt",12}" +
                      $"{"ilave I",12}{"ilave J",12}");

    foreach (var r in satir)
        Console.WriteLine($"  {r.Beam,-8}{Sayi(r.CirozAdedi),7}{Don(r.MontajAdet, r.MontajCap),12}" +
                          $"{Don(r.AltAdet, r.AltCap),12}{Bos(r.IlaveI),12}{Bos(r.IlaveJ),12}");

    var (tuttu, not) = soz(satir, p.Ayarlar);
    Console.WriteLine();
    Console.WriteLine($"  SOZ: {(tuttu ? "TUTULDU " : "TUTULMADI")}  -  {not}");

    var bayrak = satir.SelectMany(r => r.Flags.Split('|'))
        .Select(x => x.Trim())
        .Where(x => x.Contains("DIZIDEN") || x.Contains("ESITLIK")
                 || x.Contains("ADET") || x.Contains("YETMIYOR")
                 || x.Contains("SIGMIYOR") || x.Contains("IKI SIRA"))
        .Distinct().Take(4).ToList();

    foreach (string b in bayrak) Console.WriteLine($"       {b}");

    Console.WriteLine();
    if (!tuttu) basarisiz++;
}

// ======================================================================
//  MONTAJ SUREKLILIGI - DERIN SINAMA
//
//  "Adetler esit" yetmez. Tikin asil sozu su: cubuklar mesnetten
//  KESILMEDEN gecsin. Bunu ancak CIZILEN cubuk listesinden anlariz.
//
//  Bakilanlar:
//    1. Cubuk gruplari kac acikligi birden kapsiyor?
//    2. Her aciklik KENDI talebini hala karsiliyor mu? (sureklilik
//       yalnizca artirmali)
//    3. Cubuklar her acikligin KENDI genisligine sigiyor mu?
//    4. Montaj buyudukce mesnet ilavesi dustu mu?
//    5. Kesit DARALAN modelde zorlamiyor mu?
// ======================================================================

Console.WriteLine(new string('=', 78));
Console.WriteLine("MONTAJ SUREKLILIGI - DERIN SINAMA");
Console.WriteLine(new string('=', 78));

string gecici = Path.Combine(Path.GetTempPath(), "kirisdone-montaj-surekli");
Directory.CreateDirectory(gecici);

int derinSorun = 0;

foreach (bool surekli in new[] { false, true })
{
    var p = Taze();
    p.Ayarlar.MontajSurekli = surekli;

    var sonuc = Pipeline.Calistir(tablolar, p, new SessizKarar());

    string dizin = Path.Combine(gecici, surekli ? "acik" : "kapali");
    if (Directory.Exists(dizin)) Directory.Delete(dizin, true);
    Directory.CreateDirectory(dizin);

    tPencere.GetMethod("CiktilariYazToplu",
        BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public)!
        .Invoke(pencere, new object[] { sonuc, tablolar, dizin, true, true });

    var satir = sonuc.Done.OrderBy(r => r.Beam, StringComparer.Ordinal).ToList();

    Console.WriteLine();
    Console.WriteLine($"--- montaj surekliligi {(surekli ? "ACIK" : "KAPALI")} ---");

    // --- cizilen montaj cubuklari ---
    string cubukYol = Path.Combine(dizin, "csv", "donatilar.csv");
    var montajCubuk = File.Exists(cubukYol)
        ? CsvOku(cubukYol).Where(c => c["rol"] == "montaj").ToList()
        : new List<Dictionary<string, string>>();

    Console.WriteLine($"  cizilen montaj cubuk grubu : {montajCubuk.Count}");

    // Her grup kac acikligi kapsiyor?
    var aciklikAralik = new List<(string Ad, double X0, double X1)>();
    foreach (var dizi in BarLayout.KirisDizileri(sonuc.Done))
        foreach (var a in dizi.Aciklik)
            aciklikAralik.Add((a.Row.Beam, a.X0, a.X1));

    int cokAciklik = 0;
    foreach (var c in montajCubuk)
    {
        if (!double.TryParse(c["x_bas_m"], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double x0)) continue;
        if (!double.TryParse(c["x_son_m"], System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double x1)) continue;

        // Kac acikligin ORTASINDAN geciyor?
        int kapsanan = aciklikAralik.Count(a =>
        {
            double orta = (a.X0 + a.X1) / 2.0;
            return orta >= x0 && orta <= x1;
        });

        if (kapsanan > 1) cokAciklik++;
    }

    Console.WriteLine($"  birden cok acikligi gecen   : {cokAciklik}");

    // --- her aciklik kendi talebini karsiliyor mu ---
    int eksik = 0, sigmayan = 0;
    var kural = p.YerlesimKurali();

    foreach (var r in satir)
    {
        if (double.IsNaN(r.MontajAdet)) continue;

        double alan = r.MontajAdet * Bars.BarArea(r.MontajCap);
        if (!double.IsNaN(r.MontajGerekCm2) && alan / 100.0 < r.MontajGerekCm2 - 0.005)
            eksik++;

        if (Bars.RowsFor((int)r.MontajAdet, r.MontajCap, r.BwMm,
                         p.PaspayiMm, p.EtriyeCapMm, 2, kural) == null)
            sigmayan++;
    }

    double ilaveAlan = satir.Sum(r =>
        (double.IsNaN(r.IlaveAdetI) ? 0 : r.IlaveAdetI * Bars.BarArea(r.IlaveCapI)) +
        (double.IsNaN(r.IlaveAdetJ) ? 0 : r.IlaveAdetJ * Bars.BarArea(r.IlaveCapJ)));

    double montajAlanTop = satir.Sum(r =>
        double.IsNaN(r.MontajAdet) ? 0 : r.MontajAdet * Bars.BarArea(r.MontajCap));

    Console.WriteLine($"  talebin altinda kalan       : {eksik}");
    Console.WriteLine($"  kesite sigmayan             : {sigmayan}");
    Console.WriteLine($"  montaj alani toplami        : {montajAlanTop / 100:F2} cm2");
    Console.WriteLine($"  mesnet ilavesi toplami      : {ilaveAlan / 100:F2} cm2");

    foreach (var r in satir)
        Console.WriteLine($"     {r.Beam,-4} bw={Py.F(r.BwMm, 0),4}  " +
                          $"montaj {Don(r.MontajAdet, r.MontajCap),-7} " +
                          $"(gereken {Py.F(r.MontajGerekCm2, 2),6} cm2)  " +
                          $"ilave {Bos(r.IlaveI),-7} {Bos(r.IlaveJ),-7}");

    if (eksik > 0)
    {
        Console.WriteLine("  HATA: bir aciklik kendi talebinin ALTINA indi");
        derinSorun++;
    }

    if (sigmayan > 0)
    {
        Console.WriteLine("  HATA: cubuklar kesite sigmiyor");
        derinSorun++;
    }

    if (surekli && cokAciklik == 0)
    {
        Console.WriteLine("  HATA: tik acik ama hicbir cubuk birden cok acikligi gecmiyor");
        derinSorun++;
    }
}

basarisiz += derinSorun;

Console.WriteLine();
Console.WriteLine(new string('=', 78));
Console.WriteLine(basarisiz == 0
    ? $"{varyasyonlar.Length} varyasyonun hepsinde tikler amacina ULASTI."
    : $"{basarisiz} varyasyonda tik amacina ULASAMADI.");
Console.WriteLine(new string('=', 78));

pencere.Close();
return basarisiz == 0 ? 0 : 1;

// ---------------------------------------------------------------- yazim
static string Don(double adet, double cap)
    => double.IsNaN(adet) || double.IsNaN(cap)
        ? "-" : $"{(int)adet}Ø{(int)cap}";

static string Sayi(double v) => double.IsNaN(v) ? "-" : ((int)v).ToString();

static string Bos(string s) => string.IsNullOrWhiteSpace(s) ? "-" : s;

static List<Dictionary<string, string>> CsvOku(string yol)
{
    var outp = new List<Dictionary<string, string>>();
    string[] L = File.ReadAllLines(yol);
    if (L.Length < 2) return outp;

    var bas = L[0].TrimStart('\uFEFF').Split(',');
    foreach (string satir in L.Skip(1))
    {
        var p = satir.Split(',');
        var d = new Dictionary<string, string>();
        for (int i = 0; i < bas.Length && i < p.Length; i++) d[bas[i]] = p[i];
        outp.Add(d);
    }

    return outp;
}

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
