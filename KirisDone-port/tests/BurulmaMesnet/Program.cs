using System.Reflection;
using System.Text;
using KirisDone.Core;
using KirisDone.Core.Design;
using KirisDone.Core.Model;
using KirisDone.Ui;

// ======================================================================
//  BURULMALI KİRİŞTE MESNET ÜSTÜ TAM MI?
//
//  Kullanıcı (2026-09-12): "B426 kirişi, ETABS'ta solda 3837 yazıyor,
//  program gerekli olarak 23.02 yazıyor, sol ilave 4.80. Bu gerekli
//  montajı okurken bir hata yapıyor."
//
//  Bulunan: burulma payı sürekli montaj talebine ekleniyor ama mesnet
//  ilavesine eklenmiyordu. 2026-09-12'de kök çözüm uygulandı: talep artık
//  doğrudan ETABS'ın AsTopTotal sütunundan, istasyon bölgesi bazında
//  okunuyor. Burulma o sayının İÇİNDE, ayrıca eklenmiyor.
//
//  Değişmez kural:
//      montaj(sağlanan) + ilave(sağlanan)  >=  AsTop(mesnet)
//  ve AsTop artık ETABS'ın TOPLAM talebidir.
// ======================================================================

const BindingFlags OZEL = BindingFlags.NonPublic | BindingFlags.Instance;

// Depo koku, bu dosyanin derlendigi yerden: tests\<ad>\Program.cs -> ..\..\..
// (Yol sabit yazilmaz; depo kokunden bulunur.)
static string DepoKoku([System.Runtime.CompilerServices.CallerFilePath] string f = "")
    => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(f)!, "..", "..", ".."));

string girdi = args.FirstOrDefault()
    ?? Path.Combine(DepoKoku(), "araclar", "burulmali.xlsx");

if (!File.Exists(girdi))
{
    Console.WriteLine($"Girdi bulunamadi: {girdi}");
    Console.WriteLine("Once: python araclar\\BURULMALI-URET.py");
    return 2;
}

Console.OutputEncoding = Encoding.UTF8;
ApplicationConfiguration.Initialize();

var kaynak = new DosyaGirdisi { Yol = girdi };
AnaPencere.ProfilOtomatikYuklensin = false;

using var pencere = new AnaPencere(kaynak);
pencere.Show();

var tPencere = typeof(AnaPencere);
tPencere.GetMethod("KombinasyonAyarla")?.Invoke(pencere, new object[] { "UDConS2", "UDConS4" });
var tablolar = kaynak.Yukle(Console.WriteLine);

object tuple = tPencere.GetMethod("AyarlariOku", OZEL)!.Invoke(pencere, null)!;
var p = (DesignParams)tuple.GetType().GetField("Item1")!.GetValue(tuple)!;

var sonuc = Pipeline.Calistir(tablolar, p, new SessizKarar());

int hata = 0;
int burulmali = 0;
int tali = 0;
int mesnetli = 0;
int bildirilen = 0;

void Hata(string baslik, string ayrinti)
{
    hata++;
    Console.WriteLine($"   HATA  {baslik}");
    Console.WriteLine($"         {ayrinti}");
}

Console.WriteLine();
Console.WriteLine(new string('=', 78));
Console.WriteLine("MESNET USTU: montaj + ilave  >=  AsTop + burulma");
Console.WriteLine(new string('=', 78));
Console.WriteLine($"{"kiris",-10} {"uc",-3} {"AsTop",8} {"burulma",8} {"gerekli",8} "
                  + $"{"montaj",9} {"ilave",9} {"toplam",8}");
Console.WriteLine("(AsTop = ETABS TOPLAM talebi; burulma sutunu yalniz bilgi)");

foreach (var r in sonuc.Done.OrderBy(x => x.Beam, StringComparer.Ordinal))
{
    double bur = double.IsNaN(r.BurulmaUstCm2) ? 0.0 : r.BurulmaUstCm2;
    if (bur > 0.005) burulmali++;

    // TALI KIRIS: iki ucu da kolona/perdeye oturmuyor. Program mesnet
    // ilavesini BILEREK kaldiriyor ve bunu yaziyor - bu bir eksik degil,
    // bildirilmis bir karardir.
    bool ilavesiz = r.Flags.Contains("mesnet ilavesi KALDIRILDI");
    if (ilavesiz) tali++; else mesnetli++;
    if (ilavesiz) continue;

    double montaj = double.IsNaN(r.MontajAdet) || double.IsNaN(r.MontajCap)
        ? 0.0 : r.MontajAdet * Bars.BarArea(r.MontajCap) / 100.0;

    foreach (var (uc, asTop, adet, cap) in new[]
             {
                 ("I", r.AsTopICm2, r.IlaveAdetI, r.IlaveCapI),
                 ("J", r.AsTopJCm2, r.IlaveAdetJ, r.IlaveCapJ),
             })
    {
        if (double.IsNaN(asTop) || asTop <= 0) continue;

        double ilave = double.IsNaN(adet) || double.IsNaN(cap)
            ? 0.0 : adet * Bars.BarArea(cap) / 100.0;

        // asTop ZATEN egilme + burulma toplami; bur ayrica eklenmez.
        double gerekli = asTop;
        double toplam = montaj + ilave;

        if (bur > 0.005 || toplam + 0.005 < gerekli)
            Console.WriteLine($"{r.Beam,-10} {uc,-3} {asTop,8:0.00} {bur,8:0.00} "
                              + $"{gerekli,8:0.00} {montaj,9:0.00} {ilave,9:0.00} {toplam,8:0.00}");

        // Cozulemeyen kiris bu sinamanin konusu degil - bayrakli zaten.
        if (montaj <= 0) continue;

        if (toplam + 0.005 < gerekli)
        {
            // Program "ilave kesite SIGMIYOR, kesit buyutulmeli" diyorsa bu
            // bildirilmis bir yetersizliktir - muhendisin karar verecegi bir
            // durum. SINAMANIN konusu SESSIZ eksikliktir.
            bool bayrakli = r.Flags.Contains("SIGMIYOR")
                         || r.Flags.Contains("YETMIYOR")
                         || r.Flags.Contains("KESIT BUYUTULMELI");

            if (bayrakli) { bildirilen++; continue; }

            Hata("mesnet ustu SESSIZCE EKSIK",
                $"{r.Story}/{r.Beam} {uc}: gerekli {gerekli:0.00} cm2 "
                + $"(icindeki burulma payi en cok {bur:0.00}), "
                + $"saglanan {toplam:0.00} cm2"
                + $"{Environment.NewLine}         ilave metni: '{(uc == "I" ? r.IlaveI : r.IlaveJ)}'"
                + $"  need {(uc == "I" ? r.NeedIMm2 : r.NeedJMm2) / 100:0.00} cm2"
                + $"{Environment.NewLine}         bayraklar: {r.Flags}");
        }
    }
}

Console.WriteLine();

if (burulmali == 0)
{
    Console.WriteLine("Bu modelde burulma yok - sinama bir sey olcemedi.");
    Console.WriteLine("'Concrete Beam Design Summary' tablosu ve AsTopTotal sutunu gerekli.");
    pencere.Close();
    return 2;
}

Console.WriteLine($"burulmali kiris : {burulmali}");
Console.WriteLine($"mesnetli kiris  : {mesnetli}");
Console.WriteLine($"tali kiris      : {tali}  (mesnet ilavesi bilerek yok)");
Console.WriteLine($"bildirilen eksik: {bildirilen}  (SIGMIYOR / KESIT BUYUTULMELI)");
Console.WriteLine(new string('=', 78));
Console.WriteLine(hata == 0
    ? "MESNET USTU: burulma payi dahil TAM (sessiz eksik yok)."
    : $"MESNET USTUNDE {hata} SESSIZ EKSIK");
Console.WriteLine(new string('=', 78));

pencere.Close();
return hata == 0 ? 0 : 1;

// ======================================================================

sealed class SessizKarar : IKararlar
{
    public void Log(string mesaj) { }

    public bool MontajOnerileriniKabulEt(
        IReadOnlyList<(int Cap, int Adet, string Neden)> o, IReadOnlyList<int> m) => true;

    public bool InceCaplariKabulEt(double a, double b, double c,
        IReadOnlyDictionary<string, List<int>> d, int e, int f, int g) => false;

    public bool UyarilariKabulEt(IReadOnlyList<string> u) => true;

    public string? KombinasyonSec(IReadOnlyList<string> adaylar, string girilen, string amac)
        => null;
}
