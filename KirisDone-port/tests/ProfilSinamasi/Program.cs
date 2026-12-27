using System.Collections;
using System.Reflection;
using System.Text;
using KirisDone.Core.Design;
using KirisDone.Core.Model;
using KirisDone.Ui;

// ======================================================================
//  KULLANICI AYAR PROFİLİ SINAMASI
//
//  Kullanıcı kuralı (2026-09-12): "kullanıcı kendi son ayarlarını
//  kaydetsin... sonraki açılışta açılır listeden kendini seçtiğinde kendi
//  ayarları otomatik yüklensin. BU AYAR SEKMESİ NE ZAMAN BİR GÜNCELLEME
//  OLSA HİÇ BOZULMAMALI."
//
//  Buradaki sorular:
//    1. Kaydedip yeniden açınca AYNI ayarlar mı geliyor? (tam gidiş-dönüş)
//    2. Dosyada TANINMAYAN anahtar varsa ne oluyor? (yeni sürümün ayarı)
//    3. Dosyada EKSİK anahtar varsa ne oluyor? (eski sürümden kalma dosya)
//    4. Değer BOZUKSA ne oluyor?
//    5. Ad Türkçe harf, boşluk, nokta içerince?
//
//  2, 3 ve 4 "güncelleme bozmasın" şartının asıl karşılığıdır.
// ======================================================================

const BindingFlags OZEL = BindingFlags.NonPublic | BindingFlags.Instance;

Console.OutputEncoding = Encoding.UTF8;
ApplicationConfiguration.Initialize();

// Profiller GERÇEK kullanıcı klasörüne değil, geçici bir yere yazılsın.
string kok = Path.Combine(Path.GetTempPath(), "kirisdone-profil-sinama");
if (Directory.Exists(kok)) Directory.Delete(kok, true);
Profil.Klasor = kok;

AnaPencere.ProfilOtomatikYuklensin = false;

int sorun = 0;

void Hata(string baslik, string ayrinti)
{
    sorun++;
    Console.WriteLine($"   HATA  {baslik}");
    Console.WriteLine($"         {ayrinti}");
}

void Gecti(string ne) => Console.WriteLine($"   tamam  {ne}");

// ======================================================================
//  1) TAM GIDIŞ-DÖNÜŞ - iki yönetmelikte de
// ======================================================================

foreach (var yn in Yonetmelik.Hepsi)
{
    Console.WriteLine();
    Console.WriteLine(new string('=', 70));
    Console.WriteLine($"GIDIS-DONUS: {yn.Ad}");
    Console.WriteLine(new string('=', 70));

    string ad = $"Ornek Kullanici ({yn.Madde.Etiket})";

    using var yazan = new AnaPencere(new DosyaGirdisi());
    Doldur(yazan, yn);

    Kutu(yazan, "_profil").Text = ad;
    yazan.GetType().GetMethod("ProfiliKaydet", OZEL)!.Invoke(yazan, null);

    if (!File.Exists(Profil.Yol(ad)))
    {
        Hata("dosya yazilmadi", Profil.Yol(ad));
        continue;
    }

    // Yeni pencere = programin bir sonraki acilisi.
    using var okuyan = new AnaPencere(new DosyaGirdisi());
    okuyan.GetType().GetMethod("ProfiliUygula", OZEL)!
        .Invoke(okuyan, new object[] { ad, true });

    var a = Params(yazan);
    var b = Params(okuyan);

    var fark = Karsilastir(a, b);

    if (fark.Count > 0)
        foreach (string f in fark) Hata("gidis-donusta deger degisti", f);
    else
        Gecti($"{Sayac(a)} alanin hepsi aynen geri geldi");

    // Ad Türkçe harf, boşluk ve parantez içeriyor - listede görünmeli.
    if (!Profil.Adlar().Contains(ad))
        Hata("ad listede yok", $"'{ad}' kaydedildi ama Adlar() dondurmedi");
    else
        Gecti("Turkce harfli / bosluklu ad listede dogru gorunuyor");

    if (Profil.SonSecilen != ad)
        Hata("son secilen yazilmadi", $"beklenen '{ad}', bulunan '{Profil.SonSecilen}'");
    else
        Gecti("son secilen profil kaydedildi");
}

// ======================================================================
//  2-3-4) GÜNCELLEME DAYANIKLILIĞI
// ======================================================================

Console.WriteLine();
Console.WriteLine(new string('=', 70));
Console.WriteLine("GUNCELLEME DAYANIKLILIGI");
Console.WriteLine(new string('=', 70));

// --- 2) tanınmayan anahtar: yok sayılmalı VE kaybolmamalı ---
{
    string ad = "gelecek-surum";
    File.WriteAllText(Profil.Yol(ad),
        "ad = gelecek-surum\r\n" +
        "bicim_surumu = 9\r\n" +
        "paspayi = 35\r\n" +
        "ayar.montaj_surekli = 1\r\n" +
        "ayar.hic_olmayan_yeni_tik = 1\r\n" +
        "bilinmeyen.bir.anahtar = degeri\r\n",
        new UTF8Encoding(true));

    using var pencere = new AnaPencere(new DosyaGirdisi());
    pencere.GetType().GetMethod("ProfiliUygula", OZEL)!
        .Invoke(pencere, new object[] { ad, true });

    var p = Params(pencere);

    if (Math.Abs(p.PaspayiMm - 35) > 1e-9)
        Hata("taninmayan anahtar okumayi bozdu", $"paspayi {p.PaspayiMm}, beklenen 35");
    else if (!p.Ayarlar.MontajSurekli)
        Hata("taninmayan anahtar okumayi bozdu", "montaj surekli tiki gelmedi");
    else
        Gecti("taninmayan anahtarlar yok sayildi, taninanlar okundu");

    // Şimdi üzerine kaydet: bilinmeyen anahtarlar DURMALI.
    Kutu(pencere, "_profil").Text = ad;
    pencere.GetType().GetMethod("ProfiliKaydet", OZEL)!.Invoke(pencere, null);

    string metin = File.ReadAllText(Profil.Yol(ad));

    foreach (string anahtar in new[] { "ayar.hic_olmayan_yeni_tik", "bilinmeyen.bir.anahtar" })
        if (!metin.Contains(anahtar))
            Hata("taninmayan anahtar KAYBOLDU", $"'{anahtar}' uzerine yazinca silindi");

    if (metin.Contains("bilinmeyen.bir.anahtar"))
        Gecti("baska surumun anahtarlari uzerine yazmada korundu");
}

// --- 3) eksik anahtar: programın varsayılanı geçerli ---
{
    string ad = "eski-surum";
    File.WriteAllText(Profil.Yol(ad),
        "ad = eski-surum\r\n" +
        "fck = 45\r\n",
        new UTF8Encoding(true));

    using var temiz = new AnaPencere(new DosyaGirdisi());
    var varsayilan = Params(temiz);

    using var pencere = new AnaPencere(new DosyaGirdisi());
    pencere.GetType().GetMethod("ProfiliUygula", OZEL)!
        .Invoke(pencere, new object[] { ad, true });

    var p = Params(pencere);

    if (Math.Abs(p.Fck - 45) > 1e-9)
        Hata("eksik anahtarli dosya okunamadi", $"fck {p.Fck}, beklenen 45");

    // fck DIŞINDA her şey varsayılanda kalmalı.
    var fark = Karsilastir(varsayilan, p).Where(x => !x.StartsWith("Fck")).ToList();

    if (fark.Count > 0)
        foreach (string f in fark) Hata("eksik anahtar varsayilani bozdu", f);
    else
        Gecti("eksik anahtarlarda programin varsayilani korundu");
}

// --- 4) bozuk değer: çökmemeli, varsayılana dönmeli ---
{
    string ad = "bozuk";
    File.WriteAllText(Profil.Yol(ad),
        "ad = bozuk\r\n" +
        "paspayi = abc\r\n" +
        "ayar.adet_cift_olsun = belki\r\n" +
        "ayar.alt_ust_adet_farki = \r\n" +
        "ayar.montaj_adetleri = 25:4 | bozuk | :7 | -5:6 | 40:8\r\n" +
        "cap.montaj = 20, xx, 25\r\n" +
        "= degersiz anahtar\r\n" +
        "anahtarsiz satir\r\n",
        new UTF8Encoding(true));

    try
    {
        using var pencere = new AnaPencere(new DosyaGirdisi());
        pencere.GetType().GetMethod("ProfiliUygula", OZEL)!
            .Invoke(pencere, new object[] { ad, true });

        var p = Params(pencere);

        // "abc" sayı değil: hiç yazılmamalı, kutu varsayılanında kalmalı.
        if (Math.Abs(p.PaspayiMm - 30) > 1e-9)
            Hata("bozuk sayi kutuya yazildi",
                 $"paspayi {p.PaspayiMm}, beklenen varsayilan 30");
        else
            Gecti("sayi olmayan deger yok sayildi, kutu varsayilanda kaldi");

        if (p.MontajCaplar.Count != 2 || !p.MontajCaplar.Contains(20)
            || !p.MontajCaplar.Contains(25))
            Hata("bozuk cap listesi", "beklenen {20,25}, bulunan "
                + string.Join(",", p.MontajCaplar));
        else
            Gecti("cap listesindeki bozuk oge atlandi, digerleri alindi");

        var t = p.Ayarlar.MontajAdetleri;
        if (t.Count != 2 || t[0].Adet != 4 || t[1].Adet != 8)
            Hata("bozuk tablo satirlari", "beklenen 2 saglam kural, bulunan "
                + string.Join(" | ", t.Select(x => $"{x.BwCm}:{x.Adet}")));
        else
            Gecti("tablodaki bozuk satirlar atlandi, saglamlari alindi");

        if (p.Ayarlar.AltUstAdetFarkiEnCok != 3)
            Hata("bos deger varsayilana donmedi",
                 $"adet farki {p.Ayarlar.AltUstAdetFarkiEnCok}, beklenen 3");
        else
            Gecti("bos ve anlamsiz degerler varsayilana dondu");
    }
    catch (Exception ex)
    {
        Hata("bozuk dosya COKERTTI", ex.GetType().Name + ": " + ex.Message);
    }
}

// --- 5) tablo anahtarı BOŞ yazılmışsa: kullanıcı tabloyu temizlemiştir ---
{
    var bos = new Profil("bos-tablo");
    bos.Yaz(ProfilAyar.OnEk + "montaj_adetleri", "");
    bos.Kaydet();

    var geri = Profil.Yukle("bos-tablo")!;
    var a = ProfilAyar.Oku(geri, Ornek());

    if (a.MontajAdetleri.Count != 0)
        Hata("bos tablo varsayilana dondu",
             $"{a.MontajAdetleri.Count} kural geldi, beklenen 0");
    else
        Gecti("bos tablo, kullanicinin tabloyu temizledigi anlamina geliyor");

    // Anahtar HİÇ yoksa varsayılan tablo durmalı.
    var yok = new Profil("tablosuz");
    yok.Kaydet();

    var b = ProfilAyar.Oku(Profil.Yukle("tablosuz")!, Ornek());
    if (b.MontajAdetleri.Count != Ornek().MontajAdetleri.Count)
        Hata("anahtarsiz tablo bozuldu", $"{b.MontajAdetleri.Count} kural geldi");
    else
        Gecti("anahtar yoksa varsayilan tablo yerinde kaldi");
}

// --- 5b) ESKİ BANT biçimindeki profil hâlâ açılıyor mu ---
// 2026-09-12'den önce tablo aralık yazıyordu. O dosyalar kaybolmamalı.
{
    var eski = new Profil("eski-bant");
    eski.Yaz(ProfilAyar.OnEk + "montaj_tablosu", "25-40:4 | 40-60:6");
    eski.Kaydet();

    var a = ProfilAyar.Oku(Profil.Yukle("eski-bant")!, new Ayarlar());

    // 25-40 -> 25, 30, 35   |   40-60 -> 40, 45, 50, 55
    var bek25 = new[] { 25.0, 30, 35 };
    var bek40 = new[] { 40.0, 45, 50, 55 };

    bool dogru =
        bek25.All(bw => a.MontajAdetleri.Any(k => Math.Abs(k.BwCm - bw) < 1e-9 && k.Adet == 4))
        && bek40.All(bw => a.MontajAdetleri.Any(k => Math.Abs(k.BwCm - bw) < 1e-9 && k.Adet == 6))
        && a.MontajAdetleri.Count == bek25.Length + bek40.Length;

    if (!dogru)
        Hata("eski bant bicimi cevrilemedi", string.Join(" | ",
            a.MontajAdetleri.Select(k => $"{k.BwCm}:{k.Adet}")));
    else
        Gecti("eski BANT bicimindeki profil tam genisliklere cevrildi");
}

// --- 6) dosya adında yasak karakter ---
{
    string ad = "Proje 12/B - dar kesit";
    var p = new Profil(ad);
    p.Yaz("fck", 50);
    p.Kaydet();

    if (!Profil.Adlar().Contains(ad))
        Hata("yasak karakterli ad kayboldu",
             $"'{ad}' kaydedildi, listede {string.Join(" / ", Profil.Adlar())}");
    else
        Gecti("dosya adinda yasak karakter olan ad dogru geri okundu");

    Profil.Sil(ad);
    if (Profil.Adlar().Contains(ad)) Hata("silinmedi", ad);
    else Gecti("silme calisiyor");
}

// --- 7) çubuk gerçekten SAĞ ÜSTTE mi ---
{
    using var pencere = new AnaPencere(new DosyaGirdisi());
    pencere.Show();
    Application.DoEvents();

    var etiket = Bul(pencere, c => c is Label { Text: "Ayarlarım:" });
    var kaydet = Bul(pencere, c => c is Button { Text: "Ayarları Kaydet" });

    if (etiket == null || kaydet == null)
    {
        Hata("profil cubugu yok", "'Ayarlarım:' ya da 'Ayarları Kaydet' bulunamadi");
    }
    else
    {
        var ekran = pencere.RectangleToClient(
            kaydet.Parent!.RectangleToScreen(kaydet.Bounds));

        // Sag yariya ve pencerenin ust seridine dusmeli.
        if (ekran.Left < pencere.ClientSize.Width / 2)
            Hata("cubuk sagda degil",
                 $"'Ayarları Kaydet' x={ekran.Left}, pencere geniligi {pencere.ClientSize.Width}");
        else if (ekran.Top > 120)
            Hata("cubuk ustte degil", $"y={ekran.Top}");
        else
            Gecti($"profil cubugu sag ustte (x={ekran.Left}, y={ekran.Top})");
    }

    string png = Path.Combine(kok, "1-done-uret.png");
    using (var bmp = new Bitmap(pencere.Width, pencere.Height))
    {
        pencere.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
        bmp.Save(png, System.Drawing.Imaging.ImageFormat.Png);
    }

    Console.WriteLine($"   goruntu: {png}");

    // --- Ayarlar sekmesi: genislik listesi dolu halde ---
    var sekmeler = (TabControl)Bul(pencere, c => c is TabControl)!;
    sekmeler.SelectedIndex = 2;

    var ayarPanel = (AyarlarPaneli)Bul(pencere, c => c is AyarlarPaneli)!;
    ayarPanel.GenislikleriBildir(new[] { 25.0, 30, 40, 50, 90 });
    ayarPanel.Yukle(new Ayarlar
    {
        MontajTabaniAcik = true,
        MontajAdetleri = new List<MontajAdetKurali>
        {
            new() { BwCm = 25, Adet = 4 },
            new() { BwCm = 30, Adet = 4 },
            new() { BwCm = 40, Adet = 6 },
            new() { BwCm = 40, Adet = 8 },
            new() { BwCm = 45, Adet = 6 },
        },
    });
    Application.DoEvents();

    string png3 = Path.Combine(kok, "3-ayarlar.png");
    using (var bmp = new Bitmap(pencere.Width, pencere.Height))
    {
        pencere.DrawToBitmap(bmp, new Rectangle(0, 0, bmp.Width, bmp.Height));
        bmp.Save(png3, System.Drawing.Imaging.ImageFormat.Png);
    }

    Console.WriteLine($"   goruntu: {png3}");
    pencere.Close();
}

// ======================================================================

Console.WriteLine();
Console.WriteLine(new string('=', 70));
Console.WriteLine(sorun == 0
    ? "AYAR PROFILI: BUTUN SINAMALAR GECTI."
    : $"AYAR PROFILINDE {sorun} SORUN");
Console.WriteLine(new string('=', 70));

return sorun == 0 ? 0 : 1;

// ======================================================================
//  yardımcılar
// ======================================================================

/// <summary>
/// Sınamada "varsayılan" yerine kullanılan örnek ayar takımı.
///
/// Programın kendi varsayılanı BOŞ listedir; boşla boşu karşılaştırmak
/// hiçbir şey kanıtlamaz, o yüzden dolu bir takım kullanılıyor.
/// </summary>
static Ayarlar Ornek() => new()
{
    MontajAdetleri = new List<MontajAdetKurali>
    {
        new() { BwCm = 25, Adet = 4 },
        new() { BwCm = 30, Adet = 6 },
        new() { BwCm = 40, Adet = 6 },
        new() { BwCm = 40, Adet = 8 },
    },
};

/// <summary>Denetim agacinda ilk uyan denetimi bulur.</summary>
static Control? Bul(Control kok, Func<Control, bool> kosul)
{
    foreach (Control c in kok.Controls)
    {
        if (kosul(c)) return c;

        var alt = Bul(c, kosul);
        if (alt != null) return alt;
    }

    return null;
}

static DesignParams Params(AnaPencere pencere)
{
    object t = pencere.GetType()
        .GetMethod("AyarlariOku", BindingFlags.NonPublic | BindingFlags.Instance)!
        .Invoke(pencere, null)!;

    return (DesignParams)t.GetType().GetField("Item1")!.GetValue(t)!;
}

static dynamic Kutu(AnaPencere pencere, string alan)
    => pencere.GetType()
        .GetField(alan, BindingFlags.NonPublic | BindingFlags.Instance)!
        .GetValue(pencere)!;

/// <summary>Arayüze ayırt edici, varsayılandan farklı değerler yazar.</summary>
static void Doldur(AnaPencere pencere, Yonetmelik yn)
{
    var t = pencere.GetType();

    void Metin(string alan, string deger) => Kutu(pencere, alan).Text = deger;
    void Tik(string alan, bool deger) => Kutu(pencere, alan).Checked = deger;

    Kutu(pencere, "_yonetmelik").SelectedItem = yn;

    Metin("_paspayi", "35");
    Metin("_etriyeCap", "12");
    Metin("_defaultCiroz", "2");
    Metin("_cubukAralik", "60");
    Metin("_azamiAralik", "180");

    Metin("_fck", "35");
    Metin("_fyk", "500");
    Metin("_etriyeAralik", "130");
    Metin("_sarilmaS", "110");
    Metin("_etriyeKol", "4");
    Metin("_disEtriye", "1");

    Metin("_kesmeKomb", "SINAMA-KESME");
    Metin("_duseyKomb", "SINAMA-DUSEY");
    Metin("_govdeEsik", "500");
    Metin("_surekliUst", "0.60");

    // DTS secimi (TBDY 7.4.2.3) - varsayilan 0, sinamada 1.
    Kutu(pencere, "_dts").SelectedIndex = 1;
    Metin("_mpMr", "1.25");

    // ACI'de bu iki kutu kapalı ve değeri formülden gelir - dokunma.
    if (Kutu(pencere, "_kenetlenme").Enabled)
    {
        Metin("_kenetlenme", "45");
        Metin("_bindirme", "55");
    }

    Metin("_ilaveOrani", "3");

    Tik("_acilimUret", false);
    Tik("_csvUret", false);

    var kutular = (IDictionary)t.GetField("_capKutulari",
        BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(pencere)!;

    void Caplar(string rol, params int[] secili)
    {
        var d = (IDictionary)kutular[rol]!;
        foreach (DictionaryEntry e in d)
            ((CheckBox)e.Value!).Checked = secili.Contains((int)e.Key);
    }

    Caplar("ilave", 16, 20);
    Caplar("montaj", 20, 25);
    Caplar("alt", 14, 18, 22);
    Caplar("govde", 12, 14);

    var panel = (AyarlarPaneli)t.GetField("_ayarlar",
        BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(pencere)!;

    panel.Yukle(new Ayarlar
    {
        MontajTabaniAcik = true,
        MontajAdetleri = Ornek().MontajAdetleri,
        MontajAltEsit = false,
        AltUstAdetFarkiEnCok = 2,
        IkinciSiraYasak = true,
        AdetCiftOlsun = true,
        AltDonatiSurekli = true,
        MontajSurekli = true,
        CirozTablosuAcik = true,
        CirozTablosu = new List<CirozBandi>
        {
            new() { BwCm = 30, Adet = 1 },
            new() { BwCm = 60, Adet = 3 },
        },
        SarilmaAraligiOtomatik = true,
        SarilmaAralikAdimiMm = 50,
    });
}

/// <summary>Kaç alan karşılaştırıldı - rapor için.</summary>
static int Sayac(DesignParams p)
    => typeof(DesignParams).GetProperties().Length
       + typeof(Ayarlar).GetFields(BindingFlags.Public | BindingFlags.Instance).Length;

/// <summary>
/// İki parametre nesnesini alan alan karşılaştırır.
///
/// Tek tek yazmak yerine YANSIMA kullanılıyor: ileride DesignParams'a bir
/// alan eklenirse sınama onu kendiliğinden kapsar. Kullanıcının şartı
/// tam da bu - "güncelleme bu sayfayı bozmasın".
/// </summary>
static List<string> Karsilastir(DesignParams a, DesignParams b)
{
    var fark = new List<string>();

    foreach (var pi in typeof(DesignParams).GetProperties())
    {
        if (pi.Name is "Override") continue;   // kosuma özgü, profilde yok

        object? x = pi.GetValue(a), y = pi.GetValue(b);

        if (pi.Name == "Yonetmelik")
        {
            if (((Yonetmelik)x!).Ad != ((Yonetmelik)y!).Ad)
                fark.Add($"Yonetmelik: {((Yonetmelik)x!).Ad} -> {((Yonetmelik)y!).Ad}");
            continue;
        }

        if (pi.Name == "Ayarlar")
        {
            fark.AddRange(AyarFarki((Ayarlar)x!, (Ayarlar)y!));
            continue;
        }

        if (!Ayni(x, y)) fark.Add($"{pi.Name}: {Yaz(x)} -> {Yaz(y)}");
    }

    return fark;
}

static List<string> AyarFarki(Ayarlar a, Ayarlar b)
{
    var fark = new List<string>();

    foreach (var fi in typeof(Ayarlar).GetFields(BindingFlags.Public | BindingFlags.Instance))
    {
        object? x = fi.GetValue(a), y = fi.GetValue(b);

        if (x is List<MontajAdetKurali> mx && y is List<MontajAdetKurali> my)
        {
            string sx = string.Join("|", mx.Select(v => $"{v.BwCm}:{v.Adet}"));
            string sy = string.Join("|", my.Select(v => $"{v.BwCm}:{v.Adet}"));
            if (sx != sy) fark.Add($"Ayarlar.{fi.Name}: {sx} -> {sy}");
            continue;
        }

        if (x is List<CirozBandi> cx && y is List<CirozBandi> cy)
        {
            string sx = string.Join("|", cx.Select(v => $"{v.BwCm}:{v.Adet}"));
            string sy = string.Join("|", cy.Select(v => $"{v.BwCm}:{v.Adet}"));
            if (sx != sy) fark.Add($"Ayarlar.{fi.Name}: {sx} -> {sy}");
            continue;
        }

        if (!Ayni(x, y)) fark.Add($"Ayarlar.{fi.Name}: {Yaz(x)} -> {Yaz(y)}");
    }

    return fark;
}

static bool Ayni(object? x, object? y)
{
    if (x is List<int> lx && y is List<int> ly)
        return lx.OrderBy(v => v).SequenceEqual(ly.OrderBy(v => v));

    if (x is double dx && y is double dy)
        return double.IsNaN(dx) && double.IsNaN(dy) || Math.Abs(dx - dy) < 1e-9;

    return Equals(x, y);
}

static string Yaz(object? v)
    => v switch
    {
        null => "(bos)",
        List<int> l => "{" + string.Join(",", l) + "}",
        _ => v.ToString() ?? "",
    };
