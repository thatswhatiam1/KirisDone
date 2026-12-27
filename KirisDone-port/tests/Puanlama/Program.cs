using KirisDone.Core.Design;
using KirisDone.Core.Model;

// PUANLI DONATI SECIMI
//
// Kullanici (2026-10-10): "donati-adet matrisinde uygun olan adaylar yerlesim,
// geometrik rahatlik, metraj ve uygulanabilirlik gibi konulara gore puanlanip en
// yuksek puani alan donati-adet secilmeli".
//
// Degismez kurallar:
//   1) Puanlama KAPALIYKEN secim eskisiyle birebir ayni (null agirlik).
//   2) Acikken secilen aday, aday listesinin EN YUKSEK puanlisi.
//   3) Yalniz metraj agirligi -> en hafif aday; yalniz yerlesim -> tek sira.
//   4) Profil gidis-donusu puan ayarlarini korur.

var hata = new List<string>();
void Dogru(string ad, bool kosul, string ayrinti = "")
{
    if (!kosul) hata.Add(ad + (ayrinti.Length > 0 ? " - " + ayrinti : ""));
}

// --- tek tek kurallar ---
Dogru("metraj %0 = 100", Puanlama.MetrajPuani(1000, 1000) == 100);
Dogru("metraj %15 = 50", Math.Abs(Puanlama.MetrajPuani(1150, 1000) - 50) < 1e-9);
Dogru("metraj %30 = 0", Puanlama.MetrajPuani(1300, 1000) == 0);
Dogru("yerlesim 1 sira", Puanlama.YerlesimPuani(1) == 100);
Dogru("yerlesim 2 sira", Puanlama.YerlesimPuani(2) == 30);
Dogru("yerlesim ust sira 2", Puanlama.YerlesimPuani(1, 2) == 30);
var k0 = new YerlesimKurali(25, 0);
Dogru("rahatlik en az aralikta 0", Puanlama.RahatlikPuani(25, 20, k0) == 0);
Dogru("rahatlik iki katinda 100", Puanlama.RahatlikPuani(50, 20, k0) == 100);
var kAz = new YerlesimKurali(25, 200);
Dogru("rahatlik azamiye dayaninca 50", Math.Abs(Puanlama.RahatlikPuani(200, 20, kAz) - 50) < 1e-9);
// 500 genislik, pas 30, etr 10 -> net 420; 4O20 tek sira: (420-80)/3 = 113.3
Dogru("net aralik", Math.Abs(Puanlama.NetAralik(4, 1, 20, 500, 30, 10) - 340.0 / 3) < 1e-9);

// --- secim: gercekci bir kiris ailesi ---
double bw = 500, pas = 30, etr = 10;
var caplar = new List<int> { 14, 16, 20, 22, 25, 28, 30 };
var talepler = new[] { (8e2, 6e2), (12e2, 15e2), (20e2, 26e2), (32e2, 38e2), (41e2, 43e2) };

foreach (var (m, a) in talepler)
{
    var kapali = new YerlesimKurali(45, 200);
    var acik = kapali with { Puan = new PuanAgirliklari() };

    var eski = Bars.ChooseMontajAlt(m, a, 4, bw, pas, etr, caplar, caplar, null, kapali);
    var eski2 = Bars.ChooseMontajAlt(m, a, 4, bw, pas, etr, caplar, caplar, null, kapali with { Puan = null });
    Dogru($"kapali ayni ({m}/{a})", eski == eski2);

    var yeni = Bars.ChooseMontajAlt(m, a, 4, bw, pas, etr, caplar, caplar, null, acik);
    string not = Bars.PuanAciklamasi(m, a, 4, bw, pas, etr, caplar, caplar, null, acik);
    if (yeni is { } y)
    {
        string ad = y.MontajCap == y.AltCap ? $"{y.N}Ø{y.MontajCap}" : $"{y.N}Ø{y.MontajCap}/{y.N}Ø{y.AltCap}";
        Dogru($"aciklama secileni yaziyor ({m}/{a})", not.Contains($"secilen {ad} ="), not);
    }
    Console.WriteLine($"  talep montaj {m / 100:0.#} / alt {a / 100:0.#} cm2: eski {Ad(eski)}  puanli {Ad(yeni)}");
    Console.WriteLine($"     {not}");

    // yalniz metraj -> en hafif aday
    var metraj = kapali with { Puan = new PuanAgirliklari(100, 0, 0, 0) };
    // 2026-11-09 kullanici kurali: tek sira montajli aday varken montaji iki sira olan aday geri gecer
    // (mesnette ilave ucuncu siraya iner) - en hafif, tek sira montajlilar arasindan aranir.
    var adaylarM = Bars.MontajAltAdaylari(m, a, 4, bw, pas, etr, caplar, caplar, null, kapali);
    var tekMontaj = adaylarM.Where(x => (x.MontajSira ?? 1) <= 1).ToList();
    var hafif = (tekMontaj.Count > 0 ? tekMontaj : adaylarM).OrderBy(x => x.ToplamAlanMm2).First();
    var sM = Bars.ChooseMontajAlt(m, a, 4, bw, pas, etr, caplar, caplar, null, metraj);
    Dogru($"yalniz metraj en hafif ({m}/{a})",
          sM is { } q && Math.Abs(q.N * (Bars.BarArea(q.MontajCap) + Bars.BarArea(q.AltCap)) - hafif.ToplamAlanMm2) < 1e-6,
          $"{Ad(sM)} vs en hafif {hafif.N}Ø{hafif.MontajCap}/{hafif.AltCap}");

    // yalniz yerlesim -> tek sira varsa tek sira
    var yer = kapali with { Puan = new PuanAgirliklari(0, 100, 0, 0) };
    bool tekSiraVar = Bars.MontajAltAdaylari(m, a, 4, bw, pas, etr, caplar, caplar, null, kapali)
                          .Any(x => Math.Max(x.MontajSira ?? 1, x.AltSira ?? 1) == 1);
    var sY = Bars.ChooseMontajAlt(m, a, 4, bw, pas, etr, caplar, caplar, null, yer);
    if (tekSiraVar)
        Dogru($"yalniz yerlesim tek sira ({m}/{a})", sY is { } z && Math.Max(z.MontajSira ?? 1, z.AltSira ?? 1) == 1);
}

// --- ilave: tek cubuk cezasi ---
var ilaveK = new YerlesimKurali(45, 200) { IlaveGrubu = true, Puan = new PuanAgirliklari() };
var il = Bars.ChooseBars(300, new[] { 14, 16, 20, 22, 25 }, 1, bw, pas, etr, null, 2, null, ilaveK);
Console.WriteLine($"  ilave 3.0 cm2 puanli: {il}");
Dogru("ilave 3 cm2 tek cubuk olmamali (puanli)", il is { } ib && ib.N >= 2, $"{il}");

// --- profil gidis-donus ---
var pr = new Profil("sinama-puan");
var a0 = new Ayarlar { PuanliSecim = true, PuanMetraj = 50, PuanYerlesim = 10, PuanRahatlik = 15, PuanUygulama = 25,
                       IlaveAzAdetTercihi = false };
ProfilAyar.Yaz(pr, a0);
var a1 = ProfilAyar.Oku(pr);
Dogru("profil puanli", a1.PuanliSecim);
Dogru("profil agirliklar", a1.PuanMetraj == 50 && a1.PuanYerlesim == 10 && a1.PuanRahatlik == 15 && a1.PuanUygulama == 25);
Dogru("profil ilave az adet", a1.IlaveAzAdetTercihi == false);
Dogru("kapali profil -> null agirlik", new Ayarlar().PuanAgirliklariEtkin() == null);

// --- ilave az cubuk tercihi (B75, 2026-11-06): 50 cm, montaj 4O20, gerek 2.99 cm2 ---
foreach (bool puanli in new[] { false, true })
foreach (bool azCubuk in new[] { true, false })
{
    var dp = new DesignParams { IlaveCaplar = new() { 14, 16, 20, 22 } };
    dp.Ayarlar.PuanliSecim = puanli;
    dp.Ayarlar.IlaveAzAdetTercihi = azCubuk;
    var ilv = Bars.ChooseBars(299, dp.IlaveCaplar, 1, 500, dp.PaspayiMm, dp.EtriyeCapMm, 14, 2,
                              new[] { (500.0, (4, 20.0)) }, dp.IlaveYerlesimKurali());
    string bek = azCubuk ? "1O20" : "2O14";
    string sec = ilv is { } v ? $"{v.N}O{v.D}" : "-";
    Dogru($"ilave az cubuk={azCubuk} puanli={puanli}", sec == bek, $"{sec}, beklenen {bek}");
}

if (hata.Count == 0)
{
    Console.WriteLine("PUANLAMA: kurallar, secim, uc agirliklar ve profil TUTARLI.");
    return 0;
}
Console.WriteLine("PUANLAMA HATALI:");
foreach (var h in hata) Console.WriteLine("  " + h);
return 1;

static string Ad(MontajAltSel? s) => s is { } x
    ? (x.MontajCap == x.AltCap ? $"{x.N}Ø{x.MontajCap}" : $"{x.N}Ø{x.MontajCap}/{x.N}Ø{x.AltCap}") +
      $" ({Math.Max(x.MontajSira ?? 1, x.AltSira ?? 1)} sira)"
    : "-";
