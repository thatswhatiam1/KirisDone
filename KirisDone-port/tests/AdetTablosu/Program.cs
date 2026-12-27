using System.Reflection;
using System.Text;
using KirisDone.Core;
using KirisDone.Core.Design;
using KirisDone.Core.Io;
using KirisDone.Core.Model;
using KirisDone.Ui;

// ======================================================================
//  "İZİN VERİLEN ADET LİSTESİ" TABLOSUNUN SINAMASI
//
//  Tablo bir taban değil, KESİN bir listedir: o genişlikteki kiriş yalnız
//  yazılan adetlerden birini alır. Program en küçükten başlayıp yukarı
//  doğru dener, ilk tutan kazanır.
//
//  Kural ARALIĞA değil TAM GENİŞLİĞE yazılır (kullanıcı kararı,
//  2026-09-12): aralıklar çakışıp boşluk bırakabiliyor ve kullanıcı bunu
//  fark etmeden sessiz bir sonuç alabiliyordu.
//
//  Bu sınama tabloyu gerçekten doldurup her kirişin ne aldığını
//  BEKLENEN cevapla karşılaştırır. Beklenti koda yazılıdır; sonuca
//  bakıp "demek ki böyleymiş" denmiyor.
//
//  Model: araclar\zorlu-senaryo.xlsx  (genişlikler 25 / 30 / 40 / 90)
// ======================================================================

const BindingFlags OZEL = BindingFlags.NonPublic | BindingFlags.Instance;

// Depo koku, bu dosyanin derlendigi yerden: tests\<ad>\Program.cs -> ..\..\..
// (Yol sabit yazilmaz; depo kokunden bulunur.)
static string DepoKoku([System.Runtime.CompilerServices.CallerFilePath] string f = "")
    => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(f)!, "..", "..", ".."));

string girdi = args.FirstOrDefault()
    ?? Path.Combine(DepoKoku(), "araclar", "zorlu-senaryo.xlsx");

if (!File.Exists(girdi))
{
    Console.WriteLine($"Girdi bulunamadi: {girdi}");
    Console.WriteLine("Once: python araclar\\ZORLU-SENARYO-URET.py");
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

// Kiris hic donatilanamamis olabilir - listedeki adetlerin hicbiri
// talebi karsilamiyordur. Bu bir SINAMA basarisizligi degildir; sart,
// sebebin SOMUT yazilmis olmasi.
static (bool, string)? Cozulemedi(DoneRow r)
{
    // 2026-10-10: liste tukenince kiris artik DONATISIZ kalmiyor; serbest secime dusup
    // "tablo DISI N adet" diye bildiriliyor. Sart yine ayni: sebep SOMUT yazilmali.
    if (r.Flags.Contains("listedeki adetlerin hicbiri yetmedi"))
    {
        bool sebep = r.Flags.Contains("tablo DISI")
                  && (r.Flags.Contains("yetmiyor") || r.Flags.Contains("SIGMIYOR")
                      || r.Flags.Contains("sigmiyor") || r.Flags.Contains("yerlesmiyor"));
        return (sebep, sebep ? $"liste yetmedi, tablo disi {(int)r.MontajAdet} - sebebi YAZILDI"
                             : "liste yetmedi ama SEBEP/secim YOK");
    }
    if (!double.IsNaN(r.MontajAdet)) return null;

    bool somut = r.Flags.Contains("YETMIYOR")
              || r.Flags.Contains("SIGMIYOR")
              || r.Flags.Contains("en az Ø");

    return (somut, somut ? "cozulemedi, sebebi YAZILDI" : "cozulemedi ve SEBEP YOK");
}

static MontajAdetKurali K(double bw, int adet)
    => new() { BwCm = bw, Adet = adet };

/// <summary>Modeldeki dört genişliğe de aynı adetleri yazar.</summary>
static List<MontajAdetKurali> Hepsi(params int[] adetler)
    => new[] { 25.0, 30, 40, 90 }
        .SelectMany(bw => adetler.Select(x => K(bw, x)))
        .ToList();

int hata = 0;

// ======================================================================
//  DURUM 1 - genislik bandina gore AYRI listeler
// ======================================================================
hata += Dene(
    "1) Her genislige TEK adet: 25 -> 4,  30 -> 4,  40 -> 6,  90 -> 8",
    a =>
    {
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = new List<MontajAdetKurali>
        {
            K(25, 4), K(30, 4), K(40, 6), K(90, 8),
        };
    },
    "her kiris KENDI genisligindeki adedi almali",
    (r, a) =>
    {
        if (Cozulemedi(r) is { } c1) return c1;

        var izinli = a.IzinliAdetler(r.BwMm);
        if (izinli.Count == 0) return (true, "kural yok - serbest");

        int beklenen = izinli[0];
        if (r.Flags.Contains("ADET TABLOSU KULLANILAMADI"))
            return (true, $"tablo kullanilamadi (taban {(int)r.NMin}) - bildirildi");

        return ((int)r.MontajAdet == beklenen,
            $"beklenen {beklenen}, gelen {(int)r.MontajAdet}");
    });

// ======================================================================
//  DURUM 2 - listede BOSLUK: yalniz 4 ve 8
// ======================================================================
hata += Dene(
    "2) Listede BOSLUK: yalniz 4 ve 8 (5,6,7 yasak)",
    a =>
    {
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = Hepsi(4, 8);
    },
    "adet yalniz 4 ya da 8 olmali, arasi olmamali",
    (r, a) =>
    {
        if (Cozulemedi(r) is { } c2) return c2;

        if (r.Flags.Contains("ADET TABLOSU KULLANILAMADI"))
            return (true, $"tablo kullanilamadi (taban {(int)r.NMin}) - bildirildi");

        int n = (int)r.MontajAdet;
        return (n == 4 || n == 8, $"gelen {n}");
    });

// ======================================================================
//  DURUM 3 - EN KUCUKTEN basliyor mu?
// ======================================================================
hata += Dene(
    "3) EN KUCUKTEN basla: 4, 6, 8, 10 - talebi karsilayan ILK adet secilmeli",
    a =>
    {
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = Hepsi(4, 6, 8, 10);
    },
    "listede daha KUCUK bir adet de tutuyorsa o secilmis olmali",
    (r, a) =>
    {
        if (Cozulemedi(r) is { } c3) return c3;
        if (r.Flags.Contains("ADET TABLOSU KULLANILAMADI"))
            return (true, "tablo kullanilamadi - bildirildi");

        int secilen = (int)r.MontajAdet;
        var izinli = a.IzinliAdetler(r.BwMm).Where(x => x >= (int)r.NMin).ToList();

        // Secilenden KUCUK bir izinli adet, ayni capla talebi karsiliyor mu?
        foreach (int kucuk in izinli.Where(x => x < secilen))
        {
            double alan = kucuk * Bars.BarArea(r.MontajCap);
            if (alan / 100.0 >= r.MontajGerekCm2 - 0.005)
                return (false, $"{kucuk} adet de yeterdi ({alan / 100:F2} cm2 >= "
                             + $"{r.MontajGerekCm2:F2}) ama {secilen} secildi");
        }

        return (true, $"secilen {secilen}, daha kucugu yetmiyordu");
    });

// ======================================================================
//  DURUM 4 - liste CIFT SAYI tercihini EZER
// ======================================================================
hata += Dene(
    "4) Liste {5} + 'adetler cift sayi' tiki ACIK - liste kazanmali",
    a =>
    {
        a.AdetCiftOlsun = true;
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = Hepsi(5);
    },
    "cift sayi tikine ragmen adet 5 kalmali",
    (r, a) =>
    {
        if (Cozulemedi(r) is { } c4) return c4;
        if (r.Flags.Contains("ADET TABLOSU KULLANILAMADI"))
            return (true, $"tablo kullanilamadi (taban {(int)r.NMin}) - bildirildi");

        return ((int)r.MontajAdet == 5, $"gelen {(int)r.MontajAdet} (5 bekleniyordu)");
    });

// ======================================================================
//  DURUM 5 - bant BOSLUGU: 40 cm hicbir banda girmiyor
// ======================================================================
hata += Dene(
    "5) KISMI kapsama: yalniz 25 ve 30 cm yazili (40 ve 90 kuralsiz)",
    a =>
    {
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = new List<MontajAdetKurali> { K(25, 4), K(30, 4) };
    },
    "kurali yazili kiris listeden, yazilmayan SERBEST secilmeli",
    (r, a) =>
    {
        if (Cozulemedi(r) is { } c5) return c5;

        var izinli = a.IzinliAdetler(r.BwMm);

        if (izinli.Count == 0)
            return (true, $"kural yok, serbest secildi: {(int)r.MontajAdet}");

        if (r.Flags.Contains("ADET TABLOSU KULLANILAMADI"))
            return (true, "tablo kullanilamadi - bildirildi");

        return (izinli.Contains((int)r.MontajAdet),
            $"kural {string.Join(",", izinli)}, gelen {(int)r.MontajAdet}");
    });

// ======================================================================
//  DURUM 6 - liste CIROZ tabanini saglamiyor
// ======================================================================
hata += Dene(
    "6) Liste {4} ama genis kesitte ciroz tabani 8 - geri cekilme bildirilmeli",
    a =>
    {
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = Hepsi(4);
    },
    "tabani saglamayan kiriste ADET TABLOSU KULLANILAMADI yazmali",
    (r, a) =>
    {
        if (Cozulemedi(r) is { } c6) return c6;

        int taban = (int)r.NMin;

        if (taban > 4)
            return (r.Flags.Contains("ADET TABLOSU KULLANILAMADI"),
                $"taban {taban} > 4; bayrak {(r.Flags.Contains("ADET TABLOSU KULLANILAMADI") ? "VAR" : "YOK")}");

        return ((int)r.MontajAdet == 4, $"taban {taban}, gelen {(int)r.MontajAdet}");
    });

// ======================================================================
//  DURUM 7 - AYNI genislige birden cok adet, genisligi genislige gore ayri
// ======================================================================
hata += Dene(
    "7) 25 -> {4,6},  30 -> {6},  40 -> {6,8},  90 -> {8,10}",
    a =>
    {
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = new List<MontajAdetKurali>
        {
            K(25, 4), K(25, 6),
            K(30, 6),
            K(40, 6), K(40, 8),
            K(90, 8), K(90, 10),
        };
    },
    "her kiris KENDI genisliginin listesinden bir adet almali",
    (r, a) =>
    {
        if (Cozulemedi(r) is { } c7) return c7;
        if (r.Flags.Contains("ADET TABLOSU KULLANILAMADI"))
            return (true, $"tablo kullanilamadi (taban {(int)r.NMin}) - bildirildi");

        var izinli = a.IzinliAdetler(r.BwMm);
        if (izinli.Count == 0) return (true, "kural yok - serbest");

        return (izinli.Contains((int)r.MontajAdet),
            $"kural {string.Join(",", izinli)}, gelen {(int)r.MontajAdet}");
    });

Console.WriteLine();
Console.WriteLine(new string('=', 78));
Console.WriteLine(hata == 0
    ? "ADET TABLOSU: butun durumlar BEKLENEN sonucu verdi."
    : $"ADET TABLOSU: {hata} durumda beklenenden SAPMA var.");
Console.WriteLine(new string('=', 78));

pencere.Close();
return hata == 0 ? 0 : 1;

// ======================================================================

int Dene(string baslik, Action<Ayarlar> kur, string beklenti,
         Func<DoneRow, Ayarlar, (bool Tamam, string Not)> denetim)
{
    var p = Taze();
    kur(p.Ayarlar);

    var sonuc = Pipeline.Calistir(tablolar, p, new SessizKarar());
    var satir = sonuc.Done.OrderBy(r => r.Beam, StringComparer.Ordinal).ToList();

    Console.WriteLine();
    Console.WriteLine(new string('-', 78));
    Console.WriteLine(baslik);
    Console.WriteLine($"   beklenti: {beklenti}");
    Console.WriteLine(new string('-', 78));
    Console.WriteLine($"  {"kiris",-6}{"bw",4}{"ciroz",7}{"taban",7}  {"izinli",-12}" +
                      $"{"montaj",-9}{"sonuc",-7}not");

    int sapma = 0;

    foreach (var r in satir)
    {
        var (tamam, not) = denetim(r, p.Ayarlar);
        if (!tamam) sapma++;

        string izinli = p.Ayarlar.IzinliAdetler(r.BwMm) is { Count: > 0 } l
            ? string.Join(",", l) : "-";

        Console.WriteLine($"  {r.Beam,-6}{Py.F(r.BwMm / 10, 0),4}" +
                          $"{Sayi(r.CirozAdedi),7}{Sayi(r.NMin),7}  {izinli,-12}" +
                          $"{Don(r.MontajAdet, r.MontajCap),-9}" +
                          $"{(tamam ? "ok" : "SAPMA"),-7}{not}");
    }

    Console.WriteLine();
    Console.WriteLine(sapma == 0
        ? "   SONUC: beklenen gibi."
        : $"   SONUC: {sapma} kiriste beklenenden SAPMA.");

    return sapma;
}

static string Don(double adet, double cap)
    => double.IsNaN(adet) || double.IsNaN(cap) ? "-" : $"{(int)adet}Ø{(int)cap}";

static string Sayi(double v) => double.IsNaN(v) ? "-" : ((int)v).ToString();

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
