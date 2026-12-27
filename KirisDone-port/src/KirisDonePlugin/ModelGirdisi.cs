using CSiAPIv1;
using KirisDone.Core.Io;
using KirisDone.Etabs;
using KirisDone.Ui;

namespace KirisDonePlugin;

/// <summary>
/// Arayuzun 1. bolumunun PLUGIN hali - iki kabuk arasindaki TEK fark.
///
/// Bagimsiz exe'de burasi bir dosya secicidir. Plugin'de model zaten aciktir,
/// bu yuzden dosya sormak yerine acik modelin kunyesi gosterilir. Ikinci
/// secenek olarak dosya da birakildi: eski bir export'u yeniden kosturmak
/// icin ETABS'ta o modeli acmak gerekmesin.
/// </summary>
public sealed class ModelGirdisi : IGirdiKaynagi
{
    private readonly cSapModel _model;

    private readonly RadioButton _canli = new()
    {
        Text = "Acik modelden oku", Checked = true, AutoSize = true,
    };

    private readonly RadioButton _dosyadan = new()
    {
        Text = "Excel dosyasindan oku:", AutoSize = true,
    };

    private readonly TextBox _dosyaYolu = new() { Enabled = false };
    private readonly Button _gozat = new() { Text = "Gozat...", AutoSize = true, Enabled = false };
    private readonly Label _kunye = new() { AutoSize = true, ForeColor = Color.FromArgb(0x33, 0x33, 0x33) };

    public ModelGirdisi(cSapModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));
    }

    /// <summary>Kuvvet tablosunun okunacagi kombinasyonlar (bos = ETABS'ta secili olanlarin hepsi).</summary>
    private IReadOnlyList<string> _kuvvetKombinasyonlari = Array.Empty<string>();

    public IReadOnlyList<string> KombinasyonAdlari()
    {
        if (_dosyadan.Checked) return Array.Empty<string>();
        try
        {
            int adet = 0;
            string[] adlar = Array.Empty<string>();
            int ret = _model.RespCombo.GetNameList(ref adet, ref adlar);
            return ret == 0 && adlar != null ? adlar.Take(Math.Max(adet, 0)).ToList() : Array.Empty<string>();
        }
        catch
        {
            return Array.Empty<string>();   // ad listesi alinamazsa eski davranis: sinir yok
        }
    }

    public void KuvvetleriSinirla(IReadOnlyList<string> adlar) => _kuvvetKombinasyonlari = adlar;

    public string Baslik => "1) Girdi";

    public Control PanelOlustur()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3,
            AutoSize = true, Padding = new Padding(4),
        };

        // --- acik model ---
        var canliSatir = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        canliSatir.Controls.Add(_canli);
        panel.Controls.Add(canliSatir);

        _kunye.Text = ModelKunyesi();
        _kunye.Margin = new Padding(22, 0, 0, 6);
        panel.Controls.Add(_kunye);

        // --- dosya secenegi ---
        var dosyaSatir = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 3, RowCount = 1, AutoSize = true,
        };
        dosyaSatir.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        dosyaSatir.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        dosyaSatir.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        dosyaSatir.Controls.Add(_dosyadan);

        _dosyaYolu.Dock = DockStyle.Fill;
        dosyaSatir.Controls.Add(_dosyaYolu);

        _gozat.Click += (_, _) => Gozat();
        dosyaSatir.Controls.Add(_gozat);

        panel.Controls.Add(dosyaSatir);

        // --- tani ---
        var taniDugmesi = new Button
        {
            Text = "Modeldeki tablolari listele...", AutoSize = true,
            Margin = new Padding(22, 6, 0, 0),
        };
        taniDugmesi.Click += (_, _) => TaniGoster();
        panel.Controls.Add(taniDugmesi);

        // Secenek degisince dosya alanlari acilir/kapanir
        void Guncelle()
        {
            _dosyaYolu.Enabled = _dosyadan.Checked;
            _gozat.Enabled = _dosyadan.Checked;
        }

        _canli.CheckedChanged += (_, _) => Guncelle();
        _dosyadan.CheckedChanged += (_, _) => Guncelle();

        return panel;
    }

    private string ModelKunyesi()
    {
        string surum = "";
        double s = 0;
        try { _model.GetVersion(ref surum, ref s); } catch { }

        string dosya = ModelDosyasi();

        return $"ETABS {surum}\r\n" +
               (dosya.Length > 0 ? dosya : "(model henuz kaydedilmemis)");
    }

    private string ModelDosyasi()
    {
        try { return _model.GetModelFilename(true) ?? ""; }
        catch { return ""; }
    }

    private void Gozat()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "ETABS export dosyasini sec",
            Filter = "Excel (*.xlsx;*.xlsm)|*.xlsx;*.xlsm|Tum dosyalar (*.*)|*.*",
        };

        if (dlg.ShowDialog() == DialogResult.OK) _dosyaYolu.Text = dlg.FileName;
    }

    /// <summary>
    /// Ihtiyac duyulan tablolarin modeldeki GERCEK adlarini ve alan adlarini
    /// gosterir. Bir sutun eslesmediginde tek tek hata almak yerine hepsini
    /// bir kerede gormek icin - metni kopyalayip gonderebilirsin.
    /// </summary>
    private void TaniGoster()
    {
        string metin;

        try
        {
            using var kaynak = new CanliTabloKaynagi(_model);
            var satirlar = kaynak.Tani();

            var sb = new System.Text.StringBuilder();
            sb.AppendLine(ModelKunyesi().Replace("\r\n", " - "));
            sb.AppendLine();

            foreach (var s in satirlar)
            {
                sb.AppendLine($"### {s.Baslik}");

                if (s.Hata.Length > 0)
                {
                    sb.AppendLine($"    DURUM  : {s.Hata}");
                }
                else
                {
                    sb.AppendLine($"    anahtar: {s.Anahtar}");
                    sb.AppendLine($"    satir  : {s.Satir}");
                    sb.AppendLine($"    alanlar: {string.Join(", ", s.Alanlar)}");

                    if (s.EslesmeyenSutunlar.Length > 0)
                        sb.AppendLine($"    ESLESMEYEN: {string.Join(", ", s.EslesmeyenSutunlar)}");
                }

                sb.AppendLine();
            }

            metin = sb.ToString();
        }
        catch (Exception ex)
        {
            metin = "Tani alinamadi:\r\n\r\n" + ex;
        }

        using var pencere = new Form
        {
            Text = "Modeldeki tablolar",
            StartPosition = FormStartPosition.CenterParent,
            ClientSize = new Size(900, 600),
            Font = new Font("Segoe UI", 9F),
        };

        var kutu = new TextBox
        {
            Multiline = true, ReadOnly = true, Dock = DockStyle.Fill,
            ScrollBars = ScrollBars.Both, WordWrap = false,
            Font = new Font("Consolas", 9F), Text = metin,
        };

        var alt = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft,
        };

        var kopyala = new Button { Text = "Panoya kopyala", AutoSize = true };
        kopyala.Click += (_, _) =>
        {
            if (metin.Length > 0) Clipboard.SetText(metin);
        };
        alt.Controls.Add(kopyala);

        pencere.Controls.Add(kutu);
        pencere.Controls.Add(alt);
        pencere.ShowDialog();
    }

    public List<double> GenislikleriTara(Action<string> log)
    {
        if (_dosyadan.Checked)
        {
            string yol = _dosyaYolu.Text.Trim();
            if (yol.Length == 0) throw new GirdiYokException("ETABS export dosyasini secin.");
            if (!File.Exists(yol)) throw new GirdiYokException($"Dosya bulunamadi:\n{yol}");

            log("Kesit genislikleri okunuyor (yalniz kesit tablolari).");
            using var dosya = new XlsxTabloKaynagi(yol);
            return FlexLoader.GenislikleriTara(dosya);
        }

        log("Acik modelden kesit genislikleri okunuyor (yalniz kesit tablolari)...");

        using var kaynak = new CanliTabloKaynagi(_model);
        return FlexLoader.GenislikleriTara(kaynak);
    }

    public EtabsTables Yukle(Action<string> log)
    {
        if (_dosyadan.Checked)
        {
            string yol = _dosyaYolu.Text.Trim();
            if (yol.Length == 0) throw new GirdiYokException("ETABS export dosyasini secin.");
            if (!File.Exists(yol)) throw new GirdiYokException($"Dosya bulunamadi:\n{yol}");

            log($"ETABS export dosyasi okunuyor: {yol}");
            return FlexLoader.Load(yol);
        }

        log("Acik ETABS modelinden okunuyor (birimler kN-mm-C'ye kilitlendi)...");

        if (_kuvvetKombinasyonlari.Count > 0)
            log("Kuvvet tablosu yalniz su kombinasyonlarla okunuyor: " + string.Join(", ", _kuvvetKombinasyonlari));

        // using: cikista kullanicinin birim sistemi geri yuklenir.
        using var kaynak = new CanliTabloKaynagi(_model) { KuvvetKombinasyonlari = _kuvvetKombinasyonlari, Gunluk = log };
        var tablolar = FlexLoader.Load(kaynak);

        log($"Modelden okundu: {tablolar.Beams.Count} kiris, " +
            $"{tablolar.Points.Count} dugum, " +
            $"{(tablolar.Forces == null ? "kuvvet tablosu YOK" : tablolar.Forces.Count + " kuvvet satiri")}.");

        return tablolar;
    }

    public string? VarsayilanCiktiKlasoru()
    {
        if (_dosyadan.Checked)
        {
            string yol = _dosyaYolu.Text.Trim();
            if (yol.Length == 0) return null;
            string? k = Path.GetDirectoryName(yol);
            return k == null ? null : Path.Combine(k, "done-cikti");
        }

        string dosya = ModelDosyasi();
        if (dosya.Length == 0) return Path.Combine(Path.GetTempPath(), "done-cikti");

        string? klasor = Path.GetDirectoryName(dosya);
        return klasor == null ? null : Path.Combine(klasor, "done-cikti");
    }
}
