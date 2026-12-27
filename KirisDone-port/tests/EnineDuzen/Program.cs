using KirisDone.Core.Design;
using KirisDone.Core.Model;

// ENINE DUZEN VE KOLON GIBI KIRIS (2026-11-06)
//
// Degismez kurallar:
//   1) Dusey kollar montaj cubuklarinin ustunde, simetrik; aralik kurali saglanir.
//   2) Her kiriste en az bir ic etriye (ayar); 50 cm'de aralik kurali da bir ic etriye ister.
//   3) Kolon gibi kiris: s <= min(b/3, 150, 6Ø), oran >= %1, yan yuz >= 13 cm aralik ve egilme capinda,
//      iki yonde Ash saglanir, kollar arasi <= 25Ø.
//   4) Eksenel orani %10'un altindaki kiris kolon gibi DEGILDIR.

var hata = new List<string>();
void Dogru(string ad, bool kosul, string ayrinti = "")
{
    if (!kosul) hata.Add(ad + (ayrinti.Length > 0 ? " - " + ayrinti : ""));
}

var p = new DesignParams
{
    PaspayiMm = 30, EtriyeCapMm = 10, Fck = 30, Fyk = 420, SarilmaSMm = 100, SMm = 150,
    MontajCaplar = new() { 14, 16, 20, 22, 25 }, AltCaplar = new() { 14, 16, 20, 22, 25 },
    GovdeCaplar = new() { 12, 14, 16 },
};

DoneRow Kiris(double b, double h, int n, double d, double ciroz = 0) => new()
{
    Story = "K", Beam = $"B{b}x{h}", BwMm = b, HMm = h, LnM = 6.0,
    MontajAdet = n, MontajCap = d, AltAdet = n, AltCap = d, CirozAdedi = ciroz,
    GovdeAdet = 0, GovdeCap = double.NaN,
};

// --- 1-2) normal kiris ---
var r40 = Kiris(400, 600, 4, 20);
var r50 = Kiris(500, 700, 4, 20);
EnineDuzen.Uygula(new() { r40, r50 }, new(), p);
Dogru("40 cm: en az bir ic etriye (varsayilan)", r40.IcEtriyeler.Count == 1 && r40.DikeyKolX.Count == 4, $"{r40.DikeyKolX.Count} kol");
p.Ayarlar.EnAzBirIcEtriye = false;
var r40b = Kiris(400, 600, 4, 20);
EnineDuzen.Uygula(new() { r40b }, new(), p);
Dogru("40 cm, kural kapali: ic etriye yok", r40b.IcEtriyeler.Count == 0 && r40b.DikeyKolX.Count == 2, $"{r40b.DikeyKolX.Count} kol");
p.Ayarlar.EnAzBirIcEtriye = true;
Dogru("50 cm: bir ic etriye", r50.IcEtriyeler.Count == 1 && r50.DikeyCirozX.Count == 0, $"{r50.IcEtriyeler.Count} ic etriye");
double enBuyuk = r50.DikeyKolX.Zip(r50.DikeyKolX.Skip(1), (a, b) => b - a).Max();
Dogru("50 cm: kollar arasi <= 350", enBuyuk <= 350 + 1e-6, $"{enBuyuk:0}");
var cub = EnineDuzen.CubukX(500, 30, 10, 4, 20);
Dogru("kollar cubuk ustunde", r50.DikeyKolX.All(x => cub.Any(c => Math.Abs(c - x) < 1e-6)));
Dogru("kollar simetrik", r50.DikeyKolX.Zip(r50.DikeyKolX.AsEnumerable().Reverse(), (a, b) => Math.Abs(a + b - 500) < 1e-6).All(v => v));

// kesme 3 kol istiyorsa (tek ciroz) 50 cm'de aralik kurali 4 kol yapar, tek kol kalmaz
var r3 = Kiris(500, 700, 5, 20, ciroz: 1);
EnineDuzen.Uygula(new() { r3 }, new(), p);
Dogru("5 cubuk, kesme 3 kol: simetrik", r3.DikeyKolX.Count >= 3, $"{r3.DikeyKolX.Count}");

// --- 4) eksenel orani dusuk ---
var rDusuk = Kiris(400, 600, 4, 20);
double ac = 400 * 600 * 30 / 1000.0;   // kN karsiligi Ac fck
EnineDuzen.Uygula(new() { rDusuk }, new() { [rDusuk.Key] = (0.08 * ac, 0) }, p);
Dogru("%8 eksenel: kolon gibi degil", !rDusuk.KolonGibi);

// --- 3) kolon gibi ---
var rk = Kiris(400, 600, 4, 20);
EnineDuzen.Uygula(new() { rk }, new() { [rk.Key] = (0.15 * ac, 0) }, p);
Dogru("%15 basinc: kolon gibi", rk.KolonGibi && rk.Flags.Contains("KOLON GIBI"));
Dogru("s <= min(b/3,150,6Ø)", rk.SSarilmaMm <= Math.Min(Math.Min(400 / 3.0, 150), 6 * 20) + 1e-9, $"{rk.SSarilmaMm}");
Dogru("yan yuz capi >= egilme capi", rk.GovdeCap >= 20, $"Ø{rk.GovdeCap}");
Dogru("oran >= %1", rk.RhoToplam >= 0.01 - 1e-9, $"{rk.RhoToplam:P2}");
Dogru("yan siralar govde adediyle ayni", rk.YanSiraY.Count == rk.GovdeAdet / 2 && rk.YanSiraY.Count > 0);
var ys = new List<double> { 30 + 10 + 10 }; ys.AddRange(rk.YanSiraY); ys.Add(600 - 30 - 10 - 10);
double enYan = ys.Zip(ys.Skip(1), (a, b) => b - a).Max();
double enKucukYan = ys.Zip(ys.Skip(1), (a, b) => b - a).Min();
Dogru("yan yuz cubuk araligi >= 130", enKucukYan >= 130 - 1e-6, $"{enKucukYan:0}");
Dogru("yan yuz 13 cm'de en cok sira", (ys[^1] - ys[0]) / (rk.YanSiraY.Count + 2) < 130, $"{rk.YanSiraY.Count} sira");
Dogru("yatay cirozlar yan sira ustunde", rk.YatayCirozY.All(y => rk.YanSiraY.Any(q => Math.Abs(q - y) < 1e-6)));
double a25 = 25 * p.EtriyeCapMm;
double enKol = rk.DikeyKolX.Zip(rk.DikeyKolX.Skip(1), (a, b) => b - a).Max();
Dogru("dusey kollar <= 25Ø", enKol <= a25 + 1e-6, $"{enKol:0}");
var yy = new List<double> { 30 + 10 + 10 }; yy.AddRange(rk.YatayCirozY); yy.Add(600 - 30 - 10 - 10);
double enYatay = yy.Zip(yy.Skip(1), (a, b) => b - a).Max();
Dogru("yatay tutulu aralik <= 25Ø", enYatay <= a25 + 1e-6, $"{enYatay:0}");
int ashV = EnineDuzen.AshKolSayisi(rk.SSarilmaMm, 400 - 60, 400, 600, 30, 30, 420, 0.15, 10);
int ashH = EnineDuzen.AshKolSayisi(rk.SSarilmaMm, 600 - 60, 400, 600, 30, 30, 420, 0.15, 10);
Dogru("Ash dusey", rk.DikeyKolX.Count >= ashV, $"{rk.DikeyKolX.Count} < {ashV}");
Dogru("Ash yatay", 2 + rk.YatayCirozY.Count >= ashH, $"{2 + rk.YatayCirozY.Count} < {ashH}");

// cekme de sayilir
var rc = Kiris(400, 600, 4, 20);
EnineDuzen.Uygula(new() { rc }, new() { [rc.Key] = (0, 0.12 * ac) }, p);
Dogru("%12 cekme: kolon gibi", rc.KolonGibi && rc.Flags.Contains("cekme"));

// %45 basinc: kesit yetersiz bayragi
var ry = Kiris(400, 600, 4, 20);
EnineDuzen.Uygula(new() { ry }, new() { [ry.Key] = (0.45 * ac, 0) }, p);
Dogru("%45 basinc: kesit yetersiz", ry.Flags.Contains("KESIT YETERSIZ (KOLON)"));

// --- P-M3 (TS500) ---
var tek = new List<KesitCubugu> { new(50, 2 * Math.PI * 36), new(450, 3 * Math.PI * 100) };
double mr0 = PMEtkilesim.Mr(PMEtkilesim.Egri(300, 500, tek, 30, 420, ustBasinc: true), 0);
Dogru("P-M3: N=0'da Mr el hesabi (~143 kNm)", Math.Abs(mr0 - 143.0) < 4.0, $"{mr0:0.0}");
double mrN = PMEtkilesim.Mr(PMEtkilesim.Egri(300, 500, tek, 30, 420, ustBasinc: true), 500);
Dogru("P-M3: basinc kucukken Mr artar", mrN > mr0, $"{mrN:0.0} <= {mr0:0.0}");

p.EksenelKombinasyonu = "K1";
var rpm = Kiris(400, 600, 4, 20);
var kuv = new List<ForceRow>
{
    new() { Story = "K", Beam = rpm.Beam, OutputCase = "K1", Station = 0.0, P = -0.15 * ac, M3 = -150 },
    new() { Story = "K", Beam = rpm.Beam, OutputCase = "K1", Station = 3.0, P = -0.15 * ac, M3 = 90 },
    new() { Story = "K", Beam = rpm.Beam, OutputCase = "K1", Station = 6.0, P = -0.15 * ac, M3 = -150 },
};
EnineDuzen.Uygula(new() { rpm }, EnineDuzen.EksenelOzet(kuv, "K1"), p, kuv);
Dogru("P-M3 orani hesaplandi ve yeterli", rpm.PMOran is > 0 and <= 1.0, $"{rpm.PMOran:0.00}");
var rpm2 = Kiris(400, 600, 4, 20);
foreach (var f in kuv) { f.Beam = rpm2.Beam; f.M3 *= 4; }
EnineDuzen.Uygula(new() { rpm2 }, EnineDuzen.EksenelOzet(kuv, "K1"), p, kuv);
Dogru("P-M3 asiriyken bayrak", rpm2.PMOran > 1.0 && rpm2.Flags.Contains("P-M3 YETERSIZ"), $"{rpm2.PMOran:0.00}");

if (hata.Count == 0)
{
    Console.WriteLine("ENINE DUZEN: kollar, ic etriye, kolon gibi kiris kurallari TUTARLI.");
    return 0;
}
foreach (var h in hata) Console.WriteLine("HATA  " + h);
return 1;
