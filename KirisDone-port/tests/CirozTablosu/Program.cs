using KirisDone.Core.Model;
using KirisDone.Core.Shear;

// CIROZ GENISLIK TABLOSU
//
// Kullanici (2026-10-10): "done programinin ciroz verme algoritmasi kontrol
// edilmeli cok veriyor, 3. sayfadaki check isaretleri sorunlu olabilir".
//
// Bulunan: done secimi tabloyu kullaniyordu ama kesme tarafi (DesignCiroz,
// kesme tahkiki) gomulu kurali (70 cm'de 4, her +10 cm'de +1) SABIT
// ekliyordu. Tablo 70 cm'e 2 dese de kirise 4 gidiyor, ustune yanlis
// "CIROZ KESMEDEN GELDI" bayragi cikiyordu. Tablo yalniz artirabiliyordu.
//
// Degismez kural: kesme ihtiyaci dusukse ciroz = genislik tabani (tablo
// aciksa tablo, degilse gomulu kural); kesme yuksekse kesme belirler.

var hata = new List<string>();

DesignParams Param(bool tabloAcik, params (double Bw, int Adet)[] bantlar)
{
    var p = new DesignParams { Fck = 30, Fyk = 420, PaspayiMm = 30, EtriyeCapMm = 10,
                               SarilmaSMm = 100, EtriyeKolSayisi = 2, DisEtriyeAdedi = 0 };
    p.Ayarlar.CirozTablosuAcik = tabloAcik;
    if (bantlar.Length > 0)
        p.Ayarlar.CirozTablosu = bantlar.Select(b => new CirozBandi { BwCm = b.Bw, Adet = b.Adet }).ToList();
    return p;
}

// Uc kiris, h = 60: 50, 70, 80 cm genislik; kesme DUSUK (20 kN).
var kesitler = new List<SectionDim>
{
    new() { Story = "S", Beam = "B50", BwMm = 500, HMm = 600 },
    new() { Story = "S", Beam = "B70", BwMm = 700, HMm = 600 },
    new() { Story = "S", Beam = "B80", BwMm = 800, HMm = 600 },
};

List<ForceRow> Kuvvet(double v) => kesitler.SelectMany(k => new[]
{
    new ForceRow { Story = "S", Beam = k.Beam, OutputCase = "C", Station = 0.0, V2 = v },
    new ForceRow { Story = "S", Beam = k.Beam, OutputCase = "C", Station = 5.0, V2 = -v },
}).ToList();

Dictionary<string, double> Ciroz(DesignParams p, double v) =>
    ShearDesign.DesignCiroz(Kuvvet(v), kesitler, p).ToDictionary(c => c.Beam, c => c.CirozKesme);

void Bekle(string senaryo, Dictionary<string, double> olan, string kiris, double beklenen)
{
    if (olan[kiris] != beklenen)
        hata.Add($"{senaryo}: {kiris} ciroz {olan[kiris]} - beklenen {beklenen}");
}

// 1) Tik KAPALI: gomulu kural.
var c1 = Ciroz(Param(false), 20);
Bekle("tik kapali", c1, "B50", 0); Bekle("tik kapali", c1, "B70", 4); Bekle("tik kapali", c1, "B80", 5);

// 2) Tik ACIK, tablo AZALTIYOR (70:2, 80:2) - hatanin ta kendisi.
var p2 = Param(true, (70, 2), (80, 2));
var c2 = Ciroz(p2, 20);
Bekle("tablo azaltir", c2, "B50", 0); Bekle("tablo azaltir", c2, "B70", 2); Bekle("tablo azaltir", c2, "B80", 2);

// 3) Tik ACIK, tablo ARTIRIYOR (50:1, 70:6).
var c3 = Ciroz(Param(true, (50, 1), (70, 6)), 20);
Bekle("tablo artirir", c3, "B50", 1); Bekle("tablo artirir", c3, "B70", 6); Bekle("tablo artirir", c3, "B80", 6);

// 4) Kesme YUKSEK: tablo ne derse desin kesme belirler (tabandan buyuk olmali).
//    (70/80'lik kiriste 2 kol + 2 ciroz ~860 kN tasir; 1200 kN ile asilir.)
var c4a = Ciroz(p2, 700);
if (!(c4a["B50"] > 0)) hata.Add($"yuksek kesme: B50 ciroz {c4a["B50"]} - 0'in USTUNDE olmaliydi");
var c4b = Ciroz(p2, 1200);
foreach (var k in new[] { "B70", "B80" })
    if (!(c4b[k] > 2))
        hata.Add($"yuksek kesme: {k} ciroz {c4b[k]} - tablo tabani 2'nin USTUNDE olmaliydi");

// 5) Kesme tahkiki ayni tabani kullanmali (CirozMinGerekli) - tablo 70:2 iken
//    2 ciroz koyulan 70'lik kiris "ciroz eksik" sayilmamali.
var done = kesitler.Select(k => new DoneRow { Story = "S", Beam = k.Beam, HMm = k.HMm,
                                              CirozAdedi = c2[k.Beam] }).ToList();
var (_, ozet, _) = ShearDesign.CheckShear(Kuvvet(20), kesitler, done, p2);
foreach (var r in ozet)
{
    double taban = p2.Ayarlar.ZorunluCiroz(r.BwMm);
    if (r.CirozMinGerekli != taban)
        hata.Add($"kesme tahkiki: {r.Beam} CirozMinGerekli {r.CirozMinGerekli} - tablo {taban}");
    if (!r.CirozAralikOk)
        hata.Add($"kesme tahkiki: {r.Beam} tabloya uyan ciroz EKSIK sayildi");
}
if (ozet.Count == 0) hata.Add("kesme tahkiki ozet bos");

if (hata.Count == 0)
{
    Console.WriteLine("CIROZ TABLOSU: tik kapali/acik, artirma/azaltma ve kesme tahkiki TUTARLI.");
    return 0;
}
Console.WriteLine("CIROZ TABLOSU HATALI:");
foreach (var h in hata) Console.WriteLine("  " + h);
return 1;
