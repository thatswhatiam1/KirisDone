using System.Globalization;
using System.Reflection;
using System.Text;
using KirisDone.Core;
using KirisDone.Core.Design;
using KirisDone.Core.Io;
using KirisDone.Core.Model;
using KirisDone.Ui;

// ======================================================================
//  ÇIKTI ÇAKIŞTIRMA
//
//  Kullanıcının gördüğü SON değer her yerde aynı mı?
//
//  Kullanıcı kuralı (2026-09-11): "her zaman kullanıcının göreceği son
//  değer hem 2. sayfada hem açılım DXF'de hem done DXF'de hem de Excel ve
//  CSV çıktılarında aynı olmalı."
//
//  Bu sınama tasarımın DOĞRU olup olmadığına bakmaz - BAGIMSIZ-DENETIM.py
//  ona bakıyor. Buradaki tek soru: aynı kiriş için farklı dosyalarda aynı
//  donatı mı yazıyor?
//
//  Karşılaştırılan altı aile:
//    1. "Done Düzenle" sayfasının gösterdiği satırlar   -> REFERANS
//    2. done-listesi.xlsx  (Done sayfası)
//    3. kiris done ciktilari.xlsx  (Revit)
//    4. csv\donatilar.csv  - açıklığın ORTASINDAN geçen çubuklar toplanır
//    5. DONE_*.dxf  - kiriş etiketi altındaki MONTAJ/ALT/GOVDE yazıları
//    6. kirdet\*.csv  - kat basina, dizi dizi; adlar sirayla verilir
//
//  4 numara neden toplama: sürekli dizide 4 çubuk, bindirmeler aynı yere
//  gelmesin diye iki ayrı zincire bölünüyor ve açılımda "2Ø14" olarak
//  görünüyor. Tek bir satıra bakmak yanlış alarm verir; açıklığın
//  ortasından geçen bütün grupların TOPLAMI doğru sayıyı verir.
// ======================================================================

const BindingFlags OZEL = BindingFlags.NonPublic | BindingFlags.Instance;

string girdi = args.FirstOrDefault(x => !x.StartsWith("--"))
    ?? @"ornek-girdi.xlsx";

string kokDizin = Path.Combine(Path.GetTempPath(), "kirisdone-cakistirma");
Directory.CreateDirectory(kokDizin);

if (!File.Exists(girdi))
{
    Console.WriteLine($"Girdi bulunamadi: {girdi}");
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
tPencere.GetMethod("KombinasyonAyarla")?.Invoke(pencere, new object[] { "UDConS2", "UDConS4" });
var tablolar = kaynak.Yukle(_ => { });

// Adet kurallari artik TAM GENISLIGE yazılıyor, aralık yok. O yüzden
// kurallar modelde gerçekten bulunan genişliklerden üretiliyor - böylece
// sınama hangi dosyayla çalıştırılırsa çalıştırılsın gerçekten kısıtlıyor.
var modelGenislikleri = KirisDone.Core.Io.KesitTarama.GenislikleriBul(tablolar);
Console.WriteLine("Modeldeki kesit genislikleri: "
    + string.Join(", ", modelGenislikleri) + " cm");
Console.WriteLine($"Kesit tanim tablosu: {tablolar.FrameSections.Count} kesit");

// HAFIF TARAMA, tam okumayla AYNI genislikleri vermeli. Ayarlar sayfasi
// artik butun export'u degil yalniz kesit tablolarini okuyor; iki yolun
// ayni sonucu verdigi burada dogrulaniyor.
{
    var saat = System.Diagnostics.Stopwatch.StartNew();
    using var kaynak2 = new KirisDone.Core.Io.XlsxTabloKaynagi(girdi);
    var hafif = KirisDone.Core.Io.FlexLoader.GenislikleriTara(kaynak2);
    saat.Stop();

    Console.WriteLine($"Hafif tarama: {string.Join(", ", hafif)} cm  "
        + $"({saat.ElapsedMilliseconds} ms)");

    if (!hafif.SequenceEqual(modelGenislikleri))
    {
        Console.WriteLine("  HATA: hafif tarama tam okumadan FARKLI sonuc verdi.");
        return 1;
    }
}

foreach (string u in tablolar.Warnings.Where(x => x.Contains("TANIM") || x.Contains("tanim")))
    Console.WriteLine("  UYARI: " + u);

List<MontajAdetKurali> Kurallar(params int[] adetler)
    => modelGenislikleri
        .SelectMany(bw => adetler.Select(x => new MontajAdetKurali { BwCm = bw, Adet = x }))
        .ToList();

// Senaryolar: kullanicinin tik bilesimleri.
var senaryolar = new (string Ad, Action<Ayarlar> Ayar)[]
{
    ("varsayilan", _ => { }),
    ("montaj surekli", a => a.MontajSurekli = true),
    ("alt surekli", a => a.AltDonatiSurekli = true),
    ("ikisi surekli", a => { a.AltDonatiSurekli = true; a.MontajSurekli = true; }),
    ("cift adet", a => a.AdetCiftOlsun = true),
    ("esitlik kapali", a => a.MontajAltEsit = false),
    ("ikisi surekli + cift adet",
        a => { a.AltDonatiSurekli = true; a.MontajSurekli = true; a.AdetCiftOlsun = true; }),

    // Kullanicinin 2026-09-11'de bildirdigi bilesim: montaj surekli +
    // esitlik + izin verilen adet listesi. Uc kural birbirinin adedini
    // degistiriyor, oncelik sirasi burada sinaniyor.
    ("adet listesi + montaj surekli + esitlik", a =>
    {
        a.MontajSurekli = true;
        a.MontajAltEsit = true;
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = Kurallar(4, 6, 8);
    }),

    ("adet listesi + ikisi surekli + esitlik", a =>
    {
        a.AltDonatiSurekli = true;
        a.MontajSurekli = true;
        a.MontajAltEsit = true;
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = Kurallar(4, 6, 8);
    }),

    // Tek bir adet yazilmis hali - listenin en dar kullanimi.
    ("tek adet listesi (6) + montaj surekli + esitlik", a =>
    {
        a.MontajSurekli = true;
        a.MontajAltEsit = true;
        a.MontajTabaniAcik = true;
        a.MontajAdetleri = Kurallar(6);
    }),
};

int toplamSorun = 0;

foreach (var (ad, ayar) in senaryolar)
{
    Console.WriteLine();
    Console.WriteLine(new string('=', 70));
    Console.WriteLine($"SENARYO: {ad}");
    Console.WriteLine(new string('=', 70));

    object tuple = tPencere.GetMethod("AyarlariOku", OZEL)!.Invoke(pencere, null)!;
    var p = (DesignParams)tuple.GetType().GetField("Item1")!.GetValue(tuple)!;
    ayar(p.Ayarlar);

    var sonuc = Pipeline.Calistir(tablolar, p, new SessizKarar());

    string dizin = Path.Combine(kokDizin, ad.Replace(' ', '-').Replace('+', '_'));
    if (Directory.Exists(dizin)) Directory.Delete(dizin, true);
    Directory.CreateDirectory(dizin);

    // Arayuzun KENDI yazma yolu - cikti nasil uretiliyorsa oyle uretilsin.
    tPencere.GetMethod("CiktilariYazToplu",
        BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Public)!
        .Invoke(pencere, new object[] { sonuc, tablolar, dizin, true, true });

    // 2. sayfayi gercekten doldur; referans ORADAN okunur.
    var duzenle = (Control)tPencere.GetField("_duzenle", OZEL)!.GetValue(pencere)!;
    var secimler = tPencere.GetField("_elleSecimler", OZEL)!.GetValue(pencere)!;
    duzenle.GetType().GetMethod("Doldur")!
        .Invoke(duzenle, new[] { sonuc.Done, (object)p, secimler });
    Application.DoEvents();

    toplamSorun += Denetle(duzenle, sonuc.Done, dizin, p);
}

Console.WriteLine();
Console.WriteLine(new string('=', 70));
Console.WriteLine(toplamSorun == 0
    ? "BUTUN SENARYOLARDA CIKTILAR BIREBIR TUTUYOR."
    : $"TOPLAM {toplamSorun} UYUSMAZLIK");
Console.WriteLine(new string('=', 70));

pencere.Close();
return toplamSorun == 0 ? 0 : 1;

// ======================================================================

int Denetle(Control panel, List<DoneRow> done, string dizin, DesignParams p)
{
    var sorun = new Dictionary<string, int>();
    var ornek = new Dictionary<string, List<string>>();

    void Bul(string baslik, string kim, string ayrinti)
    {
        sorun[baslik] = sorun.GetValueOrDefault(baslik) + 1;
        if (!ornek.TryGetValue(baslik, out var l)) ornek[baslik] = l = new List<string>();
        if (l.Count < 3) l.Add($"{kim}: {ayrinti}");
    }

    static string Yaz(double adet, double cap)
        => double.IsNaN(adet) || double.IsNaN(cap) || (int)adet == 0
            ? "" : $"{(int)adet}x{(int)cap}";

    // --- 1) REFERANS: 2. sayfanin gosterdigi satirlar ---
    var panelSatir = (System.Collections.IEnumerable)panel.GetType()
        .GetField("_tumu", OZEL)!.GetValue(panel)!;

    var referans = new Dictionary<(string, string), DoneRow>();
    foreach (var o in panelSatir)
        if (o is DoneRow r) referans[(r.Story, r.Beam)] = r;

    Console.WriteLine($"2. sayfa: {referans.Count} kiris");

    // Panel ile pipeline ayni nesneleri mi gosteriyor?
    foreach (var r in done)
    {
        if (!referans.TryGetValue((r.Story, r.Beam), out var pr))
        {
            Bul("2. sayfada kiris yok", $"{r.Story}/{r.Beam}", "panelde bulunamadi");
            continue;
        }

        if (!ReferenceEquals(pr, r) &&
            (pr.MontajAdet != r.MontajAdet || pr.MontajCap != r.MontajCap
             || pr.AltAdet != r.AltAdet || pr.AltCap != r.AltCap))
            Bul("2. sayfa != pipeline", $"{r.Story}/{r.Beam}",
                $"panel {Yaz(pr.MontajAdet, pr.MontajCap)} / pipeline {Yaz(r.MontajAdet, r.MontajCap)}");
    }

    // --- 2) done-listesi.xlsx ---
    var excel = XlsxOku(Path.Combine(dizin, "done-listesi.xlsx"), "Done");
    if (excel.Count > 0)
    {
        var ix = excel[0].Select((a, i) => (a, i)).ToDictionary(x => x.a, x => x.i);

        foreach (var satir in excel.Skip(1))
        {
            var anahtar = (Hucre(satir, ix, "Story"), Hucre(satir, ix, "Beam"));
            if (!referans.TryGetValue(anahtar, out var r)) continue;

            void Kiyas(string ad, string sutunAdet, string sutunCap, double adet, double cap)
            {
                string bekle = Yaz(adet, cap);
                string olan = Birlestir(satir, ix, sutunAdet, sutunCap);
                if (bekle != olan)
                    Bul($"Excel Done != 2. sayfa ({ad})", $"{anahtar.Item1}/{anahtar.Item2}",
                        $"sayfa \"{bekle}\" / excel \"{olan}\"");
            }

            Kiyas("montaj", "montaj_adet", "montaj_cap", r.MontajAdet, r.MontajCap);
            Kiyas("alt", "alt_adet", "alt_cap", r.AltAdet, r.AltCap);
            Kiyas("govde", "govde_adet", "govde_cap", r.GovdeAdet, r.GovdeCap);
            Kiyas("ilave I", "ilave_adet_I", "ilave_cap_I", r.IlaveAdetI, r.IlaveCapI);
            Kiyas("ilave J", "ilave_adet_J", "ilave_cap_J", r.IlaveAdetJ, r.IlaveCapJ);
        }
    }

    // --- 3) Revit ciktisi ---
    var revit = XlsxOku(Path.Combine(dizin, "kiris done ciktilari.xlsx"), null);
    if (revit.Count > 1)
    {
        var uidIle = referans.Values
            .Where(x => !string.IsNullOrWhiteSpace(x.UniqueName))
            .ToDictionary(x => x.UniqueName.Trim(), x => x);

        foreach (var satir in revit.Skip(1))
        {
            string k = satir[0].Trim();
            if (k.Length == 0 || !uidIle.TryGetValue(k, out var r)) continue;

            var bekle = new[]
            {
                Yaz(r.IlaveAdetI, r.IlaveCapI), Yaz(r.IlaveAdetJ, r.IlaveCapJ),
                Yaz(r.MontajAdet, r.MontajCap), Yaz(r.AltAdet, r.AltCap),
                Yaz(r.GovdeAdet, r.GovdeCap),
            };
            var adlar = new[] { "sol ilave", "sag ilave", "montaj", "alt", "govde" };

            for (int i = 0; i < bekle.Length; i++)
            {
                string olan = i + 1 < satir.Count ? satir[i + 1].Trim() : "";
                if (bekle[i] != olan)
                    Bul($"Revit != 2. sayfa ({adlar[i]})", $"{r.Story}/{r.Beam}",
                        $"sayfa \"{bekle[i]}\" / revit \"{olan}\"");
            }
        }
    }

    // --- 4) cubuk listesi: acikligin ORTASINDAN gecen gruplar toplanir ---
    string cubukYol = Path.Combine(dizin, "csv", "donatilar.csv");
    if (File.Exists(cubukYol))
    {
        var cubuk = CsvOku(cubukYol);
        var diziKonum = DiziKonumlari(done);
        var diziUyeleri = DiziUyeleri(done);

        // SUREKLILIK tikinin CIZIMDEKI karsiligi: tik acikken montaj
        // cubuklari mesnetten kesilmeden gecmeli, yani en az bir grup
        // birden cok acikligin ortasindan gecmeli.
        foreach (var (rol, acik) in new[]
                 { ("montaj", p.Ayarlar.MontajSurekli), ("alt", p.Ayarlar.AltDonatiSurekli) })
        {
            if (!acik) continue;

            var kimlik2 = KirisDiziKimligi(cubuk, diziUyeleri);

            int gecen = 0;
            foreach (var c in cubuk)
            {
                if (c["rol"] != rol) continue;
                if (!Say(c["x_bas_m"], out double x0) || !Say(c["x_son_m"], out double x1))
                    continue;

                // YALNIZ bu cubugun kendi dizisindeki aciklikları say.
                int kapsanan = diziKonum.Count(kv =>
                    kv.Value.Count > 0
                    && kimlik2.TryGetValue(kv.Key, out var d) && d.Contains(c["dizi_id"])
                    && kv.Value[4] >= x0 && kv.Value[4] <= x1);

                if (kapsanan > 1) gecen++;
            }

            int cokAciklikliDizi = BarLayout.KirisDizileri(done)
                .Count(d => d.Aciklik.Count > 1);

            if (cokAciklikliDizi > 0 && gecen == 0)
                Bul($"sureklilik cizime yansimadi ({rol})", "-",
                    $"{cokAciklikliDizi} cok acikliklı dizi var ama hicbir cubuk "
                    + "birden cok acikligi gecmiyor");
        }

        foreach (var (anahtar, orta) in diziKonum)
        {
            if (!referans.TryGetValue(anahtar, out var r)) continue;

            foreach (var (rol, adet, cap) in new (string, double, double)[]
                     {
                         ("montaj", r.MontajAdet, r.MontajCap),
                         ("alt", r.AltAdet, r.AltCap),
                     })
            {
                if (double.IsNaN(adet) || double.IsNaN(cap)) continue;

                // BINDIRME bolgesinde giden ve gelen zincir birlikte durur;
                // orada sayi GECICI olarak artar. Aciklik taranip EN AZ deger
                // alinir - tasarim adedi odur.
                int enAz = int.MaxValue;
                var caplar = new HashSet<int>();

                foreach (double nokta in orta)
                {
                    int toplam = 0;

                    foreach (var c in cubuk)
                    {
                        if (c["kat"] != anahtar.Item1 || c["rol"] != rol) continue;
                        if (!DiziyeAit(c["ait_oldugu"], anahtar.Item2, diziUyeleri)) continue;
                        if (!Say(c["x_bas_m"], out double x0)) continue;
                        if (!Say(c["x_son_m"], out double x1)) continue;
                        if (nokta < x0 || nokta > x1) continue;
                        if (!Say(c["adet"], out double sayi)) continue;
                        if (!Say(c["cap_mm"], out double d)) continue;

                        toplam += (int)sayi;
                        caplar.Add((int)d);
                    }

                    if (toplam > 0) enAz = Math.Min(enAz, toplam);
                }

                if (enAz == int.MaxValue) continue;   // dizi adi eslesmediyse atla

                if (enAz != (int)adet || !caplar.SetEquals(new[] { (int)cap }))
                    Bul($"cubuk listesi != 2. sayfa ({rol})",
                        $"{anahtar.Item1}/{anahtar.Item2}",
                        $"sayfa {(int)adet}x{(int)cap} / cizimde en az {enAz}x" +
                        string.Join(",", caplar));
            }
        }
    }

    // --- 4b) MESNET ILAVESI cizimde var mi? ---
    // Ilave cubuklari "mesnet N" diye kaydediliyor ve mesnet etrafinda
    // ln/4 uzaniyor. Kirisin ucundaki x koordinatini kapsayan ilave
    // gruplarinin TOPLAMI, satirdaki ilave adedine esit olmali.
    if (File.Exists(cubukYol))
    {
        var cubuk = CsvOku(cubukYol);
        var uclar = UcKonumlari(done);
        var kimlik = KirisDiziKimligi(cubuk, DiziUyeleri(done));

        foreach (var ((anahtar, uc), x) in uclar)
        {
            if (!referans.TryGetValue(anahtar, out var r)) continue;
            if (!kimlik.TryGetValue(anahtar, out var diziler)) continue;

            double adet = uc == "I" ? r.IlaveAdetI : r.IlaveAdetJ;
            double cap = uc == "I" ? r.IlaveCapI : r.IlaveCapJ;
            if (double.IsNaN(adet) || double.IsNaN(cap)) continue;

            int cizilen = 0;
            var caplar = new HashSet<int>();

            foreach (var c in cubuk)
            {
                if (c["kat"] != anahtar.Item1 || c["rol"] != "ilave") continue;
                if (!diziler.Contains(c["dizi_id"])) continue;
                if (!Say(c["x_bas_m"], out double x0)) continue;
                if (!Say(c["x_son_m"], out double x1)) continue;
                if (x < x0 - 1e-6 || x > x1 + 1e-6) continue;
                if (!Say(c["adet"], out double na)) continue;
                if (!Say(c["cap_mm"], out double nd)) continue;

                cizilen += (int)na;
                caplar.Add((int)nd);
            }

            if (cizilen == 0)
            {
                Bul("ilave 2. sayfada VAR, cizimde YOK", $"{anahtar.Item1}/{anahtar.Item2}",
                    $"{uc} ucu: sayfa {(int)adet}x{(int)cap}");
                continue;
            }

            if (cizilen != (int)adet || !caplar.Contains((int)cap))
                Bul("ilave cizimde farkli", $"{anahtar.Item1}/{anahtar.Item2}",
                    $"{uc} ucu: sayfa {(int)adet}x{(int)cap} / cizimde {cizilen}x"
                    + string.Join(",", caplar));
        }
    }

    // --- 5) DONE paftasi ---
    foreach (var yol in Directory.GetFiles(dizin, "DONE_*.dxf"))
    {
        string kat = Path.GetFileNameWithoutExtension(yol)["DONE_".Length..];
        var etiket = PlanEtiketleri(yol);

        foreach (var r in referans.Values.Where(x => x.Story == kat))
        {
            string uid = r.UniqueName?.Trim() ?? "";
            if (uid.Length == 0 || !etiket.TryGetValue(uid, out var yazi)) continue;

            void Kiyas(string ad, double adet, double cap)
            {
                if (double.IsNaN(adet) || double.IsNaN(cap)) return;
                string bekle = $"{(int)adet}{(int)cap}";
                string olan = yazi.GetValueOrDefault(ad, "");
                if (bekle != olan)
                    Bul($"DONE paftasi != 2. sayfa ({ad})", $"{kat}/{r.Beam}",
                        $"sayfa \"{bekle}\" / pafta \"{olan}\"");
            }

            Kiyas("MONTAJ", r.MontajAdet, r.MontajCap);
            Kiyas("ALT", r.AltAdet, r.AltCap);
        }
    }

    // --- 6) ACILIM paftasinin etiketleri cubuk listesiyle tutuyor mu ---
    // Acilim ALT donatiya "DUZ" diyor ve cubugu zincire boluyor. O yuzden
    // tek tek degil, kat basina (rol, adet, cap) KIRILIMI karsilastirilir.
    if (File.Exists(cubukYol))
    {
        var cubuk = CsvOku(cubukYol);

        foreach (var yol in Directory.GetFiles(dizin, "ACILIM_*.dxf"))
        {
            string kat = Path.GetFileNameWithoutExtension(yol)["ACILIM_".Length..];

            var pafta = new Dictionary<(string, int, int), int>();
            foreach (string m in DxfMetinleri(yol))
            {
                var g = System.Text.RegularExpressions.Regex.Match(
                    m, @"^(MONTAJ|DUZ|ILAVE|GOVDE)\s+(\d+)%%c(\d+)");
                if (!g.Success) continue;

                string rol = g.Groups[1].Value.ToUpperInvariant() == "DUZ"
                    ? "alt" : g.Groups[1].Value.ToLowerInvariant();

                var k = (rol, int.Parse(g.Groups[2].Value), int.Parse(g.Groups[3].Value));
                pafta[k] = pafta.GetValueOrDefault(k) + 1;
            }

            if (pafta.Count == 0) continue;

            var liste = new Dictionary<(string, int, int), int>();
            foreach (var c in cubuk)
            {
                if (c["kat"] != kat) continue;
                if (!Say(c["adet"], out double na) || !Say(c["cap_mm"], out double nd)) continue;

                var k = (c["rol"], (int)na, (int)nd);
                liste[k] = liste.GetValueOrDefault(k) + 1;
            }

            foreach (var k in pafta.Keys.Union(liste.Keys))
            {
                int p1 = pafta.GetValueOrDefault(k), p2 = liste.GetValueOrDefault(k);
                if (p1 != p2)
                    Bul("ACILIM paftasi != cubuk listesi", $"{kat} / {k.Item1}",
                        $"{k.Item2}Ø{k.Item3}: paftada {p1}, listede {p2}");
            }
        }
    }

    // --- 7) kirdet CSV'leri ---
    //
    // kirdet kirisi ADIYLA tanimaz: adlar T.<kat kodu><sira> diye SIRAYLA
    // verilir. O yuzden dosyadaki satir sirasi programin dizi sirasiyla
    // eslestirilir, sonra HER ALAN karsilastirilir.
    //
    // Eslesmenin dogrulugu ayrica UC bagimsiz yoldan sinanir:
    //   - satirdaki En / Boy / Aciklik eslesen kirisin kendi olculeri
    //     olmak zorunda (mapping kayarsa bu tutmaz),
    //   - adlar 001'den baslayip kesintisiz artmali,
    //   - dizi gruplari planda asagidan yukari, esitse soldan saga
    //     siralanmis olmali - dosyanin KENDI uzerinde olculur.
    string kirdetDizin = Path.Combine(dizin, "kirdet");

    if (Directory.Exists(kirdetDizin))
    {
        var (onek, kodlar) = KirdetAyariOku(
            Path.Combine(dizin, KirisDone.Core.Excel.KirdetAyarlari.DosyaAdi));

        var beklenen = KirdetSirasi(done);
        int bakilanKat = 0;

        foreach (var (kat, aciklar) in beklenen)
        {
            string kod = kodlar.TryGetValue(kat, out string? kk) && kk.Length > 0
                ? kk : kat.Replace(" ", "");
            string yol = Path.Combine(kirdetDizin, $"{onek}_{kod}.csv");

            if (!File.Exists(yol))
            {
                Bul("kirdet dosyasi yok", kat, Path.GetFileName(yol));
                continue;
            }

            bakilanKat++;
            var gruplar = KirdetOku(yol);
            var satirlar = gruplar.SelectMany(g => g.Satirlar).ToList();

            if (satirlar.Count != aciklar.Count)
            {
                Bul("kirdet kiris sayisi farkli", kat,
                    $"dosyada {satirlar.Count}, 2. sayfada {aciklar.Count}");
                continue;
            }

            // --- grup basliklari kendi satirlariyla tutuyor mu ---
            foreach (var g in gruplar)
            {
                var icerdeki = g.Satirlar.Select(x => x[1]).ToList();

                if (!g.Adlar.SequenceEqual(icerdeki))
                    Bul("kirdet baslik satiri icerigiyle tutmuyor", kat,
                        $"baslik ({string.Join(" ", g.Adlar)}), satirlar "
                        + string.Join(" ", icerdeki));
            }

            // --- dizi gruplari planda sirali mi (dosyanin kendi uzerinde) ---
            double oncekiY = double.NegativeInfinity, oncekiX = double.NegativeInfinity;
            int bas = 0;

            foreach (var g in gruplar)
            {
                var kesim = aciklar.Skip(bas).Take(g.Satirlar.Count).ToList();
                bas += g.Satirlar.Count;
                if (kesim.Count == 0) continue;

                double y = kesim.Min(a => Py.Round(Math.Min(a.Row.Yi, a.Row.Yj), 2));
                double x = kesim.Min(a => Py.Round(Math.Min(a.Row.Xi, a.Row.Xj), 2));

                if (y < oncekiY - 1e-9 || (Math.Abs(y - oncekiY) < 1e-9 && x < oncekiX - 1e-9))
                    Bul("kirdet dizileri planda sirali degil", kat,
                        $"({x:0.##}, {y:0.##}) once ({oncekiX:0.##}, {oncekiY:0.##}) geldi");

                oncekiY = y;
                oncekiX = x;
            }

            // --- satir satir alanlar ---
            for (int i = 0; i < satirlar.Count; i++)
            {
                var h = satirlar[i];
                var a = aciklar[i];
                var r0 = a.Row;
                string kim = $"{kat}/{r0.Beam}";

                if (h.Count != 29)
                {
                    Bul("kirdet satiri 29 alan degil", kim, $"{h.Count} alan");
                    continue;
                }

                string ad = $"{onek}.{kod}{(i + 1).ToString("D3", CultureInfo.InvariantCulture)}";
                if (h[1] != ad)
                    Bul("kirdet adi sirali degil", kim, $"dosyada {h[1]}, beklenen {ad}");

                // GEOMETRI - eslesmenin bagimsiz kontrolu
                Esit("kirdet kesiti farkli", kim, "En", h[2], Sm(r0.BwMm / 10.0));
                Esit("kirdet kesiti farkli", kim, "Boy", h[3], Sm(r0.HMm / 10.0));
                Esit("kirdet kesiti farkli", kim, "Aciklik",
                     h[4], Sm(Py.Round(a.Ln * 100.0, 0)));

                // DONATI - kullanicinin 2. sayfada gordugu satirdan
                if (!referans.TryGetValue((r0.Story, r0.Beam), out var r))
                {
                    Bul("kirdet kirisi 2. sayfada yok", kim, ad);
                    continue;
                }

                Esit("kirdet montaj farkli", kim, "Ust",
                     h[21], Cift(r.MontajAdet, r.MontajCap));
                Esit("kirdet alt farkli", kim, "Alt",
                     h[22], Cift(r.AltAdet, r.AltCap));
                Esit("kirdet govde farkli", kim, "Govde",
                     h[23], KirdetGovde(r.GovdeAdet, r.GovdeCap));

                // Sol/sag uc dizi yonune gore - yon bilgisi programla AYNI
                // kaynaktan geliyor, yani bu bir tutarlilik kontrolu.
                string solUc = a.Ters ? "J" : "I";
                string sagUc = a.Ters ? "I" : "J";

                Esit("kirdet ilave farkli", kim, "Sol ust ilave",
                     h[24], Cift(Ilv(r, solUc, true), Ilv(r, solUc, false)));
                Esit("kirdet ilave farkli", kim, "Sag ust ilave",
                     h[26], Cift(Ilv(r, sagUc, true), Ilv(r, sagUc, false)));

                // Alt ilave sutunlari kirdet'te kullanilmiyor - bos kalmali
                if (h[25].Length > 0 || h[27].Length > 0)
                    Bul("kirdet alt ilave sutunu dolu", kim, $"'{h[25]}' / '{h[27]}'");

                // ETRIYE
                Esit("kirdet etriye farkli", kim, "Cap",
                     h[18], double.IsNaN(p.EtriyeCapMm) ? "" : Sm(p.EtriyeCapMm));
                Esit("kirdet etriye farkli", kim, "Aralik", h[19],
                     $"{Sm(p.SarilmaSMm / 10.0)}-{Sm(p.SMm / 10.0)}-{Sm(p.SarilmaSMm / 10.0)}");

                string ciroz = double.IsNaN(r.CirozAdedi) || r.CirozAdedi <= 0 ? "0" : "1";
                Esit("kirdet ciroz bayragi farkli", kim, "C Etriye", h[20], ciroz);
            }
        }

        Console.WriteLine($"kirdet: {bakilanKat} kat dosyasi denetlendi.");

        void Esit(string baslik, string kim, string alan, string bulunan, string beklenen)
        {
            if (bulunan != beklenen)
                Bul(baslik, kim, $"{alan}: kirdet '{bulunan}', 2. sayfa '{beklenen}'");
        }
    }

    // --- rapor ---
    if (sorun.Count == 0)
    {
        Console.WriteLine("   butun aileler tutuyor.");
        return 0;
    }

    foreach (var kv in sorun.OrderByDescending(x => x.Value))
    {
        Console.WriteLine($"   {kv.Key,-52} {kv.Value}");
        foreach (var x in ornek[kv.Key]) Console.WriteLine($"        {x}");
    }

    return sorun.Values.Sum();
}

// ---------------------------------------------------------------- yardimcilar

/// <summary>kirdet'in sayi bicimi: tam sayiysa ondaliksiz.</summary>
static string Sm(double v)
    => double.IsNaN(v) ? "" : Py.F(v, 0);

/// <summary>kirdet'in donati bicimi: "4-20". Adet 0 ya da yoksa bos.</summary>
static string Cift(double adet, double cap)
    => double.IsNaN(adet) || double.IsNaN(cap) || adet <= 0
        ? "" : $"{Py.F(adet, 0)}-{Py.F(cap, 0)}";

/// <summary>kirdet'in govde bicimi: "1x2-12" - sira x 2 - cap.</summary>
static string KirdetGovde(double adet, double cap)
    => double.IsNaN(adet) || double.IsNaN(cap) || adet <= 0
        ? "" : $"{(int)adet / 2}x2-{Py.F(cap, 0)}";

static double Ilv(DoneRow r, string uc, bool adet)
    => uc == "I" ? (adet ? r.IlaveAdetI : r.IlaveCapI)
                 : (adet ? r.IlaveAdetJ : r.IlaveCapJ);

/// <summary>
/// kirdet CSV'sini gruplara ayirir. Baslik satirinin 1. alani "(ad ad)",
/// veri satirinin 1. alani BOS - ayrim buradan yapilir.
/// </summary>
static List<KirdetGrup> KirdetOku(string yol)
{
    var gruplar = new List<KirdetGrup>();
    KirdetGrup? su = null;

    foreach (string satir in File.ReadAllLines(yol))
    {
        if (satir.Trim().Length == 0) continue;

        var alan = satir.Split(',').ToList();

        if (alan[0].StartsWith("("))
        {
            su = new KirdetGrup
            {
                Adlar = alan[0].Trim('(', ')')
                    .Split(' ', StringSplitOptions.RemoveEmptyEntries).ToList(),
            };
            gruplar.Add(su);
            continue;
        }

        su?.Satirlar.Add(alan);
    }

    return gruplar;
}

/// <summary>kirdet-ayarlari.csv: onek ve kat -> kod.</summary>
static (string Onek, Dictionary<string, string> Kodlar) KirdetAyariOku(string yol)
{
    string onek = "T";
    var kodlar = new Dictionary<string, string>(StringComparer.Ordinal);

    if (!File.Exists(yol)) return (onek, kodlar);

    bool baslik = false;

    foreach (string satir in File.ReadAllLines(yol))
    {
        var a = satir.Split(',').Select(x => x.Trim().Trim('"')).ToList();
        if (a.Count == 0 || a[0].Length == 0) continue;

        if (a[0] == "onek") { if (a.Count > 1) onek = a[1]; continue; }
        if (a[0] == "etabs_kat") { baslik = true; continue; }
        if (!baslik || a.Count < 2) continue;

        kodlar[a[0]] = a[1];
    }

    return (onek, kodlar);
}

/// <summary>
/// kirdet dosyasindaki satir sirasinin karsiligi: kat -> aciklikllar.
/// KirdetOut ile AYNI siralama - bu bir tutarlilik eslesmesidir; sirlamanin
/// kendisi dosya uzerinde ayrica olculuyor.
/// </summary>
static List<(string Kat, List<Aciklik> Aciklar)> KirdetSirasi(List<DoneRow> done)
{
    var katDizileri = new Dictionary<string, List<Dizi>>(StringComparer.Ordinal);
    var katSirasi = new List<string>();

    foreach (var d in BarLayout.KirisDizileri(done))
    {
        if (!katDizileri.TryGetValue(d.Story, out var l))
        {
            katDizileri[d.Story] = l = new List<Dizi>();
            katSirasi.Add(d.Story);
        }
        l.Add(d);
    }

    var outp = new List<(string, List<Aciklik>)>();

    foreach (string kat in katSirasi)
    {
        var sirali = katDizileri[kat]
            .OrderBy(d => Py.Round(d.Aciklik.Min(a => Math.Min(a.Row.Yi, a.Row.Yj)), 2))
            .ThenBy(d => Py.Round(d.Aciklik.Min(a => Math.Min(a.Row.Xi, a.Row.Xj)), 2))
            .ThenBy(d => d.Ad, StringComparer.Ordinal)
            .ToList();

        var liste = new List<Aciklik>();
        foreach (var d in sirali) liste.AddRange(d.Aciklik);
        outp.Add((kat, liste));
    }

    return outp;
}

static bool Say(string s, out double v)
    => double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out v);

/// <summary>Satir basliktan KISA olabilir - bos hucreler yazilmiyor.</summary>
static string Hucre(List<string> satir, Dictionary<string, int> ix, string ad)
    => ix.TryGetValue(ad, out int i) && i < satir.Count ? satir[i] : "";

static string Birlestir(List<string> satir, Dictionary<string, int> ix,
                        string adetAd, string capAd)
{
    if (!Say(Hucre(satir, ix, adetAd), out double a)) return "";
    if (!Say(Hucre(satir, ix, capAd), out double c)) return "";
    return (int)a == 0 ? "" : $"{(int)a}x{(int)c}";
}

/// <summary>
/// Her kirisin CSV'deki dizi_id'si. Montaj/alt satirlarinin "ait_oldugu"
/// alanindan turetilir: ya kirisin kendi adi ya da "ilk..son" araligi.
///
/// Gerekli, cunku farkli aks hatlari AYNI x araliginda olabiliyor; yalniz
/// koordinata bakmak baska hattin cubugunu sayar.
/// </summary>
static Dictionary<(string, string), HashSet<string>> KirisDiziKimligi(
    List<Dictionary<string, string>> cubuk,
    Dictionary<string, HashSet<string>> diziUyeleri)
{
    var outp = new Dictionary<(string, string), HashSet<string>>();

    void Ekle(string kat, string kiris, string id)
    {
        var k = (kat, kiris);
        if (!outp.TryGetValue(k, out var kume)) outp[k] = kume = new HashSet<string>();
        kume.Add(id);
    }

    foreach (var c in cubuk)
    {
        if (c["rol"] != "montaj" && c["rol"] != "alt") continue;

        string ait = c["ait_oldugu"].Trim();
        if (ait.Contains(".."))
        {
            if (diziUyeleri.TryGetValue(ait, out var uyeler))
                foreach (string u in uyeler) Ekle(c["kat"], u, c["dizi_id"]);
        }
        else
        {
            Ekle(c["kat"], ait, c["dizi_id"]);
        }
    }

    return outp;
}

/// <summary>Her kirisin I ve J ucunun dizi eksenindeki x konumu (m).</summary>
static Dictionary<((string, string), string), double> UcKonumlari(List<DoneRow> done)
{
    var outp = new Dictionary<((string, string), string), double>();

    foreach (var dizi in BarLayout.KirisDizileri(done))
        foreach (var a in dizi.Aciklik)
        {
            // Ters cizilmis aciklikta I ucu X1'de kalir.
            double xi = a.Ters ? a.X1 : a.X0;
            double xj = a.Ters ? a.X0 : a.X1;

            outp[((a.Row.Story, a.Row.Beam), "I")] = xi;
            outp[((a.Row.Story, a.Row.Beam), "J")] = xj;
        }

    return outp;
}

/// <summary>
/// Cubuk listesindeki "ait_oldugu" alani ya tek kiris adi ("B100") ya da
/// dizi araligi ("B176..B164") olabilir. Duz metin aramasi yanlistir:
/// "B2" metni "B20" icinde de gecer. Aralik verilmisse dizinin UYE
/// listesinden bakilir.
/// </summary>
static bool DiziyeAit(string aitOldugu, string kiris,
                      Dictionary<string, HashSet<string>> uyeler)
{
    string a = aitOldugu.Trim();
    if (a == kiris) return true;
    if (!a.Contains("..")) return false;

    return uyeler.TryGetValue(a, out var kume) && kume.Contains(kiris);
}

/// <summary>"B176..B164" -> o dizideki butun kiris adlari.</summary>
static Dictionary<string, HashSet<string>> DiziUyeleri(List<DoneRow> done)
{
    var outp = new Dictionary<string, HashSet<string>>();

    foreach (var dizi in BarLayout.KirisDizileri(done))
    {
        var adlar = dizi.Aciklik.Select(a => a.Row.Beam).ToList();
        if (adlar.Count < 2) continue;

        string anahtar = $"{adlar[0]}..{adlar[^1]}";
        if (!outp.TryGetValue(anahtar, out var kume))
            outp[anahtar] = kume = new HashSet<string>();

        foreach (string x in adlar) kume.Add(x);
    }

    return outp;
}

/// <summary>
/// Her kirisin dizi ekseninde TARANACAK noktalari (m). Tek nokta yetmez:
/// bindirme bolgesine denk gelirse cubuk sayisi yuksek gorunur.
/// </summary>
static Dictionary<(string, string), List<double>> DiziKonumlari(List<DoneRow> done)
{
    var outp = new Dictionary<(string, string), List<double>>();

    foreach (var dizi in BarLayout.KirisDizileri(done))
        foreach (var a in dizi.Aciklik)
        {
            var noktalar = new List<double>();
            for (int i = 1; i <= 9; i++) noktalar.Add(a.X0 + (a.X1 - a.X0) * i / 10.0);
            outp[(a.Row.Story, a.Row.Beam)] = noktalar;
        }

    return outp;
}

/// <summary>
/// DONE paftasindaki kiris etiketleri: "1625 (40/40)" satirindan sonra
/// gelen MONTAJ / ALT / GOVDE yazilari o kirise aittir.
/// </summary>
static Dictionary<string, Dictionary<string, string>> PlanEtiketleri(string yol)
{
    var outp = new Dictionary<string, Dictionary<string, string>>();
    string? aktif = null;

    foreach (string m in DxfMetinleri(yol))
    {
        var kimlik = System.Text.RegularExpressions.Regex.Match(m, @"^(\S+)\s+\(\d+/\d+\)$");
        if (kimlik.Success)
        {
            aktif = kimlik.Groups[1].Value;
            outp.TryAdd(aktif, new Dictionary<string, string>());
            continue;
        }

        if (aktif == null) continue;

        // Pafta ek bilgi tasiyabiliyor: "ALT 4%%c20 (2S)" iki sira demek.
        // Deseni sona kilitlemek bu satirlari GORMEZDEN geliyordu.
        var rol = System.Text.RegularExpressions.Regex.Match(
            m, @"^(MONTAJ|ALT|GOVDE)\s+(\d+)%%c(\d+)\b");
        if (rol.Success)
            outp[aktif][rol.Groups[1].Value] = rol.Groups[2].Value + rol.Groups[3].Value;
    }

    return outp;
}

/// <summary>DXF'teki TEXT/MTEXT govdelerini SIRAYLA dondurur.</summary>
static List<string> DxfMetinleri(string yol)
{
    var outp = new List<string>();
    string[] L = File.ReadAllLines(yol);

    string? tur = null;
    var par = new StringBuilder();

    for (int i = 0; i + 1 < L.Length; i += 2)
    {
        string k = L[i].Trim(), v = L[i + 1];

        if (k == "0")
        {
            if ((tur == "TEXT" || tur == "MTEXT") && par.Length > 0) outp.Add(par.ToString());
            tur = v.Trim();
            par.Clear();
        }
        else if ((k == "1" || k == "3") && (tur == "TEXT" || tur == "MTEXT"))
        {
            par.Append(v.Trim());
        }
    }

    if ((tur == "TEXT" || tur == "MTEXT") && par.Length > 0) outp.Add(par.ToString());
    return outp;
}

static List<List<string>> XlsxOku(string yol, string? sayfa)
{
    var outp = new List<List<string>>();
    if (!File.Exists(yol)) return outp;

    using var zip = System.IO.Compression.ZipFile.OpenRead(yol);

    var paylasilan = new List<string>();
    var ss = zip.GetEntry("xl/sharedStrings.xml");
    if (ss != null)
    {
        using var r = new StreamReader(ss.Open());
        string ham = r.ReadToEnd();
        foreach (System.Text.RegularExpressions.Match m in
                 System.Text.RegularExpressions.Regex.Matches(ham, @"<si>(.*?)</si>",
                     System.Text.RegularExpressions.RegexOptions.Singleline))
        {
            var sb = new StringBuilder();
            foreach (System.Text.RegularExpressions.Match t in
                     System.Text.RegularExpressions.Regex.Matches(m.Groups[1].Value,
                         @"<t[^>]*>(.*?)</t>", System.Text.RegularExpressions.RegexOptions.Singleline))
                sb.Append(System.Net.WebUtility.HtmlDecode(t.Groups[1].Value));
            paylasilan.Add(sb.ToString());
        }
    }

    // Sayfa adi verilmisse workbook.xml'den sirasini bul.
    int sira = 1;
    if (sayfa != null)
    {
        var wbE = zip.GetEntry("xl/workbook.xml");
        if (wbE != null)
        {
            using var r = new StreamReader(wbE.Open());
            string ham = r.ReadToEnd();
            var adlar = System.Text.RegularExpressions.Regex.Matches(ham, @"<sheet[^>]*name=""([^""]*)""")
                .Select(x => System.Net.WebUtility.HtmlDecode(x.Groups[1].Value)).ToList();
            int i = adlar.IndexOf(sayfa);
            if (i >= 0) sira = i + 1;
        }
    }

    var giris = zip.GetEntry($"xl/worksheets/sheet{sira}.xml");
    if (giris == null) return outp;

    using var sr = new StreamReader(giris.Open());
    string sayfaHam = sr.ReadToEnd();

    foreach (System.Text.RegularExpressions.Match satir in
             System.Text.RegularExpressions.Regex.Matches(sayfaHam, @"<row[^>]*>(.*?)</row>",
                 System.Text.RegularExpressions.RegexOptions.Singleline))
    {
        var hucreler = new List<string>();
        foreach (System.Text.RegularExpressions.Match h in
                 System.Text.RegularExpressions.Regex.Matches(satir.Groups[1].Value,
                     @"<c([^>]*)>(.*?)</c>|<c([^>]*)/>",
                     System.Text.RegularExpressions.RegexOptions.Singleline))
        {
            string nitelik = h.Groups[1].Success ? h.Groups[1].Value : h.Groups[3].Value;
            string govde = h.Groups[2].Value;

            // BOS hucreler XML'e yazilmiyor; sirayla dizmek sutunlari
            // kaydirir ve montaj yerine capi okuruz.
            int sutun = SutunNo(nitelik);
            while (sutun >= 0 && hucreler.Count <= sutun) hucreler.Add("");

            var v = System.Text.RegularExpressions.Regex.Match(govde, @"<v>(.*?)</v>");
            string deger = v.Success ? System.Net.WebUtility.HtmlDecode(v.Groups[1].Value) : "";

            if (nitelik.Contains("t=\"s\"") && int.TryParse(deger, out int si)
                && si >= 0 && si < paylasilan.Count)
                deger = paylasilan[si];
            else if (nitelik.Contains("t=\"inlineStr\""))
            {
                var t = System.Text.RegularExpressions.Regex.Match(govde, @"<t[^>]*>(.*?)</t>",
                    System.Text.RegularExpressions.RegexOptions.Singleline);
                deger = t.Success ? System.Net.WebUtility.HtmlDecode(t.Groups[1].Value) : "";
            }

            if (sutun >= 0) hucreler[sutun] = deger;
            else hucreler.Add(deger);
        }

        outp.Add(hucreler);
    }

    return outp;
}

/// <summary>r="B5" niteliginden 0 tabanli sutun numarasi; yoksa -1.</summary>
static int SutunNo(string nitelik)
{
    var m = System.Text.RegularExpressions.Regex.Match(
        nitelik, "r=\"([A-Z]+)[0-9]+\"");
    if (!m.Success) return -1;

    int n = 0;
    foreach (char c in m.Groups[1].Value) n = n * 26 + (c - 'A' + 1);
    return n - 1;
}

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

/// <summary>kirdet dosyasindaki bir dizi grubu: baslik adlari + veri satirlari.</summary>
sealed class KirdetGrup
{
    public List<string> Adlar = new();
    public List<List<string>> Satirlar = new();
}
