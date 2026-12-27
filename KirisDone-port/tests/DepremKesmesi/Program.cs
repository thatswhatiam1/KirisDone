using KirisDone.Core.Design;
using KirisDone.Core.Model;
using KirisDone.Core.Shear;

// DEPREMLI KESME KURALLARI - TBDY 2018 7.4.5.2 ve 7.4.5.3 (2026-12-27)
//
//   7.4.5.2  Ve <= Vr  ve  Ve <= 0.85 bw d kok(fck)   (TS 500'un 0.22 fcd siniri da kalir)
//   7.4.5.3  Sarilma bolgesinde, yalniz depremden gelen kesme depremli durumdaki toplam
//            kesmenin YARISINDAN buyukse Vc = 0.
//
// Beklenen sayilar elle: bw = 300, h = 600, paspayi 30, etriye O10 -> d = 600 - 30 - 20 = 550.
//   C30: fctd = 0.35 kok30 / 1.5 = 1.27802 ; Vc = 0.8 x 0.65 x fctd x 300 x 550 = 109.654 kN
//   2 kol O10 / 100, S420: Vw = 157.0796 x 365.2174 x 550 / 100 = 315.525 kN

var hata = new List<string>();
void Yakin(string ad, double olan, double beklenen, double pay = 0.01)
{
    if (!(Math.Abs(olan - beklenen) <= pay)) hata.Add($"{ad}: {olan} - beklenen {beklenen}");
}
void Dogru(string ad, bool kosul) { if (!kosul) hata.Add(ad); }

var ts = Yonetmelik.TS500;
const double bw = 300, d = 550, Vc30 = 109.654, Vw2 = 315.525;

// ------------------------------------------------------------ 1) ust sinir (7.4.5.2)
double Vmax(double fck) => ShearCore.AxisCheck(100, fck, 420, bw, d, 10, 2, 100, ts).VmaxKN;
Yakin("C30 Vmax = 0.22 fcd bw d", Vmax(30), 0.22 * 20 * bw * d / 1000);
Yakin("C40 Vmax = 0.85 kok(fck) bw d", Vmax(40), 0.85 * Math.Sqrt(40) * bw * d / 1000);
Yakin("C50 Vmax = 0.85 kok(fck) bw d", Vmax(50), 0.85 * Math.Sqrt(50) * bw * d / 1000);

// Kol onerisi de ayni siniri kullanmali: C50, Ve = 1100 kN iki sinirin ARASINDA (992 / 1210).
Dogru("C50 Ve=1100: kol sayisi sonsuz (kesit yetersiz) olmali",
      double.IsInfinity(ShearCore.RequiredKolSayisi(1100, 50, 420, bw, d, 10, 100, 2, ts)));

// ------------------------------------------------------------ 2) Vc = 0 (7.4.5.3)
var a0 = ShearCore.AxisCheck(100, 30, 420, bw, d, 10, 2, 100, ts, vcSifir: true);
var a1 = ShearCore.AxisCheck(100, 30, 420, bw, d, 10, 2, 100, ts, vcSifir: false);
Yakin("Vc=0 iken Vc", a0.VcKN, 0);
Yakin("Vc=0 iken Vr = Vw", a0.VrKN, Vw2);
Yakin("Vc=0 iken Vcr aynen raporlanir", a0.VcrKN, Vc30 / 0.8);
Yakin("Vc hesaba katilirken Vr", a1.VrKN, Vc30 + Vw2);
// Ve = 400: Vc ile 2 kol yeter (425), Vc = 0 ile 3 kol gerekir (315 < 400 <= 473)
Yakin("Ve=400 Vc'li kol", ShearCore.RequiredKolSayisi(400, 30, 420, bw, d, 10, 100, 2, ts, vcSifir: false), 2);
Yakin("Ve=400 Vc=0 kol", ShearCore.RequiredKolSayisi(400, 30, 420, bw, d, 10, 100, 2, ts, vcSifir: true), 3);

// ------------------------------------------------------------ 3) deprem payi olcusu
ForceRow F(string komb, double x, double v, string kiris = "B1") =>
    new() { Story = "S", Beam = kiris, OutputCase = komb, Station = x, V2 = v };
bool Pay(ForceRow[] kesme, ForceRow[]? dusey, double x = 0) =>
    kesme.Where(f => f.Station == x).Any(f =>
        DepremPayi.Kur(kesme, dusey, dusey == null ? "" : "G", ts.VcSifirDepremPayi).Baskin("S", "B1", x, f.V2));

Dogru("± cift, Vg=100 VE=60 -> pay 0.375, Vc kalir",
      !Pay(new[] { F("E", 0, 160), F("E", 0, 40) }, new[] { F("G", 0, 100) }));
Dogru("± cift, Vg=100 VE=140 -> pay 0.58, Vc = 0",
      Pay(new[] { F("E", 0, 240), F("E", 0, -40) }, new[] { F("G", 0, 100) }));
Dogru("± iki ayri kombinasyon da cifttir",
      Pay(new[] { F("E+", 0, 240), F("E-", 0, -40) }, new[] { F("G", 0, 100) }));
Dogru("tek yonlu, V=240 dusey=100 -> VE=140, Vc = 0",
      Pay(new[] { F("E", 0, 240) }, new[] { F("G", 0, 100) }));
Dogru("tek yonlu, V=160 dusey=100 -> VE=60, Vc kalir",
      !Pay(new[] { F("E", 0, 160) }, new[] { F("G", 0, 100) }));
Dogru("ters isaret, V=-160 dusey=100 -> VE=260, Vc = 0",
      Pay(new[] { F("E", 0, -160) }, new[] { F("G", 0, 100) }));
Dogru("dusey 1.4G+1.6Q secilmis, V=100 < 160: deprem kesmeyi buyutmuyor, Vc kalir",
      !Pay(new[] { F("E", 0, 100) }, new[] { F("G", 0, 160) }));
Dogru("ayni satir hem kesme hem dusey (yalniz dusey yuk) -> Vc kalir",
      !Pay(new[] { F("G", 0, 160) }, new[] { F("G", 0, 160) }));
Dogru("dusey kombinasyon secilmedi -> bilinmiyor, guvenli taraf Vc = 0",
      Pay(new[] { F("E", 0, 160), F("E", 0, 140) }, null));
Dogru("dusey kombinasyonda bu kiris yok -> guvenli taraf Vc = 0",
      Pay(new[] { F("E", 0, 160), F("E", 0, 140) }, new[] { F("G", 0, 100, "B2") }));

// Eleman siniri: ETABS ayni istasyona iki eleman icin iki satir yazar (tekil yuk altinda V2 atlar).
// 0.5 m'de sol eleman 320/280, sag eleman -30/-70: iki yanda da VE = 20, deprem baskin DEGIL.
var bolunmus = new[]
{
    F("E", 0, 330), F("E", 0.5, 320), F("E", 0.5, -30), F("E", 4, -40),     // Max kosusu
    F("E", 0, 290), F("E", 0.5, 280), F("E", 0.5, -70), F("E", 4, -80),     // Min kosusu
};
var bolunmusG = new[] { F("G", 0, 310), F("G", 0.5, 300), F("G", 0.5, -50), F("G", 4, -60) };
Dogru("eleman sinirinda tekil yuk atlamasi deprem sanilmamali", !Pay(bolunmus, bolunmusG, 0.5));
// Sagdaki elemanda deprem baskin (-50 ± 90), soldakinde degil (300 ± 20): karar satira gore.
var ayri = new[] { F("E", 0.5, 320), F("E", 0.5, 40), F("E", 4, 50), F("E", 0.5, 280), F("E", 0.5, -140), F("E", 4, -130) };
var payAyri = DepremPayi.Kur(ayri, bolunmusG, "G", ts.VcSifirDepremPayi);
Dogru("eleman siniri: sol elemanin satirinda Vc kalir", !payAyri.Baskin("S", "B1", 0.5, 320));
Dogru("eleman siniri: sag elemanin satirinda Vc = 0", payAyri.Baskin("S", "B1", 0.5, -140));

// ------------------------------------------------------------ 4) ciroz tasarimi
// 5 m kiris, h = 600 -> sarilma 1.2 m. Uclarda V = 400.
var kesit = new List<SectionDim> { new() { Story = "S", Beam = "B1", BwMm = bw, HMm = 600 } };
DesignParams P(double fck = 30) => new()
{
    Fck = fck, Fyk = 420, PaspayiMm = 30, EtriyeCapMm = 10, SarilmaSMm = 100, SMm = 150,
    EtriyeKolSayisi = 2, DisEtriyeAdedi = 0, DuseyKombinasyon = "G", KesmeKombinasyonu = "E",
};
ForceRow[] Dusey(double v) => new[] { F("G", 0, v), F("G", 2.5, 0), F("G", 5, -v) };
ForceRow[] Deprem(double vg, double ve) => new[]
{
    F("E", 0, vg + ve), F("E", 2.5, ve), F("E", 5, -vg + ve),
    F("E", 0, vg - ve), F("E", 2.5, -ve), F("E", 5, -vg - ve),
};
DepremPayi PayKur(ForceRow[] e, ForceRow[] g) => DepremPayi.Kur(e, g, "G", ts.VcSifirDepremPayi);
double Ciroz(double vg, double ve) =>
    ShearDesign.DesignCiroz(Deprem(vg, ve), kesit, P(), PayKur(Deprem(vg, ve), Dusey(vg)))[0].CirozKesme;
Yakin("dusey baskin (300 + 100): ciroz 0", Ciroz(300, 100), 0);
Yakin("deprem baskin (100 + 300): ciroz 1", Ciroz(100, 300), 1);
Yakin("pay bilgisi verilmezse guvenli taraf: ciroz 1",
      ShearDesign.DesignCiroz(Deprem(300, 100), kesit, P())[0].CirozKesme, 1);

// Yalniz ORTA bolgede deprem baskin: sarilma kurali ciroz istememeli (orta bolgede Vc kalir).
Yakin("orta bolgede deprem baskin olmasi ciroz getirmez", Ciroz(395, 5), 0);

// ------------------------------------------------------------ 5) tahkik satirlari
(List<ShearRow> Detay, List<ShearRow> Ozet) Tahkik(ForceRow[] e, ForceRow[] g, DesignParams p, double ciroz = 0)
{
    var done = new List<DoneRow> { new() { Story = "S", Beam = "B1", HMm = 600, CirozAdedi = ciroz,
                                           MontajCap = 20, AltCap = 20 } };
    var (det, oz, _) = ShearDesign.CheckShear(e, kesit, done, p, PayKur(e, g));
    return (det, oz);
}
var (det, oz) = Tahkik(Deprem(100, 300), Dusey(100), P());
ShearRow Bolge(List<ShearRow> l, string z) => l.First(r => r.Zone == z);
Yakin("sarilma bolgesi Vc", Bolge(oz, "i").V2VcKN, 0);
Dogru("sarilma satirinda VcSifir isareti", Bolge(oz, "i").VcSifir);
Yakin("orta bolgede Vc kalir", Bolge(oz, "middle").V2VcKN, Vc30);
Dogru("orta bolge satirinda VcSifir isareti yok", !Bolge(oz, "middle").VcSifir);
Dogru("Vc=0 iken 400 > 315: kapasite yetersiz", !Bolge(oz, "i").V2KapasiteOk);
Yakin("onerilen kol da Vc=0 ile", Bolge(oz, "i").OnerilenKolSayisi, 3);
Dogru("dusey baskinken ayni kesme yeterli", Bolge(Tahkik(Deprem(300, 100), Dusey(300), P()).Ozet, "i").V2KapasiteOk);

// Ust sinir uyarisi hangi maddenin belirledigini yazmali.
string UstUyari(double fck, double v) => string.Join(" ",
    ShearDesign.KesmeUyarilari(Tahkik(Deprem(100, v - 100), Dusey(100), P(fck), 6).Ozet, 150, ts).SelectMany(k => k.Value));
Dogru("C30 ust sinir: TS500 8.7", UstUyari(30, 800).Contains("Vmax ASILDI") && UstUyari(30, 800).Contains("TS500 8.7"));
Dogru("C50 ust sinir: TBDY 7.4.5.2", UstUyari(50, 1100).Contains("Vmax ASILDI") && UstUyari(50, 1100).Contains("TBDY 7.4.5.2"));

// ------------------------------------------------------------ 6) kapasite tablosu
// Yuzde dusey baskin (Vc var, V = 400), 1.0 m iceride deprem baskin (Vc = 0, V = 300). Saglanan:
// yuzde 425 >= 400, iceride 315 >= 300 -> kiris YETERLI. Yuzun kesmesi iceridekinin Vr'siyle
// karsilastirilirsa (400 > 315) yanlis "KESME YETERSIZ" cikar.
var e6 = new[] { F("E", 0, 400), F("E", 1, 300), F("E", 2.5, 100), F("E", 5, -380),
                 F("E", 0, 200), F("E", 1, -20), F("E", 2.5, -100), F("E", 5, -200) };
var g6 = new[] { F("G", 0, 300), F("G", 1, 140), F("G", 2.5, 0), F("G", 5, -290) };
var (det6, oz6) = Tahkik(e6, g6, P());
Dogru("6: yuz Vc'li, 1 m Vc=0", !det6.First(r => r.Station == 0).VcSifir && det6.First(r => r.Station == 1).VcSifir);
Dogru("6: butun satirlar yeterli", det6.All(r => r.V2KapasiteOk));
Yakin("6: tasarim kesmesinin Vr'si kendi satirindan", Capacity.VrTasarim(det6)[("S", "B1")], Vc30 + Vw2);
Yakin("6: Mp'den gelen Ve icin en kucuk uc Vr'si", Capacity.VrByBeam(oz6)[("S", "B1")], Vw2);

// ------------------------------------------------------------ 7) ACI degismedi
var aci = Yonetmelik.ACI318;
Yakin("ACI sarilma Vc = 0", ShearCore.AxisCheck(100, 30, 420, bw, d, 10, 2, 100, aci, vcSifir: true).VcKN, 0);
Yakin("ACI pay sorulmaz (hep Vc = 0)", aci.VcSifirDepremPayi, 0);

// ------------------------------------------------------------ 8) 2h sinirindaki ara deger
// Zarf kombinasyonu Max ve Min satirlarini AYNI adla, pes pese yazar. h = 600 -> sinirlar 1.2 ve 4.8 m.
//   Max 200 -> 0 -> 0      : 1.2'de 120, 4.8'de 0
//   Min -20 -> -100 -> -100: 1.2'de -52, 4.8'de -100
var h600 = new[] { new SectionDim { Story = "S", Beam = "B1", BwMm = bw, HMm = 600 } };
double[] Eklenen(params ForceRow[] f) =>
    ShearCore.BolgeSiniriEkle(f, h600, 2).Skip(f.Length).Select(r => Math.Round(r.V2)).OrderBy(v => v).ToArray();
void Ayni(string ad, double[] olan, params double[] beklenen)
{
    if (!olan.SequenceEqual(beklenen)) hata.Add($"{ad}: [{string.Join(", ", olan)}] - beklenen [{string.Join(", ", beklenen)}]");
}
var zMax = new[] { F("Z", 0, 200), F("Z", 3, 0), F("Z", 6, 0) };
var zMin = new[] { F("Z", 0, -20), F("Z", 3, -100), F("Z", 6, -100) };
Ayni("8: Max ve Min ayri ayri ara deger alir", Eklenen(zMax.Concat(zMin).ToArray()), -100, -52, 0, 120);
Ayni("8: tek satir dizisi", Eklenen(zMax), 0, 120);
// Istasyon sinirin sarilma tarafinda (1 mm'den yakin, proje-A 4th/B231) ya da tam ustunde ise o
// satir i / j bolgesine sayilir; orta bolge siniri gormek icin yine noktaya muhtactir.
Ayni("8: istasyon sinirdan 0.7 mm once",
     Eklenen(F("Z", 0, 200), F("Z", 1.1993, 120), F("Z", 4.8007, -100), F("Z", 6, -200)), -100, 120);
Ayni("8: istasyon tam sinirda",
     Eklenen(F("Z", 0, 200), F("Z", 1.2, 120), F("Z", 4.8, -100), F("Z", 6, -200)), -100, 120);
// Eleman sinirinda (2 m, tekil yuk) istasyon iki kez yazilir: 200 -> 160 | 60 -> -20
Ayni("8: eleman siniri", Eklenen(F("Z", 0, 200), F("Z", 2, 160), F("Z", 2, 60), F("Z", 6, -20)), 4, 176);

if (hata.Count == 0)
{
    Console.WriteLine("DEPREM KESMESI: 7.4.5.2 ust siniri, 7.4.5.3 Vc = 0, ciroz, tahkik, uyari ve 2h siniri TUTARLI.");
    return 0;
}
Console.WriteLine("DEPREM KESMESI HATALI:");
foreach (var h in hata) Console.WriteLine("  " + h);
return 1;
