using KirisDone.Core.Design;
using KirisDone.Core.Model;

// TS 500 PROFILI KILIDI
//
// Yonetmelik sayilari eskiden yedi dosyaya dagilmis const'lardi. Tek yere
// toplandilar; bu sinama, o tasima sirasinda (ve bundan sonraki her
// duzenlemede) TS 500 degerlerinin YERINDEN OYNAMADIGINI dogrular.
//
// Buradaki sagdaki sayilar, tasimadan ONCE kodda duran sayilardir. Biri
// degisiyorsa ya gercekten bilerek degistiriliyordur - o zaman bu dosya da
// guncellenmeli - ya da bir kaza olmustur.

var y = Yonetmelik.TS500;
var hata = new List<string>();

void Esit(string ad, double olan, double olmasiGereken)
{
    if (olan != olmasiGereken)
        hata.Add($"{ad}: {olan} - beklenen {olmasiGereken}");
}

void Yakin(string ad, double olan, double olmasiGereken)
{
    if (Math.Abs(olan - olmasiGereken) > 1e-6)
        hata.Add($"{ad}: {olan} - beklenen {olmasiGereken}");
}

void Metin(string ad, string olan, string olmasiGereken)
{
    if (olan != olmasiGereken)
        hata.Add($"{ad}: {olan} - beklenen {olmasiGereken}");
}

void Dogru(string ad, bool olan, bool olmasiGereken)
{
    if (olan != olmasiGereken)
        hata.Add($"{ad}: {olan} - beklenen {olmasiGereken}");
}

// --- guvenlik formati ---
Dogru("Format malzeme katsayisi", y.Format == GuvenlikFormati.MalzemeKatsayisi, true);
Esit("GammaC", y.GammaC, 1.5);
Esit("GammaS", y.GammaS, 1.15);

// --- boyuna donati oranlari ---
Esit("SurekliUstOran", y.SurekliUstOran, 0.25);
Esit("MesnetAltOran", y.MesnetAltOran, 0.50);
Esit("RoMax", y.RoMax, 0.02);
// 2026-12-27: sabit 0.003 yerine TBDY Denk.(7.8): ro >= 0.8 fctd / fyd
Dogru("RoMinHesapli var", y.RoMinHesapli is not null, true);
Yakin("ro_min C25/S420", y.RoMinEtkin(25, 420), 0.002556);
Yakin("ro_min C30/S420", y.RoMinEtkin(30, 420), 0.002799);
Yakin("ro_min C40/S420", y.RoMinEtkin(40, 420), 0.003233);
Yakin("ro_min C50/S420", y.RoMinEtkin(50, 420), 0.003614);

// --- sarilma ---
Esit("SarilmaKatsayi", y.SarilmaKatsayi, 2.0);
Esit("IlkEtriyeMm", y.IlkEtriyeMm, 50.0);

// --- kesme ---
Esit("VcrKatsayi", y.VcrKatsayi, 0.65);
Esit("VcVcrOrani", y.VcVcrOrani, 0.8);
Esit("VmaxKatsayi", y.VmaxKatsayi, 0.22);
Esit("AsgariKesmeDonatiKatsayi", y.AsgariKesmeDonatiKatsayi, 0.3);
Esit("VmaxKokKatsayi (TBDY 7.4.5.2)", y.VmaxKokKatsayi, 0.85);
Dogru("DepremdeVcSifir (TBDY 7.4.5.3)", y.DepremdeVcSifir, true);
Esit("VcSifirDepremPayi (TBDY 7.4.5.3)", y.VcSifirDepremPayi, 0.5);

// --- madde numaralari: TBDY 2018 metninden okundu (2026-12-27) ---
Metin("Madde.RoMin", y.Madde.RoMin, "TBDY 7.4.2.1");
Metin("Madde.RoMax", y.Madde.RoMax, "TBDY 7.4.2.4");
Metin("Madde.Sarilma", y.Madde.Sarilma, "TBDY 7.4.4");

// --- kapasite kesmesi ---
Esit("MpMrOrani", y.MpMrOrani, 1.4);
Esit("MprAkmaCarpani", y.MprAkmaCarpani, 0.0);

// --- yerlesim ---
Esit("AsgariNetAralikMm", y.AsgariNetAralikMm, 25.0);
Esit("SiraArasiMm", y.SiraArasiMm, 25.0);
Esit("KenetlenmeCap", y.KenetlenmeCap, 40.0);
Esit("BindirmeCap", y.BindirmeCap, 50.0);
Esit("KancaKuyrukCap", y.KancaKuyrukCap, 12.0);

// --- govde ---
Esit("GovdeOran", y.GovdeOran, 0.001);
Esit("GovdeAralikMinMm", y.GovdeAralikMinMm, 150.0);
Esit("GovdeAralikMaxMm", y.GovdeAralikMaxMm, 250.0);
Esit("KisaKirisGovdeOran", y.KisaKirisGovdeOran, 0.30);
Esit("KisaKirisKatsayi", y.KisaKirisKatsayi, 4.0);
Esit("DerinKirisKatsayi", y.DerinKirisKatsayi, 5.0);

// --- turetilmis dayanimlar: C30/S420 ile eski formullerin AYNISI ---
Esit("Fcd(30)", y.Fcd(30.0), 30.0 / 1.5);
Esit("Fyd(420)", y.Fyd(420.0), 420.0 / 1.15);
Esit("Fctd(30)", y.Fctd(30.0), 0.35 * Math.Sqrt(30.0) / 1.5);
Esit("AsgariDonatiAlani(300,540)", y.AsgariDonatiAlani(300, 540, 30, 420),
     0.8 * y.Fctd(30.0) / y.Fyd(420.0) * 300 * 540);

// --- profile bagli varsayilanlar DesignParams'a dogru dusuyor mu ---
var p = new DesignParams();
Dogru("DesignParams varsayilan profili TS 500", ReferenceEquals(p.Yonetmelik, y), true);
Esit("p.SarilmaKatsayi", p.SarilmaKatsayi, 2.0);
Esit("p.KenetlenmeCap", p.KenetlenmeCap, 40.0);
Esit("p.BindirmeCap", p.BindirmeCap, 50.0);
Esit("TbdySurekliUstTaban", DesignParams.TbdySurekliUstTaban, 0.25);
Esit("Bars.MinClearSpacingMm", Bars.MinClearSpacingMm, 25.0);
Esit("BarLayout.KancaKuyrukCap", BarLayout.KancaKuyrukCap, 12.0);
Esit("BarLayout.IlkEtriyeMm", BarLayout.IlkEtriyeMm, 50.0);
Esit("GovdeSecim.GovdeOran", GovdeSecim.GovdeOran, 0.001);
Esit("GovdeSecim.AralikMinMm", GovdeSecim.AralikMinMm, 150.0);
Esit("GovdeSecim.AralikMaxMm", GovdeSecim.AralikMaxMm, 250.0);

// ==================================================================
//  ACI 318 profili - sayilari ve BICIM anahtarlari
// ==================================================================

var a = Yonetmelik.ACI318;

Dogru("ACI dayanim azaltma formati", a.Format == GuvenlikFormati.DayanimAzaltma, true);
Esit("ACI PhiEgilme", a.PhiEgilme, 0.90);
Esit("ACI PhiKesme", a.PhiKesme, 0.75);
Dogru("ACI kesme bicimi", a.KesmeBicimi == KesmeFormu.Aci318, true);
Dogru("ACI depremde Vc sifir", a.DepremdeVcSifir, true);
Esit("ACI Vc=0 icin deprem payi sorulmaz", a.VcSifirDepremPayi, 0.0);
Esit("ACI Vmax kok kolu kapali", a.VmaxKokKatsayi, 0.0);

Esit("ACI SurekliUstOran", a.SurekliUstOran, 0.25);
Esit("ACI MesnetAltOran", a.MesnetAltOran, 0.50);
Esit("ACI RoMax", a.RoMax, 0.025);
Esit("ACI MprAkmaCarpani", a.MprAkmaCarpani, 1.25);
Esit("ACI MpMrOrani kapali", a.MpMrOrani, 0.0);

Esit("ACI AciVcKatsayi", a.AciVcKatsayi, 0.17);
Esit("ACI AciVsUstSinirKatsayi", a.AciVsUstSinirKatsayi, 0.66);
Esit("ACI AciAvMinKokKatsayi", a.AciAvMinKokKatsayi, 0.062);
Esit("ACI AciAvMinTabanKatsayi", a.AciAvMinTabanKatsayi, 0.35);
Esit("ACI Lambda", a.Lambda, 1.0);

Esit("ACI SarilmaAralikDBolen", a.SarilmaAralikDBolen, 4.0);
Esit("ACI SarilmaAralikCapCarpani", a.SarilmaAralikCapCarpani, 6.0);
Esit("ACI SarilmaAralikUstMm", a.SarilmaAralikUstMm, 150.0);

// ACI'de dayanimlar BOLUNMEZ - azaltma sonda phi ile yapilir.
Esit("ACI Fcd(30) = 30", a.Fcd(30.0), 30.0);
Esit("ACI Fyd(420) = 420", a.Fyd(420.0), 420.0);
Esit("ACI Fctd(30) = kok(30)", a.Fctd(30.0), Math.Sqrt(30.0));

// ro_min = max(0.25 kok(f'c), 1.4) / fy  - 9.6.1.2
Dogru("ACI RoMinHesapli var", a.RoMinHesapli is not null, true);
Esit("ACI ro_min (C30/S420)", a.RoMinHesapli!(30.0, 420.0),
     Math.Max(0.25 * Math.Sqrt(30.0), 1.4) / 420.0);

// ld/db - 25.4.2.3, Ø19 ve alti / ustu ayrimi; ust donatida psi_t = 1.3
Esit("ACI ld/db (O16 alt, C30/S420)", a.KenetlenmeHesapli!(30.0, 420.0, 16.0, false),
     420.0 / (2.1 * Math.Sqrt(30.0)));
Esit("ACI ld/db (O25 alt, C30/S420)", a.KenetlenmeHesapli!(30.0, 420.0, 25.0, false),
     420.0 / (1.7 * Math.Sqrt(30.0)));
Esit("ACI ld/db (O25 UST) = 1.3 x alt", a.KenetlenmeHesapli!(30.0, 420.0, 25.0, true),
     1.3 * 420.0 / (1.7 * Math.Sqrt(30.0)));
Esit("ACI bindirme = 1.3 ld", a.BindirmeHesapli!(30.0, 420.0, 25.0, false),
     1.3 * 420.0 / (1.7 * Math.Sqrt(30.0)));
Esit("ACI kenetlenme asgarisi", a.KenetlenmeAsgariMm, 300.0);
Esit("ACI bindirme asgarisi", a.BindirmeAsgariMm, 300.0);
Esit("ACI ro_max S420", a.RoMaxEtkin(420.0), 0.025);
Esit("ACI ro_max S550", a.RoMaxEtkin(550.0), 0.020);
Esit("TS 500 ro_max sinifa bagli degil", y.RoMaxEtkin(550.0), 0.02);
Esit("ACI ln >= 4d kosulu", a.AsgariAciklikDCarpani, 4.0);
Esit("ACI bw >= min(0.3h, 250)", a.AsgariGenislikHOran, 0.30);
Esit("ACI bw taban (mm)", a.AsgariGenislikMm, 250.0);
Dogru("ACI derin kiris h ile olculur", a.DerinKirisYuksekligeGore, true);
Dogru("TS 500 derin kiris d ile olculur", y.DerinKirisYuksekligeGore, false);
Esit("ACI kisa kiris govde kurali kapali", a.KisaKirisGovdeOran, 0.0);
Esit("ACI kisa kiris katsayisi kapali", a.KisaKirisKatsayi, 0.0);
Esit("TS 500 kenetlenme asgarisi yok", y.KenetlenmeAsgariMm, 0.0);

// Sarilma araligi siniri
// ACI 18.6.4.4: min(d/4, 6db, 150).  TBDY 7.4.4: min(h/4, 8db, 150).
Esit("ACI sarilma araligi (d=350, db=14)", a.SarilmaAralikSiniri(350.0, 14.0, 400.0), 84.0);
Esit("ACI sarilma araligi (d=700, db=25)", a.SarilmaAralikSiniri(700.0, 25.0, 800.0), 150.0);
Dogru("ACI olcuyu d ile alir", a.SarilmaAralikYuksekligeGore, false);

Esit("TBDY sarilma araligi (h=400, db=14)", y.SarilmaAralikSiniri(350.0, 14.0, 400.0), 100.0);
Esit("TBDY sarilma araligi (h=800, db=14)", y.SarilmaAralikSiniri(700.0, 14.0, 800.0), 112.0);
Esit("TBDY sarilma araligi (h=800, db=25)", y.SarilmaAralikSiniri(700.0, 25.0, 800.0), 150.0);
Dogru("TBDY olcuyu h ile alir", y.SarilmaAralikYuksekligeGore, true);
Esit("TBDY cap carpani", y.SarilmaAralikCapCarpani, 8.0);
Esit("TBDY aralik ust siniri", y.SarilmaAralikUstMm, 150.0);

// Madde numaralari - ACI kosumunda TBDY yazmamali
Dogru("ACI madde metinlerinde TBDY yok",
      !(a.Madde.RoMin + a.Madde.RoMax + a.Madde.Sarilma + a.Madde.KapasiteKesmesi
        + a.Madde.KesmeUstSinir + a.Madde.Etiket).Contains("TBDY"), true);

if (hata.Count == 0)
{
    Console.WriteLine("Yonetmelik profilleri KILITLI - TS 500 ve ACI 318 sayilari yerinde.");
    return 0;
}

Console.WriteLine("YONETMELIK PROFILI KAYMIS:");
foreach (string h in hata) Console.WriteLine("  " + h);
return 1;
