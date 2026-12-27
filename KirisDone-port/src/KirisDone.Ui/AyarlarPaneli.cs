using KirisDone.Core.Design;
using KirisDone.Core.Model;

namespace KirisDone.Ui;

/// <summary>
/// "3) Ayarlar" sekmesi.
///
/// Buradaki her kutu, programın kendi kararlarından birini kullanıcıya
/// devreder. Hepsinin varsayılanı, bu sekme eklenmeden önceki davranışın
/// AYNISIDIR - hiçbirine dokunmadan çalıştırırsanız çıktı değişmez.
///
/// Sayfa İKİ SÜTUN: tek sütunda sağ taraf bomboş kalıyordu.
/// Uzun açıklamalar ekrana basılmaz, tikin üzerine gelince ipucu olarak
/// çıkar.
///
/// Panel ayarı TUTMAZ; <see cref="Oku"/> çağrıldığında ekrandaki hâli bir
/// <see cref="Ayarlar"/> nesnesine yazar. Böylece "ekranda ne varsa o
/// uygulanır" kuralı tek yerde duruyor.
/// </summary>
public sealed class AyarlarPaneli : UserControl
{
    private readonly ToolTip _ipucu = new()
    {
        AutoPopDelay = 30000, InitialDelay = 250, ReshowDelay = 100, ShowAlways = true,
    };

    private readonly CheckBox _montajTabani = Tik(
        "Montaj/alt donatı adedini kesit genişliğine göre ben vereyim");

    /// <summary>Tabloya girilen adetlerdeki sorunları anında yazar.</summary>
    private readonly Label _tabloUyari = new()
    {
        AutoSize = true, MaximumSize = new Size(430, 0),
        ForeColor = Color.FromArgb(0x8C, 0x1F, 0x11),
        Margin = new Padding(30, 0, 0, 4),
    };

    private readonly DataGridView _montajIzgara = Izgara();

    /// <summary>Tik kapalıyken pasifleşecek denetimler.</summary>
    private readonly List<Control> _tabloDenetimleri = new();

    /// <summary>Açılır listedeki adet sınırları. 2 ve 3 girilemez - 4 tabandır.</summary>
    private const int EnAzAdet = 1;
    private const int EnCokAdet = 25;

    /// <summary>Projede bulunan kesit genişlikleri (cm), küçükten büyüğe.</summary>
    private List<double> _projeGenislikleri = new();

    /// <summary>Bulunan genişlikleri yazar; henüz taranmadıysa onu söyler.</summary>
    private readonly Label _genislikNotu = new()
    {
        AutoSize = true, MaximumSize = new Size(430, 0),
        ForeColor = Color.FromArgb(0x1F, 0x4E, 0x79),
        Margin = new Padding(30, 2, 0, 4),
    };

    /// <summary>
    /// Kullanıcı "Projedeki genişlikleri tara"ya bastı. Ana pencere modeli
    /// okuyup <see cref="GenislikleriBildir"/> ile geri döner - bu panel
    /// girdi kaynağını bilmez.
    /// </summary>
    public event EventHandler? GenislikTaramasiIstendi;

    /// <summary>
    /// Üç kesitli çözüm henüz bağlanmadı. Kutu ekranda duruyor ama KAPALI:
    /// işaretlenebilen ama hiçbir şey yapmayan bir kutu, çalıştığı sanılarak
    /// kullanılır ve sessizce yanıltır.
    /// </summary>
    private readonly CheckBox _ucKesit = Tik(
        "Done, kirişi baş / orta / son olmak üzere üç kesitte versin");

    private readonly CheckBox _esitAdet = Tik(
        "Montaj adedi ile alt donatı adedi eşit olsun");

    private readonly NumericUpDown _adetFarki = new()
    {
        Minimum = 0, Maximum = 10, Value = 3, Width = 52,
    };

    private readonly CheckBox _tekSira = Tik(
        "İkinci sıra donatıya izin verme, sığmayan kirişi bayrakla");

    private readonly CheckBox _ciftAdet = Tik(
        "Donatı adetleri çift sayı olsun (simetrik yerleşim)");

    private readonly CheckBox _altSurekli = Tik(
        "Sürekli kirişte ALT donatı mesnetten kesilmeden devam etsin");

    private readonly CheckBox _montajSurekli = Tik(
        "Sürekli kirişte MONTAJ donatısı mesnetten kesilmeden devam etsin");

    private readonly CheckBox _cirozTablosu = Tik(
        "Genişliğe bağlı zorunlu çiroz adedini ben vereyim");

    private readonly DataGridView _cirozIzgara = Izgara();

    private readonly CheckBox _sarilmaOto = Tik(
        "Sarılma bölgesi etriye aralığını program seçsin");

    private readonly NumericUpDown _sarilmaAdim = new()
    {
        Minimum = 5, Maximum = 100, Increment = 5, Value = 25, Width = 52,
    };

    private readonly CheckBox _cizimdeLabel = Tik(
        "Çizimlerde kiriş adı olarak ETABS Label yaz (kapalı: UniqueName)");

    private readonly CheckBox _puanli = Tik(
        "Donatı adet/çapını PUANLA seç (metraj, yerleşim, rahatlık, uygulama)");

    private readonly ComboBox _puanProfil = new()
    {
        DropDownStyle = ComboBoxStyle.DropDownList, Width = 160,
        Items = { "Büyük proje", "Konut" },
    };

    private readonly CheckBox _puanGelismis = Tik(
        "Gelişmiş: ağırlıkları elle ayarla");

    private static NumericUpDown Agirlik(decimal v) => new()
    {
        Minimum = 0, Maximum = 100, Increment = 5, Value = v, Width = 52,
    };

    private readonly NumericUpDown _puanMetraj = Agirlik(23);
    private readonly NumericUpDown _puanYerlesim = Agirlik(42);
    private readonly NumericUpDown _puanRahatlik = Agirlik(24);
    private readonly NumericUpDown _puanUygulama = Agirlik(11);

    // Ilave "az cubuk / kalin cap" tercihi (2026-11-06'ya kadar ekranda yoktu).
    private readonly CheckBox _ilaveAzAdet = Tik(
        "İlavede az çubuk / kalın çap tercih et (2Ø14 yerine 1Ø20 gibi)");

    private readonly NumericUpDown _ilaveAzAdetTolerans = new()
    {
        Minimum = 0, Maximum = 60, Increment = 5, Value = 35, Width = 52,
    };

    // Dusey etriye kollari arasi en cok aralik (konstruktif, 2026-11-06).
    private readonly NumericUpDown _dikeyKolAralik = new()
    {
        Minimum = 0, Maximum = 800, Increment = 25, Value = 350, Width = 60,
    };

    private readonly CheckBox _icEtriye = Tik("Her kirişte en az bir iç etriye (4 düşey kol)");

    private readonly NumericUpDown _kolonYanAralik = new()
    {
        Minimum = 50, Maximum = 300, Increment = 10, Value = 130, Width = 60,
    };

    private readonly Label _yonetmelikNotu = new()
    {
        AutoSize = true, MaximumSize = new Size(430, 0),
        ForeColor = Color.FromArgb(0x55, 0x55, 0x55),
        Margin = new Padding(20, 4, 0, 0),
    };

    public AyarlarPaneli()
    {
        Dock = DockStyle.Fill;
        AutoScroll = true;

        var kok = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2,
            AutoScroll = true, Padding = new Padding(12, 10, 12, 10),
        };
        kok.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        kok.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 50));
        kok.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        kok.RowStyles.Add(new RowStyle(SizeType.Percent, 100));

        // --- üst şerit, iki sütunu da kaplar ---
        var serit = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.TopDown, WrapContents = false,
            AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 8),
        };

        serit.Controls.Add(new Label
        {
            Text = "Varsayılan hâli, bu sayfa eklenmeden önceki davranışın aynısıdır. "
                 + "Açıklama için tikin üzerine gelin.",
            AutoSize = true, MaximumSize = new Size(980, 0),
        });

        serit.Controls.Add(new Label
        {
            Text = "Hiçbir ayar yönetmelik sınırını gevşetemez. Komşu kirişlerde mesnet "
                 + "ilavesinin ortaklaştırılması ayar değildir, her zaman açıktır.",
            AutoSize = true, MaximumSize = new Size(980, 0),
            ForeColor = Color.FromArgb(0x8C, 0x1F, 0x11),
        });

        kok.Controls.Add(serit, 0, 0);
        kok.SetColumnSpan(serit, 2);

        // ================= SOL SÜTUN =================
        var sol = Sutun();

        sol.Controls.Add(Baslik("İzin verilen montaj / alt donatı adetleri"));
        sol.Controls.Add(_montajTabani);
        Ipucu(_montajTabani,
            "Bu bir TABAN değil, KESİN bir listedir: o genişlikteki kiriş",
            "yalnız yazdığınız adetlerden birini alır, aradaki sayıları alamaz.",
            "",
            "Aynı genişlik için istediğiniz kadar satır ekleyin. Program en",
            "KÜÇÜK adetten başlar, yukarı doğru dener, ilk tutan kazanır.",
            "",
            "Genişlik ARALIK olarak yazılmaz: kutuda yalnız projede gerçekten",
            "bulunan genişlikler vardır. Böylece iki kural çakışamaz ve",
            "aralarında boşluk kalamaz.",
            "",
            "Çaplar birinci sayfadaki listeden gelir.",
            "",
            "Montaj seçilirken mesnet ilavesi de yoklanır: ilave kesite",
            "yerleşmiyorsa listenin bir üstüne geçilir.",
            "",
            "Çiroz tabanı (2 + çiroz) bu listenin üstündedir; sağlamayan",
            "satır o kiriş için atlanır. Çift sayı tercihi ise bu listeyi",
            "EZEMEZ, liste kesindir.");

        // İki sütun da AÇILIR LİSTE: elle sayı yazılmadığı için yazım
        // hatası, çakışan aralık ve unutulmuş boşluk mümkün değil.
        // HER IKI SUTUN DA METIN degeri tutar (ValueType = string).
        // Bir sutunda int, digerinde string tutmak WinForms'ta bicim
        // hatasina ve hucrenin sessizce bosalmasina yol aciyor.
        _montajIzgara.Columns.Add(new DataGridViewComboBoxColumn
        {
            Name = "bw", HeaderText = "Kesit genişliği (cm)",
            FlatStyle = FlatStyle.Flat, ValueType = typeof(string),
        });
        _montajIzgara.Columns.Add(new DataGridViewComboBoxColumn
        {
            Name = "adet", HeaderText = "Adet",
            FlatStyle = FlatStyle.Flat, ValueType = typeof(string),
        });

        for (int i = EnAzAdet; i <= EnCokAdet; i++)
            AdetSutunu.Items.Add(i.ToString(System.Globalization.CultureInfo.InvariantCulture));

        _montajIzgara.Height = 150;

        // EditOnEnter KASITLI OLARAK YOK: hucreye girer girmez duzenleme
        // acilirsa, sayfa kaydirilirken fare tekerlegi acik acilir kutunun
        // uzerine denk geliyor ve secili adedi degistiriyor. Kullanicinin
        // "4 sectim ama kendi kendine 1 oldu" dedigi davranis budur.
        _montajIzgara.EditingControlShowing += (_, e) =>
        {
            if (e.Control is not ComboBox kutu) return;

            // Ayni denetim yeniden kullaniliyor - iki kez baglanmasin.
            kutu.MouseWheel -= TekerlegiYut;
            kutu.MouseWheel += TekerlegiYut;
        };

        _montajIzgara.CellValueChanged += (_, _) => TabloyuDenetle();
        _montajIzgara.RowsRemoved += (_, _) => TabloyuDenetle();

        // Listede olmayan bir değer hücreye düşerse (elle düzenlenmiş profil)
        // WinForms istisna atar. Değeri listeye ekleyip sessizce devam etmek
        // doğrusu: kullanıcının ayarı kaybolmasın.
        _montajIzgara.DataError += (_, e) => e.ThrowException = false;

        sol.Controls.Add(_montajIzgara);

        var satirSil = new Button
        {
            Text = "Seçili satırı sil", AutoSize = true,
            Margin = new Padding(30, 2, 0, 2),
        };
        satirSil.Click += (_, _) => SeciliSatiriSil();
        Ipucu(satirSil,
            "Soldaki gri başlıktan bir satır seçip bu düğmeye ya da",
            "klavyedeki Delete tuşuna basın.",
            "",
            "Bütün kuralları kaldırmak isterseniz satırları tek tek silin;",
            "tablo boş kalınca hiçbir kiriş kısıtlanmaz.");

        var tara = new Button
        {
            Text = "Projedeki genişlikleri tara", AutoSize = true,
            Margin = new Padding(6, 2, 0, 2),
        };
        tara.Click += (_, _) => GenislikTaramasiIstendi?.Invoke(this, EventArgs.Empty);
        _tabloDenetimleri.Add(satirSil);
        _tabloDenetimleri.Add(tara);
        _tabloDenetimleri.Add(_montajIzgara);
        Ipucu(tara,
            "1. sayfada seçtiğiniz dosyayı okur ve içindeki kiriş kesit",
            "genişliklerini bulup yukarıdaki açılır listeye koyar.",
            "Tasarım çalıştırılmaz, yalnızca kesit adları okunur.");
        var dugmeSatiri = new FlowLayoutPanel
        {
            AutoSize = true, WrapContents = false, Margin = new Padding(0),
        };
        dugmeSatiri.Controls.Add(satirSil);
        dugmeSatiri.Controls.Add(tara);
        sol.Controls.Add(dugmeSatiri);

        sol.Controls.Add(_genislikNotu);
        sol.Controls.Add(_tabloUyari);

        sol.Controls.Add(new Label
        {
            Text = "Genişlik kutusu projede bulunan kesitleri listeler; aralık "
                 + "yazılmadığı için iki kural çakışamaz, arada boşluk kalamaz.\r\n"
                 + "Aynı genişlik için birden çok satır yazabilirsiniz: o genişlikteki "
                 + "kiriş yalnız yazdığınız adetlerden birini alır.\r\n"
                 + "Listeye hiç yazılmayan genişlik SERBESTTİR, o kirişler eskisi gibi "
                 + "seçilir. Kuralsız kalan genişlikler aşağıda yazar.\r\n"
                 + "Bir satırı kaldırmak için soldaki gri başlıktan seçip Delete'e "
                 + "ya da \"Seçili satırı sil\"e basın; tablo tamamen boş kalırsa "
                 + "hiçbir kiriş kısıtlanmaz." + Environment.NewLine
                 + "Çiroz tabanı (2 + çiroz) bu listenin üstündedir; 2 ve 3 adet "
                 + "kullanılmaz.",
            AutoSize = true, MaximumSize = new Size(430, 0),
            ForeColor = Color.FromArgb(0x55, 0x55, 0x55),
            Margin = new Padding(30, 0, 0, 6),
        });

        GenislikleriBildir(new List<double>());

        sol.Controls.Add(Baslik("Montaj ve alt donatı adedi"));
        sol.Controls.Add(_esitAdet);
        Ipucu(_esitAdet,
            "Açıkken ikisi aynı adette tutulur.",
            "",
            "Kapatırsanız her yüz KENDİ talebine iner. Montaj şişirilmez;",
            "pratikte montaj talebi daha düşük kalır. Alt donatı",
            "gerektiğinde artar.",
            "",
            "Taban yine 2 + çirozdur: çiroz üstteki bir çubuğu alttaki bir",
            "çubuğa bağladığı için adet sınırlaması her iki yüze de uygulanır.");

        sol.Controls.Add(Satir("Alt adedi montajı en çok şu kadar geçebilir:", _adetFarki));
        Ipucu(_adetFarki,
            "Bu kural kapatılamaz, yalnızca sayısı değiştirilebilir.",
            "",
            "Fark aşılırsa alt donatı indirilmez, talebi karşılamak zorunda.",
            "Bunun yerine montaj yükseltilir.",
            "",
            "Elle müdahale ya da dizi eşitlemesi kuralı bozarsa kiriş",
            "bayraklanır.");

        sol.Controls.Add(Baslik("Done kesit sayısı"));
        _ucKesit.Enabled = false;
        _ucKesit.ForeColor = SystemColors.GrayText;
        sol.Controls.Add(_ucKesit);
        sol.Controls.Add(new Label
        {
            Text = "yapım aşamasında", AutoSize = true,
            ForeColor = SystemColors.GrayText,
            Margin = new Padding(32, 0, 0, 2),
        });
        Ipucu(_ucKesit,
            "Tek kesitte bütün açıklık, üç istasyonun en ağır talebiyle",
            "donatılandırılır. Üç kesitte done baş, orta ve son için ayrı",
            "donatı verir. Kirdet çıktısı bunun dışındadır; orada kiriş",
            "başına tek satır kalır.",
            "",
            "Henüz yapılmadı. Sebebi: bir kiriş satırı tek bir donatı takımı",
            "taşıyor; üçe çıkarmak DXF, Excel, kirdet, Revit çıktısı ve elle",
            "düzenleme sayfasına yayılıyor.",
            "",
            "Ölçülen tavan kazanç: alt donatıda %14.3, model genelinde %5.7.");

        kok.Controls.Add(sol, 0, 1);

        // ================= SAĞ SÜTUN =================
        var sag = Sutun();

        sag.Controls.Add(Baslik("Yerleşim"));
        sag.Controls.Add(_tekSira);
        Ipucu(_tekSira,
            "Açıkken tek sıraya sığmayan kiriş ikinci sıraya taşınmaz;",
            "bayraklanır ve kesit büyütülmesi istenir.",
            "",
            "Dikkat: gerçek bir modelde bu ayar çok sayıda kirişi çözümsüz",
            "bırakabilir. Mesnet ilavesi de yerleşemezse ayrıca bayraklanır.");

        sag.Controls.Add(_ciftAdet);
        Ipucu(_ciftAdet,
            "Montaj, alt ve ilave adetleri yukarı yuvarlanıp çiftlenir.",
            "Simetrik yerleşim için.",
            "",
            "Adet arttığı için bir kısım kiriş ikinci sıraya geçebilir.");

        sag.Controls.Add(_ilaveAzAdet);
        Ipucu(_ilaveAzAdet,
            "Mesnet ilavesinde aynı alanı DAHA AZ çubukla karşılayan seçenek",
            "aşağıdaki orana kadar fazla çeliğe rağmen tercih edilir.",
            "Örnek (2.99 cm² gerek): 2Ø14 = 3.08, 1Ø20 = 3.14 → 1Ø20.",
            "",
            "Sıra sayısını asla artırmaz; ilave çapı montaj + 1 kademeyi",
            "geçmez. Puanlı seçim açıkken de geçerlidir.",
            "Kapalıyken: tek sıraya sığan en ince çap (çok ince çubuk).");
        sag.Controls.Add(Satir("Bunun için kabul edilen fazla çelik (%):", _ilaveAzAdetTolerans));
        _ilaveAzAdet.CheckedChanged += (_, _) => _ilaveAzAdetTolerans.Enabled = _ilaveAzAdet.Checked;

        sag.Controls.Add(_icEtriye);
        Ipucu(_icEtriye,
            "Açıkken her kirişte dış etriyenin içinde en az bir kapalı iç etriye olur;",
            "kollar montaj çubuklarının üstüne simetrik konur. Kesme daha çok kol isterse o kazanır.");
        sag.Controls.Add(Satir("Düşey etriye kolları arası en çok (mm, 0 = yok):", _dikeyKolAralik));
        Ipucu(_dikeyKolAralik,
            "Dış etriye, iç etriye ve çiroz kolları arasındaki en büyük yatay uzaklık.",
            "Konstrüktif kural: kesme daha çok kol isterse o kazanır.",
            "Kollar montaj çubuklarının üstüne, simetrik konur; iki iç kol bir iç",
            "kapalı etriye, tek kalan bir çiroz olur (kesit çiziminde görünür).",
            "",
            "Örnek (350 mm): 40 cm kirişte iç etriye çıkmaz, 50 cm'de bir iç etriye çıkar.",
            "Kolon gibi kirişte (TBDY 7.4.1.2) ayrıca 25 × etriye çapı uygulanır.");

        sag.Controls.Add(Satir("Kolon gibi kirişte yan yüz çubuk aralığı en az (mm):", _kolonYanAralik));
        Ipucu(_kolonYanAralik,
            "Eksenel kuvveti Ac·fck'nin %10'unu aşan kiriş kolon gibi donatılır.",
            "Üst ve alt ETABS eğilme donatısı AYNEN kalır (eğilme azaltılmaz);",
            "yan yüzlere bu aralıkla (daha sık değil), eğilme çapından ince olmayan",
            "çubuk konur. Kesit P–M3 eğrisiyle kontrol edilir; yetmezse yan yüz çapı büyür.",
            "Yatay çiroz en az sayıda: tutulu sıralar arası ≤ 25 × etriye çapı ve Ash.");

        sag.Controls.Add(Baslik("Sürekli kiriş"));
        sag.Controls.Add(_altSurekli);
        Ipucu(_altSurekli,
            "Yan yana açıklıklarda alt donatı farklıysa çubuk mesnette",
            "kesilir. Açıkken dizinin en ağır seçimi bütün açıklıklara",
            "yazılır ve çubuk kesilmeden geçer.",
            "",
            "Yalnızca artırır; hiçbir açıklık kendi talebinin altına inmez.");

        sag.Controls.Add(_montajSurekli);
        Ipucu(_montajSurekli,
            "Aynı kural montaj donatısı için. Alt tikinden bağımsız çalışır.",
            "",
            "Yalnızca artırır; hiçbir açıklık kendi talebinin altına inmez.");

        sag.Controls.Add(Baslik("Zorunlu çiroz"));
        sag.Controls.Add(_cirozTablosu);
        Ipucu(_cirozTablosu,
            "Programın gömülü kuralı: 70 cm'de 4, her +10 cm'de bir fazla,",
            "70 cm altı 0. Ofis alışkanlığı farklıysa tabloyu değiştirin.",
            "",
            "Kesme tahkikinden gelen çiroz ihtiyacı daha büyükse yine o",
            "uygulanır; bu tablo yalnızca taban koyar.");

        _cirozIzgara.Columns.Add("bw", "bw en az (cm)");
        _cirozIzgara.Columns.Add("adet", "çiroz adedi");
        _cirozIzgara.Height = 112;
        sag.Controls.Add(_cirozIzgara);

        sag.Controls.Add(Baslik("Sarılma bölgesi etriye aralığı"));
        sag.Controls.Add(_sarilmaOto);
        Ipucu(_sarilmaOto,
            "Girdiğiniz değer üst sınır olarak kalır; program onu ancak",
            "küçültür.",
            "",
            "Kesme kapasitesi zaten çiroz adediyle sağlanıyor; burada",
            "bakılan tek şey yönetmeliğin sarılma bölgesi aralık üst sınırı.");

        sag.Controls.Add(Satir("Aşağı yuvarlama adımı (mm):", _sarilmaAdim));
        sag.Controls.Add(_yonetmelikNotu);

        sag.Controls.Add(Baslik("Çizimlerde kiriş adı"));
        sag.Controls.Add(_cizimdeLabel);
        Ipucu(_cizimdeLabel,
            "Açılım (ACILIM_*.dxf) ve done paftası (DONE_*.dxf) AYNI adı yazar.",
            "Kapalı (varsayılan): ETABS UniqueName - modelde Select by Unique Name ile",
            "doğrudan bulunur, kat içinde tekrar etmez.",
            "Açık: ETABS Label (B103) - kat içinde tekrar edebilir.");

        sag.Controls.Add(Baslik("Puanlı donatı seçimi"));
        sag.Controls.Add(_puanli);
        Ipucu(_puanli,
            "Kapalıyken: önce sıra sayısı, sonra en az çubuk, sonra en az çelik.",
            "Açıkken her aday 0-100 puan alır, ağırlıklı toplamı en yüksek seçilir:",
            "  Metraj: en hafif adaya göre fazla çelik (%30 fazla = 0)",
            "  Yerleşim: tek sıra 100, iki sıra 30",
            "  Geometrik rahatlık: net aralık en az aralıkta 0, iki katında 100",
            "  Uygulanabilirlik: farklı çap, tercih dışı çap, fazla çubuk,",
            "  Ø28+ ve tek çubuklu ilave puan düşürür.",
            "",
            "İzin verilen adet tablosu açıksa adedi tablo belirler.",
            "Done sayfasında her kirişte seçilen ve rakip adaylar puanıyla yazılır.");
        sag.Controls.Add(Satir("Proje tipi:", _puanProfil));
        Ipucu(_puanProfil,
            "Büyük proje: büyük kesit/çap, az çap çeşidi - yerleşim %42, rahatlık %24,",
            "metraj %23, uygulanabilirlik %11.",
            "Konut: metraj %36, uygulanabilirlik %36, yerleşim %18, rahatlık %9",
            "(iki sıra kesin istenmiyorsa 'ikinci sıraya izin verme' tikini de açın).",
            "",
            "Ağırlıklar ikili karşılaştırmalardan (AHP) türetildi; tutarlılık oranı < 0.01.");
        sag.Controls.Add(_puanGelismis);
        Ipucu(_puanGelismis,
            "Kapalıyken ağırlık kutuları SÖNÜK ve seçili proje tipinin değerlerini gösterir.",
            "Açınca dört ağırlığı elle girebilirsiniz (göreli; toplamları 100 olmak zorunda değil).");
        sag.Controls.Add(Satir("Metraj ağırlığı:", _puanMetraj));
        sag.Controls.Add(Satir("Yerleşim ağırlığı:", _puanYerlesim));
        sag.Controls.Add(Satir("Geometrik rahatlık ağırlığı:", _puanRahatlik));
        sag.Controls.Add(Satir("Uygulanabilirlik ağırlığı:", _puanUygulama));
        _puanli.CheckedChanged += (_, _) => PuanKutulari();
        _puanGelismis.CheckedChanged += (_, _) => PuanKutulari();
        _puanProfil.SelectedIndexChanged += (_, _) => PuanKutulari();

        kok.Controls.Add(sag, 1, 1);

        Controls.Add(kok);

        _esitAdet.CheckedChanged += (_, _) => FarkKutusunuAyarla();
        _montajTabani.CheckedChanged += (_, _) => TabloTikiDegisti();
        Varsayilanlara(new Ayarlar());
    }

    /// <summary>
    /// Seçili yönetmeliğin sarılma aralığı kuralını ekranda gösterir.
    /// Sayılar görüntülenmeden uygulanırsa mühendis doğru olup olmadığını
    /// denetleyemez.
    /// </summary>
    public void YonetmeligiGoster(Yonetmelik y)
    {
        var p = new List<string>();
        if (y.SarilmaAralikDBolen > 0)
            p.Add($"{(y.SarilmaAralikYuksekligeGore ? "h" : "d")}/{Py.G(y.SarilmaAralikDBolen)}");
        if (y.SarilmaAralikCapCarpani > 0) p.Add($"{Py.G(y.SarilmaAralikCapCarpani)}db");
        if (y.SarilmaAralikUstMm > 0) p.Add($"{Py.G(y.SarilmaAralikUstMm)} mm");

        _yonetmelikNotu.Text = p.Count == 0
            ? $"{y.Ad}: sarılma bölgesi için ayrı bir aralık üst sınırı tanımlı değil."
            : $"{y.Ad} üst sınırı: min({string.Join(", ", p)})  ·  {y.Madde.Sarilma}";
    }

    /// <summary>
    /// Verilen ayarları ekrana yazar - kullanıcı profili yüklenirken
    /// kullanılır. <see cref="Oku"/> ile tam gidiş-dönüş yapar.
    /// </summary>
    public void Yukle(Ayarlar a) => Varsayilanlara(a);

    /// <summary>Ekrandaki hâli bir ayar nesnesine yazar.</summary>
    public Ayarlar Oku()
    {
        var a = new Ayarlar
        {
            MontajTabaniAcik = _montajTabani.Checked,
            UcKesitliCozum = _ucKesit.Checked,
            MontajAltEsit = _esitAdet.Checked,
            AltUstAdetFarkiEnCok = (int)_adetFarki.Value,
            IkinciSiraYasak = _tekSira.Checked,
            AdetCiftOlsun = _ciftAdet.Checked,
            AltDonatiSurekli = _altSurekli.Checked,
            MontajSurekli = _montajSurekli.Checked,
            CirozTablosuAcik = _cirozTablosu.Checked,
            SarilmaAraligiOtomatik = _sarilmaOto.Checked,
            SarilmaAralikAdimiMm = (double)_sarilmaAdim.Value,
            IlaveAzAdetTercihi = _ilaveAzAdet.Checked,
            IlaveAzAdetToleransi = 1.0 + (double)_ilaveAzAdetTolerans.Value / 100.0,
            DikeyKolAralikEnCokMm = (double)_dikeyKolAralik.Value,
            KolonYanAralikMm = (double)_kolonYanAralik.Value,
            EnAzBirIcEtriye = _icEtriye.Checked,
            PuanliSecim = _puanli.Checked,
            PuanProfili = _puanProfil.SelectedIndex == 1 ? "konut" : "buyuk",
            PuanGelismis = _puanGelismis.Checked,
            CizimdeLabel = _cizimdeLabel.Checked,
            PuanMetraj = (double)_puanMetraj.Value,
            PuanYerlesim = (double)_puanYerlesim.Value,
            PuanRahatlik = (double)_puanRahatlik.Value,
            PuanUygulama = (double)_puanUygulama.Value,
        };

        a.MontajAdetleri = OkuKurallar();
        a.CirozTablosu = OkuCiroz();
        return a;
    }

    private List<MontajAdetKurali> OkuKurallar()
    {
        var liste = new List<MontajAdetKurali>();

        foreach (DataGridViewRow r in _montajIzgara.Rows)
        {
            if (r.IsNewRow) continue;
            if (!Say(r.Cells[0].Value, out double bw)) continue;
            if (!Say(r.Cells[1].Value, out double adet)) continue;
            if (bw <= 0 || adet < 2) continue;

            liste.Add(new MontajAdetKurali { BwCm = bw, Adet = (int)adet });
        }

        return liste;
    }

    // ==================================================================
    //  projedeki genişlikler
    // ==================================================================

    /// <summary>Genişlik sütunu.</summary>
    private DataGridViewComboBoxColumn BwSutunu
        => (DataGridViewComboBoxColumn)_montajIzgara.Columns["bw"]!;

    /// <summary>Adet sütunu (1..20).</summary>
    private DataGridViewComboBoxColumn AdetSutunu
        => (DataGridViewComboBoxColumn)_montajIzgara.Columns["adet"]!;

    /// <summary>
    /// Ana pencere modeli okuyunca bulunan genişlikleri buraya verir.
    /// Zaten yazılmış kuralların genişlikleri de listeye eklenir, yoksa
    /// açılır kutu o satırı gösteremez.
    /// </summary>
    public void GenislikleriBildir(IEnumerable<double> cm)
    {
        _projeGenislikleri = cm.Distinct().OrderBy(x => x).ToList();

        var hepsi = new SortedSet<double>(_projeGenislikleri);
        foreach (var k in OkuKurallar()) hepsi.Add(k.BwCm);

        BwSutunu.Items.Clear();
        foreach (double bw in hepsi) BwSutunu.Items.Add(Py.G(bw));

        _genislikNotu.Text = _projeGenislikleri.Count == 0
            ? "Projedeki genişlikler henüz taranmadı. 1. sayfadan dosyayı seçip "
              + "aşağıdaki düğmeye basın."
            : "Projede bulunan kesit genişlikleri: "
              + string.Join(", ", _projeGenislikleri.Select(Py.G)) + " cm";

        TabloyuDenetle();
    }

    private List<CirozBandi> OkuCiroz()
    {
        var liste = new List<CirozBandi>();

        foreach (DataGridViewRow r in _cirozIzgara.Rows)
        {
            if (r.IsNewRow) continue;
            if (!Say(r.Cells[0].Value, out double bw)) continue;
            if (!Say(r.Cells[1].Value, out double adet)) continue;
            if (bw <= 0 || adet < 0) continue;

            liste.Add(new CirozBandi { BwCm = bw, Adet = (int)adet });
        }

        return liste;
    }

    /// <summary>
    /// Adet hücresinin metni. Değer açılır listede yoksa listeye EKLENİR -
    /// yoksa hücre sessizce boşalır ve kullanıcının yazdığı kural kaybolur.
    /// </summary>
    private string AdetMetni(int adet)
    {
        string m = adet.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (!AdetSutunu.Items.Contains(m)) AdetSutunu.Items.Add(m);
        return m;
    }

    private static bool Say(object? v, out double sonuc)
        => double.TryParse((v?.ToString() ?? "").Trim().Replace(',', '.'),
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out sonuc);

    /// <summary>
    /// Tabloya girilen adetleri anında denetler ve sorunları yazar.
    ///
    /// İki şey bakılır: 4'ten küçük adet (3 ve 2 çubuklu düzen
    /// kullanılmıyor) ve bandın genişliğinden gelen zorunlu çirozun
    /// gerektirdiği 2 + çiroz tabanı. Çiroz kesme tahkikinden de büyük
    /// gelebilir, o yüzden bu bir ÖN uyarıdır; kesin eleme tasarımda olur.
    /// </summary>
    private void TabloyuDenetle()
    {
        var a = Oku();
        var sorun = new List<string>();

        foreach (var k in a.MontajAdetleri)
        {
            if (k.Adet < 4)
            {
                sorun.Add($"{Py.G(k.BwCm)} cm: {k.Adet} adet kullanılmıyor, "
                          + "en az 4 olmalı");
                continue;
            }

            double bwMm = k.BwCm * 10.0;
            double ciroz = a.CirozTablodan(bwMm);
            if (double.IsNaN(ciroz)) ciroz = Bars.MinCirozByWidth(bwMm);

            int taban = (int)(2 + ciroz);
            if (k.Adet < taban)
                sorun.Add($"{Py.G(k.BwCm)} cm: {k.Adet} adet, bu genişlikte çiroz "
                          + $"{Py.G(ciroz)} olduğu için en az {taban} gerekir");
        }

        // SESSİZ HATA 1: projede olmayan bir genişliğe kural yazılmış.
        string bosuna = "";

        if (_projeGenislikleri.Count > 0)
        {
            var yok = a.MontajAdetleri
                .Select(k => k.BwCm)
                .Distinct()
                .Where(bw => !_projeGenislikleri.Any(
                    g => Math.Abs(g - bw) < Ayarlar.GenislikToleransCm))
                .OrderBy(x => x)
                .ToList();

            if (yok.Count > 0)
                bosuna = "Projede bu genişlikte kiriş yok, bu satırlar hiçbir şeyi "
                         + "etkilemiyor: " + string.Join(", ", yok.Select(Py.G)) + " cm";
        }

        // SESSİZ HATA 2: projede olup da kuralı yazılmamış genişlik. Aralık
        // düzeninde bu görünmüyordu; asıl "istemeden serbest kalma" hatası
        // buradan çıkıyordu.
        string bos = "";

        if (_montajTabani.Checked && _projeGenislikleri.Count > 0)
        {
            var kuralsiz = _projeGenislikleri
                .Where(g => !a.MontajAdetleri.Any(
                    k => Math.Abs(g - k.BwCm) < Ayarlar.GenislikToleransCm))
                .ToList();

            if (kuralsiz.Count > 0)
                bos = "Kuralı yazılmamış genişlikler SERBEST seçilecek: "
                      + string.Join(", ", kuralsiz.Select(Py.G)) + " cm";
        }

        var satirlar = new List<string>();

        if (sorun.Count > 0)
            satirlar.Add("Bu satırlar ilgili kirişlerde ATLANIR:" + Environment.NewLine
                         + string.Join(Environment.NewLine, sorun.Select(x => "  · " + x)));

        if (bosuna.Length > 0) satirlar.Add(bosuna);
        if (bos.Length > 0) satirlar.Add(bos);

        _tabloUyari.Text = string.Join(Environment.NewLine, satirlar);
    }

    /// <summary>
    /// Tik kapalıyken tablo hiçbir işe yaramıyor; düzenlenebilir durması
    /// kullanıcıyı yanıltıyordu. Kurallar SİLİNMEZ, sadece pasifleşir.
    /// </summary>
    private void TabloTikiDegisti()
    {
        foreach (var c in _tabloDenetimleri) c.Enabled = _montajTabani.Checked;
        TabloyuDenetle();
    }

    /// <summary>
    /// Açık bir açılır kutunun üzerinde fare tekerleği DEĞERİ DEĞİŞTİRİR.
    /// Ayarlar sayfası uzun; kullanıcı sayfayı kaydırırken seçtiği adet
    /// sessizce kayıyordu. Tekerlek burada yutuluyor, kaydırma ızgaraya
    /// kalıyor.
    /// </summary>
    private static void TekerlegiYut(object? gonderen, MouseEventArgs e)
    {
        if (e is HandledMouseEventArgs h) h.Handled = true;
    }

    /// <summary>Seçili satırı (ya da imlecin bulunduğu satırı) siler.</summary>
    private void SeciliSatiriSil()
    {
        var silinecek = _montajIzgara.SelectedRows.Cast<DataGridViewRow>()
            .Where(r => !r.IsNewRow)
            .ToList();

        if (silinecek.Count == 0 && _montajIzgara.CurrentRow is { IsNewRow: false } r0)
            silinecek.Add(r0);

        if (silinecek.Count == 0)
        {
            _tabloUyari.Text = "Önce soldaki gri başlıktan silinecek satırı seçin.";
            return;
        }

        foreach (var r in silinecek) _montajIzgara.Rows.Remove(r);
        TabloyuDenetle();
    }

    /// <summary>Adet farkı kutusu yalnız eşitlik KAPALIYKEN iş yapar.</summary>
    private void FarkKutusunuAyarla() => _adetFarki.Enabled = !_esitAdet.Checked;

    private void Varsayilanlara(Ayarlar a)
    {
        _montajTabani.Checked = a.MontajTabaniAcik;
        _ucKesit.Checked = a.UcKesitliCozum;
        _esitAdet.Checked = a.MontajAltEsit;
        _adetFarki.Value = a.AltUstAdetFarkiEnCok;
        _tekSira.Checked = a.IkinciSiraYasak;
        _ciftAdet.Checked = a.AdetCiftOlsun;
        _altSurekli.Checked = a.AltDonatiSurekli;
        _montajSurekli.Checked = a.MontajSurekli;
        _cirozTablosu.Checked = a.CirozTablosuAcik;
        _sarilmaOto.Checked = a.SarilmaAraligiOtomatik;
        _sarilmaAdim.Value = (decimal)a.SarilmaAralikAdimiMm;
        _ilaveAzAdet.Checked = a.IlaveAzAdetTercihi;
        _ilaveAzAdetTolerans.Value = Sinirla(_ilaveAzAdetTolerans,
            Math.Round((a.IlaveAzAdetToleransi - 1.0) * 100.0));
        _ilaveAzAdetTolerans.Enabled = a.IlaveAzAdetTercihi;
        _dikeyKolAralik.Value = Sinirla(_dikeyKolAralik, a.DikeyKolAralikEnCokMm);
        _kolonYanAralik.Value = Sinirla(_kolonYanAralik, a.KolonYanAralikMm);
        _icEtriye.Checked = a.EnAzBirIcEtriye;
        _puanli.Checked = a.PuanliSecim;
        _puanProfil.SelectedIndex = a.PuanProfili == "konut" ? 1 : 0;
        _puanGelismis.Checked = a.PuanGelismis;
        _cizimdeLabel.Checked = a.CizimdeLabel;
        _puanMetraj.Value = Sinirla(_puanMetraj, a.PuanMetraj);
        _puanYerlesim.Value = Sinirla(_puanYerlesim, a.PuanYerlesim);
        _puanRahatlik.Value = Sinirla(_puanRahatlik, a.PuanRahatlik);
        _puanUygulama.Value = Sinirla(_puanUygulama, a.PuanUygulama);
        PuanKutulari();

        // Kuralların genişlikleri açılır listede yoksa önce eklenmeli.
        var bilinen = new SortedSet<double>(_projeGenislikleri);
        foreach (var k in a.MontajAdetleri) bilinen.Add(k.BwCm);

        BwSutunu.Items.Clear();
        foreach (double bw in bilinen) BwSutunu.Items.Add(Py.G(bw));

        _montajIzgara.Rows.Clear();
        foreach (var k in a.MontajAdetleri)
            _montajIzgara.Rows.Add(Py.G(k.BwCm), AdetMetni(k.Adet));

        _cirozIzgara.Rows.Clear();
        foreach (var b in a.CirozTablosu)
            _cirozIzgara.Rows.Add(Py.G(b.BwCm), b.Adet);

        FarkKutusunuAyarla();
        TabloTikiDegisti();   // pasiflik + denetim, tek yerden
    }

    private void PuanKutulari()
    {
        _puanProfil.Enabled = _puanli.Checked && !_puanGelismis.Checked;
        _puanGelismis.Enabled = _puanli.Checked;
        bool elle = _puanli.Checked && _puanGelismis.Checked;
        if (!_puanGelismis.Checked)
        {
            // sonuk kutular on ayarin degerlerini gostersin
            var w = PuanAgirliklari.OnAyar(_puanProfil.SelectedIndex == 1 ? "konut" : "buyuk");
            _puanMetraj.Value = (decimal)w.Metraj; _puanYerlesim.Value = (decimal)w.Yerlesim;
            _puanRahatlik.Value = (decimal)w.Rahatlik; _puanUygulama.Value = (decimal)w.Uygulama;
        }
        foreach (var k in new[] { _puanMetraj, _puanYerlesim, _puanRahatlik, _puanUygulama })
            k.Enabled = elle;
    }

    private static decimal Sinirla(NumericUpDown k, double v)
        => Math.Max(k.Minimum, Math.Min(k.Maximum, (decimal)v));

    // ==================================================================
    //  küçük arayüz yardımcıları
    // ==================================================================

    /// <summary>Açıklamayı ekrana değil İPUCUNA yazar - sayfa kompakt kalsın.</summary>
    private void Ipucu(Control hedef, params string[] satirlar)
        => _ipucu.SetToolTip(hedef, string.Join(Environment.NewLine, satirlar));

    private static FlowLayoutPanel Sutun() => new()
    {
        FlowDirection = FlowDirection.TopDown, WrapContents = false,
        AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 18, 0),
    };

    private static CheckBox Tik(string metin) => new()
    {
        Text = metin, AutoSize = true, Margin = new Padding(14, 2, 0, 2),
    };

    private static Label Baslik(string metin) => new()
    {
        Text = metin, AutoSize = true, Font = new Font(DefaultFont, FontStyle.Bold),
        Margin = new Padding(0, 10, 0, 2),
    };

    private static FlowLayoutPanel Satir(string etiket, Control alan)
    {
        var p = new FlowLayoutPanel
        {
            AutoSize = true, WrapContents = false, Margin = new Padding(14, 2, 0, 2),
        };
        p.Controls.Add(new Label
        {
            Text = etiket, AutoSize = true, Margin = new Padding(0, 6, 4, 0),
        });
        p.Controls.Add(alan);
        return p;
    }

    private static DataGridView Izgara() => new()
    {
        AllowUserToResizeRows = false,

        // Satir basligi GORUNUR: satiri secip Delete'e basmanin gorunur
        // yolu budur. Gizliyken kullanici yazdigi satiri silemiyordu.
        RowHeadersVisible = true,
        RowHeadersWidth = 26,
        AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill,
        Width = 340,
        Margin = new Padding(30, 2, 0, 4),
    };
}
