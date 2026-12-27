using KirisDone.Core;
using KirisDone.Core.Design;
using KirisDone.Core.Dxf;
using KirisDone.Core.Excel;
using KirisDone.Core.Io;
using KirisDone.Core.Model;

namespace KirisDone.Ui;

/// <summary>
/// Kiris Donati DONE arayuzu - gui_done.py'nin karsiligi.
///
/// IKI KABUK da bunu kullanir; tek fark 1. bolumu dolduran
/// <see cref="IGirdiKaynagi"/>'dir (bagimsiz exe'de dosya secici, ETABS
/// plugin'inde acik model + dosya secenegi).
/// </summary>
public sealed class AnaPencere : Form
{
    public const string Surum = ProgramSurumu.No;

    /// <summary>Arayuzun sag altinda ve DXF paftalarinda gorunen imza.</summary>
    public const string Imza = "MG/2026";

    private static readonly int[] Caplar = { 12, 14, 16, 18, 20, 22, 25, 26, 28, 30, 32, 36, 40 };

    // gui_done.DEFAULT_CHECKED - Ø14'ler kullanici karariyla eklendi
    // (2026-08-17). Secenek taramasi olcmustu: alt listesine Ø14 eklemek
    // tek basina -5,4 t ve uyari artisi SIFIR; ilave listesine eklemek
    // celikte az kazandiriyor ama fireyi 16,1 -> 11,8 t dusuruyor.
    // Ø12 hala isaretli degil: montaj/alt icin ONERILMEZ (bkz.
    // Bars.AsgariOnerilenMontajAltCap), ilavede de yerini Ø14 aliyor.
    private static readonly Dictionary<string, int[]> VarsayilanIsaretli = new()
    {
        ["ilave"] = new[] { 14, 16, 20, 25 },
        // Montaj adedi zaten (2+ciroz) ile sabit; kucuk cap isciligi
        // azaltmaz, mesnet ilavesini buyutur. O12 bu yuzden isaretli degil.
        //
        // Liste ONCE {14,16} idi ve TAVAN buydu: ilave O25'e cikabilirken
        // montaj O16'da takiliyordu, program farki ilaveye yikmak zorunda
        // kaliyordu. Liste alt donati ile ayni yapildi; kullanici istemedigi
        // capi kutucuktan kaldirabilir.
        ["montaj"] = new[] { 14, 16, 20, 25 },
        ["alt"] = new[] { 14, 16, 20, 25 },
        ["govde"] = new[] { 12 },
    };

    private readonly IGirdiKaynagi _girdi;

    private readonly Dictionary<string, Dictionary<int, CheckBox>> _capKutulari = new()
    {
        ["ilave"] = new(), ["montaj"] = new(), ["alt"] = new(), ["govde"] = new(),
    };

    private readonly TextBox _ciktiKlasoru = new();
    private readonly TextBox _gunluk = new();
    private readonly Button _calistir = new();
    private readonly Button _klasoruAc = new();

    private readonly TextBox _paspayi = Alan("30");
    private readonly TextBox _etriyeCap = Alan("10");
    private readonly TextBox _defaultCiroz = Alan("1");
    private readonly TextBox _fck = Alan("30");

    /// <summary>
    /// Hangi yonetmelige gore tasarlanacagi. Secim butun hesap katmanina
    /// DesignParams.Yonetmelik uzerinden gider; ciktilarda madde numaralari
    /// da buna gore yazilir.
    /// </summary>
    private readonly ComboBox _yonetmelik = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList, Width = 260,
    };

    /// <summary>
    /// Parametre kutusunun altindaki uzun aciklama. Icindeki madde
    /// numaralari ve kesme kurallari yonetmelige gore degistigi icin sabit
    /// metin degil; YonetmeligeGoreYenile() yazar.
    /// </summary>
    private readonly Label _parametreNotu = new()
    {
        ForeColor = Color.FromArgb(0x55, 0x55, 0x55),
        AutoSize = true, MaximumSize = new Size(900, 0),
    };

    /// <summary>Secili yonetmeligin iki ayirt edici kuralini yazar.</summary>
    private readonly Label _sarilmaKatsayiNotu = new()
    {
        AutoSize = true, Margin = new Padding(6, 6, 2, 0), ForeColor = SystemColors.GrayText,
    };
    private readonly TextBox _fyk = Alan("420");
    private readonly TextBox _etriyeAralik = Alan("150");
    private readonly TextBox _etriyeKol = Alan("2");
    private readonly TextBox _disEtriye = Alan("0");
    private readonly ComboBox _duseyKomb = new() { Width = 150 };
    private readonly ComboBox _kesmeKomb = new() { Width = 230 };

    /// <summary>Kesme icin BIRDEN COK kombinasyon secimi (kutu '; ' ile birlesmis adlari tutar).</summary>
    private readonly Button _kesmeKombSec = new() { Text = "Seç...", AutoSize = true, Margin = new Padding(2, 2, 6, 2) };

    // Eksenel kuvvet kombinasyonlari (egilme) - kolon gibi kiris kontrolu (2026-11-06).
    private readonly ComboBox _eksenelKomb = new() { Width = 230 };
    private readonly Button _eksenelKombSec = new() { Text = "Seç...", AutoSize = true, Margin = new Padding(2, 2, 6, 2) };
    private readonly TextBox _mpMr = Alan("1.4");
    private readonly TextBox _sarilmaS = Alan("100");
    private readonly TextBox _govdeEsik = Alan("600");
    private readonly TextBox _surekliUst = Alan("0.50");

    // Surekli ust orani icin KAYDIRMA CUBUGU (2026-11-06): kutu yerinde kalir (tam sayi
    // girmek icin); cubuk ve altindaki cumle oranin NE YAPTIGINI gosterir.
    private readonly TrackBar _oranCubugu = new()
    {
        Minimum = 25, Maximum = 100, TickFrequency = 5, SmallChange = 5, LargeChange = 10,
        Value = 50, Width = 300, AutoSize = false, Height = 32,
    };
    private readonly Label _oranYazi = new()
    {
        AutoSize = true, MaximumSize = new Size(760, 0),
        ForeColor = Color.FromArgb(0x55, 0x55, 0x55), Margin = new Padding(6, 0, 0, 4),
    };
    private bool _oranEsliyor;

    /// <summary>
    /// Deprem Tasarim Sinifi - TBDY 7.4.2.3'teki %50 / %30 ayrimi buna
    /// bagli. Program bugune kadar hep %50 uyguluyordu; varsayilan o.
    /// </summary>
    private readonly ComboBox _dts = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList, Width = 150,
    };
    private readonly TextBox _cubukAralik = Alan("50");
    private readonly TextBox _azamiAralik = Alan("200");

    /// <summary>"Done duzenle" sekmesindeki elle secimler.</summary>
    private DoneOverrideSeti _elleSecimler = new();
    private readonly DoneDuzenlePaneli _duzenle = new();
    private readonly AyarlarPaneli _ayarlar = new();

    /// <summary>
    /// Son TAM kosumun kesme sonuclari. "Uygula" bunlari yeniden hesaplamaz -
    /// kullanici karari: ciroz/etriye zaten asgariden secildi, elle mudahale
    /// yalnizca boyuna donatiyi ve ona bagli degerleri degistirsin.
    /// </summary>
    private PipelineOnbellek? _kesmeOnbellek;

    /// <summary>
    /// Kullanicinin ZATEN kabul ettigi "DIKKAT" uyarilari.
    ///
    /// Bu soru HER kosumda soruluyordu, "Uygula"da da. Kullanici Hayir derse
    /// ya da pencereyi fark etmezse kosum sessizce durup DXF'ler eski
    /// halinde kaliyordu. Girdi degismedikce ayni uyari bir daha sorulmuyor.
    /// </summary>
    private string _kabulEdilenUyarilar = "";

    /// <summary>Bu kosum elle mudahale kosumu mu (kesme atlanacak mi)?</summary>
    private bool _onbellekliKosum;

    /// <summary>
    /// Son okunan ETABS tablolari (2026-11-04). Buyuk modelde ETABS'in tasarim tablolarini
    /// uretmesi dakikalar suruyor; "Uygula" ve parametre degistirip yeniden uretme her seferinde
    /// bastan okuyordu. Tablolar salt okunur - ayni nesne tekrar tekrar cozulebilir
    /// ("Doneler ile oyna" da boyle yapiyor).
    /// </summary>
    private EtabsTables? _sonTablolar;
    private DateTime _sonOkuma;

    private readonly CheckBox _yenidenOku = new()
    {
        Text = "Modeli ETABS'tan yeniden oku", Checked = true, AutoSize = true,
        Margin = new Padding(16, 7, 0, 0),
    };
    private TabControl? _sekmeler;
    private readonly TextBox _kenetlenme = Alan("40");
    private readonly TextBox _bindirme = Alan("50");
    private readonly TextBox _ilaveOrani = Alan("4");
    private readonly CheckBox _acilimUret = new() { Text = "Acilim DXF", Checked = true, AutoSize = true };
    private readonly CheckBox _csvUret = new() { Text = "Cizim programi CSV", Checked = true, AutoSize = true };

    private string? _sonCiktiKlasoru;

    /// <summary>Surekli ust orani kutusunun aciklamasi - yonetmelik atfi dahil.</summary>
    private readonly ToolTip _oranIpucu = new()
    {
        AutoPopDelay = 40000, InitialDelay = 250, ShowAlways = true,
    };

    // ------------------------------------------------------------------
    //  KULLANICI PROFILI - "Ayarlarim"
    //
    //  Kullanici kendi adiyla kaydeder, sonraki acilista listeden secince
    //  butun ayarlari geri gelir. Dosyalar program klasorunde DEGIL,
    //  %APPDATA%\KirisDone\profiller altinda - guncelleme ya da yeniden
    //  kurulum bunlara dokunmaz. Ayrintili gerekce: Core\Model\Profil.cs
    // ------------------------------------------------------------------

    /// <summary>
    /// Acilista son kullanilan profil kendiliginden yuklensin mi?
    ///
    /// Sinamalar bunu KAPATIR: yoksa gelistiricinin kendi kayitli ayarlari
    /// teste sizar ve sonuc makineden makineye degisir.
    /// </summary>
    public static bool ProfilOtomatikYuklensin = true;

    private readonly ComboBox _profil = new()
    {
        DropDownStyle = ComboBoxStyle.DropDown, Width = 190,
    };

    /// <summary>Liste programca degistirilirken secim olayi is yapmasin.</summary>
    private bool _profilYukleniyor;

    public AnaPencere(IGirdiKaynagi girdi)
    {
        _girdi = girdi ?? throw new ArgumentNullException(nameof(girdi));

        Text = $"Kiris Donati DONE Uretici {Surum} ({Yonetmelik.TS500.Madde.Etiket})";
        StartPosition = FormStartPosition.CenterScreen;
        // Parametre bolumu uzun; 800 px yukseklikte islem kaydi tamamen
        // eziliyordu (kullanici pencereyi elle asagi buyutmek zorunda kaldi).
        // Ayrica 2. sekmedeki matrisler icin de daha genis bir baslangic lazim.
        Font = new Font("Segoe UI", 9F);
        // 2026-10-13: sabit 1360x900 / en az 1000x760 kucuk ve olcekli ekranda tasiyordu - ekrana sigdir.
        EkranaSigdir.Uygula(this, new Size(1360, 900), new Size(800, 560));

        ArayuzuKur();
    }

    private static TextBox Alan(string deger) => new() { Text = deger, Width = 55 };

    // ==================================================================
    //  arayuz
    // ==================================================================

    private void ArayuzuKur()
    {
        var kok = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 8, Padding = new Padding(8),
        };
        for (int i = 0; i < 6; i++) kok.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        kok.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        kok.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        kok.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // --- 0) sag ust: kullanicinin kendi ayarlari ---
        kok.Controls.Add(ProfilCubugu());

        // --- 1) girdi (kabuga gore degisen TEK bolum) ---
        var g1 = Kutu(_girdi.Baslik);
        g1.Controls.Add(_girdi.PanelOlustur());
        kok.Controls.Add(g1);

        // --- 2) caplar ---
        var g2 = Kutu("2) Kullanilabilir Donati Caplari (santiyede stok/tercih)");
        var capPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, AutoSize = true,
        };
        capPanel.Controls.Add(CapSatiri("Ilave (mesnet ust)", "ilave"));
        capPanel.Controls.Add(CapSatiri("Montaj (ust surekli)*", "montaj"));
        capPanel.Controls.Add(CapSatiri("Alt donati", "alt"));
        capPanel.Controls.Add(CapSatiri("Govde donatisi", "govde"));
        capPanel.Controls.Add(new Label
        {
            Text = "* Montaj adedi zaten (2+ciroz) ile sabittir; kucuk cap secmek isciligi " +
                   "azaltmaz, mesnet ilavesini buyutur. Ø12 bu yuzden varsayilan olarak " +
                   "isaretli degildir.",
            ForeColor = Color.FromArgb(0x55, 0x55, 0x55),
            AutoSize = true, MaximumSize = new Size(900, 0),
        });
        g2.Controls.Add(capPanel);
        kok.Controls.Add(g2);

        // --- 3) parametreler ---
        var g3 = Kutu("3) Parametreler");
        var pPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 6, AutoSize = true,
        };

        foreach (var yn in Yonetmelik.Hepsi) _yonetmelik.Items.Add(yn);
        _yonetmelik.SelectedIndexChanged += (_, _) => YonetmeligeGoreYenile();
        _mpMr.TextChanged += (_, _) => SarilmaNotunuYaz();
        _yonetmelik.SelectedItem = Yonetmelik.TS500;
        YonetmeligeGoreYenile();

        pPanel.Controls.Add(Satir(
            ("Yonetmelik:", _yonetmelik), ("", _sarilmaKatsayiNotu)));

        pPanel.Controls.Add(Satir(
            ("Paspayi (mm):", _paspayi),
            ("Etriye/Ciroz Capi (mm):", _etriyeCap),
            ("Asgari Ciroz Adedi:", _defaultCiroz),
            ("Cubuklar arasi net aralik (mm)  en az:", _cubukAralik),
            ("en cok:", _azamiAralik)));

        pPanel.Controls.Add(Satir(
            ("Kesme tahkiki -   fck (MPa):", _fck),
            ("fyk (MPa):", _fyk),
            ("Etriye Araligi s (mm):", _etriyeAralik),
            ("Sarilma s (mm):", _sarilmaS),
            ("Etriye Kol Sayisi:", _etriyeKol),
            ("Dis Etriye Adedi:", _disEtriye)));

        pPanel.Controls.Add(Satir(
            ("TASARIM kesmesi - D ile artirilmis kombinasyon(lar):", _kesmeKomb),
            ("", _kesmeKombSec),
            ("Govde donatisi h esigi (mm):", _govdeEsik),
            ("Deprem Tasarim Sinifi:", _dts)));

        // Oran KENDI satirinda: kutu + kaydirma cubugu yan yana (2026-11-06). Eskiden kutu uzun
        // kesme satirinin icinde, cubuk ayri satirdaydi; kullanici cubugu bulamadi.
        var oranSatiri = new FlowLayoutPanel
        {
            AutoSize = true, WrapContents = false, Dock = DockStyle.Fill, Margin = new Padding(0, 4, 0, 0),
        };
        oranSatiri.Controls.Add(new Label
        {
            Text = "SUREKLI UST / MESNET USTU ORANI:", AutoSize = true, Margin = new Padding(6, 8, 2, 0),
        });
        _surekliUst.Margin = new Padding(2, 5, 8, 0);
        oranSatiri.Controls.Add(_surekliUst);
        oranSatiri.Controls.Add(new Label
        {
            Text = "← çok ilave, ince montaj", AutoSize = true, Margin = new Padding(2, 8, 2, 0),
        });
        oranSatiri.Controls.Add(_oranCubugu);
        oranSatiri.Controls.Add(new Label
        {
            Text = "kalın montaj, az ilave →", AutoSize = true, Margin = new Padding(2, 8, 2, 0),
        });
        pPanel.Controls.Add(oranSatiri);
        pPanel.Controls.Add(_oranYazi);
        _oranCubugu.ValueChanged += (_, _) => OranCubuktanKutuya();
        _surekliUst.TextChanged += (_, _) => OranKutudanCubuga();
        // Kutunun ustunde fare tekerlegi de 0.05 adimla oynatir.
        _surekliUst.MouseWheel += (_, e) =>
        {
            int yeni = _oranCubugu.Value + (e.Delta > 0 ? 5 : -5);
            _oranCubugu.Value = Math.Max(_oranCubugu.Minimum, Math.Min(_oranCubugu.Maximum, yeni));
        };
        OranKutudanCubuga();

        pPanel.Controls.Add(Satir(
            ("EKSENEL kuvvet - egilme kombinasyon(lar)i (kolon gibi kiris, |N| > 0.10 Ac fck):", _eksenelKomb),
            ("", _eksenelKombSec)));
        _eksenelKombSec.Click += (_, _) =>
        {
            var adaylarE = KombinasyonAdaylari();
            if (adaylarE.Count == 0) { KesmeKombinasyonlariniSec(); return; }
            if (KombinasyonPenceresi.CokluSec(this, adaylarE, _eksenelKomb.Text, "Eksenel kuvvet (egilme kombinasyonlari)") is { } se)
                _eksenelKomb.Text = se;
        };
        new ToolTip { AutoPopDelay = 20000 }.SetToolTip(_eksenelKombSec,
            "Eğilme için kullandığınız kombinasyonları seçin. Basınç ya da çekme Ac·fck'nin %10'unu" + Environment.NewLine +
            "aşan kiriş KOLON GİBİ donatılır (TBDY 7.4.1.2): iki yönde sargı, yan yüz donatısı, kesitte" + Environment.NewLine +
            "yatay çirozlar. Boş bırakılırsa bu kontrol yapılmaz.");

        _kesmeKombSec.Click += (_, _) => KesmeKombinasyonlariniSec();
        new ToolTip { AutoPopDelay = 20000 }.SetToolTip(_kesmeKombSec,
            "Kesme için birden çok kombinasyon seçin. Kuvvet tablosu yalnız bunlarla okunur," + Environment.NewLine +
            "tasarım kesmesi seçilenlerin en büyüğünden alınır.");

        _dts.Items.Add("DTS 1, 1a, 2, 2a");
        _dts.Items.Add("DTS 3, 3a, 4, 4a");
        _dts.SelectedIndex = 0;
        _dts.SelectedIndexChanged += (_, _) => DtsIpucunuYaz();

        OranIpucunuYaz();

        pPanel.Controls.Add(Satir(
            ("Mp bilgisi icin -   Dusey yuk kombinasyonu:", _duseyKomb),
            ("Mp / Mr orani:", _mpMr)));

        var r4 = Satir(
            ("Acilim -   Kenetlenme (xcap):", _kenetlenme),
            ("Bindirme (xcap):", _bindirme),
            ("Mesnet ilavesi ln/", _ilaveOrani));
        r4.Controls.Add(_acilimUret);
        r4.Controls.Add(_csvUret);
        pPanel.Controls.Add(r4);

        // Uzun aciklama sayfayi asagi itiyor ve dugmeleri ekranin disina tasiyordu
        // (2026-11-04). Varsayilan gizli; isteyen baglantiyla acar.
        var aciklamaAc = new LinkLabel { Text = "Parametre açıklamalarını göster", AutoSize = true, Margin = new Padding(3, 4, 0, 2) };
        _parametreNotu.Visible = false;
        aciklamaAc.LinkClicked += (_, _) =>
        {
            _parametreNotu.Visible = !_parametreNotu.Visible;
            aciklamaAc.Text = _parametreNotu.Visible ? "Parametre açıklamalarını gizle" : "Parametre açıklamalarını göster";
        };
        pPanel.Controls.Add(aciklamaAc);
        pPanel.Controls.Add(_parametreNotu);

        g3.Controls.Add(pPanel);
        kok.Controls.Add(g3);

        // --- 4) cikti klasoru ---
        var g4 = Kutu("4) Cikti Klasoru (her kat icin ayri DXF + done listesi Excel)");
        var ciktiPanel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, AutoSize = true,
            Padding = new Padding(4),
        };
        ciktiPanel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        ciktiPanel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _ciktiKlasoru.Dock = DockStyle.Fill;
        ciktiPanel.Controls.Add(_ciktiKlasoru);

        var gozat = new Button { Text = "Gozat...", AutoSize = true };
        gozat.Click += (_, _) => KlasorSec();
        ciktiPanel.Controls.Add(gozat);

        g4.Controls.Add(ciktiPanel);
        kok.Controls.Add(g4);

        // --- dugmeler ---
        var dugmeler = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true };

        _calistir.Text = "DONE Uret (DXF + Excel)";
        _calistir.AutoSize = true;
        _calistir.Padding = new Padding(10, 4, 10, 4);
        _calistir.Click += async (_, _) => await CalistirAsync();
        dugmeler.Controls.Add(_calistir);

        dugmeler.Controls.Add(_yenidenOku);
        new ToolTip { AutoPopDelay = 20000 }.SetToolTip(_yenidenOku,
            "İşaretliyse tablolar ETABS'tan (ya da Excel dosyasından) baştan okunur." + Environment.NewLine +
            "İşaretsizse son okuma kullanılır: parametre değiştirip yeniden üretmek saniyeler sürer." + Environment.NewLine +
            "Modeli ETABS'ta değiştirdiyseniz (analiz / tasarım yeniden koştuysa) işaretleyin." + Environment.NewLine +
            "2. sayfadaki 'Uygula' her zaman son okumayı kullanır.");

        _klasoruAc.Text = "Cikti Klasorunu Ac";
        _klasoruAc.AutoSize = true;
        _klasoruAc.Enabled = false;
        _klasoruAc.Click += (_, _) => KlasoruAc();
        dugmeler.Controls.Add(_klasoruAc);

        var kirdet = new Button
        {
            Text = "Kirdet Ayarlari...", AutoSize = true, Margin = new Padding(12, 3, 0, 3),
        };
        kirdet.Click += (_, _) => KirdetAyarlariniDuzenle();
        dugmeler.Controls.Add(kirdet);

        var oyna = new Button
        {
            Text = "Doneler ile oyna...", AutoSize = true, Margin = new Padding(12, 3, 0, 3),
        };
        oyna.Click += async (_, _) => await OynaAsync();
        dugmeler.Controls.Add(oyna);

        // Dugmeler kayan sayfanin ICINDE DEGIL: 1. sekmenin altinda sabit serit (asagida).
        // Sayfa uzayinca "DONE Uret" ekranin disinda kalip ulasilamiyordu (2026-11-04).
        kok.Controls.Add(new Panel { Height = 0, Margin = Padding.Empty });

        // --- gunluk ---
        var g5 = Kutu("Islem Kaydi");
        _gunluk.Multiline = true;
        _gunluk.ReadOnly = true;
        _gunluk.ScrollBars = ScrollBars.Both;
        _gunluk.WordWrap = false;
        _gunluk.Dock = DockStyle.Fill;
        _gunluk.Font = new Font("Consolas", 9F);
        _gunluk.BackColor = SystemColors.Window;
        g5.Controls.Add(_gunluk);
        g5.Dock = DockStyle.Fill;
        // Gunluk artik 1. sekmenin icinde DEGIL: her sekmenin altinda, ustundeki
        // ayirici surklenerek buyutulup kucultulen ayri bir panel (2026-11-04).
        // Eskiden parametreler uzayinca ezilip gorunmez oluyordu.
        kok.Controls.Add(new Panel { Height = 0, Margin = Padding.Empty });   // eski satirin yeri

        // --- imza: sag altta, silik ---
        kok.Controls.Add(new Label
        {
            Text = Imza,
            Dock = DockStyle.Fill,
            TextAlign = ContentAlignment.MiddleRight,
            ForeColor = Color.FromArgb(0xB0, 0xB0, 0xB0),
            Font = new Font("Segoe UI", 8F),
            Margin = new Padding(0, 2, 2, 0),
            AutoSize = false,
            Height = 16,
        });

        // --- uc sekme: uretim, elle duzenleme, ayarlar ---
        _sekmeler = new TabControl { Dock = DockStyle.Fill };

        // Pencere icerikten kucukse sayfa KAYDIRILSIN; eskiden satirlar eziliyor, alt kisim gorunmuyordu.
        var s1 = new TabPage("1) Done Uret") { UseVisualStyleBackColor = true };

        // Ust: kayan alan (parametreler); alt: SABIT dugme seridi - her zaman gorunur.
        // Kayan alandaki icerik DOCK EDILMEZ: WinForms kaydirma cubugunu yalniz dock
        // edilmemis denetimler icin hesaplar; dock edilince sayfa kaymiyor, alt kisim kayboluyordu.
        var sayfa = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        sayfa.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        sayfa.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sayfa.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        var kaydir = new Panel { Dock = DockStyle.Fill, AutoScroll = true, Margin = Padding.Empty };
        kok.Dock = DockStyle.None;
        kok.Location = new Point(0, 0);
        kok.AutoSize = true;
        kok.AutoSizeMode = AutoSizeMode.GrowAndShrink;
        kok.RowStyles[5] = new RowStyle(SizeType.AutoSize);
        kok.RowStyles[6] = new RowStyle(SizeType.AutoSize);
        kaydir.Controls.Add(kok);
        // Genislik sayfaya uysun (en az 900 px; daha darsa yatay kaydirma).
        void Genislet() => kok.MinimumSize = new Size(
            Math.Max(900, kaydir.ClientSize.Width - SystemInformation.VerticalScrollBarWidth), 0);
        kaydir.Resize += (_, _) => Genislet();

        dugmeler.Dock = DockStyle.Fill;
        dugmeler.Padding = new Padding(8, 4, 8, 4);
        dugmeler.BackColor = SystemColors.ControlLight;

        sayfa.Controls.Add(kaydir, 0, 0);
        sayfa.Controls.Add(dugmeler, 0, 1);
        s1.Controls.Add(sayfa);
        _sekmeler.TabPages.Add(s1);

        var s2 = new TabPage("2) Done Duzenle") { UseVisualStyleBackColor = true, AutoScroll = true };
        _duzenle.Uygulandi += async (_, _) => await UygulaAsync();
        s2.Controls.Add(_duzenle);
        _sekmeler.TabPages.Add(s2);

        var s3 = new TabPage("3) Ayarlar") { UseVisualStyleBackColor = true, AutoScroll = true };
        _ayarlar.GenislikTaramasiIstendi += (_, _) => GenislikleriTara();
        s3.Controls.Add(_ayarlar);
        _sekmeler.TabPages.Add(s3);

        // Sekmeler ustte, gunluk altta; ayirici surklenebilir.
        var anaBol = new SplitContainer
        {
            Dock = DockStyle.Fill, Orientation = Orientation.Horizontal, FixedPanel = FixedPanel.Panel2,
        };
        anaBol.Panel1.Controls.Add(_sekmeler);
        anaBol.Panel2.Controls.Add(g5);
        Controls.Add(anaBol);

        // Boyutlar ancak pencere olusunca belli (SplitContainer erken atamada istisna atiyor).
        // Eskiden yalniz Shown'da bir kez deneniyordu; o an yukseklik 300'un altindaysa
        // (olcekli ekran, eklentinin pencereyi sonradan boyutlamasi) hic ayarlanmiyor,
        // SplitContainer'in varsayilan 50 px'i kaliyor ve FixedPanel yuzunden gunluk
        // ~45 px'te CAKILI kaliyordu (2026-11-05). Artik boyut her degistiginde, gecerli
        // bir yukseklik gelene kadar denenir.
        g5.AutoSize = false;
        bool bolAyarli = false;
        void BolAyarla()
        {
            if (bolAyarli) return;
            int h = anaBol.Height;
            if (h < 300) return;
            try
            {
                anaBol.Panel1MinSize = 200;
                anaBol.Panel2MinSize = 90;
                int gunluk = Math.Max(130, Math.Min(240, h / 4));
                anaBol.SplitterDistance = Math.Max(200, h - gunluk);
                bolAyarli = true;
            }
            catch (Exception) { /* boyut henuz tutarsiz - bir sonraki degisimde */ }
        }
        anaBol.SizeChanged += (_, _) => BolAyarla();
        Shown += (_, _) => BolAyarla();

        // Girdi secilince cikti klasorunu oner
        if (_girdi is DosyaGirdisi d)
        {
            d.Secildi += CiktiKlasorunuOner;
            d.Secildi += () => _yenidenOku.Checked = true;   // baska dosya secildi: son okuma gecersiz
        }

        ProfilListesiniTazele(ProfilOtomatikYuklensin ? Profil.SonSecilen : "",
                              uygula: ProfilOtomatikYuklensin, sessiz: true);
    }

    // ==================================================================
    //  kullanici profili
    // ==================================================================

    private Control ProfilCubugu()
    {
        var cubuk = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, WrapContents = false,
            FlowDirection = FlowDirection.RightToLeft, Margin = new Padding(0, 0, 0, 2),
        };

        var ipucu = new ToolTip { AutoPopDelay = 20000, InitialDelay = 350 };

        // Aciklama ekrana degil IPUCUNA yazilir - sayfa kompakt kalsin.
        void Ip(Control hedef, params string[] satirlar)
            => ipucu.SetToolTip(hedef, string.Join(Environment.NewLine, satirlar));

        var sil = new Button { Text = "Sil", AutoSize = true, Margin = new Padding(6, 1, 0, 1) };
        sil.Click += (_, _) => ProfiliSil();
        Ip(sil, "Seçili ayar takımını siler. Diğer kullanıcıları etkilemez.");
        cubuk.Controls.Add(sil);

        var kaydet = new Button
        {
            Text = "Ayarları Kaydet", AutoSize = true, Margin = new Padding(6, 1, 0, 1),
        };
        kaydet.Click += (_, _) => ProfiliKaydet();
        Ip(kaydet,
            "Kutudaki adla bütün ayarlarınızı kaydeder: yönetmelik, çap listeleri,",
            "parametreler ve 3. sekmedeki tiklerin hepsi.",
            "",
            "Ayarlar programın kendi klasöründe DEĞİL, kendi kullanıcı klasörünüzde",
            "durur. Program güncellense veya yeniden kurulsa da yerinde kalır.");
        cubuk.Controls.Add(kaydet);

        _profil.SelectedIndexChanged += (_, _) =>
        {
            if (_profilYukleniyor) return;
            if (_profil.SelectedItem is string ad) ProfiliUygula(ad);
        };
        Ip(_profil,
            "Kendi adınızı yazıp 'Ayarları Kaydet'e basın.",
            "Sonraki açılışlarda listeden kendinizi seçmeniz yeterli.");
        cubuk.Controls.Add(_profil);

        cubuk.Controls.Add(new Label
        {
            Text = "Ayarlarım:", AutoSize = true, Margin = new Padding(0, 6, 2, 0),
        });

        return cubuk;
    }

    /// <summary>Listeyi diskten tazeler ve istenen adi secer.</summary>
    private void ProfilListesiniTazele(string secilecek, bool uygula, bool sessiz = false)
    {
        _profilYukleniyor = true;
        try
        {
            _profil.Items.Clear();
            foreach (string ad in Profil.Adlar()) _profil.Items.Add(ad);

            int i = _profil.Items.IndexOf(secilecek);
            if (i >= 0) _profil.SelectedIndex = i;
            else _profil.Text = secilecek;
        }
        finally
        {
            _profilYukleniyor = false;
        }

        if (uygula && secilecek.Length > 0 && _profil.SelectedIndex >= 0)
            ProfiliUygula(secilecek, sessiz);
    }

    private void ProfiliKaydet()
    {
        string ad = _profil.Text.Trim();

        if (ad.Length == 0)
        {
            MessageBox.Show(this,
                "Önce sağ üstteki kutuya bir ad yazın (örneğin kendi adınız).",
                "Ayarları Kaydet", MessageBoxButtons.OK, MessageBoxIcon.Information);
            _profil.Focus();
            return;
        }

        try
        {
            // Var olan dosyanin UZERINE yazilir ama taninmayan anahtarlari
            // korunur - baska bir surumun ayarini silmeyelim diye.
            var pr = Profil.Yukle(ad) ?? new Profil(ad);
            ProfileYaz(pr);
            pr.Kaydet();

            Profil.SonSecilen = ad;
            ProfilListesiniTazele(ad, uygula: false);
            Log($"Ayarlar kaydedildi: {ad}  ({Profil.Yol(ad)})");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Ayarlar kaydedilemedi:\r\n" + ex.Message,
                "Ayarları Kaydet", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    private void ProfiliSil()
    {
        string ad = _profil.Text.Trim();
        if (ad.Length == 0) return;

        if (MessageBox.Show(this, $"'{ad}' ayarları silinsin mi?", "Sil",
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
            return;

        try
        {
            Profil.Sil(ad);
            ProfilListesiniTazele("", uygula: false);
            _profil.Text = "";
            Log($"Ayarlar silindi: {ad}");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Silinemedi:\r\n" + ex.Message, "Sil",
                MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }

    /// <summary>Ekrandaki her seyi profile yazar.</summary>
    internal void ProfileYaz(Profil pr)
    {
        pr.Yaz("yonetmelik", SeciliYonetmelik.Ad);

        pr.Yaz("paspayi", _paspayi.Text.Trim());
        pr.Yaz("etriye_cap", _etriyeCap.Text.Trim());
        pr.Yaz("asgari_ciroz", _defaultCiroz.Text.Trim());
        pr.Yaz("cubuk_aralik_en_az", _cubukAralik.Text.Trim());
        pr.Yaz("cubuk_aralik_en_cok", _azamiAralik.Text.Trim());

        pr.Yaz("fck", _fck.Text.Trim());
        pr.Yaz("fyk", _fyk.Text.Trim());
        pr.Yaz("etriye_aralik", _etriyeAralik.Text.Trim());
        pr.Yaz("sarilma_s", _sarilmaS.Text.Trim());
        pr.Yaz("etriye_kol", _etriyeKol.Text.Trim());
        pr.Yaz("dis_etriye", _disEtriye.Text.Trim());

        pr.Yaz("kesme_kombinasyonu", _kesmeKomb.Text.Trim());
        pr.Yaz("eksenel_kombinasyonu", _eksenelKomb.Text.Trim());
        pr.Yaz("dusey_kombinasyon", _duseyKomb.Text.Trim());
        pr.Yaz("govde_esigi", _govdeEsik.Text.Trim());
        pr.Yaz("surekli_ust_orani", _surekliUst.Text.Trim());
        pr.Yaz("dts", _dts.SelectedIndex <= 0 ? "1-2" : "3-4");
        pr.Yaz("mp_mr", _mpMr.Text.Trim());

        pr.Yaz("kenetlenme", _kenetlenme.Text.Trim());
        pr.Yaz("bindirme", _bindirme.Text.Trim());
        pr.Yaz("ilave_orani", _ilaveOrani.Text.Trim());

        pr.Yaz("acilim_dxf", _acilimUret.Checked);
        pr.Yaz("cizim_csv", _csvUret.Checked);

        foreach (string rol in new[] { "ilave", "montaj", "alt", "govde" })
            pr.YazCaplar("cap." + rol, SeciliCaplar(rol));

        ProfilAyar.Yaz(pr, _ayarlar.Oku());
    }

    /// <summary>
    /// Sayi kutusuna profilden deger yazar.
    ///
    /// Deger SAYI DEGILSE yok sayilir. Elle duzenlenmis ya da baska bir
    /// surumden gelmis bozuk bir satir yuzunden kullanici "gecerli bir sayi
    /// olmali" hatasina takilmasin diye.
    /// </summary>
    private static void SayiKutusu(TextBox kutu, Profil pr, string anahtar)
    {
        string v = pr.Oku(anahtar, "").Trim();
        if (v.Length == 0) return;

        if (!double.TryParse(v.Replace(',', '.'),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out _))
            return;

        kutu.Text = v;
    }

    /// <summary>Profildeki degerleri ekrana yazar. Eksik anahtar = dokunma.</summary>
    internal void ProfiliUygula(string ad, bool sessiz = false)
    {
        var pr = Profil.Yukle(ad);
        if (pr == null) return;

        // YONETMELIK ONCE: secimi degistirmek kenetlenme/bindirme
        // kutularini yeniden yaziyor, sonra gelen degerler onu ezmeli.
        string ynAd = pr.Oku("yonetmelik", SeciliYonetmelik.Ad);
        foreach (var y in Yonetmelik.Hepsi)
            if (string.Equals(y.Ad, ynAd, StringComparison.Ordinal))
                _yonetmelik.SelectedItem = y;

        SayiKutusu(_paspayi, pr, "paspayi");
        SayiKutusu(_etriyeCap, pr, "etriye_cap");
        SayiKutusu(_defaultCiroz, pr, "asgari_ciroz");
        SayiKutusu(_cubukAralik, pr, "cubuk_aralik_en_az");
        SayiKutusu(_azamiAralik, pr, "cubuk_aralik_en_cok");

        SayiKutusu(_fck, pr, "fck");
        SayiKutusu(_fyk, pr, "fyk");
        SayiKutusu(_etriyeAralik, pr, "etriye_aralik");
        SayiKutusu(_sarilmaS, pr, "sarilma_s");
        SayiKutusu(_etriyeKol, pr, "etriye_kol");
        SayiKutusu(_disEtriye, pr, "dis_etriye");

        _kesmeKomb.Text = pr.Oku("kesme_kombinasyonu", _kesmeKomb.Text);
        _eksenelKomb.Text = pr.Oku("eksenel_kombinasyonu", _eksenelKomb.Text);
        _duseyKomb.Text = pr.Oku("dusey_kombinasyon", _duseyKomb.Text);
        SayiKutusu(_govdeEsik, pr, "govde_esigi");
        SayiKutusu(_surekliUst, pr, "surekli_ust_orani");
        _dts.SelectedIndex = pr.Oku("dts", "1-2") == "3-4" ? 1 : 0;
        SayiKutusu(_mpMr, pr, "mp_mr");

        // Kenetlenme/bindirme ACI'de formulden gelir ve kutu kapalidir;
        // o zaman profildeki sayi yazilmaz.
        if (_kenetlenme.Enabled) SayiKutusu(_kenetlenme, pr, "kenetlenme");
        if (_bindirme.Enabled) SayiKutusu(_bindirme, pr, "bindirme");
        SayiKutusu(_ilaveOrani, pr, "ilave_orani");

        _acilimUret.Checked = pr.Oku("acilim_dxf", _acilimUret.Checked);
        _csvUret.Checked = pr.Oku("cizim_csv", _csvUret.Checked);

        foreach (string rol in new[] { "ilave", "montaj", "alt", "govde" })
        {
            var caplar = pr.OkuCaplar("cap." + rol);
            if (caplar == null) continue;

            foreach (var (cap, kutu) in _capKutulari[rol])
                kutu.Checked = caplar.Contains(cap);
        }

        _ayarlar.Yukle(ProfilAyar.Oku(pr, _ayarlar.Oku()));

        Profil.SonSecilen = ad;
        if (!sessiz) Log($"'{ad}' ayarlari yuklendi.");
    }

    private static GroupBox Kutu(string baslik) => new()
    {
        Text = baslik, Dock = DockStyle.Fill, AutoSize = true,
        Padding = new Padding(6, 4, 6, 6),
    };

    private FlowLayoutPanel CapSatiri(string etiket, string rol)
    {
        var satir = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Margin = new Padding(0, 2, 0, 2) };
        satir.Controls.Add(new Label { Text = etiket + ":", Width = 145, AutoSize = false, TextAlign = ContentAlignment.MiddleLeft });

        foreach (int d in Caplar)
        {
            var kutu = new CheckBox
            {
                Text = $"Ø{d}",
                Checked = VarsayilanIsaretli[rol].Contains(d),
                AutoSize = true,
                Margin = new Padding(2, 3, 2, 3),
            };
            _capKutulari[rol][d] = kutu;
            satir.Controls.Add(kutu);
        }

        return satir;
    }

    /// <summary>DTS kutusunun aciklamasi - secime gore oran degisiyor.</summary>
    private void DtsIpucunuYaz()
    {
        var y = SeciliYonetmelik;
        bool yuksek = _dts.SelectedIndex <= 0;
        double oran = yuksek ? y.MesnetAltOran : y.MesnetAltOranDusuk;

        _oranIpucu.SetToolTip(_dts, string.Join(Environment.NewLine, new[]
        {
            "Kiriş MESNEDİNDEKİ alt donatı, aynı mesnetteki üst donatının en",
            "az bu oranı kadar olmak zorunda.",
            "",
            y.Madde.MesnetAlt + ":",
            "   DTS 1, 1a ve DTS 2, 2a  ->  %50",
            "   diğer durumlarda        ->  %30'a indirilebilir",
            "",
            $"Şu anki seçimle oran: %{Py.F(oran * 100, 0)}",
            "",
            y.MesnetAltOran == y.MesnetAltOranDusuk
                ? "Seçili yönetmelikte böyle bir ayrım yok; seçim sonucu değiştirmez."
                : "Program bu seçenek açılana kadar (2026-09-12) hep %50 uyguluyordu.",
        }));
    }

    private void OranCubuktanKutuya()
    {
        if (_oranEsliyor) return;
        _oranEsliyor = true;
        _surekliUst.Text = (_oranCubugu.Value / 100.0).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
        _oranEsliyor = false;
        OranYazisiniGuncelle();
    }

    private void OranKutudanCubuga()
    {
        if (!_oranEsliyor &&
            double.TryParse(_surekliUst.Text.Trim().Replace(',', '.'), System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out double v))
        {
            _oranEsliyor = true;
            _oranCubugu.Value = Math.Max(_oranCubugu.Minimum,
                                Math.Min(_oranCubugu.Maximum, (int)Math.Round(v * 100)));
            _oranEsliyor = false;
        }
        OranYazisiniGuncelle();
    }

    /// <summary>Oranin donatiya etkisini duz Turkce anlatir.</summary>
    private void OranYazisiniGuncelle()
    {
        double r = _oranCubugu.Value / 100.0;
        int yuzde = (int)Math.Round(r * 100);
        string etki = r <= 0.30
            ? "Yönetmelik tabanına yakın: montaj ince, mesnet ilavesi kalın ve çok. En az çelik; " +
              "mesnette sıkışma ve ikinci sıra riski en yüksek."
            : r <= 0.55
                ? "Dengeli: montaj ve ilave yükü paylaşır."
                : r <= 0.80
                    ? "Montaj ağırlıklı: ilaveler küçülür, mesnet çoğunlukla tek sıra kalır; " +
                      "bir miktar fazla çelik."
                    : "Montaj mesnetin neredeyse tamamını taşır: ilave nadiren gerekir. " +
                      "En sade uygulama, en çok çelik.";
        _oranYazi.Text =
            $"Montaj ≥ {r:0.00} × mesnet üstü donatı: mesnet donatısının en az %{yuzde}'i açıklık " +
            $"boyunca kesilmeden devam eder, kalanı ilave. {etki} " +
            $"(Taban {DesignParams.TbdySurekliUstTaban:0.00}, altına inilmez.)";
    }

    /// <summary>
    /// Surekli ust orani kutusunun aciklamasi. Yonetmelik degisince
    /// atif da degistigi icin ayri bir yordam.
    /// </summary>
    private void OranIpucunuYaz()
    {
        _oranIpucu.SetToolTip(_surekliUst, string.Join(Environment.NewLine, new[]
        {
            "Açıklığı baştan başa geçen ÜST (montaj) donatısı, aynı kirişin",
            "MESNETİNDEKİ üst donatının en az bu oranı kadar olmalı.",
            "",
            "Yönetmelik tabanı 1/4'tür (" + SeciliYonetmelik.Madde.SurekliUst + ");",
            "daha küçük bir sayı girilirse program sessizce 1/4'e yükseltir.",
            "",
            "Bu kutu gerekli MONTAJ alanını doğrudan belirler:",
            "   gerekli = en büyüğü( açıklık ortası talebi ;",
            "                        bu oran × mesnet üstü ;",
            "                        asgari donatı ) + burulma payı",
            "",
            "0.50 girerseniz mesnet donatısının yarısı açıklık boyunca devam",
            "eder; montaj kalınlaşır, mesnet ilavesi küçülür.",
            "0.25 girerseniz montaj genelde açıklık ortası talebiyle kalır ve",
            "fark mesnet ilavesine gider.",
            "",
            "Hangi terimin kazandığını 2. sayfada montaj kutusunun üzerine",
            "gelerek görebilirsiniz.",
        }));
    }

    /// <summary>Arayuzde secili yonetmelik profili.</summary>
    private Yonetmelik SeciliYonetmelik
        => _yonetmelik.SelectedItem as Yonetmelik ?? Yonetmelik.TS500;

    /// <summary>
    /// Yonetmelik degisince arayuzu ona gore ayarlar.
    ///
    /// Kenetlenme ve bindirme ACI'de FORMULDEN gelir (25.4.2.3); kutulardaki
    /// sayi o zaman kullanilmaz. Kutuyu acik birakmak "girdigim sayi gecerli"
    /// yanilgisi yaratir - bu yuzden kapatiliyor.
    /// </summary>
    private void YonetmeligeGoreYenile()
    {
        var yn = SeciliYonetmelik;

        Text = $"Kiris Donati DONE Uretici {Surum} ({yn.Madde.Etiket})";

        bool elle = yn.KenetlenmeHesapli is null;
        _kenetlenme.Enabled = elle;
        _bindirme.Enabled = elle;
        if (!elle)
        {
            // Ø20 UST donati icin ornek - kutu kapali, yalnizca fikir versin.
            _kenetlenme.Text = Py.F(yn.KenetlenmeHesapli!(30, 420, 20, true), 0);
            _bindirme.Text = Py.F(yn.BindirmeHesapli!(30, 420, 20, true), 0);
        }
        else
        {
            _kenetlenme.Text = Py.G(yn.KenetlenmeCap);
            _bindirme.Text = Py.G(yn.BindirmeCap);
        }

        OranIpucunuYaz();
        DtsIpucunuYaz();

        SarilmaNotunuYaz();

        // Mp/Mr kutusu ACI'de kullanilmaz - Mpr'nin kendi carpani var.
        _mpMr.Enabled = yn.MprAkmaCarpani <= 0;

        _parametreNotu.Text = ParametreNotu(yn);
        _ayarlar.YonetmeligiGoster(yn);
    }

    /// <summary>
    /// Yonetmelik notu. Mp/Mr icin KUTUDAKI degeri yazar; once profilin varsayilanini
    /// (1.4) yaziyordu, kutuda 1.25 varken "Mp = 1.4 x Mr" gorunuyordu.
    /// </summary>
    private void SarilmaNotunuYaz()
    {
        var yn = SeciliYonetmelik;
        string oran = _mpMr.Text.Trim().Length > 0 ? _mpMr.Text.Trim() : Py.G(yn.MpMrOrani);
        _sarilmaKatsayiNotu.Text =
            $"Sarilma bolgesi {Py.G(yn.SarilmaKatsayi)}h ({yn.Madde.Sarilma}); " +
            (yn.MprAkmaCarpani > 0
                ? $"kapasite kesmesi Mpr ile ({yn.Madde.KapasiteKesmesi})"
                : $"kapasite kesmesi Mp = {oran} x Mr ({yn.Madde.KapasiteKesmesi})");
    }

    /// <summary>Parametre kutusunun altindaki aciklamayi yonetmelige gore yazar.</summary>
    private static string ParametreNotu(Yonetmelik yn)
    {
        string nl = Environment.NewLine;
        string taban = Py.G(yn.SurekliUstOran);

        string kapasite = yn.MprAkmaCarpani > 0
            ? "Kapasite kesmesi: Ve = Vdy + (Mpri+Mprj)/ln. Mpr, akma dayanimi " +
              $"{Py.G(yn.MprAkmaCarpani)} x fy alinarak ve dayanim azaltma katsayisi " +
              "UYGULANMADAN hesaplanir; DIKDORTGEN ve TEK DONATILI kesit kabulu " +
              "(basinc donatisi ve tabliye katkisi ihmal edilir - Ve bu yuzden hafif " +
              $"DUSUK cikar). {yn.Madde.KapasiteKesmesi}."
            : "Kapasite kesmesi: Ve = Vdy + (Mpi+Mpj)/ln. Mp ~= (Mp/Mr orani) x Mr; Mr " +
              "tasarim dayanimlariyla, DIKDORTGEN ve TEK DONATILI kesit kabulüyle " +
              "hesaplanir (basinc donatisi ve tabliye katkisi ihmal edilir - Ve bu " +
              $"yuzden hafif DUSUK cikar). {yn.Madde.KapasiteKesmesi}.";

        string kenetlenme = yn.KenetlenmeHesapli is null
            ? ""
            : nl + "Kenetlenme ve bindirme bu yonetmelikte FORMULDEN gelir (cap ve beton " +
                   "sinifina bagli); o iki kutu bu yuzden KAPALIDIR ve icindeki sayi " +
                   "yalnizca Ø20 icin ornektir.";

        string kesmeNotu = yn.DepremdeVcSifir
            ? (yn.VcSifirDepremPayi > 0
                ? $" Sarilma bolgesinde deprem kesmesi toplam kesmenin yarisini asarsa betonun kesme katkisi SIFIR alinir ({yn.Madde.VcSifir})"
                : " Sarilma bolgesinde betonun kesme katkisi SIFIR alinir") +
              $" ve etriye araligi en cok min({(yn.SarilmaAralikYuksekligeGore ? "h" : "d")}/4, {Py.G(yn.SarilmaAralikCapCarpani)}db, " +
              $"{Py.G(yn.SarilmaAralikUstMm)} mm) olabilir ({yn.Madde.Sarilma})."
            : "";

        return
            "Surekli ust / mesnet ustu orani. Mesnet ustundeki donati iki parcadan " +
            "olusur: acikligi bastan basa gecen MONTAJ ve yalniz mesnet cevresinde " +
            "duran ILAVE. Bu kutu, montajin mesnet ustu donatisinin en az ne kadarini " +
            "tasiyacagini soyler; kalani ilaveye kalir." + nl +
            "0.50 girildiginde montaj mesnet donatisinin yarisini tasir, yani ilave " +
            $"montaji hicbir zaman gecemez. {taban} girilseydi montaj yalnizca bu " +
            "kadarini tasir ve ilave cok daha buyurdu. Buyuk deger = kalin montaj + " +
            "kucuk ilave; kucuk deger = ince montaj + kocaman ilave." + nl +
            $"Yonetmeligin verdigi TABAN {taban}'tir ve altina inilemez; program daha " +
            "kucuk bir sayi girilirse tabani uygular." + nl +
            "Ciroz adedi iki kaynagin buyugudur: genislik kurali (santiye) ve KESME " +
            $"KAPASITESI ihtiyaci (V2 zarfi, {yn.Ad} kesme kurallari).{kesmeNotu} " +
            "Montaj/alt donati adedi >= 2 + ciroz ve her halukarda >= 4'tur - 3 adet " +
            "montaj/alt donatisi kullanilmaz." + nl +
            kapasite + kenetlenme;
    }

    private static FlowLayoutPanel Satir(params (string Etiket, Control Alan)[] ogeler)
    {
        // WrapContents = TRUE: uzun parametre satiri pencereye sigmayinca alt
        // satira sarar. False iken "Dis Etriye Adedi" kutusu pencerenin
        // DISINDA kaliyordu - etiketi kesik gorunuyor, kutusu hic gorunmuyordu.
        var satir = new FlowLayoutPanel
        {
            AutoSize = true, WrapContents = true, Dock = DockStyle.Fill,
            Margin = new Padding(0, 2, 0, 2),
        };

        foreach (var (etiket, alan) in ogeler)
        {
            satir.Controls.Add(new Label
            {
                Text = etiket, AutoSize = true, Margin = new Padding(6, 6, 2, 0),
            });
            alan.Margin = new Padding(0, 3, 10, 3);
            satir.Controls.Add(alan);
        }

        return satir;
    }

    // ==================================================================
    //  yardimci islemler
    // ==================================================================

    private void CiktiKlasorunuOner()
    {
        if (_ciktiKlasoru.Text.Trim().Length > 0) return;
        string? oneri = _girdi.VarsayilanCiktiKlasoru();
        if (oneri != null) _ciktiKlasoru.Text = oneri;
    }

    private void KlasorSec()
    {
        using var dlg = new FolderBrowserDialog { Description = "Cikti klasorunu sec" };
        if (dlg.ShowDialog() == DialogResult.OK) _ciktiKlasoru.Text = dlg.SelectedPath;
    }

    /// <summary>
    /// "Kirdet Ayarlari" - onek ve kat kodlari.
    ///
    /// Kat listesi MODELDEN geliyor, o yuzden tablolar okunuyor; tasarim
    /// KOSTURULMUYOR (yalnizca kat adlari ve kotlar lazim). Ayar cikti
    /// klasorune yazilir, DONE uretilirken oradan okunur.
    /// </summary>
    /// <summary>
    /// 3. sekmedeki adet kurallarinin acilir listesini doldurmak icin
    /// modeldeki kiris kesit genisliklerini okur. TASARIM CALISTIRILMAZ.
    ///
    /// Kullanicinin elle aralik yazmasi bu yuzden gerekmiyor: genislik
    /// projede gercekten bulunan degerlerden seciliyor.
    /// </summary>
    private void GenislikleriTara()
    {
        try
        {
            Cursor = Cursors.WaitCursor;
            Log("Kesit genislikleri icin model okunuyor (tasarim calistirilmiyor)...");

            var genislikler = _girdi.GenislikleriTara(Log);

            if (genislikler.Count == 0)
            {
                MessageBox.Show(this,
                    "Modelde cozulebilen bir kiris kesiti bulunamadi." + Environment.NewLine +
                    Environment.NewLine +
                    "Kesit adinda 'genislik x yukseklik' kalibi araniyor (B30X60, K30/60).",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            _ayarlar.GenislikleriBildir(genislikler);
            Log($"Projede {genislikler.Count} farkli kesit genisligi bulundu: " +
                string.Join(", ", genislikler.Select(Py.G)) + " cm");
        }
        catch (Exception ex)
        {
            MessageBox.Show(this, "Model okunamadi:" + Environment.NewLine + ex.Message,
                Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }

    private void KirdetAyarlariniDuzenle()
    {
        string dizin = _ciktiKlasoru.Text.Trim();

        if (dizin.Length == 0)
        {
            MessageBox.Show(this,
                "Once 4. bolumden CIKTI KLASORUNU secin." + Environment.NewLine +
                Environment.NewLine +
                "Kirdet ayarlari o klasore 'kirdet-ayarlari.csv' olarak kaydediliyor " +
                "ve DONE uretilirken oradan okunuyor.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        try
        {
            Cursor = Cursors.WaitCursor;
            Log("Kirdet ayarlari icin model okunuyor (tasarim calistirilmiyor)...");

            EtabsTables tablolar = _girdi.Yukle(Log);

            var katlar = tablolar.Flex.Select(f => f.Story)
                                      .Where(x => x.Length > 0)
                                      .Distinct()
                                      .ToList();

            if (katlar.Count == 0)
            {
                MessageBox.Show(this, "Modelde kiris bulunamadi - kat listesi cikarilamadi.",
                    Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Directory.CreateDirectory(dizin);
            string yol = Path.Combine(dizin, KirdetAyarlari.DosyaAdi);

            var ayar = KirdetAyarlari.Yukle(yol) ?? KirdetAyarlari.Varsayilan(tablolar, katlar);

            // Modelde yeni kat cikmissa eklenir; eski ayarlar KORUNUR.
            var varsayilan = KirdetAyarlari.Varsayilan(tablolar, katlar);
            foreach (var k in varsayilan.Katlar)
                if (ayar.Kat(k.EtabsKat) == null)
                    ayar.Katlar.Add(k);

            Cursor = Cursors.Default;

            using var dlg = new KirdetAyarDialog(ayar);
            if (dlg.ShowDialog(this) != DialogResult.OK) return;

            ayar.Kaydet(yol);
            Log($"Kirdet ayarlari kaydedildi: {yol}");
        }
        catch (EtabsFileException ex)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception ex)
        {
            Log("HATA: " + ex);
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }

    private void KlasoruAc()
    {
        string? d = _sonCiktiKlasoru ?? (_ciktiKlasoru.Text.Trim().Length > 0 ? _ciktiKlasoru.Text.Trim() : null);
        if (d != null && Directory.Exists(d))
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(d) { UseShellExecute = true });
    }

    private void Log(string mesaj)
    {
        if (InvokeRequired) { BeginInvoke(() => Log(mesaj)); return; }

        _gunluk.AppendText($"[{DateTime.Now:HH:mm:ss}] {mesaj}\r\n");
    }

    private List<int> SeciliCaplar(string rol)
        => _capKutulari[rol].Where(kv => kv.Value.Checked).Select(kv => kv.Key).ToList();

    private static double Sayi(TextBox kutu, string ad)
    {
        if (double.TryParse(kutu.Text.Trim(), System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double v))
            return v;

        // Turkce klavyede virgullu girilebilir - onu da kabul et.
        if (double.TryParse(kutu.Text.Trim().Replace(',', '.'),
                System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out v))
            return v;

        throw new GirdiYokException($"'{ad}' gecerli bir sayi olmali.");
    }

    /// <summary>
    /// Toplu (arayuzsuz) kosum icin: pencerenin O ANKI ayarlarini verir.
    /// Dogrulamada kullaniliyor - boylece arayuzun varsayilanlari ve
    /// parametre ayristirmasi da sinanmis oluyor, ayri bir kopya degil.
    /// </summary>
    internal (DesignParams P, bool Acilim, bool Csv) AyarlariOku()
        => (ParametreleriTopla(), _acilimUret.Checked, _csvUret.Checked);

    /// <summary>Toplu kosumda kombinasyonu onceden ayarlamak icin.</summary>
    internal void KombinasyonAyarla(string dusey, string? kesme = null)
    {
        _duseyKomb.Text = dusey;
        if (kesme != null) _kesmeKomb.Text = kesme;
    }

    internal void CiktilariYazToplu(PipelineSonucu sonuc, EtabsTables tablolar,
                                    string ciktiDizin, bool acilim, bool csv)
        => CiktilariYaz(sonuc, tablolar, ciktiDizin, acilim, csv);

    /// <summary>
    /// Surekli ust donati orani. Yonetmelik tabani 0.25; altina girilirse
    /// sessizce yukseltilir, cunku yonetmelik sarti pazarlik konusu degil.
    /// </summary>
    private double SurekliUstOku()
    {
        double v = Sayi(_surekliUst, "Surekli ust / mesnet ustu orani");

        if (v < DesignParams.TbdySurekliUstTaban)
        {
            Log($"Surekli ust orani {v:0.##} girilmisti; yonetmelik tabani " +
                $"{DesignParams.TbdySurekliUstTaban:0.##} uygulaniyor.");
            return DesignParams.TbdySurekliUstTaban;
        }

        return Math.Min(v, 1.0);
    }

    private DesignParams ParametreleriTopla()
    {
        foreach (var (rol, etiket) in new[]
                 {
                     ("ilave", "Ilave"), ("montaj", "Montaj"), ("alt", "Alt"), ("govde", "Govde"),
                 })
        {
            if (SeciliCaplar(rol).Count == 0)
                throw new GirdiYokException($"{etiket} icin en az bir cap secin.");
        }

        var p = new DesignParams
        {
            PaspayiMm = Sayi(_paspayi, "Paspayi"),
            AsgariCubukAraligiMm = Math.Max(Bars.MinClearSpacingMm,
                Sayi(_cubukAralik, "Cubuklar arasi en az net aralik")),
            AzamiCubukAraligiMm = Sayi(_azamiAralik, "Cubuklar arasi en cok net aralik"),
            EtriyeCapMm = Sayi(_etriyeCap, "Etriye/Ciroz Capi"),
            DefaultCiroz = (int)Sayi(_defaultCiroz, "Asgari Ciroz Adedi"),
            IlaveCaplar = SeciliCaplar("ilave"),
            MontajCaplar = SeciliCaplar("montaj"),
            AltCaplar = SeciliCaplar("alt"),
            GovdeCaplar = SeciliCaplar("govde"),
            Fck = Sayi(_fck, "fck"),
            Fyk = Sayi(_fyk, "fyk"),
            SMm = Sayi(_etriyeAralik, "Etriye Araligi"),
            EtriyeKolSayisi = Sayi(_etriyeKol, "Etriye Kol Sayisi"),
            DisEtriyeAdedi = Sayi(_disEtriye, "Dis Etriye Adedi"),
            DuseyKombinasyon = _duseyKomb.Text.Trim(),
            KesmeKombinasyonu = _kesmeKomb.Text.Trim(),
            EksenelKombinasyonu = _eksenelKomb.Text.Trim(),
            SarilmaSMm = Sayi(_sarilmaS, "Sarilma s"),
            GovdeHEsigiMm = Sayi(_govdeEsik, "Govde h esigi"),
            MpMr = Sayi(_mpMr, "Mp / Mr orani"),
            SurekliUstOran = SurekliUstOku(),
            Dts = _dts.SelectedIndex <= 0
                ? DepremTasarimSinifi.BirVeyaIki
                : DepremTasarimSinifi.UcVeyaDort,
            KenetlenmeCap = Sayi(_kenetlenme, "Kenetlenme"),
            BindirmeCap = Sayi(_bindirme, "Bindirme"),
            IlaveOrani = 1.0 / Sayi(_ilaveOrani, "Mesnet ilavesi orani"),
            Yonetmelik = SeciliYonetmelik,
            Ayarlar = _ayarlar.Oku(),
        };

        if (p.SMm <= 0 || p.Fck <= 0 || p.Fyk <= 0)
            throw new GirdiYokException("fck, fyk ve etriye araligi sifirdan buyuk olmali.");

        // Uygulama alt siniri - daha sik etriye betonun yerlesmesini engeller.
        double asgari = DesignParams.EtriyeAsgariAralikMm;
        if (p.SMm < asgari || p.SarilmaSMm < asgari)
            throw new GirdiYokException(
                $"Etriye araligi {Py.G(asgari)} mm'den kucuk olamaz (uygulama siniri).\r\n" +
                $"Girilen: orta {Py.G(p.SMm)} mm, sarilma {Py.G(p.SarilmaSMm)} mm.");

        return p;
    }

    // ==================================================================
    //  calistir
    // ==================================================================

    /// <summary>
    /// Metraji etkileyen serbest parametreleri tarar ve karsilastirma
    /// tablosunu acar. Secilen secenek arayuze GERI YAZILIR - boylece
    /// "DONE Uret"e bastiginda o ayarlarla uretir.
    /// </summary>
    private async Task OynaAsync()
    {
        try
        {
            var p = ParametreleriTopla();
            var tablolar = await Task.Run(() => _girdi.Yukle(Log));

            Log("Secenekler taraniyor (her biri tam bir tasarim kosumu)...");
            Cursor = Cursors.WaitCursor;

            var secenekler = await Task.Run(() =>
                SecenekTarayici.Tara(tablolar, p, s => Log("  " + s)));

            Cursor = Cursors.Default;
            Log($"{secenekler.Count} secenek olculdu.");

            var secilen = SecenekPenceresi.Goster(this, secenekler);
            if (secilen == null) return;

            ParametreleriYaz(secilen);
            Log("Secenek arayuze uygulandi - uretmek icin 'DONE Uret'e basin.");
        }
        catch (GirdiYokException ex)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (Exception ex)
        {
            Log("HATA: " + ex.Message);
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            Cursor = Cursors.Default;
        }
    }

    /// <summary>Secilen secenegin parametrelerini arayuz alanlarina yazar.</summary>
    private void ParametreleriYaz(DesignParams p)
    {
        foreach (var (rol, liste) in new (string, List<int>)[]
                 {
                     ("ilave", p.IlaveCaplar), ("montaj", p.MontajCaplar),
                     ("alt", p.AltCaplar), ("govde", p.GovdeCaplar),
                 })
        {
            foreach (var kv in _capKutulari[rol]) kv.Value.Checked = liste.Contains(kv.Key);
        }

        _etriyeAralik.Text = Py.G(p.SMm);
        _sarilmaS.Text = Py.G(p.SarilmaSMm);
        _govdeEsik.Text = Py.G(p.GovdeHEsigiMm);
        _defaultCiroz.Text = Py.G(p.DefaultCiroz);
    }

    /// <summary>
    /// "Done duzenle" sekmesindeki Uygula. Ayri bir yol degil, ayni kosumun
    /// kendisi - boylece elle secimle uretilen done ile normal done arasinda
    /// hicbir davranis farki olmaz.
    /// </summary>
    /// <summary>Kombinasyon adlari: canli modelde ETABS'tan, dosyada son okumanin kuvvet tablosundan.</summary>
    private IReadOnlyList<string> KombinasyonAdaylari()
    {
        var adlar = _girdi.KombinasyonAdlari();
        if (adlar.Count > 0) return adlar;
        if (_sonTablolar?.Forces is { } f) return Core.Shear.Capacity.KombinasyonListesi(f);
        return _kesmeKomb.Items.Cast<object>().Select(x => x.ToString() ?? "").Where(x => x.Length > 0).ToList();
    }

    private void KesmeKombinasyonlariniSec()
    {
        var adaylar = KombinasyonAdaylari();
        if (adaylar.Count == 0)
        {
            MessageBox.Show(this, "Kombinasyon listesi henüz yok. Excel dosyasından okuyorsanız önce bir kez " +
                "DONE Üret'e basın; kombinasyonlar dosyadaki kuvvet tablosundan gelir.", Text,
                MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (KombinasyonPenceresi.CokluSec(this, adaylar, _kesmeKomb.Text, "Kesme tasarimi (D ile artirilmis)") is { } s)
            _kesmeKomb.Text = s;
    }

    private async Task UygulaAsync()
    {
        if (_elleSecimler.Sayi == 0)
        {
            MessageBox.Show(this,
                "Henuz elle bir secim yapilmadi. Matriste bir hucreye CIFT TIKLAYIN.",
                Text, MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }

        _sekmeler!.SelectedIndex = 0;      // kullanici islem kaydini gorsun

        // Ne gonderildigi kayda gecsin - "uyguladim ama cizim degismedi"
        // durumunda sorunun nerede koptugu buradan gorulur.
        Log($"--- ELLE SECIM: {_elleSecimler.Sayi} kiris ---");
        foreach (var o in _elleSecimler.Hepsi.Take(10))
            Log($"    {o.Story}/{o.Beam}: montaj {o.MontajAdet}O{o.MontajCap}, " +
                $"alt {o.AltAdet}O{o.AltCap}, govde {o.GovdeAdet}O{o.GovdeCap}, " +
                $"ilave I {o.IlaveAdetI}O{o.IlaveCapI}, J {o.IlaveAdetJ}O{o.IlaveCapJ}");
        if (_elleSecimler.Sayi > 10) Log($"    ... ve {_elleSecimler.Sayi - 10} kiris daha");

        // Kesme hesabi TEKRARLANMAZ (kullanici karari): ciroz ve etriye zaten
        // asgariden secildi. Boyuna donati buyudugunde kapasite kesmesi de
        // buyur; done listesindeki kesme sutunlari onceki tam kosumundur.
        _onbellekliKosum = _kesmeOnbellek is { Dolu: true };

        if (_onbellekliKosum)
            Log("Elle mudahale kosumu: kesme tahkiki ve kapasite kesmesi " +
                "ATLANIYOR, kesme sutunlari onceki tam kosumdan geliyor.");

        try
        {
            await CalistirAsync();
        }
        finally
        {
            _onbellekliKosum = false;
        }
    }

    private async Task CalistirAsync()
    {
        _calistir.Enabled = false;
        _gunluk.Clear();

        try
        {
            var p = ParametreleriTopla();

            // DEGISIKLIK (2026-10-10): fyk = 50 MPa ile kosulmus bir done'da (C50 + B500C modelde) kesme
            // ciroz'u ~8 kat sisirmisti; program bunu sormadan kabul ediyordu. Makul aralik disinda ONAY istenir
            // (engellenmez - ozel malzeme olabilir). Bassiz kosum bu yoldan gecmez.
            var supheli = new List<string>();
            if (p.Fyk < 220 || p.Fyk > 600) supheli.Add($"fyk = {Py.G(p.Fyk)} MPa (beklenen 220-600, ornek B420C 420, B500C 500)");
            if (p.Fck < 16 || p.Fck > 90) supheli.Add($"fck = {Py.G(p.Fck)} MPa (beklenen 16-90)");
            if (supheli.Count > 0 &&
                MessageBox.Show(this, "Malzeme degerleri olagan disi:" + Environment.NewLine + Environment.NewLine +
                                string.Join(Environment.NewLine, supheli) + Environment.NewLine + Environment.NewLine +
                                "Kesme (ciroz) ve kapasite hesabi bu degerlerle yapilacak. Devam edilsin mi?",
                                "Malzeme kontrolu", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                return;

            string ciktiDizin = _ciktiKlasoru.Text.Trim();
            if (ciktiDizin.Length == 0) throw new GirdiYokException("Cikti klasorunu secin.");

            bool acilim = _acilimUret.Checked;
            bool csv = _csvUret.Checked;

            // BUYUK MODEL (2026-11-04): canli modelde kombinasyon adlari tablo okumadan alinir ve
            // kuvvet tablosu yalniz kesme zarfi (+ dusey kombinasyon) ile okunur. Eskiden ETABS'ta
            // secili butun kombinasyonlar okunuyordu; buyuk modelde ETABS dakikalarca donuyordu.
            var kombAdlari = _girdi.KombinasyonAdlari();
            if (kombAdlari.Count > 0)
            {
                bool Var(string ad) => kombAdlari.Contains(ad.Trim(), StringComparer.OrdinalIgnoreCase);

                // Kutudaki adlardan hicbiri modelde yoksa (ilk kez / baska model) listeden sectir.
                if (!Core.Shear.Capacity.KombinasyonKumesi(p.KesmeKombinasyonu).Any(Var))
                {
                    string secilen = KombinasyonPenceresi.CokluSec(this, kombAdlari, p.KesmeKombinasyonu,
                                         "Kesme tasarimi (D ile artirilmis)") ?? "";
                    p.KesmeKombinasyonu = secilen;
                    _kesmeKomb.Text = secilen;
                }

            }

            // Son okuma kullanilabilir mi? Uygula'da her zaman; DONE Uret'te kutu isaretsizse.
            // Gereken kombinasyon son okumanin kuvvet tablosunda yoksa (kullanici degistirdi)
            // yeniden okunur - yoksa kesme hesabi yanlis kombinasyonla yururdu.
            var gerekenKomb = Core.Shear.Capacity.KombinasyonKumesi(p.KesmeKombinasyonu)
                .Concat(Core.Shear.Capacity.KombinasyonKumesi(p.DuseyKombinasyon))
                .Concat(Core.Shear.Capacity.KombinasyonKumesi(p.EksenelKombinasyonu))
                .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            bool onbellekUygun = _sonTablolar is { } st &&
                (_onbellekliKosum || !_yenidenOku.Checked) &&
                (st.Forces == null || gerekenKomb.All(k =>
                    Core.Shear.Capacity.KombinasyonListesi(st.Forces)
                        .Contains(k, StringComparer.OrdinalIgnoreCase)));

            EtabsTables tablolar;
            if (onbellekUygun)
            {
                tablolar = _sonTablolar!;
                Log($"ETABS'tan YENIDEN OKUNMADI - {_sonOkuma:HH:mm} tarihli okuma kullaniliyor " +
                    "(model degistiyse 'Modeli ETABS'tan yeniden oku'yu isaretleyin).");
            }
            else
            {
                if (kombAdlari.Count > 0)
                {
                    var sinir = gerekenKomb
                        .Where(x => kombAdlari.Contains(x, StringComparer.OrdinalIgnoreCase))
                        .Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                    _girdi.KuvvetleriSinirla(sinir);

                    if (sinir.Count == 0)
                        Log("UYARI: kesme kombinasyonu secilmedi - kuvvet tablosu ETABS'ta SECILI butun " +
                            "kombinasyonlarla okunacak; buyuk modelde uzun surebilir.");
                }

                var okumaSuresi = System.Diagnostics.Stopwatch.StartNew();
                tablolar = await Task.Run(() => _girdi.Yukle(Log));
                Log($"Okuma {okumaSuresi.Elapsed.TotalSeconds:0.0} sn surdu. Sonraki uretimler bu okumayi " +
                    "kullanir ('Modeli ETABS'tan yeniden oku' kutusu kaldirildi).");

                _sonTablolar = tablolar;
                _sonOkuma = DateTime.Now;
                _yenidenOku.Checked = false;
            }

            // Kombinasyon listesini arayuze doldur (Python'daki komb_combo). Canli modelde
            // kuvvet tablosu artik yalniz secilenleri tasidigi icin liste modelin kendisinden.
            var adaylar = kombAdlari.Count > 0
                ? kombAdlari.ToList()
                : Core.Shear.Capacity.KombinasyonListesi(tablolar.Forces);
            BeginInvoke(() =>
            {
                // Items.Clear() duzenlenebilir ComboBox'ta METNI de siler;
                // profilden gelen kombinasyon adi boylece kayboluyordu.
                string dusey = _duseyKomb.Text, kesme = _kesmeKomb.Text, eksenel = _eksenelKomb.Text;

                _duseyKomb.Items.Clear();
                _duseyKomb.Items.AddRange(adaylar.Cast<object>().ToArray());
                _kesmeKomb.Items.Clear();
                _kesmeKomb.Items.AddRange(adaylar.Cast<object>().ToArray());

                _duseyKomb.Text = dusey;
                _kesmeKomb.Text = kesme;
                _eksenelKomb.Items.Clear();
                _eksenelKomb.Items.AddRange(adaylar.Cast<object>().ToArray());
                _eksenelKomb.Text = eksenel;

                // Ayarlar sekmesindeki genislik listesi de tazelensin -
                // kullanici ayri bir dugmeye basmak zorunda kalmasin.
                _ayarlar.GenislikleriBildir(Core.Io.KesitTarama.GenislikleriBul(tablolar));
            });

            Log($"Okundu: {tablolar.Flex.Count} egilme zarfi satiri, " +
                $"{tablolar.Sections.Count} kesit atamasi, {tablolar.Beams.Count} kiris, " +
                $"{tablolar.Points.Count} dugum noktasi" +
                (tablolar.Offsets == null ? "" : $", {tablolar.Offsets.Count} uc-offset") + ".");

            foreach (var u in tablolar.Warnings) Log("UYARI: " + u);

            var kritik = tablolar.Warnings.Where(u => u.StartsWith("DIKKAT")).ToList();
            string imza = string.Join("", kritik);

            if (kritik.Count > 0 && imza == _kabulEdilenUyarilar)
            {
                Log($"{kritik.Count} DIKKAT uyarisi daha once kabul edilmisti - " +
                    "yeniden sorulmuyor.");
            }
            else if (kritik.Count > 0)
            {
                var cevap = MessageBox.Show(this,
                    string.Join(Environment.NewLine + Environment.NewLine, kritik) +
                    Environment.NewLine + Environment.NewLine + "Yine de devam edilsin mi?",
                    Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning);

                if (cevap != DialogResult.Yes)
                {
                    Log("Kullanici uyari uzerine islemi DURDURDU - hicbir cikti " +
                        "yazilmadi, onceki dosyalar oldugu gibi kaldi.");
                    return;
                }

                _kabulEdilenUyarilar = imza;
            }
            else
            {
                _kabulEdilenUyarilar = "";
            }

            p.Override = _elleSecimler;

            // Secimleri kosumdan ONCE de yaz: kosum yarida kalsa bile
            // 'done-elle.csv' elde kalir ve ne gonderildigi belli olur.
            if (_elleSecimler.Sayi > 0)
                try { _elleSecimler.Kaydet(Path.Combine(ciktiDizin, DoneOverrideSeti.DosyaAdi)); }
                catch (Exception exc) { Log("Elle secim dosyasi yazilamadi: " + exc.Message); }

            if (_elleSecimler.Sayi > 0)
                Log($"{_elleSecimler.Sayi} kiriste elle secim uygulanacak " +
                    "('Done duzenle' sekmesi).");

            var kararlar = new PencereKararlari(this, Log);
            var onbellek = _onbellekliKosum ? _kesmeOnbellek : null;
            var sonuc = await Task.Run(() => Pipeline.Calistir(tablolar, p, kararlar, onbellek));

            // Tam kosumun kesme sonuclarini sakla - sonraki "Uygula" kullansin.
            if (onbellek == null)
                _kesmeOnbellek = new PipelineOnbellek
                {
                    Ciroz = sonuc.Ciroz,
                    CirozByBeam = sonuc.Ciroz != null
                        ? Core.Shear.ShearDesign.CirozByBeam(sonuc.Ciroz)
                        : null,
                    KesmeDetay = sonuc.KesmeDetay,
                    KesmeOzet = sonuc.KesmeOzet,
                    KesmeProps = sonuc.KesmeProps,
                    Kapasite = sonuc.Kapasite,
                };

            // Kombinasyon diyalogda secilmis olabilir - arayuze yansit.
            BeginInvoke(() =>
            {
                _duseyKomb.Text = sonuc.Params.DuseyKombinasyon;
                _kesmeKomb.Text = sonuc.Params.KesmeKombinasyonu;
                _eksenelKomb.Text = sonuc.Params.EksenelKombinasyonu;
            });

            // Secimler done'ye GERCEKTEN islendi mi? Islenmediyse cizim de
            // degismez; sebebi burada yakalanir.
            if (_elleSecimler.Sayi > 0)
            {
                int isaretli = sonuc.Done.Count(r => (r.Flags ?? "").Contains("ELLE SECILDI"));
                Log(isaretli == _elleSecimler.Sayi
                    ? $"Elle secim {isaretli} kirise islendi - cikti buna gore uretiliyor."
                    : $"DIKKAT: {_elleSecimler.Sayi} kiriste secim vardi ama done'ye " +
                      $"{isaretli} kiris islendi. Kiris adlari eslesmemis olabilir.");
            }

            await Task.Run(() => CiktilariYaz(sonuc, tablolar, ciktiDizin, acilim, csv));

            _sonCiktiKlasoru = ciktiDizin;
            _klasoruAc.Enabled = true;

            // Elle secimleri cikti klasorunde sakla - bassiz kosum da okusun.
            _elleSecimler.Kaydet(Path.Combine(ciktiDizin, DoneOverrideSeti.DosyaAdi));

            // 2. sekmeyi bu kosumun sonucuyla doldur.
            BeginInvoke(() => _duzenle.Doldur(sonuc.Done, p, _elleSecimler));

            Log("TAMAMLANDI.");
        }
        catch (GirdiYokException ex)
        {
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        catch (EtabsFileException ex)
        {
            Log("HATA: " + ex.Message);
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception ex)
        {
            Log("HATA: " + ex);
            MessageBox.Show(this, ex.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _calistir.Enabled = true;
        }
    }

    private void CiktilariYaz(PipelineSonucu sonuc, EtabsTables tablolar,
                              string ciktiDizin, bool acilim, bool csv)
    {
        Directory.CreateDirectory(ciktiDizin);
        var p = sonuc.Params;

        if (sonuc.KesmeDetay is { Count: > 0 })
        {
            string yol = Path.Combine(ciktiDizin, "kesme-tahkik-detay.csv");
            CsvOut.YazKesmeDetay(yol, sonuc.KesmeDetay);
            Log($"  Kesme detayi (tum kombinasyonlar): {yol}");
        }

        Log("Kat bazli plan DXF dosyalari yaziliyor...");
        foreach (var yol in DxfOut.WriteStoryDxfs(sonuc.Done, sonuc.Supports, ciktiDizin, p))
            Log($"  DXF: {yol}");

        if (acilim)
        {
            Log("Kiris acilimlari (boy kesit) uretiliyor...");
            var (yollar, nDizi) = Elevation.WriteStoryElevations(
                sonuc.Done, p, ciktiDizin, sonuc.Derinlikler, sonuc.Mesnetler);
            Log($"  {nDizi} surekli kiris dizisi, {yollar.Count} acilim dosyasi.");
            foreach (var yol in yollar) Log($"  ACILIM: {yol}");
        }

        if (csv)
        {
            Log("Cizim programi icin CSV yaziliyor...");
            var (yollar, _) = CsvOut.Yaz(Path.Combine(ciktiDizin, "csv"),
                sonuc.Done, p, sonuc.Derinlikler);
            foreach (var kv in yollar) Log($"  CSV: {kv.Value}");
        }

        // --- kirdet CSV: kat basina bir dosya ---
        var katlar = sonuc.Done.Select(r => r.Story).Distinct().ToList();
        string ayarYolu = Path.Combine(ciktiDizin, KirdetAyarlari.DosyaAdi);

        var kirdetAyar = KirdetAyarlari.Yukle(ayarYolu)
                         ?? KirdetAyarlari.Varsayilan(tablolar, katlar);

        // Modelde yeni kat cikmissa ayara eklenir (eski ayar korunur).
        foreach (string k in katlar)
            if (kirdetAyar.Kat(k) == null)
                kirdetAyar.Katlar.Add(new KirdetKat { EtabsKat = k, Kod = k.Replace(" ", "") });

        kirdetAyar.Kaydet(ayarYolu);

        Log("kirdet CSV yaziliyor...");
        var kirdetYollari = KirdetOut.Yaz(Path.Combine(ciktiDizin, "kirdet"),
            sonuc.Done, p, kirdetAyar, sonuc.Derinlikler, sonuc.Mesnetler, Log);
        Log($"  {kirdetYollari.Count} kirdet dosyasi.");

        string xlsx = ExcelOut.Yaz(Path.Combine(ciktiDizin, "done-listesi.xlsx"),
            sonuc.Done, sonuc.Kapasite, sonuc.KesmeOzet, sonuc.KesmeProps,
            ExcelOut.ParametreSayfasi(p, tablolar.Forces != null),
            tablolar.FrameAssignments, p);
        Log($"Done listesi: {xlsx}");

        string ciktilar = ExcelOut.YazCiktilar(
            Path.Combine(ciktiDizin, "kiris done ciktilari.xlsx"), sonuc.Done, p);
        Log($"Kiris done ciktilari: {ciktilar}");
    }

    // ==================================================================
    //  diyaloglar
    // ==================================================================

    /// <summary>
    /// Boru hattinin sorularini pencereyle cevaplar. Arka is parcaciginda
    /// cagrildigi icin her diyalog UI parcacigina gecirilir.
    /// </summary>
    private sealed class PencereKararlari : IKararlar
    {
        private readonly AnaPencere _pencere;
        private readonly Action<string> _log;

        public PencereKararlari(AnaPencere pencere, Action<string> log)
        {
            _pencere = pencere;
            _log = log;
        }

        public void Log(string mesaj) => _log(mesaj);

        private T UiIsle<T>(Func<T> is_) => _pencere.InvokeRequired
            ? (T)_pencere.Invoke(is_)!
            : is_();

        public bool MontajOnerileriniKabulEt(
            IReadOnlyList<(int Cap, int Adet, string Neden)> oneriler, IReadOnlyList<int> mevcut)
        {
            // Kullanici hakli olarak soruyor: "listemde Ø28 isaretli, nasil
            // olur da Ø26 gerekiyor?" Cevabi ONERININ YANINDA yazilmali.
            string satirlar = string.Join("\r\n", oneriler.OrderBy(o => o.Cap)
                .Select(o => $"    Ø{o.Cap}  →  {o.Adet} kirişte gerekli"
                           + (o.Neden.Length > 0 ? "\r\n         " + o.Neden : "")));

            string mesaj =
                "Montaj ve alt donatı adedi eşit olmak zorunda (etriye/çiroz kancaları " +
                "üstte ve altta aynı hizada donatı bulmalı).\r\n\r\n" +
                $"Seçtiğiniz montaj çapları ({string.Join(", ", mevcut.OrderBy(x => x).Select(d => "Ø" + d))}) " +
                "bazı kirişlerde üst talebi karşılamıyor.\r\n\r\n" +
                "Gereken en küçük çap(lar):\r\n" + satirlar + "\r\n\r\n" +
                "Listede daha kalın bir çap işaretli olsa bile o kirişte " +
                "KULLANILAMIYOR olabilir: çubuk çapı kesit genişliğine bağlı üst " +
                "o kirişte çubuklar sıraya sığmıyor olabilir.\r\n\r\n" +
                "Bu çap(lar) montaj listesine eklensin mi?\r\n" +
                "(Hayır derseniz bu kirişler 'MONTAJ ÇAPI YETERSİZ' uyarısıyla işaretlenir.)";

            return UiIsle(() => MessageBox.Show(_pencere, mesaj, _pencere.Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes);
        }

        public bool InceCaplariKabulEt(double mevcutKg, double altKg, double kazanc,
            IReadOnlyDictionary<string, List<int>> adaylar,
            int etkilenen, int uyariMevcut, int uyariAlt)
        {
            string eklenecek = string.Join("\r\n", adaylar
                .OrderBy(kv => kv.Key, StringComparer.Ordinal)
                .Select(kv => $"    {char.ToUpper(kv.Key[0]) + kv.Key[1..]}: " +
                              string.Join(", ", kv.Value.Select(d => "Ø" + d))));

            string mesaj =
                "Seçtiğiniz çaplarla done üretildi; sonuç geçerli. Yalnızca bir ölçüm " +
                "paylaşmak istiyoruz:\r\n\r\n" +
                $"    Şu anki seçim          ~{Py.F(mevcutKg / 1000.0, 1)} ton boyuna çelik\r\n" +
                $"    Daha ince çaplarla     ~{Py.F(altKg / 1000.0, 1)} ton   " +
                $"(%{Py.F(kazanc * 100, 1)} daha az)\r\n\r\n" +
                $"Bu fark {etkilenen} kirişte çap değişmesinden geliyor. İşaretlenmemiş " +
                "olan şu çaplara da izin verilirse:\r\n" + eklenecek + "\r\n\r\n" +
                $"Uyarılı satır sayısı: {uyariMevcut} → {uyariAlt}\r\n\r\n" +
                "Çap listesi çoğu zaman şantiyedeki stok ve uygulama tercihidir; bilerek " +
                "kalın seçtiyseniz mevcut done doğrudur ve olduğu gibi kullanılabilir.\r\n\r\n" +
                "İnce çaplara da izin verilerek yeniden seçilsin mi?";

            return UiIsle(() => MessageBox.Show(_pencere, mesaj, _pencere.Text,
                MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes);
        }

        public string? KombinasyonSec(IReadOnlyList<string> adaylar, string girilen, string amac)
            => UiIsle(() => KombinasyonPenceresi.Sec(_pencere, adaylar, girilen, amac));
    }
}
