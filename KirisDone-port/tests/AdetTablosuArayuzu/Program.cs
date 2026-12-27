using System.Reflection;
using System.Text;
using KirisDone.Core.Model;
using KirisDone.Ui;

// ======================================================================
//  ADET KURALI TABLOSUNUN ARAYÜZ SINAMASI
//
//  Kullanıcı (2026-09-12): "Bir kullanıcının isteyeceği tüm detayları
//  silebilir, kaldırabilir, ekleyebilir, değiştirmek isteyebilir. Burası
//  epey problemli şu an, her ihtimali test etmeliyiz."
//
//  Bu sınama tabloyu KULLANICI GİBİ sürer: hücreye değer yazar, satır
//  ekler, satır siler, tiki açıp kapatır. Her adımdan sonra tek soru:
//  ekranda ne görünüyorsa Oku() aynısını mı veriyor?
// ======================================================================

const BindingFlags OZEL = BindingFlags.NonPublic | BindingFlags.Instance;

Console.OutputEncoding = Encoding.UTF8;
ApplicationConfiguration.Initialize();

int hata = 0;

void Bulundu(string baslik, string ayrinti)
{
    hata++;
    Console.WriteLine($"   HATA  {baslik}");
    Console.WriteLine($"         {ayrinti}");
}

void Gecti(string ne) => Console.WriteLine($"   tamam  {ne}");

// ----------------------------------------------------------------------
//  düzenek
// ----------------------------------------------------------------------

var panel = new AyarlarPaneli();

// Panelin denetimleri, Form'a konmadan da çalışır ama DataGridView'in
// düzenleme akışı için tutamaç (handle) gerekiyor.
using var form = new Form { Width = 1200, Height = 900 };
form.Controls.Add(panel);
form.Show();
Application.DoEvents();

var izgara = (DataGridView)typeof(AyarlarPaneli)
    .GetField("_montajIzgara", OZEL)!.GetValue(panel)!;

var tik = (CheckBox)typeof(AyarlarPaneli)
    .GetField("_montajTabani", OZEL)!.GetValue(panel)!;

var uyari = (Label)typeof(AyarlarPaneli)
    .GetField("_tabloUyari", OZEL)!.GetValue(panel)!;

tik.Checked = true;
panel.GenislikleriBildir(new[] { 25.0, 30, 40, 50, 90 });
Application.DoEvents();

// ----------------------------------------------------------------------
//  yardımcılar - kullanıcı hareketleri
// ----------------------------------------------------------------------

/// <summary>Bir satır ekler; hücreleri açılır listeden seçilmiş gibi doldurur.</summary>
void Ekle(object bw, object adet)
{
    int i = izgara.Rows.Add();
    izgara.Rows[i].Cells[0].Value = bw;
    izgara.Rows[i].Cells[1].Value = adet?.ToString();
    izgara.EndEdit();
    Application.DoEvents();
}

void Degistir(int satir, int sutun, object deger)
{
    izgara.CurrentCell = izgara.Rows[satir].Cells[sutun];
    izgara.BeginEdit(true);
    izgara.Rows[satir].Cells[sutun].Value = deger.ToString();
    izgara.EndEdit();
    Application.DoEvents();
}

void Sil(int satir)
{
    izgara.Rows.RemoveAt(satir);
    Application.DoEvents();
}

void Temizle()
{
    izgara.Rows.Clear();
    Application.DoEvents();
}

string Ekranda()
{
    var p = new List<string>();

    foreach (DataGridViewRow r in izgara.Rows)
    {
        if (r.IsNewRow) continue;
        p.Add($"{r.Cells[0].Value ?? "-"}:{r.Cells[1].Value ?? "-"}");
    }

    return string.Join(" | ", p);
}

string Okunan()
    => string.Join(" | ", panel.Oku().MontajAdetleri
        .Select(k => $"{KirisDone.Core.Design.Py.G(k.BwCm)}:{k.Adet}"));

void Bekle(string ne, string beklenen)
{
    string gelen = Okunan();
    if (gelen == beklenen) Gecti($"{ne}  ->  {(gelen.Length == 0 ? "(bos)" : gelen)}");
    else Bulundu(ne, $"beklenen '{beklenen}', okunan '{gelen}', ekranda '{Ekranda()}'");
}

// ======================================================================
//  1) EKLEME
// ======================================================================
Console.WriteLine();
Console.WriteLine("1) SATIR EKLEME");

Temizle();
Ekle("25", 4);
Bekle("tek satir eklendi", "25:4");

Ekle("40", 6);
Ekle("40", 8);
Bekle("ayni genislige iki adet daha", "25:4 | 40:6 | 40:8");

// Kullanıcının en sık yapacağı şey: 4 seçmek. Bozulmamalı.
Temizle();
for (int adet = 1; adet <= 20; adet++)
{
    Temizle();
    Ekle("40", adet);

    string bek = adet < 2 ? "" : $"40:{adet}";
    string gelen = Okunan();

    if (gelen != bek)
    {
        Bulundu("secilen adet degisti",
            $"{adet} secildi, tabloda '{Ekranda()}', okunan '{gelen}'");
        break;
    }

    if (adet == 20) Gecti("1'den 20'ye kadar her adet secildigi gibi kaldi");
}

// Asıl kullanıcı hareketi: hücreye girip AÇILIR LİSTEDEN seçmek.
// Değeri koda yazmak bu yolu atlar; burada gerçek düzenleme denetimi
// üzerinden seçiliyor.
void ListedenSec(int satir, int sutun, object deger)
{
    izgara.CurrentCell = izgara.Rows[satir].Cells[sutun];
    izgara.BeginEdit(true);
    Application.DoEvents();

    if (izgara.EditingControl is ComboBox kutu)
    {
        kutu.SelectedItem = deger.ToString();
        if (kutu.SelectedItem == null)
            Bulundu("acilir listede deger yok", $"'{deger}' listede bulunamadi");
    }
    else
    {
        izgara.Rows[satir].Cells[sutun].Value = deger.ToString();
    }

    izgara.EndEdit();
    Application.DoEvents();
}

Console.WriteLine();
Console.WriteLine("1b) ACILIR LISTEDEN SECME (gercek duzenleme yolu)");

for (int adet = 2; adet <= 20; adet++)
{
    Temizle();
    int i = izgara.Rows.Add();
    ListedenSec(i, 0, "40");
    ListedenSec(i, 1, adet);

    string gelen = Okunan();
    if (gelen != $"40:{adet}")
    {
        Bulundu("acilir listeden secilen adet degisti",
            $"{adet} secildi, ekranda '{Ekranda()}', okunan '{gelen}'");
        break;
    }

    if (adet == 20) Gecti("acilir listeden secilen her adet yerinde kaldi");
}

// YENİ SATIR (en alttaki boş satır) üzerinden seçmek
Console.WriteLine();
Console.WriteLine("1c) EN ALTTAKI BOS SATIRDAN SECME");

Temizle();
{
    var yeni = izgara.Rows[izgara.NewRowIndex];
    izgara.CurrentCell = yeni.Cells[0];
    izgara.BeginEdit(true);
    if (izgara.EditingControl is ComboBox k1) k1.SelectedItem = "40";
    else Bulundu("genislik hucresi acilir liste degil", "");
    izgara.EndEdit();
    Application.DoEvents();

    izgara.CurrentCell = izgara.Rows[0].Cells[1];
    izgara.BeginEdit(true);
    if (izgara.EditingControl is ComboBox k2) k2.SelectedItem = "4";
    izgara.EndEdit();
    Application.DoEvents();

    Bekle("bos satirdan 40 / 4 secildi", "40:4");
}

// ======================================================================
//  2) DEĞİŞTİRME
// ======================================================================
Console.WriteLine();
Console.WriteLine("2) SATIR DEGISTIRME");

Temizle();
Ekle("25", 4);
Ekle("40", 6);

Degistir(0, 1, 8);
Bekle("adet 4 -> 8", "25:8 | 40:6");

Degistir(0, 0, "90");
Bekle("genislik 25 -> 90", "90:8 | 40:6");

Degistir(1, 1, 4);
Bekle("ikinci satirin adedi 6 -> 4", "90:8 | 40:4");

// ======================================================================
//  1d) FARE TEKERLEGI SECILI ADEDI DEGISTIRMESIN
//
//  Ayarlar sayfasi uzun. Kullanici sayfayi kaydirirken imlec acilir
//  kutunun uzerindeyse, tekerlek secili degeri kaydiriyordu; "4 sectim
//  ama kendi kendine 1 oldu" sikayetinin bilinen sebebi budur.
// ======================================================================
Console.WriteLine();
Console.WriteLine("1d) FARE TEKERLEGI");

Temizle();
Ekle("40", 4);

{
    izgara.CurrentCell = izgara.Rows[0].Cells[1];
    izgara.BeginEdit(true);
    Application.DoEvents();

    if (izgara.EditingControl is ComboBox kutu)
    {
        // ComboBox tekerlegi OnMouseWheel'de degil WndProc'ta isliyor;
        // gercek yolu sinamak icin WM_MOUSEWHEEL dogrudan gonderiliyor.
        var wndProc = typeof(Control).GetMethod("WndProc",
            BindingFlags.NonPublic | BindingFlags.Instance)!;

        kutu.Focus();
        Application.DoEvents();

        // Yukari dogru bes cevirim - korumasiz halde adet 1'e kadar duser.
        for (int i = 0; i < 5; i++)
        {
            var m = Message.Create(kutu.Handle, 0x020A, (IntPtr)(120 << 16), IntPtr.Zero);
            object[] arg = { m };
            wndProc.Invoke(kutu, arg);
            Application.DoEvents();
        }

        izgara.EndEdit();
        Application.DoEvents();

        Bekle("tekerlek cevrildi, adet degismemeli", "40:4");
    }
    else
    {
        Bulundu("adet hucresi acilir liste degil", "");
    }
}

// ======================================================================
//  2b) TABLO DOLUYKEN YENIDEN TARAMA
//
//  Kullanici kurallari yazdiktan sonra "DONE Uret"e basinca model
//  okunuyor ve genislik listesi TAZELENIYOR. Yazilmis kurallar bundan
//  etkilenmemeli.
// ======================================================================
Console.WriteLine();
Console.WriteLine("2b) TABLO DOLUYKEN GENISLIK LISTESI TAZELENINCE");

Temizle();
Ekle("25", 4);
Ekle("40", 6);
Ekle("90", 8);

panel.GenislikleriBildir(new[] { 25.0, 30, 40, 50, 90 });
Application.DoEvents();
Bekle("ayni genislikler yeniden bildirildi", "25:4 | 40:6 | 90:8");

// Baska bir model acildi: 90 artik yok, 60 var.
panel.GenislikleriBildir(new[] { 25.0, 40, 60 });
Application.DoEvents();
Bekle("baska model acildi, kurallar yine duruyor", "25:4 | 40:6 | 90:8");

panel.GenislikleriBildir(new[] { 25.0, 30, 40, 50, 90 });
Application.DoEvents();

// ======================================================================
//  3) SİLME
// ======================================================================
Console.WriteLine();
Console.WriteLine("3) SATIR SILME");

Temizle();
Ekle("25", 4);
Ekle("30", 6);
Ekle("40", 8);

Sil(1);
Bekle("ortadaki satir silindi", "25:4 | 40:8");

Sil(0);
Bekle("ilk satir silindi", "40:8");

Sil(0);
Bekle("son satir da silindi", "");

if (izgara.AllowUserToDeleteRows) Gecti("satir silme ACIK (Delete tusu calisir)");
else Bulundu("satir silinemiyor", "AllowUserToDeleteRows kapali");

if (izgara.RowHeadersVisible || Dugme("Seçili satırı sil") != null)
    Gecti("silme icin gorunur bir yol var (satir basligi ya da dugme)");
else
    Bulundu("silmenin gorunur yolu yok",
        "satir basliklari gizli ve 'Seçili satırı sil' dugmesi yok");

// ======================================================================
//  4) BOŞ / YARIM SATIR
// ======================================================================
Console.WriteLine();
Console.WriteLine("4) BOS VE YARIM SATIR");

Temizle();
Ekle("40", 6);
Ekle(null!, null!);
Bekle("tamamen bos satir yok sayilir", "40:6");

Temizle();
Ekle("40", 6);
Ekle("90", null!);
Bekle("adeti girilmemis satir yok sayilir", "40:6");

Temizle();
Ekle("40", 6);
Ekle(null!, 8);
Bekle("genisligi girilmemis satir yok sayilir", "40:6");

// ======================================================================
//  5) TİK KAPALIYKEN TABLO PASİF Mİ
// ======================================================================
Console.WriteLine();
Console.WriteLine("5) TIK KAPALIYKEN");

Temizle();
Ekle("40", 6);

tik.Checked = false;
Application.DoEvents();

if (izgara.Enabled)
    Bulundu("tik kapaliyken tablo hala aktif",
        "kullanici hicbir ise yaramayan bir tabloyu duzenleyebiliyor");
else
    Gecti("tik kapaninca tablo pasiflesti");

var tara = Dugme("Projedeki genişlikleri tara");
if (tara != null && tara.Enabled)
    Bulundu("tik kapaliyken tarama dugmesi aktif", "pasif olmali");
else if (tara != null)
    Gecti("tik kapaninca tarama dugmesi de pasiflesti");

// Kurallar KAYBOLMAMALI - tiki geri acinca geri gelmeli.
tik.Checked = true;
Application.DoEvents();

if (!izgara.Enabled)
    Bulundu("tik geri acildi ama tablo pasif kaldi", "");
else
    Bekle("tik geri acilinca kurallar yerinde", "40:6");

// ======================================================================
//  6) UYARILAR
// ======================================================================
Console.WriteLine();
Console.WriteLine("6) UYARI METINLERI");

Temizle();
Ekle("45", 6);    // projede 45 yok
if (uyari.Text.Contains("45"))
    Gecti("projede olmayan genislik uyarisi yaziliyor");
else
    Bulundu("projede olmayan genislik uyarisi yok", $"uyari: '{uyari.Text}'");

Temizle();
Ekle("25", 4);    // 30, 40, 50, 90 kuralsiz
if (uyari.Text.Contains("SERBEST"))
    Gecti("kuralsiz kalan genislikler uyarisi yaziliyor");
else
    Bulundu("kuralsiz genislik uyarisi yok", $"uyari: '{uyari.Text}'");

Temizle();
Ekle("90", 4);    // 90 cm'de ciroz tabani 4'ten buyuk
if (uyari.Text.Contains("ATLANIR") || uyari.Text.Contains("çiroz"))
    Gecti("ciroz tabanini saglamayan satir uyarisi yaziliyor");
else
    Bulundu("ciroz taban uyarisi yok", $"uyari: '{uyari.Text}'");

// ======================================================================
//  7) GİDİŞ-DÖNÜŞ: Yukle -> Oku
// ======================================================================
Console.WriteLine();
Console.WriteLine("7) YUKLE / OKU GIDIS-DONUSU");

var kaynak = new Ayarlar
{
    MontajTabaniAcik = true,
    MontajAdetleri = new List<MontajAdetKurali>
    {
        new() { BwCm = 25, Adet = 4 },
        new() { BwCm = 40, Adet = 6 },
        new() { BwCm = 40, Adet = 8 },
        new() { BwCm = 90, Adet = 12 },
    },
};

panel.Yukle(kaynak);
Application.DoEvents();
Bekle("Yukle ile konan kurallar aynen okunuyor", "25:4 | 40:6 | 40:8 | 90:12");

// Yüklenen kuralda projede olmayan bir genişlik varsa da görünmeli.
panel.Yukle(new Ayarlar
{
    MontajTabaniAcik = true,
    MontajAdetleri = new List<MontajAdetKurali> { new() { BwCm = 33, Adet = 6 } },
});
Application.DoEvents();
Bekle("projede olmayan genislik de listede gorunuyor", "33:6");

// ======================================================================

Console.WriteLine();
Console.WriteLine(new string('=', 70));
Console.WriteLine(hata == 0
    ? "ADET TABLOSU ARAYUZU: BUTUN HAREKETLER DOGRU."
    : $"ADET TABLOSU ARAYUZUNDE {hata} SORUN");
Console.WriteLine(new string('=', 70));

form.Close();
return hata == 0 ? 0 : 1;

// ----------------------------------------------------------------------

Button? Dugme(string metin)
{
    Button? Ara(Control kok)
    {
        foreach (Control c in kok.Controls)
        {
            if (c is Button b && b.Text == metin) return b;

            var alt = Ara(c);
            if (alt != null) return alt;
        }

        return null;
    }

    return Ara(panel);
}
