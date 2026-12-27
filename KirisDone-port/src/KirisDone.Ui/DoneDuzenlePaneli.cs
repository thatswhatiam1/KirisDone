using KirisDone.Core.Design;
using KirisDone.Core.Model;

namespace KirisDone.Ui;

/// <summary>
/// "Done duzenle" sekmesi: kullanici kiris kiris donatiyi kendi secer.
///
/// YERLESIM (2026-11-04):
///   ust     arac cubugu: kat, arama, geri al / yinele, kopyala / yapistir, elle secimi sil, Uygula
///   sol     KAT PLANI (tikla = sec, Ctrl+tikla = coklu secim) ve altinda kiris LISTESI
///   sag     secili kirisin TEMSILI KILIFI; tiklanan bolgenin (sol ilave, montaj, sag ilave,
///           govde, alt) adet x cap MATRISI altinda acilir
///
/// Kisayollar: Ctrl+Z geri al, Ctrl+Y yinele, Ctrl+C kopyala, Ctrl+V yapistir, Del elle secimi sil.
///
/// BUYUK MODELDE KASMAMASI icin:
///  1. Kiris listesi SANAL kipte (VirtualMode) - 1700 kiris de olsa yalnizca
///     ekranda gorunen satirlar uretilir, hucre nesnesi olusturulmaz.
///  2. Adet x cap matrisi YALNIZCA secili kiris ve secili bolge icin hesaplanir.
///  3. Secim yapildiginda hesap TEKRARLANMAZ; degisiklikler biriktirilir ve
///     ancak "Uygula"ya basilinca tek bir kosum yapilir.
/// </summary>
public sealed class DoneDuzenlePaneli : UserControl
{
    /// <summary>"Uygula"ya basildi - pencere doneyi yeniden uretsin.</summary>
    public event EventHandler? Uygulandi;

    private readonly DataGridView _liste = new();
    private readonly TextBox _ara = new();
    private readonly ComboBox _katFiltre = new();
    private readonly CheckBox _sadeceElle = new();
    private readonly Label _ozet = new();
    // Uyarilar: kisa, renkli maddeler (2026-11-06; eskiden tek satirlik uzun bayrak metni).
    private readonly TableLayoutPanel _uyarilar = new()
    {
        ColumnCount = 1, AutoSize = true, Dock = DockStyle.Fill, Margin = new Padding(0, 0, 0, 4),
    };
    private bool _uyariAcik;
    private readonly Label _durum = new();
    private readonly Button _uygula = new();
    private readonly Button _geriAl = new();
    private readonly Button _yinele = new();
    private readonly Button _kopyala = new();
    private readonly Button _yapistir = new();
    private readonly Button _elleSil = new();
    private readonly Panel _matrisler = new();
    private readonly PlanGorunumu _plan = new();
    private readonly KirisKilifi _kilif = new();
    private readonly ToolTip _ipucu = new() { AutoPopDelay = 20000 };
    private SplitContainer? _bol, _solBol;
    private bool _yerlesti;
    private bool _eslestiriyor;          // plan <-> liste secim esitlemesi dongu yapmasin

    private List<DoneRow> _tumu = new();
    private List<DoneRow> _gorunen = new();
    private DesignParams? _p;
    private DoneOverrideSeti _secimler = new();
    private DoneRow? _secili;
    private string _rol = "montaj";      // kilifta secili bolge

    // --- geri al / yinele: her degisiklikten ONCE secimlerin anlik kopyasi ---
    private readonly Stack<DoneOverrideSeti> _geriYigin = new();
    private readonly Stack<DoneOverrideSeti> _ileriYigin = new();

    /// <summary>Kopyalanan done: rol -> (adet, cap). Bos rol kopyalanmaz.</summary>
    private sealed record Pano(string Kaynak, Dictionary<string, (int Adet, int Cap)> Roller);
    private Pano? _pano;

    private static readonly string[] Roller = { "montaj", "alt", "ilaveI", "ilaveJ", "govde" };


    /// <summary>
    /// (kat, dugum) -> o mesnette ES DOGRULTULU kirislerin en buyuk ilave
    /// ihtiyaci ve onu belirleyen kiris.
    ///
    /// Ilave mesnette ORTAK seciliyor: ayni dugumde bulusan es dogrultulu
    /// kirislerin ust donatisi dugumden gecer, birine ilave koyup otekine
    /// koymamak mumkun degil. Bu yuzden bir kirisin KENDI ihtiyaci sifir
    /// olsa bile komsusu yuzunden ilave alir. Sekme bunu yazmazsa "gereksiz
    /// donati konmus" gibi gorunuyor.
    /// </summary>
    private readonly Dictionary<(string, string), List<DoneRow>> _mesnette = new();

    /// <summary>
    /// Son KOSUMDA uygulanmis secimlerin anlik goruntusu. Su anki secimlerle
    /// karsilastirilinca "zaten uygulanmis" ile "henuz uygulanmamis" ayrilir;
    /// ayrilmazsa dugme kaydettikten sonra bile "6 kiris" demeye devam eder.
    /// </summary>
    private Dictionary<(string Story, string Beam), string> _uygulanan = new();

    // UYGUN olan her hucre yesil, uygun olmayan kirmizi (kullanici karari).
    // Programin kendi secimi ayrica KOYU YESIL zemin ve kalin yazi.
    private static readonly Color UygunZemin = Color.FromArgb(0xE8, 0xF6, 0xE8);
    private static readonly Color UygunYazi = Color.FromArgb(0x1E, 0x6B, 0x2E);
    private static readonly Color UygunsuzZemin = Color.FromArgb(0xFB, 0xEA, 0xEA);
    private static readonly Color UygunsuzYazi = Color.FromArgb(0xB5, 0x3A, 0x3A);
    private static readonly Color SecimZemin = Color.FromArgb(0xA8, 0xDD, 0xA8);
    private static readonly Color ElleSecimZemin = Color.FromArgb(0xFF, 0xD9, 0x6B);
    private static readonly Color ElleZemin = Color.FromArgb(0xFF, 0xF3, 0xCD);
    private static readonly Color BekleyenZemin = Color.FromArgb(0xFF, 0xD9, 0x8A);

    public DoneDuzenlePaneli()
    {
        Dock = DockStyle.Fill;
        Kur();
        BosDurum();
    }

    // ==================================================================

    /// <summary>Done uretildikten sonra pencere burayi doldurur.</summary>
    public void Doldur(List<DoneRow> done, DesignParams p, DoneOverrideSeti secimler)
    {
        _tumu = done;
        _p = p;

        // Pencere AYNI seti tutuyorsa geri al gecmisi korunur (Uygula'dan sonra da geri alinabilsin).
        if (!ReferenceEquals(secimler, _secimler)) { _geriYigin.Clear(); _ileriYigin.Clear(); }
        _secimler = secimler;

        // Bu cagri bir kosumun ARDINDAN gelir: elde ne varsa artik uygulanmistir.
        _uygulanan = secimler.Anlik();

        _mesnette.Clear();
        foreach (var r in done)
        {
            if (r.UniquePtI is { Length: > 0 } pi) Ekle(r.Story, pi, r);
            if (r.UniquePtJ is { Length: > 0 } pj) Ekle(r.Story, pj, r);
        }

        // Yeni kosumda gerekli alanlar degismis olabilir - onbellegi bosalt.
        _secili = null;

        string oncekiKat = _katFiltre.SelectedItem as string ?? "(hepsi)";

        _katFiltre.Items.Clear();
        _katFiltre.Items.Add("(hepsi)");
        foreach (string k in done.Select(r => r.Story).Distinct()) _katFiltre.Items.Add(k);
        _katFiltre.SelectedItem = _katFiltre.Items.Contains(oncekiKat) ? oncekiKat : "(hepsi)";

        Suz();
        PlaniYukle();
        DugmeyiTazele();
    }



    private void Ekle(string kat, string dugum, DoneRow r)
    {
        if (!_mesnette.TryGetValue((kat, dugum), out var liste))
            _mesnette[(kat, dugum)] = liste = new List<DoneRow>();
        liste.Add(r);
    }

    /// <summary>
    /// Bu mesnette ilaveyi BELIRLEYEN kiris ve ihtiyaci. Yalnizca ES
    /// DOGRULTULU kirisler sayilir - dik gelen kirisin ilavesi ayri demettir.
    /// </summary>
    private (double Gerek, string Ad) MesnetiBelirleyen(DoneRow r, string uc, bool kendiDahil = true)
    {
        // kendiDahil=false: yalniz KOMSULAR. Kirisin kendi ihtiyaci eski montajla hesaplanmis
        // NeedI/J'dir; elle montaj buyutulunce o deger artik gecersiz (2026-11-06: 6O28 -> 6O30
        // yapilinca ilave ihtiyaci dusmuyordu, cunku eski kendi ihtiyaci max'ta kaliyordu).
        double kendi = kendiDahil ? (uc == "I" ? r.NeedIMm2 : r.NeedJMm2) : 0.0;
        if (double.IsNaN(kendi)) kendi = 0.0;

        string dugum = uc == "I" ? r.UniquePtI : r.UniquePtJ;
        if (dugum is not { Length: > 0 } || !_mesnette.TryGetValue((r.Story, dugum), out var liste))
            return (kendi, "");

        double enBuyuk = kendi;
        string ad = "";

        foreach (var (o, oUc) in Komsular(r, uc))
        {
            double g = KomsuIhtiyaci(o, oUc);
            if (double.IsNaN(g)) continue;

            if (g > enBuyuk + 1e-6) { enBuyuk = g; ad = o.Beam; }
        }

        return (enBuyuk, ad);
    }

    /// <summary>Bu ucun mesnedini paylasan ES DOGRULTULU komsu kirisler ve onlarin o mesnetteki ucu.</summary>
    private List<(DoneRow Kiris, string Uc)> Komsular(DoneRow r, string uc)
    {
        var sonuc = new List<(DoneRow, string)>();
        string dugum = uc == "I" ? r.UniquePtI : r.UniquePtJ;
        if (dugum is not { Length: > 0 } || !_mesnette.TryGetValue((r.Story, dugum), out var liste))
            return sonuc;

        var (ux, uy) = Yon(r);
        foreach (var o in liste)
        {
            if (ReferenceEquals(o, r)) continue;
            var (vx, vy) = Yon(o);
            // es dogrultu: aralarindaki aci 30 dereceden kucuk
            if (Math.Abs(ux * vx + uy * vy) < 0.866) continue;
            sonuc.Add((o, string.Equals(o.UniquePtI, dugum, StringComparison.Ordinal) ? "I" : "J"));
        }
        return sonuc;
    }

    /// <summary>Kirisin ETKIN montaji: elle secim varsa o, yoksa programinki.</summary>
    private (int? Adet, int? Cap) EtkinMontaj(DoneRow r)
    {
        var ov = _secimler.Bul(r.Story, r.Beam);
        return (ov?.MontajAdet ?? Tam(r.MontajAdet), ov?.MontajCap ?? Tam(r.MontajCap));
    }

    /// <summary>
    /// Komsunun bu mesnetteki ilave ihtiyaci (mm2). Komsuya da ELLE montaj verilmisse ona gore
    /// yeniden hesaplanir (2026-11-09): eskiden programin eski montajiyla bulunan ihtiyac kaliyor,
    /// komsunun montaji buyutulse bile "ilave koyma" secilemiyordu.
    /// </summary>
    private double KomsuIhtiyaci(DoneRow o, string oUc)
    {
        double g = oUc == "I" ? o.NeedIMm2 : o.NeedJMm2;
        var ov = _secimler.Bul(o.Story, o.Beam);
        if (ov is { MontajAdet: not null } or { MontajCap: not null } && EtkinMontaj(o) is ({ } a, { } c))
            g = Math.Max(0.0, UcTalebi(o, oUc) - a * Bars.BarArea(c));
        return g;
    }

    /// <summary>Kirisin bir ucundaki mesnet ustu talebi (mm2).</summary>
    private static double UcTalebi(DoneRow r, string uc) => Cm2(uc == "I" ? r.AsTopICm2 : r.AsTopJCm2);

    private static (double X, double Y) Yon(DoneRow r)
    {
        double dx = r.Xj - r.Xi, dy = r.Yj - r.Yi;
        double L = Math.Sqrt(dx * dx + dy * dy);
        return L > 1e-9 ? (dx / L, dy / L) : (1.0, 0.0);
    }

    /// <summary>
    /// Secimler DISARIDAN degistiginde (dosyadan yukleme, sinama) listeyi ve
    /// dugmeyi tazeler. Done yeniden uretilmez.
    /// </summary>
    public void Yenile()
    {
        Suz();
        _secili = null;
        SeciliyiGoster();
        _liste.Invalidate();
        _plan.Invalidate();
        DugmeyiTazele();
    }

    private void BosDurum()
    {
        _ozet.Text = "Önce 1. sekmede \"Done Üret\"e basın; kirişler burada listelenir.";
        DugmeyiTazele();
    }

    // ==================================================================
    //  yerlesim
    // ==================================================================

    private void Kur()
    {
        var kok = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2 };
        kok.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        kok.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        kok.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        kok.Controls.Add(AracCubugu());

        // SplitterDistance'i burada vermek ISE YARAMIYOR: denetimin daha eni
        // yokken atanan deger kirpiliyor. Gercek boyut olustugunda OnLayout'ta bir
        // kere ayarlaniyor. Panel1MinSize / Panel2MinSize de orada (burada atanirsa
        // varsayilan 150 px genislikte ISTISNA atiyor ve sekme acilirken program cokuyordu).
        var bol = new SplitContainer
        {
            Dock = DockStyle.Fill, Orientation = Orientation.Vertical, FixedPanel = FixedPanel.None,
        };
        _bol = bol;

        // --- sol: ust plan, alt liste ---
        var solBol = new SplitContainer { Dock = DockStyle.Fill, Orientation = Orientation.Horizontal };
        _solBol = solBol;

        _plan.Dock = DockStyle.Fill;
        _plan.DurumBul = PlanDurumu;
        _plan.SecimDegisti += (_, _) => PlandanSecildi();
        solBol.Panel1.Controls.Add(_plan);

        var liste = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 2, Padding = new Padding(0, 4, 0, 0) };
        liste.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        liste.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        _sadeceElle.Text = "Yalnızca elle değiştirilenler";
        _sadeceElle.AutoSize = true;
        _sadeceElle.CheckedChanged += (_, _) => Suz();
        liste.Controls.Add(_sadeceElle);

        _liste.Dock = DockStyle.Fill;
        _liste.VirtualMode = true;                    // buyuk modelde kasmasin
        _liste.AllowUserToAddRows = false;
        _liste.AllowUserToDeleteRows = false;
        _liste.ReadOnly = true;
        _liste.RowHeadersVisible = false;
        _liste.MultiSelect = false;
        _liste.SelectionMode = DataGridViewSelectionMode.FullRowSelect;
        _liste.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;

        _liste.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kat", FillWeight = 16 });
        _liste.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kiriş", FillWeight = 14 });
        _liste.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Kesit", FillWeight = 15 });
        _liste.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Montaj", FillWeight = 15 });
        _liste.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "Alt", FillWeight = 15 });
        _liste.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "İlave SOL", FillWeight = 15 });
        _liste.Columns.Add(new DataGridViewTextBoxColumn { HeaderText = "İlave SAĞ", FillWeight = 15 });

        _liste.CellValueNeeded += ListeHucre;
        _liste.RowPrePaint += ListeSatirBoya;
        _liste.SelectionChanged += (_, _) => ListedenSecildi();
        liste.Controls.Add(_liste);
        solBol.Panel2.Controls.Add(liste);

        bol.Panel1.Controls.Add(solBol);

        // --- sag: ozet, bayrak, kilif, tek matris ---
        var sag = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 5, Padding = new Padding(6, 0, 0, 0) };
        sag.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sag.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sag.RowStyles.Add(new RowStyle(SizeType.Absolute, 196));
        sag.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        sag.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        sag.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        _ozet.AutoSize = true;
        _ozet.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
        _ozet.Margin = new Padding(0, 4, 0, 2);
        sag.Controls.Add(_ozet);

        // Uyarilar: her biri tek satir, onem sirasiyla; ilk 4'u, gerisi "+N daha" ile.
        _uyarilar.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        sag.Controls.Add(_uyarilar);

        _kilif.Dock = DockStyle.Fill;
        _kilif.BolgeSecildi += (_, rol) => { _rol = rol; MatrisiGoster(); };
        sag.Controls.Add(_kilif);

        _matrisler.Dock = DockStyle.Fill;
        _matrisler.AutoScroll = true;
        sag.Controls.Add(_matrisler);

        sag.Controls.Add(new Label
        {
            Text = "Matriste yeşil = uygulanabilir, kırmızı = uygulanamaz ve SEÇİLEMEZ. " +
                   "Turuncu = henüz uygulanmamış, sarı = uygulanmış elle done. " +
                   "Seçimler çıktı klasöründe 'done-elle.csv' olarak saklanır.",
            ForeColor = Color.FromArgb(0x55, 0x55, 0x55),
            AutoSize = true, MaximumSize = new Size(700, 0), Margin = new Padding(0, 4, 0, 0),
        });

        bol.Panel2.Controls.Add(sag);
        kok.Controls.Add(bol);
        Controls.Add(kok);
    }

    private Control AracCubugu()
    {
        var c = new FlowLayoutPanel { AutoSize = true, Dock = DockStyle.Fill, WrapContents = true, Padding = new Padding(0, 2, 0, 4) };

        c.Controls.Add(new Label { Text = "Kat:", AutoSize = true, Margin = new Padding(0, 7, 3, 0) });
        _katFiltre.DropDownStyle = ComboBoxStyle.DropDownList;
        _katFiltre.Width = 120;
        _katFiltre.SelectedIndexChanged += (_, _) => { Suz(); PlaniYukle(); };
        c.Controls.Add(_katFiltre);

        c.Controls.Add(new Label { Text = "Ara:", AutoSize = true, Margin = new Padding(10, 7, 3, 0) });
        _ara.Width = 110;
        _ara.TextChanged += (_, _) => Suz();
        c.Controls.Add(_ara);

        Button Dugme(Button b, string yazi, string ipucu, Action is_, int solBosluk = 6)
        {
            b.Text = yazi;
            b.AutoSize = true;
            b.Margin = new Padding(solBosluk, 2, 0, 2);
            b.Click += (_, _) => is_();
            _ipucu.SetToolTip(b, ipucu);
            c.Controls.Add(b);
            return b;
        }

        Dugme(_geriAl, "↶ Geri al", "Son elle değişikliği geri alır (Ctrl+Z).", GeriAlAdim, 18);
        Dugme(_yinele, "↷ Yinele", "Geri alınanı yeniden yapar (Ctrl+Y).", Yinele);
        Dugme(_kopyala, "Kopyala", "Etkin kirişin donesini (montaj, alt, ilaveler, gövde) kopyalar (Ctrl+C).", Kopyala, 18);
        Dugme(_yapistir, "Yapıştır", "Kopyalanan doneyi plandaki SEÇİLİ kirişlere yapıştırır (Ctrl+V)." + Environment.NewLine +
              "Her kiriş ayrı denetlenir: o kirişte ETABS talebini karşılamayan ya da sığmayan rol yapıştırılmaz.", Yapistir);
        Dugme(_elleSil, "Elle seçimi sil", "Seçili kirişlerin bütün elle seçimlerini kaldırır; done programa geri döner (Del).", ElleSil, 18);

        _uygula.AutoSize = true;
        _uygula.Font = new Font("Segoe UI", 9F, FontStyle.Bold);
        _uygula.Margin = new Padding(18, 2, 0, 2);
        _uygula.Click += (_, _) => Uygulandi?.Invoke(this, EventArgs.Empty);
        c.Controls.Add(_uygula);

        _durum.AutoSize = true;
        _durum.Margin = new Padding(12, 7, 0, 0);
        _durum.ForeColor = Color.FromArgb(0x3B, 0x6D, 0x11);
        c.Controls.Add(_durum);
        return c;
    }

    /// <summary>
    /// Boluculeri bir KERE yerine koyar. Her boyutlanmada yapilsaydi kullanici
    /// bolucuyu elle surukleyemezdi.
    /// </summary>
    protected override void OnLayout(LayoutEventArgs e)
    {
        base.OnLayout(e);

        if (_yerlesti || _bol is not { Width: > 0 } b || _solBol is not { Height: > 0 } s) return;

        const int solEnAz = 320, sagEnAz = 420;
        // Dar pencerede en az boyutlar sigmiyorsa hic dokunma - istisna atar.
        if (b.Width < solEnAz + sagEnAz + b.SplitterWidth || s.Height < 260) return;

        b.Panel1MinSize = solEnAz;
        b.Panel2MinSize = sagEnAz;
        b.SplitterDistance = Math.Max(solEnAz, Math.Min((int)(b.Width * 0.55), b.Width - sagEnAz));

        s.Panel1MinSize = 150;
        s.Panel2MinSize = 100;
        s.SplitterDistance = Math.Max(150, Math.Min((int)(s.Height * 0.62), s.Height - 100));

        _yerlesti = true;
    }

    /// <summary>Kisayollar. Arama kutusunda yazarken metin kisayollarina karisilmaz.</summary>
    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (ActiveControl is TextBoxBase || _tumu.Count == 0) return base.ProcessCmdKey(ref msg, keyData);

        switch (keyData)
        {
            case Keys.Control | Keys.Z: GeriAlAdim(); return true;
            case Keys.Control | Keys.Y: Yinele(); return true;
            case Keys.Control | Keys.C: Kopyala(); return true;
            case Keys.Control | Keys.V: Yapistir(); return true;
            case Keys.Delete: ElleSil(); return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    // ==================================================================
    //  plan <-> liste
    // ==================================================================

    /// <summary>Plandaki kat: filtre bir kat ise o, "(hepsi)" ise secili kirisin kati.</summary>
    private void PlaniYukle()
    {
        string kat = _katFiltre.SelectedItem as string ?? "(hepsi)";
        if (kat == "(hepsi)") kat = Secili()?.Story ?? _plan.Kat;
        if (kat.Length == 0) kat = _tumu.FirstOrDefault()?.Story ?? "";
        _plan.Yukle(kat, _tumu.Where(r => r.Story == kat).ToList());
        _plan.Sec(Secili());
    }

    private PlanGorunumu.Durum PlanDurumu(DoneRow r)
    {
        if (Bekliyor(r)) return PlanGorunumu.Durum.Bekliyor;
        if (_secimler.Bul(r.Story, r.Beam) != null) return PlanGorunumu.Durum.Elle;

        string f = r.Flags ?? "";
        if (f.Contains("ETABS ALTINDA") || f.Contains("SIGMIYOR") || f.Contains("UYGULANMADI") ||
            f.Contains("DELINDI") || f.Contains("YETERSIZ"))
            return PlanGorunumu.Durum.Sorunlu;
        if (f.Contains("ELLE SECIM ETKISI")) return PlanGorunumu.Durum.Etkilenen;
        return PlanGorunumu.Durum.Temiz;
    }

    private void PlandanSecildi()
    {
        if (_eslestiriyor) return;
        _eslestiriyor = true;
        try
        {
            if (_plan.Etkin is { } r)
            {
                int i = _gorunen.FindIndex(x => x.Story == r.Story && x.Beam == r.Beam);
                if (i < 0)
                {
                    // Liste suzgeci bu kirisi gizliyorsa suzgeci gevset.
                    _ara.Text = "";
                    _sadeceElle.Checked = false;
                    i = _gorunen.FindIndex(x => x.Story == r.Story && x.Beam == r.Beam);
                }
                if (i >= 0)
                {
                    _liste.CurrentCell = _liste[1, i];
                    // Liste gorunur degilken (yukseklik 0) WinForms istisna atar - kaydirma sart degil.
                    try { _liste.FirstDisplayedScrollingRowIndex = Math.Max(0, i - 3); }
                    catch (InvalidOperationException) { }
                }
            }
            SeciliyiGoster();
            DugmeyiTazele();
        }
        finally { _eslestiriyor = false; }
    }

    private void ListedenSecildi()
    {
        if (_eslestiriyor) return;
        _eslestiriyor = true;
        try
        {
            var r = Secili();
            if (r != null && r.Story != _plan.Kat) PlaniYukle();
            else _plan.Sec(r);
            SeciliyiGoster();
            DugmeyiTazele();
        }
        finally { _eslestiriyor = false; }
    }

    // ==================================================================
    //  liste
    // ==================================================================

    private void Suz()
    {
        string ara = _ara.Text.Trim();
        string kat = _katFiltre.SelectedItem as string ?? "(hepsi)";

        IEnumerable<DoneRow> q = _tumu;

        if (kat != "(hepsi)") q = q.Where(r => r.Story == kat);

        if (ara.Length > 0)
            q = q.Where(r => r.Beam.Contains(ara, StringComparison.OrdinalIgnoreCase) ||
                             r.Section.Contains(ara, StringComparison.OrdinalIgnoreCase));

        if (_sadeceElle.Checked)
            q = q.Where(r => _secimler.Bul(r.Story, r.Beam) != null);

        _gorunen = q.ToList();

        _liste.RowCount = _gorunen.Count;
        _liste.Invalidate();

        if (_gorunen.Count > 0 && _liste.CurrentCell == null)
            _liste.CurrentCell = _liste[0, 0];

        SeciliyiGoster();
    }


    private void ListeHucre(object? s, DataGridViewCellValueEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _gorunen.Count) return;

        var r = _gorunen[e.RowIndex];
        var ov = _secimler.Bul(r.Story, r.Beam);

        // Listede FIILEN uretilen done gorunur. Henuz uygulanmamis bir secim
        // varsa "eski -> yeni" olarak iki deger birden yazilir; boylece
        // uyguladiktan sonra kullanici gercekten ne cikti gorur, uygulamadan
        // once de ne sectigini kaybetmez.
        bool bekliyor = Bekliyor(r);

        string Hucre(double adet, double cap, int? oAdet, int? oCap)
        {
            string simdiki = Donati(Tam(adet), Tam(cap));
            if (!bekliyor || (oAdet is null && oCap is null)) return simdiki;

            string yeni = Donati(oAdet ?? Tam(adet), oCap ?? Tam(cap));
            return simdiki == yeni ? simdiki : $"{simdiki} → {yeni}";
        }

        e.Value = e.ColumnIndex switch
        {
            0 => r.Story,
            1 => r.Beam,
            2 => $"{Say(r.BwMm)}/{Say(r.HMm)}",
            3 => Hucre(r.MontajAdet, r.MontajCap, ov?.MontajAdet, ov?.MontajCap),
            4 => Hucre(r.AltAdet, r.AltCap, ov?.AltAdet, ov?.AltCap),
            5 => Hucre(r.IlaveAdetI, r.IlaveCapI, ov?.IlaveAdetI, ov?.IlaveCapI),
            6 => Hucre(r.IlaveAdetJ, r.IlaveCapJ, ov?.IlaveAdetJ, ov?.IlaveCapJ),
            _ => "",
        };
    }

    private void ListeSatirBoya(object? s, DataGridViewRowPrePaintEventArgs e)
    {
        if (e.RowIndex < 0 || e.RowIndex >= _gorunen.Count) return;

        var r = _gorunen[e.RowIndex];

        _liste.Rows[e.RowIndex].DefaultCellStyle.BackColor =
            Bekliyor(r) ? BekleyenZemin
            : _secimler.Bul(r.Story, r.Beam) != null ? ElleZemin
            : Color.Empty;
    }

    private DoneRow? Secili()
    {
        int i = _liste.CurrentCell?.RowIndex ?? -1;
        return i >= 0 && i < _gorunen.Count ? _gorunen[i] : null;
    }

    // ==================================================================
    //  kilif ve matris
    // ==================================================================

    private void SeciliyiGoster()
    {
        var r = Secili();
        if (r == null || _p == null)
        {
            _matrisler.Controls.Clear();
            _kilif.Goster(null, null);
            _secili = null;
            return;
        }
        if (ReferenceEquals(r, _secili)) return;

        _secili = r;

        _ozet.Text = $"{r.Story} / {r.Beam}   {Say(r.BwMm)}/{Say(r.HMm)}   " +
                     $"ln = {Py.F(r.LnM, 2)} m";

        UyarilariGoster(r);

        _kilif.Goster(r, rol => KilifBolgesi(r, rol));
        _kilif.RolSec(_rol);
        MatrisiGoster();
    }

    /// <summary>Kilifta bir rolun ETKIN degeri: elle secim varsa o, yoksa programinki.</summary>
    private KirisKilifi.Bolge KilifBolgesi(DoneRow r, string rol)
    {
        var (oA, oC) = OverrideDegeri(_secimler.Bul(r.Story, r.Beam), rol);
        var (a, c) = ProgramDegeri(r, rol);

        int? ea = oA is { } x ? (int)Math.Round(x) : Tam(a);
        int? ec = oC is { } y ? (int)Math.Round(y) : Tam(c);
        bool elle = oA != null || oC != null;

        string yazi = Donati(ea, ec);
        if (!elle && rol == "ilaveI" && r.IlaveI.StartsWith("SIGMIYOR")) yazi = "SIĞMIYOR";
        if (!elle && rol == "ilaveJ" && r.IlaveJ.StartsWith("SIGMIYOR")) yazi = "SIĞMIYOR";

        return new KirisKilifi.Bolge(yazi, elle, elle && Bekliyor(r));
    }

    private static (double Adet, double Cap) ProgramDegeri(DoneRow r, string rol) => rol switch
    {
        "montaj" => (r.MontajAdet, r.MontajCap),
        "alt" => (r.AltAdet, r.AltCap),
        "ilaveI" => (r.IlaveAdetI, r.IlaveCapI),
        "ilaveJ" => (r.IlaveAdetJ, r.IlaveCapJ),
        "govde" => (r.GovdeAdet, r.GovdeCap),
        _ => (double.NaN, double.NaN),
    };

    private static string RolAdi(string rol) => rol switch
    {
        "montaj" => "montaj", "alt" => "alt", "ilaveI" => "sol ilave", "ilaveJ" => "sağ ilave", "govde" => "gövde",
        _ => rol,
    };

    /// <summary>
    /// Kirisin uyarilarini KISA maddeler olarak yazar (BayrakOzeti): kirmizi = yonetmelik / ETABS
    /// sorunu, turuncu = programin yaptigi degisiklik, gri = bilgi. Tam metin her maddenin ipucunda.
    /// </summary>
    private void UyarilariGoster(DoneRow r)
    {
        _uyarilar.SuspendLayout();
        foreach (Control c in _uyarilar.Controls) _ipucu.SetToolTip(c, null);
        _uyarilar.Controls.Clear();
        _uyarilar.RowStyles.Clear();

        var oz = BayrakOzeti.Ozetle(r.Flags);
        const int Kisa = 4;
        int goster = _uyariAcik ? oz.Count : Math.Min(Kisa, oz.Count);

        Label Satir(string metin, Color renk)
        {
            var l = new Label
            {
                Text = metin, AutoSize = false, AutoEllipsis = true, Height = 19,
                Dock = DockStyle.Fill, ForeColor = renk, Margin = new Padding(0),
                TextAlign = ContentAlignment.MiddleLeft,
            };
            _uyarilar.RowStyles.Add(new RowStyle(SizeType.Absolute, 19));
            _uyarilar.Controls.Add(l);
            return l;
        }

        if (oz.Count == 0)
            Satir("✓ Uyarı yok", Color.FromArgb(0x3B, 0x6D, 0x11));

        for (int i = 0; i < goster; i++)
        {
            var m = oz[i];
            var renk = m.Seviye switch
            {
                BayrakSeviye.Kritik => Color.FromArgb(0xA3, 0x2D, 0x2D),
                BayrakSeviye.Degisiklik => Color.FromArgb(0x85, 0x4F, 0x0B),
                _ => Color.FromArgb(0x5F, 0x5E, 0x5A),
            };
            string isaret = m.Seviye switch { BayrakSeviye.Kritik => "▲ ", BayrakSeviye.Degisiklik => "● ", _ => "· " };
            _ipucu.SetToolTip(Satir(isaret + m.Kisa, renk), m.Tam);
        }

        if (oz.Count > Kisa)
        {
            var link = new LinkLabel
            {
                Text = _uyariAcik ? "daha az göster" : $"+{oz.Count - Kisa} uyarı daha",
                AutoSize = true, Margin = new Padding(0, 1, 0, 0),
            };
            link.LinkClicked += (_, _) => { _uyariAcik = !_uyariAcik; UyarilariGoster(r); };
            _uyarilar.RowStyles.Add(new RowStyle(SizeType.AutoSize));
            _uyarilar.Controls.Add(link);
        }

        _uyarilar.ResumeLayout();
    }

    private void MatrisiGoster()
    {
        _matrisler.SuspendLayout();
        _matrisler.Controls.Clear();

        var r = _secili;
        if (r != null && _p != null)
        {
            int nMin = Tam(r.NMin) ?? Bars.MinMontajAltAdetFor(r.BwMm);
            var g = Gerekliler(r);

            GroupBox k = _rol switch
            {
                "alt" => MatrisKutusu("Alt donatı", "alt", g.Alt, _p.AltCaplar, nMin, r, r.AltAdet, r.AltCap),
                "ilaveI" => MatrisKutusu("Mesnet ilavesi - SOL (I) ucu" + KomsuNotu(r, "I"),
                    "ilaveI", g.IlaveI, _p.IlaveCaplar, 1, r, r.IlaveAdetI, r.IlaveCapI),
                "ilaveJ" => MatrisKutusu("Mesnet ilavesi - SAĞ (J) ucu" + KomsuNotu(r, "J"),
                    "ilaveJ", g.IlaveJ, _p.IlaveCaplar, 1, r, r.IlaveAdetJ, r.IlaveCapJ),
                "govde" => MatrisKutusu("Gövde donatısı", "govde",
                    Cm2(r.GovdeGerekCm2), _p.GovdeCaplar, 2, r, r.GovdeAdet, r.GovdeCap),
                _ => MatrisKutusu("Montaj (üst sürekli)", "montaj",
                    g.Montaj, _p.MontajCaplar, nMin, r, r.MontajAdet, r.MontajCap),
            };

            // "Gerekli 23.02 nereden cikti?" - dokumu ipucunda.
            if (_rol == "montaj" && r.MontajGerekAciklama.Length > 0)
                _ipucu.SetToolTip(k, r.MontajGerekAciklama);

            // Kutu icerigi kadar (Dock yok): genis matris yatayda, uzun matris dikeyde kayar.
            k.Dock = DockStyle.None;
            k.Location = new Point(0, 0);
            _matrisler.Controls.Add(k);
        }

        _matrisler.ResumeLayout();
    }

    /// <summary>Bir rolun matrisi - matris kutusu da yapistirma denetimi de AYNI matrisi kullanir.</summary>
    private DonatiMatrisi Matris(DoneRow r, string rol, double gerekliMm2, int adetTabani,
                                 double? seciliAdet, double? seciliCap)
    {
        // Ilave hucrelerinde sira sayisi ETKIN montajla (elle secilmis olabilir) birlikte.
        var ov = _secimler.Bul(r.Story, r.Beam);
        int? ma = ov?.MontajAdet ?? Tam(r.MontajAdet);
        int? mc = ov?.MontajCap ?? Tam(r.MontajCap);

        return DoneSecenek.Kur(
            rol.StartsWith("ilave") ? "ilave" : rol,
            gerekliMm2, Bars.StdCaplar, adetTabani,
            r.BwMm, _p!.PaspayiMm, _p.EtriyeCapMm,
            seciliAdet, seciliCap,
            _p.YerlesimKurali(),
            montaj: rol.StartsWith("ilave") && ma is { } a && mc is { } c ? (a, (double)c) : null,
            ilaveCaplar: _p.IlaveCaplar);
    }


    /// <summary>
    /// Ilave bu kirisin kendi ihtiyacindan degil KOMSUSUNDAN geliyorsa
    /// basliga yaz. Yoksa "gereksiz donati konmus" gibi gorunuyor.
    /// </summary>
    private string KomsuNotu(DoneRow r, string uc)
    {
        var (gerek, ad) = MesnetiBelirleyen(r, uc);
        if (ad.Length == 0) return "";

        double kendi = uc == "I" ? r.NeedIMm2 : r.NeedJMm2;
        if (double.IsNaN(kendi)) kendi = 0.0;

        return kendi <= 1e-6
            ? $"   [bu kirise GEREKMIYOR; ortak mesnette {ad} belirliyor]"
            : $"   [{ad} daha cok istiyor: {Py.F(gerek / 100.0, 2)} cm2]";
    }

    private GroupBox MatrisKutusu(
        string baslik, string rol, double gerekliMm2, List<int> caplar,
        int adetTabani, DoneRow r, double seciliAdet, double seciliCap)
    {
        var ov = _secimler.Bul(r.Story, r.Beam);
        var (oAdet, oCap) = OverrideDegeri(ov, rol);

        // Matris artik TUM standart caplari gosteriyor. Once yalnizca o rol
        // icin isaretli caplar vardi ve iki sorun cikiyordu:
        //  1. Kullanici daha kalin ya da daha ince bir cap SECEMIYORDU.
        //  2. Boru hatti ince cap denemesi yaparken parametre listesini
        //     degistirebiliyor; matris o degismis listeyi gosterip
        //     "montaj 14-20-22" gibi anlasilmaz bir tablo cikariyordu.
        // Isaretli olmayan caplar secilebilir ama ipucunda soyleniyor.
        var listedeki = new HashSet<int>(caplar);

        var m = Matris(r, rol, gerekliMm2, adetTabani,
            oAdet ?? (double.IsNaN(seciliAdet) ? null : seciliAdet),
            oCap ?? (double.IsNaN(seciliCap) ? null : seciliCap));

        var kutu = new GroupBox
        {
            Text = gerekliMm2 <= 1e-6
                ? $"{baslik}   -   GEREKMIYOR"
                : $"{baslik}   -   gerekli {Py.F(gerekliMm2 / 100.0, 2)} cm2",
            AutoSize = true, Margin = new Padding(0, 0, 0, 8), Padding = new Padding(6),
        };
        // Yazi tipi simdiden verilir: boyut asagida hesaplaniyor, kutu panele sonra
        // eklenince dugmeler buyuyup kirpilmasin.
        kutu.Font = this.Font;
        // AutoSize GroupBox basligi hesaba katmaz; dar matriste baslik kirpiliyordu.
        kutu.MinimumSize = new Size(TextRenderer.MeasureText(kutu.Text, Font).Width + 24, 0);

        // Izgara icerigi kadar: Dock=Fill + AutoSize birlikteyken izgara kutunun eni
        // kadar geriliyor, sutunlarin sagi GRI bos alan kaliyordu (2026-11-05). Boyut
        // asagida satir/sutun sayisindan hesaplanir; tasarsa sag panel kayar.
        var izgara = new DataGridView
        {
            AutoSize = false,
            BackgroundColor = SystemColors.Window,
            BorderStyle = BorderStyle.FixedSingle,
            ColumnHeadersHeightSizeMode = DataGridViewColumnHeadersHeightSizeMode.DisableResizing,
            ColumnHeadersHeight = 24,
            AllowUserToResizeColumns = false,
            AllowUserToAddRows = false,
            AllowUserToDeleteRows = false,
            AllowUserToResizeRows = false,
            RowHeadersVisible = true,
            ReadOnly = true,
            MultiSelect = false,
            SelectionMode = DataGridViewSelectionMode.CellSelect,
            ScrollBars = ScrollBars.None,
            Font = new Font("Consolas", 8.5F),
        };

        // Adet, satir BASLIGINDA yaziliyordu ve ekranda hic gorunmuyordu.
        // Artik normal bir sutun - her zaman okunur.
        izgara.RowHeadersVisible = false;
        izgara.Columns.Add(new DataGridViewTextBoxColumn
        {
            HeaderText = "Adet", Width = 40, SortMode = DataGridViewColumnSortMode.NotSortable,
        });

        foreach (int c in m.Caplar)
            izgara.Columns.Add(new DataGridViewTextBoxColumn
            {
                HeaderText = $"O{c}", Width = 44, SortMode = DataGridViewColumnSortMode.NotSortable,
            });

        izgara.RowTemplate.Height = 22;

        foreach (int n in m.Adetler)
        {
            int ri = izgara.Rows.Add();

            var adetH = izgara[0, ri];
            adetH.Value = n == 0 ? "yok" : n.ToString();
            adetH.Style.BackColor = Color.FromArgb(0xF0, 0xF0, 0xF0);
            adetH.Style.ForeColor = Color.Black;
            adetH.Style.Font = new Font(izgara.Font, FontStyle.Bold);
            adetH.Style.Alignment = DataGridViewContentAlignment.MiddleCenter;

            for (int ci = 0; ci < m.Caplar.Count; ci++)
            {
                var h = m.Hucre(n, m.Caplar[ci]);
                if (h is not { } hv) continue;

                var hucre = izgara[ci + 1, ri];
                hucre.Value = n == 0 ? "-" : hv.AlanCm2;
                string not = hv.Sebep.Length > 0
                    ? hv.Sebep
                    : $"{n}O{m.Caplar[ci]} = {hv.AlanCm2} cm2  (gerekli {Py.F(gerekliMm2 / 100.0, 2)})";

                if (n > 0 && !listedeki.Contains(m.Caplar[ci]))
                    not += Environment.NewLine +
                           $"NOT: O{m.Caplar[ci]} 1. sekmedeki cap listenizde isaretli degil.";

                hucre.ToolTipText = not;

                if (hv.Uygun)
                {
                    hucre.Style.BackColor = UygunZemin;
                    hucre.Style.ForeColor = UygunYazi;
                }
                else
                {
                    hucre.Style.BackColor = UygunsuzZemin;
                    hucre.Style.ForeColor = UygunsuzYazi;
                }

                // Kullanicinin bu kiris icin verdigi secim mi, programin mi?
                bool elleSecili = oAdet is { } ea && oCap is { } ec &&
                                  (int)Math.Round(ea) == n && (int)Math.Round(ec) == m.Caplar[ci];

                if (elleSecili || hv.Secili)
                {
                    hucre.Style.BackColor = elleSecili ? ElleSecimZemin : SecimZemin;
                    hucre.Style.Font = new Font(izgara.Font, FontStyle.Bold);
                    hucre.Style.ForeColor = Color.Black;
                }
            }
        }

        // KIRMIZI hucre secilemez (kullanici karari). Uygun olmayan bir
        // secenegi uygulatmak, done listesini gecerli gibi gosterip hatayi
        // gizlerdi; sebebi soyleyip reddetmek daha durust.
        void Dene(int satir, int sutun)
        {
            if (satir < 0 || sutun < 0) return;

            if (sutun == 0) return;          // "Adet" sutunu - secim degil

            var h = m.Hucre(m.Adetler[satir], m.Caplar[sutun - 1]);
            if (h is not { } hv) return;

            if (hv.Adet == 0 && rol.StartsWith("ilave")) { IlaveKoyma(r, rol, m.Caplar[0]); return; }

            if (!hv.Uygun)
            {
                MessageBox.Show(this,
                    $"{(hv.Adet == 0 ? "Donati konmamasi" : $"{hv.Adet}O{hv.Cap}")} " +
                    "bu kiriste uygulanamaz." + Environment.NewLine + Environment.NewLine +
                    hv.Sebep,
                    "Uygun olmayan secim", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                return;
            }

            Sec(r, rol, hv.Adet, hv.Cap);
        }

        void Uygula()
        {
            var h = izgara.CurrentCell;
            if (h != null) Dene(h.RowIndex, h.ColumnIndex);
        }

        izgara.CellDoubleClick += (_, e) => Dene(e.RowIndex, e.ColumnIndex);

        var sec = new Button
        {
            Text = "Sec", AutoSize = true, Margin = new Padding(0, 2, 6, 2),
        };
        sec.Click += (_, _) => Uygula();

        var temizle = new Button
        {
            Text = "Programa birak", AutoSize = true, Margin = new Padding(0, 2, 6, 2),
        };
        temizle.Click += (_, _) => RolSil(r, rol);

        var dugmeler = new FlowLayoutPanel { AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink };
        dugmeler.Controls.Add(sec);
        dugmeler.Controls.Add(temizle);

        // Montaj buyuyunce ilave tamamen gereksiz kalabilir; kullanici bunu
        // matristen secemez (matris 1 cubuktan basliyor), ayri dugme lazim.
        if (rol.StartsWith("ilave"))
        {
            var yok = new Button
            {
                Text = "Ilave koyma", AutoSize = true, Margin = new Padding(0, 2, 0, 2),
            };
            yok.Click += (_, _) => IlaveKoyma(r, rol, m.Caplar[0]);
            dugmeler.Controls.Add(yok);
        }
        dugmeler.Controls.Add(new Label
        {
            Text = "yesil hucreyi secip Sec'e basin (ya da cift tiklayin)",
            ForeColor = Color.FromArgb(0x77, 0x77, 0x77),
            AutoSize = true, Margin = new Padding(8, 7, 0, 0),
        });

        var ic = new TableLayoutPanel
        {
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink,
            ColumnCount = 1, RowCount = 2,
        };
        ic.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        ic.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        ic.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        // Izgara boyu = basliklar + satirlar (+ kenarlik). Satir yuksekligi sabit.
        int en = 3, boy = izgara.ColumnHeadersHeight + 3;
        foreach (DataGridViewColumn c in izgara.Columns) en += c.Width;
        boy += izgara.Rows.Count * izgara.RowTemplate.Height;
        izgara.Size = new Size(en, boy);
        izgara.Margin = new Padding(0, 0, 0, 4);
        ic.Controls.Add(izgara);
        ic.Controls.Add(dugmeler);

        kutu.Controls.Add(ic);

        // Kutu boyu ACIKCA hesaplanir: GroupBox'in AutoSize'i ice dock edilmis tabloyu
        // her ortamda hesaba katmiyor, izgara kirpiliyordu.
        var ps = ic.GetPreferredSize(Size.Empty);
        int bas = Font.Height + 6;
        ic.Location = new Point(6, bas);
        ic.Size = ps;
        kutu.AutoSize = false;
        kutu.Size = new Size(Math.Max(ps.Width + 12, kutu.MinimumSize.Width), ps.Height + bas + 6);
        return kutu;
    }

    /// <summary>
    /// Gerekli alanlar (mm2), KULLANICININ o an secili montajina gore.
    ///
    /// Mesnet ilavesi montajin USTUNU kapatir: ilave = mesnet talebi - montaj.
    /// Kullanici montaji buyuttugunde ilave ihtiyaci DUSER; matrisler bunu
    /// aninda gostermezse kullanici artik gerekmeyen bir ilaveyi secer.
    /// Alt donatinin tabani da mesnet ustu toplamina bagli (yonetmelik:
    /// mesnet alti >= mesnet ustunun yarisi), o yuzden o da tazeleniyor.
    ///
    /// Bunlar EKRAN icin; kesin deger yine "Uygula"dan sonra hesaptan gelir.
    /// </summary>
    private (double Montaj, double Alt, double IlaveI, double IlaveJ) Gerekliler(DoneRow r)
    {
        var ov = _secimler.Bul(r.Story, r.Beam);

        double montajGerek = Cm2(r.MontajGerekCm2);
        double altGerek = Cm2(r.AltGerekCm2);

        // Montaj degismediyse hesaptan gelen degerleri oldugu gibi kullan.
        int? mAdet = ov?.MontajAdet ?? Tam(r.MontajAdet);
        int? mCap = ov?.MontajCap ?? Tam(r.MontajCap);

        if (mAdet is not { } na || mCap is not { } nd)
            return (montajGerek, altGerek, r.NeedIMm2, r.NeedJMm2);

        double montajAlan = na * Bars.BarArea(nd);

        // Mesnet ustu talebi - hesabin kullandigi degerlerin aynisi.
        double asTopI = Cm2(r.AsTopICm2), asTopJ = Cm2(r.AsTopJCm2);

        double ilaveI = Math.Max(0.0, asTopI - montajAlan);
        double ilaveJ = Math.Max(0.0, asTopJ - montajAlan);

        // Ilave mesnette ORTAK; komsu daha cok istiyorsa belirleyen odur.
        ilaveI = Math.Max(ilaveI, MesnetiBelirleyen(r, "I", kendiDahil: false).Gerek);
        ilaveJ = Math.Max(ilaveJ, MesnetiBelirleyen(r, "J", kendiDahil: false).Gerek);

        // Yonetmelik: mesnet alti >= mesnet ustunun yarisi (DTS 3-4'te %30).
        double ustToplam = montajAlan + Math.Max(ilaveI, ilaveJ);
        altGerek = Math.Max(altGerek, (_p?.MesnetAltOranEtkin() ?? DesignRunner.TbdyMesnetAltOran) * ustToplam);

        return (montajGerek, altGerek, ilaveI, ilaveJ);
    }

    private static (double? Adet, double? Cap) OverrideDegeri(KirisOverride? ov, string rol)
        => ov == null
            ? (null, null)
            : rol switch
            {
                "montaj" => (ov.MontajAdet, ov.MontajCap),
                "alt" => (ov.AltAdet, ov.AltCap),
                "govde" => (ov.GovdeAdet, ov.GovdeCap),
                "ilaveI" => (ov.IlaveAdetI, ov.IlaveCapI),
                "ilaveJ" => (ov.IlaveAdetJ, ov.IlaveCapJ),
                _ => (null, null),
            };

    /// <summary>Henuz uygulanmamis degisiklik olan kirisler.</summary>
    private List<(string Story, string Beam)> Bekleyenler()
    {
        var simdi = _secimler.Anlik();
        var liste = new List<(string, string)>();

        foreach (var kv in simdi)
            if (!_uygulanan.TryGetValue(kv.Key, out string? eski) || eski != kv.Value)
                liste.Add(kv.Key);

        foreach (var kv in _uygulanan)          // geri alinanlar da degisikliktir
            if (!simdi.ContainsKey(kv.Key))
                liste.Add(kv.Key);

        return liste;
    }

    /// <summary>Bu kiriste uygulanmamis degisiklik var mi?</summary>
    private bool Bekliyor(DoneRow r)
    {
        var anahtar = (r.Story, r.Beam);
        bool eskiVar = _uygulanan.TryGetValue(anahtar, out string? eski);
        string yeni = _secimler.Anlik().GetValueOrDefault(anahtar, "");

        return eskiVar ? eski != yeni : yeni.Length > 0;
    }

    /// <summary>Uygula dugmesinin yazisi - kac kiriste secim var, oradan.</summary>
    private void DugmeyiTazele()
    {
        _geriAl.Enabled = _geriYigin.Count > 0;
        _yinele.Enabled = _ileriYigin.Count > 0;
        _yapistir.Enabled = _pano != null;
        _kopyala.Enabled = _elleSil.Enabled = _tumu.Count > 0;

        int n = _secimler.Sayi;
        int bekleyen = Bekleyenler().Count;

        if (_tumu.Count == 0)
        {
            _uygula.Text = "Uygula   (once done uretin)";
            _uygula.Enabled = false;
        }
        else if (bekleyen > 0)
        {
            _uygula.Text = n == bekleyen
                ? $"{bekleyen} KIRISTEKI DEGISIKLIGI UYGULA ve doneyi yeniden uret"
                : $"{bekleyen} YENI DEGISIKLIGI UYGULA   (toplam {n} kiriste elle done)";
            _uygula.Enabled = true;
        }
        else if (n > 0)
        {
            _uygula.Text = $"Uygulandi - {n} kiriste elle done yururlukte";
            _uygula.Enabled = false;
        }
        else
        {
            _uygula.Text = "Uygula   (henuz secim yok)";
            _uygula.Enabled = false;
        }
    }

    // ==================================================================
    //  secim degisiklikleri - HER BIRI geri alinabilir
    // ==================================================================

    /// <summary>Bir degisiklikten ONCE cagrilir: simdiki hali geri al yiginina koyar.</summary>
    private void Degisecek()
    {
        _geriYigin.Push(_secimler.Klon());
        _ileriYigin.Clear();
    }

    /// <summary>Secimler degisti: kilif, matris, liste, plan ve dugmeler tazelenir.</summary>
    private void Tazele()
    {
        _secimler.Temizle();
        _secili = null;
        SeciliyiGoster();
        _liste.Invalidate();
        _plan.Invalidate();
        DugmeyiTazele();
    }

    private void Durum(string mesaj, string ayrinti = "")
    {
        _durum.Text = mesaj;
        _ipucu.SetToolTip(_durum, ayrinti);
    }

    private static void Ata(KirisOverride ov, string rol, int? adet, int? cap)
    {
        switch (rol)
        {
            case "montaj": ov.MontajAdet = adet; ov.MontajCap = cap; break;
            case "alt": ov.AltAdet = adet; ov.AltCap = cap; break;
            case "govde": ov.GovdeAdet = adet; ov.GovdeCap = cap; break;
            case "ilaveI": ov.IlaveAdetI = adet; ov.IlaveCapI = cap; break;
            case "ilaveJ": ov.IlaveAdetJ = adet; ov.IlaveCapJ = cap; break;
        }
    }

    /// <summary>Bir rolun elle secimini kaldirir - o rol programa geri doner.</summary>
    private void RolSil(DoneRow r, string rol)
    {
        if (_secimler.Bul(r.Story, r.Beam) is not { } ov) return;
        Degisecek();
        Ata(ov, rol, null, null);
        Tazele();
        Durum($"{r.Beam} {RolAdi(rol)} programa bırakıldı");
    }

    /// <summary>
    /// "Ilave koyma" (2026-11-09). Montaj bu ucun talebini karsiliyorsa ilave kaldirilir. Ortak
    /// mesnetteki ES DOGRULTULU komsu hala ilave istiyorsa (kendi montajiyla) sebep acikca soylenir
    /// ve bu montaj komsunun talebini de karsiliyorsa komsunun montajini esitleyip ilaveyi kaldirmak
    /// onerilir. ETABS talebinin altina inen secim yapilmaz.
    /// </summary>
    private void IlaveKoyma(DoneRow r, string rol, int cap)
    {
        string uc = rol == "ilaveI" ? "I" : "J";
        if (EtkinMontaj(r) is not ({ } ma, { } mc)) return;
        double montajAlan = ma * Bars.BarArea(mc);
        double kendi = UcTalebi(r, uc) - montajAlan;
        string Cm(double mm2) => Py.F(mm2 / 100.0, 2);
        string S = Environment.NewLine;

        if (kendi > 0.5)
        {
            MessageBox.Show(this,
                $"{r.Beam} {uc} ucunda mesnet üstü talebi {Cm(UcTalebi(r, uc))} cm², montaj {ma}Ø{mc} = {Cm(montajAlan)} cm²." + S + S +
                $"İlavesiz bırakılamaz ({Cm(kendi)} cm² eksik). İlaveyi kaldırmak için montajı büyütün.",
                "İlave kaldırılamaz", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var isteyen = Komsular(r, uc).Where(k => KomsuIhtiyaci(k.Kiris, k.Uc) > 0.5).ToList();
        if (isteyen.Count == 0)
        {
            Sec(r, rol, 0, cap);
            return;
        }

        string liste = string.Join(S, isteyen.Select(k =>
            $"   {k.Kiris.Beam}: talep {Cm(UcTalebi(k.Kiris, k.Uc))} cm², kendi montajı " +
            $"{Donati(EtkinMontaj(k.Kiris).Adet, EtkinMontaj(k.Kiris).Cap)} -> {Cm(KomsuIhtiyaci(k.Kiris, k.Uc))} cm² ilave istiyor"));

        var yetmeyen = isteyen.Where(k => UcTalebi(k.Kiris, k.Uc) > montajAlan + 0.5).ToList();
        if (yetmeyen.Count > 0)
        {
            MessageBox.Show(this,
                "Bu mesnet komşu kirişle ORTAK; ilave orada da duruyor:" + S + liste + S + S +
                $"{ma}Ø{mc} montaj {string.Join(", ", yetmeyen.Select(k => k.Kiris.Beam))} talebini de karşılamıyor; " +
                "ilave kaldırılamaz.",
                "İlave kaldırılamaz", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        var cevap = MessageBox.Show(this,
            "Bu mesnet komşu kirişle ORTAK; ilave orada da duruyor:" + S + liste + S + S +
            $"Komşunun montajını da {ma}Ø{mc} yapıp bu mesnetteki ilaveyi kaldırayım mı?",
            "Ortak mesnet", MessageBoxButtons.YesNo, MessageBoxIcon.Question);
        if (cevap != DialogResult.Yes) return;

        Degisecek();
        Ata(_secimler.Al(r.Story, r.Beam), rol, 0, cap);
        foreach (var (o, oUc) in isteyen)
        {
            var ov = _secimler.Al(o.Story, o.Beam);
            ov.MontajAdet = ma; ov.MontajCap = mc;
            Ata(ov, oUc == "I" ? "ilaveI" : "ilaveJ", 0, cap);
        }
        Tazele();
        Durum($"{r.Beam} {uc} ilavesi kaldırıldı; montaj {ma}Ø{mc}: " +
              string.Join(", ", isteyen.Select(k => k.Kiris.Beam)));
    }

    private void Sec(DoneRow r, string rol, int adet, int cap)
    {
        Degisecek();
        Ata(_secimler.Al(r.Story, r.Beam), rol, adet, cap);
        Tazele();
        Durum($"{r.Beam} {RolAdi(rol)} = {Donati(adet, cap)}");
    }

    private void GeriAlAdim()
    {
        if (_geriYigin.Count == 0) { Durum("Geri alınacak değişiklik yok"); return; }
        _ileriYigin.Push(_secimler.Klon());
        _secimler.IcerigiAl(_geriYigin.Pop());
        Tazele();
        Durum("Geri alındı");
    }

    private void Yinele()
    {
        if (_ileriYigin.Count == 0) { Durum("Yinelenecek değişiklik yok"); return; }
        _geriYigin.Push(_secimler.Klon());
        _secimler.IcerigiAl(_ileriYigin.Pop());
        Tazele();
        Durum("Yinelendi");
    }

    /// <summary>Plandaki secili kirisler; plan secimi yoksa listede secili kiris.</summary>
    private List<DoneRow> Hedefler()
    {
        var l = _plan.Secililer.ToList();
        if (l.Count == 0 && _secili != null) l.Add(_secili);
        return l;
    }

    private void ElleSil()
    {
        var hedef = Hedefler().Where(r => _secimler.Bul(r.Story, r.Beam) != null).ToList();
        if (hedef.Count == 0) { Durum("Seçili kirişlerde elle seçim yok"); return; }

        Degisecek();
        foreach (var r in hedef) _secimler.Sil(r.Story, r.Beam);
        Tazele();
        Durum($"{hedef.Count} kirişin elle seçimi kaldırıldı");
    }

    private void Kopyala()
    {
        if (_secili is not { } r) { Durum("Önce bir kiriş seçin"); return; }

        var roller = new Dictionary<string, (int, int)>();
        foreach (string rol in Roller)
        {
            var b = KilifBolgesi(r, rol);
            var (oA, oC) = OverrideDegeri(_secimler.Bul(r.Story, r.Beam), rol);
            var (a, c) = ProgramDegeri(r, rol);
            int? ea = oA is { } x ? (int)Math.Round(x) : Tam(a);
            int? ec = oC is { } y ? (int)Math.Round(y) : Tam(c);
            if (ea is { } na && ec is { } nc && na > 0 && b.Yazi != "-") roller[rol] = (na, nc);
            // elle "ilave koyma" / "govde koyma" da kopyalanir (yapistirmada hedefte uygunsa uygulanir)
            else if (oA is 0 && DoneSecenek.SifirSecilebilir(rol.StartsWith("ilave") ? "ilave" : rol))
                roller[rol] = (0, oC is { } c0 ? (int)Math.Round(c0) : Bars.StdCaplar[0]);
        }

        if (roller.Count == 0) { Durum($"{r.Beam} kirişinde kopyalanacak donatı yok"); return; }

        _pano = new Pano($"{r.Story}/{r.Beam}", roller);
        DugmeyiTazele();
        Durum($"{r.Beam} kopyalandı: " +
              string.Join(", ", roller.Select(kv => $"{RolAdi(kv.Key)} {(kv.Value.Item1 == 0 ? "yok" : Donati(kv.Value.Item1, kv.Value.Item2))}")) +
              ". Hedefleri planda Ctrl+tık ile seçip Yapıştır'a basın.");
    }

    /// <summary>
    /// Kopyalanan doneyi hedef kirislere yazar. Her hedef ve her rol AYRI denetlenir:
    /// matrisin o kiris icin "uygun degil" dedigi hucre (ETABS talebini karsilamiyor,
    /// sigmiyor) yapistirilmaz. Kural kirmizi hucrenin elle secilememesiyle ayni.
    /// </summary>
    private void Yapistir()
    {
        if (_pano is not { } pano) { Durum("Önce bir kirişi kopyalayın"); return; }

        var hedefler = Hedefler().Where(r => $"{r.Story}/{r.Beam}" != pano.Kaynak).ToList();
        if (hedefler.Count == 0)
        {
            Durum("Hedef yok: planda Ctrl+tık ile yapıştırılacak kirişleri seçin");
            return;
        }

        Degisecek();
        var red = new List<string>();
        int tamam = 0;

        // Sira onemli: ilave ve alt ihtiyaci montaja bagli, montaj once yazilir.
        string[] sira = { "montaj", "ilaveI", "ilaveJ", "alt", "govde" };

        foreach (var t in hedefler)
        {
            var ov = _secimler.Al(t.Story, t.Beam);
            foreach (string rol in sira)
            {
                if (!pano.Roller.TryGetValue(rol, out var d)) continue;

                var (eA, eC) = OverrideDegeri(ov, rol);
                Ata(ov, rol, d.Adet, d.Cap);

                var (uygun, sebep) = HucreUygun(t, rol, d.Adet, d.Cap);
                if (uygun) { tamam++; continue; }

                Ata(ov, rol, eA is { } a ? (int)Math.Round(a) : null, eC is { } c ? (int)Math.Round(c) : null);
                red.Add($"{t.Story}/{t.Beam} {RolAdi(rol)} {Donati(d.Adet, d.Cap)}: {sebep}");
            }
        }

        Tazele();
        Durum($"{hedefler.Count} kirişe {tamam} rol yapıştırıldı" +
              (red.Count > 0 ? $", {red.Count} rol YAPIŞTIRILMADI (ayrıntı için üzerine gelin)" : ""),
              string.Join(Environment.NewLine, red));

        if (red.Count > 0)
            MessageBox.Show(this,
                "Şu roller hedef kirişte uygun olmadığı için yapıştırılmadı (program seçimi ya da önceki elle seçim kaldı):" +
                Environment.NewLine + Environment.NewLine + string.Join(Environment.NewLine, red.Take(20)) +
                (red.Count > 20 ? Environment.NewLine + $"... ve {red.Count - 20} tane daha" : ""),
                "Yapıştırma", MessageBoxButtons.OK, MessageBoxIcon.Information);
    }

    /// <summary>Bu kiriste bu rol icin adet x cap UYGUN mu? Matrisin kendi kurali.</summary>
    private (bool Uygun, string Sebep) HucreUygun(DoneRow t, string rol, int adet, int cap)
    {
        var g = Gerekliler(t);
        double gerek = rol switch
        {
            "montaj" => g.Montaj, "alt" => g.Alt, "ilaveI" => g.IlaveI, "ilaveJ" => g.IlaveJ,
            "govde" => Cm2(t.GovdeGerekCm2), _ => 0.0,
        };
        int taban = rol is "montaj" or "alt" ? Tam(t.NMin) ?? Bars.MinMontajAltAdetFor(t.BwMm) : rol == "govde" ? 2 : 1;

        var m = Matris(t, rol, gerek, taban, adet, cap);
        if (m.Hucre(adet, cap) is not { } h)
            return (false, $"bu kirişin matrisinde yok (adet {taban}-{Math.Max(taban, DoneSecenek.EnCokAdet)})");
        return (h.Uygun, h.Sebep);
    }

    // ==================================================================

    private static string Kisalt(string s, int n = 60)
        => s.Length <= n ? s : s[..n].TrimEnd() + "...";

    private static double Cm2(double cm2) => double.IsNaN(cm2) ? 0.0 : cm2 * 100.0;

    private static int? Tam(double v) => double.IsNaN(v) ? null : (int)Math.Round(v);

    private static string Say(double mm) => double.IsNaN(mm) ? "?" : Py.F(mm / 10.0, 0);

    private static string Donati(int? adet, int? cap)
        => adet is { } a && cap is { } c && a > 0 ? $"{a}Ø{c}" : "-";
}
