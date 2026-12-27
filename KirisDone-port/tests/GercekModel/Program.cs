// GERCEK MODEL DENETIMI (2026-11-04)
//
// Yapay kucuk modeller kullanicinin buldugu hatalari yakalamiyordu. Bu sinama gercek
// bir ETABS ciktisinda (varsayilan: proje-A, 1708 kiris) DEGISMEZ KURALLARI sinar:
//
//   1. ETABS ALT SINIRI  konan donati I / orta / J'de ETABS talebinin altina inmez.
//                        Butun onemli ayar bilesimlerinde ayri ayri.
//   2. ILAVE CAP TAVANI  ilave capi montajdan en cok bir kademe buyuk.
//   3. BAYRAK = SONUC   secim bayragi ya da "SECIMDEN SONRA DEGISTI" notu son montaji
//                        soyler; kiris sebepsiz baska donati gostermez (B55, 2026-11-05)
//   4. MESNET ALTI       dongu oturur, "MESNET ALTI DONATISI YETERSIZ" kalmaz
//   5. ELLE SECIM        - ETABS'in altindaki elle secim UYGULANMAZ ve nedeni yazilir
//                        - elle verilen adet baska kurallarca EZILMEZ
//                        - komsuya gecen etki SESSIZ kalmaz
//
// Kullanim:  dotnet run --project KirisDone-port\tests\GercekModel -c Release [-- <model.xlsx>]
using System.Globalization;
using KirisDone.Core;
using KirisDone.Core.Design;
using KirisDone.Core.Io;
using KirisDone.Core.Model;
using KirisDone.Core.Shear;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;

// Depo koku, bu dosyanin derlendigi yerden: tests\GercekModel\Program.cs -> ..\..\..
static string DepoKoku([System.Runtime.CompilerServices.CallerFilePath] string f = "")
    => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(f)!, "..", "..", ".."));

string model = args.FirstOrDefault()
    ?? Path.Combine(DepoKoku(), "..", "done", "denemeler3", "proje-A-kiris-deneme.xlsx");
if (!File.Exists(model)) { Console.WriteLine($"MODEL YOK: {model}"); return 2; }

var tablolar = FlexLoader.Load(model);
var komb = Capacity.KombinasyonListesi(tablolar.Forces);
int hata = 0;

void Hata(string m) { hata++; if (hata <= 30) Console.WriteLine("  HATA: " + m); }

DesignParams Temel()
{
    var caplar = new List<int> { 14, 16, 20, 22, 25, 28 };
    return new DesignParams
    {
        PaspayiMm = 25, EtriyeCapMm = 10, AsgariCubukAraligiMm = 50, AzamiCubukAraligiMm = 200,
        IlaveCaplar = new(caplar), MontajCaplar = new(caplar), AltCaplar = new(caplar),
        GovdeCaplar = new() { 14, 16, 20, 22 }, SurekliUstOran = 0.45,
        DuseyKombinasyon = komb.FirstOrDefault() ?? "", KesmeKombinasyonu = komb.LastOrDefault() ?? "",
    };
}

PipelineSonucu Coz(DesignParams p) => Pipeline.Calistir(tablolar, p, new HepsiniKabulEt());

static double A(double n, double d) => double.IsNaN(n) || double.IsNaN(d) ? 0 : n * Math.PI / 4 * d * d;

// Kural 1 + 2: bir cozumun butun kirislerinde
void Degismezler(string ad, PipelineSonucu s, DesignParams p)
{
    int once = hata;
    foreach (var r in s.Done)
    {
        string k = $"[{ad}] {r.Story}/{r.Beam}";
        // Donatisiz kalan kiris de ETABS'in altindadir - eskiden bu sinama onlari atliyordu.
        if (double.IsNaN(r.MontajAdet) || double.IsNaN(r.AltAdet))
        {
            if (r.AsTopMCm2 > 0 || r.AsBotMaxCm2 > 0) Hata($"{k} DONATISIZ kaldi ({r.Flags})");
            continue;
        }
        double m = A(r.MontajAdet, r.MontajCap), a = A(r.AltAdet, r.AltCap);
        double ilI = A(r.IlaveAdetI, r.IlaveCapI), ilJ = A(r.IlaveAdetJ, r.IlaveCapJ);

        // Bagimsiz yeniden hesap: programin kendi bayragina guvenmeden.
        if (m + ilI + 0.5 < r.AsTopICm2 * 100) Hata($"{k} I ust {(m + ilI) / 100:F2} < ETABS {r.AsTopICm2:F2}");
        if (m + ilJ + 0.5 < r.AsTopJCm2 * 100) Hata($"{k} J ust {(m + ilJ) / 100:F2} < ETABS {r.AsTopJCm2:F2}");
        if (m + 0.5 < r.AsTopMCm2 * 100) Hata($"{k} orta ust {m / 100:F2} < ETABS {r.AsTopMCm2:F2}");
        if (a + 0.5 < r.AsBotMaxCm2 * 100) Hata($"{k} alt {a / 100:F2} < ETABS {r.AsBotMaxCm2:F2}");
        if (r.Flags.Contains("ETABS ALTINDA")) Hata($"{k} program kendisi 'ETABS ALTINDA' dedi");
        if (r.Flags.Contains("MESNET ALTI DONATISI YETERSIZ")) Hata($"{k} mesnet alti yetersiz kaldi");

        // Kural 3: bayraklarin soyledigi montaj = konan montaj
        if (BayrakMontaji(r.Flags) is { } bek && bek != $"{(int)r.MontajAdet}O{(int)r.MontajCap}")
            Hata($"{k} bayrak {bek} diyor, konan {(int)r.MontajAdet}O{(int)r.MontajCap}");

        if (p.IlaveCapiMontajiGecmesin)
            foreach (var c in new[] { r.IlaveCapI, r.IlaveCapJ })
                // ikinci siraya inen cok cubuklu ilave bilerek kalinlastirilir (2026-11-06)
                if (!double.IsNaN(c) && c > Bars.IlaveCapTavani(p.IlaveCaplar, r.MontajCap) + 1e-9
                    && !r.Flags.Contains("IKI KADEME") && !(r.MesnetUstSira >= 2))
                    Hata($"{k} ilave O{c} > tavan (montaj O{r.MontajCap}) ve bayrak yok");
    }
    Console.WriteLine($"{(hata == once ? "  tamam" : "  BOZUK")}  {ad}  ({s.Done.Count} kiris)");
}

// Bayraklar sirayla okunur, sonuncusu gecerli: secim -> kalinlastirma -> adet -> sonraki degisim.
static string? BayrakMontaji(string f)
{
    string? n = null, d = null;
    var m = System.Text.RegularExpressions.Regex.Match(f, @"PUANLI SECIM \(\d+ aday\): secilen (\d+)Ø(\d+)");
    if (m.Success) (n, d) = (m.Groups[1].Value, m.Groups[2].Value);
    foreach (System.Text.RegularExpressions.Match k in System.Text.RegularExpressions.Regex.Matches(
                 f, @"MONTAJ KALINLASTIRILDI - [^;|]*?, (\d+)O(\d+) (?:ile ilave montajla|secildi)"))
        (n, d) = (k.Groups[1].Value, k.Groups[2].Value);
    m = System.Text.RegularExpressions.Regex.Match(f, @"ADETLER AYRILDI - montaj (\d+)");
    if (m.Success && n != null) n = m.Groups[1].Value;
    m = System.Text.RegularExpressions.Regex.Match(f, @"MONTAJ ADEDI YUKSELTILDI - [^;|]*?montaj (\d+) yapildi");
    if (m.Success && n != null) n = m.Groups[1].Value;
    m = System.Text.RegularExpressions.Regex.Match(f, @"SECIMDEN SONRA DEGISTI - montaj \S+ -> (\d+)Ø(\d+)");
    if (m.Success) (n, d) = (m.Groups[1].Value, m.Groups[2].Value);
    return n == null ? null : $"{n}O{d}";
}

// ---------------------------------------------------------------- 1. ayar bilesimleri
Console.WriteLine($"Model: {Path.GetFileName(model)}");
Console.WriteLine("1) ETABS alt siniri ve ilave cap tavani - ayar bilesimleri");
var senaryolar = new (string Ad, Action<DesignParams> Ayar)[]
{
    ("varsayilan", _ => { }),
    ("ikinci sira yasak", p => p.Ayarlar.IkinciSiraYasak = true),
    ("adet cift", p => p.Ayarlar.AdetCiftOlsun = true),
    ("montaj=alt kapali", p => p.Ayarlar.MontajAltEsit = false),
    ("alt surekli + montaj surekli", p => { p.Ayarlar.AltDonatiSurekli = true; p.Ayarlar.MontajSurekli = true; }),
    ("puanli secim", p => p.Ayarlar.PuanliSecim = true),
    ("puanli + surekli + ikinci sira yasak", p => { p.Ayarlar.PuanliSecim = true; p.Ayarlar.MontajSurekli = true;
                                                    p.Ayarlar.AltDonatiSurekli = true; p.Ayarlar.IkinciSiraYasak = true; }),
    ("net aralik 30 mm", p => p.AsgariCubukAraligiMm = 30),
    ("surekli ust orani 0.25", p => p.SurekliUstOran = 0.25),
    ("ilave cap tavani kapali", p => p.IlaveCapiMontajiGecmesin = false),
};
PipelineSonucu? temel = null;
foreach (var (ad, ayar) in senaryolar)
{
    var p = Temel(); ayar(p);
    var s = Coz(p);
    temel ??= s;
    Degismezler(ad, s, p);
}

// ---------------------------------------------------------------- 2. elle secim
Console.WriteLine("2) Elle secim");
var ornek = temel!.Done.Where(r => !double.IsNaN(r.MontajAdet) && r.AsTopICm2 > 8 && r.AsBotMaxCm2 > 3)
                       .OrderByDescending(r => r.AsTopICm2).First();
string kat = ornek.Story, kir = ornek.Beam;
Console.WriteLine($"  ornek kiris {kat}/{kir}: montaj {ornek.MontajAdet}O{ornek.MontajCap}, alt {ornek.AltAdet}O{ornek.AltCap}");

DoneRow Satir(PipelineSonucu s) => s.Done.First(r => r.Story == kat && r.Beam == kir);

{   // 2a: ETABS'in altindaki ilave / alt / montaj reddedilir
    var p = Temel(); p.Override = new DoneOverrideSeti();
    var o = p.Override.Al(kat, kir);
    o.IlaveAdetI = 1; o.IlaveCapI = 14; o.AltAdet = 4; o.AltCap = 12; o.MontajAdet = 4; o.MontajCap = 12;
    var s = Coz(p);
    Degismezler("ETABS altindaki elle secim", s, p);
    var r = Satir(s);
    foreach (var bek in new[] { "ELLE ILAVE UYGULANMADI", "ELLE ALT UYGULANMADI" })
        if (!r.Flags.Contains(bek)) Hata($"elle secim reddedildi ama '{bek}' yazilmadi");
}
{   // 2b: elle verilen alt adedi ezilmez (montajdan farkli olsa bile)
    var p = Temel(); p.Override = new DoneOverrideSeti();
    int hedef = (int)ornek.AltAdet + 2;
    var o = p.Override.Al(kat, kir); o.AltAdet = hedef; o.AltCap = (int)ornek.AltCap;
    var r = Satir(Coz(p));
    if ((int)r.AltAdet != hedef) Hata($"elle alt adedi {hedef} verildi, {r.AltAdet} cikti");
    else Console.WriteLine($"  tamam  elle alt adedi korundu ({hedef})");
    if ((int)r.MontajAdet != (int)ornek.MontajAdet)
        Hata($"yalniz alt degisti ama montaj {ornek.MontajAdet} -> {r.MontajAdet} oldu");
}
{   // 2c: elle secimin baska kiriste yarattigi degisiklik bayraksiz kalmaz.
    // Komsusu olan, montaji O14'ten kalin bir kiris: montaji O14'e indirilince ortak
    // mesnet ilavesi buyur ve komsuya gecer.
    var aday = temel.Done.First(r => r.MontajCap > 14 && r.AsTopMCm2 * 100 < r.MontajAdet * Math.PI / 4 * 196
                                     && r.IlaveI.Length > 0 && r.IlaveJ.Length > 0);
    var p = Temel(); p.Override = new DoneOverrideSeti();
    var o = p.Override.Al(aday.Story, aday.Beam); o.MontajAdet = (int)aday.MontajAdet; o.MontajCap = 14;
    (kat, kir) = (aday.Story, aday.Beam);
    var s = Coz(p);
    var t = temel.Done.ToDictionary(x => (x.Story, x.Beam));
    int degisen = 0;
    foreach (var r in s.Done)
    {
        if (r.Story == kat && r.Beam == kir) continue;
        var e = t[(r.Story, r.Beam)];
        bool farkli = r.MontajAdet != e.MontajAdet || r.MontajCap != e.MontajCap || r.IlaveI != e.IlaveI
                      || r.IlaveJ != e.IlaveJ || r.AltAdet != e.AltAdet || r.AltCap != e.AltCap;
        if (!farkli) continue;
        degisen++;
        if (!r.Flags.Contains("ELLE SECIM ETKISI")) Hata($"{r.Story}/{r.Beam} sessizce degisti");
    }
    Console.WriteLine($"  {(degisen > 0 ? "tamam" : "bilgi")}  elle secim {degisen} komsu kiriste degisiklik yapti, hepsi bayrakli olmali");
}

Console.WriteLine(hata == 0 ? "\nGERCEK MODEL: butun degismez kurallar SAGLANDI." : $"\nGERCEK MODEL: {hata} HATA");
return hata == 0 ? 0 : 1;
