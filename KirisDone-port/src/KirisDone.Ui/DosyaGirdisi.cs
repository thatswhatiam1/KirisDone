using KirisDone.Core.Io;

namespace KirisDone.Ui;

/// <summary>
/// ".xlsx dosyasindan oku" girdisi - bagimsiz exe'nin varsayilani, plugin'de
/// de ikinci secenek olarak kullanilir (eski bir export'u yeniden kosturmak
/// icin ETABS'ta o modeli acmak gerekmesin diye).
/// </summary>
public sealed class DosyaGirdisi : IGirdiKaynagi
{
    private readonly TextBox _yol = new();

    public string Baslik =>
        "1) ETABS Export Dosyasi (tek .xlsx: Beam Flexure Envelope + " +
        "Section Properties + Beam/Point Connectivity + Element Forces)";

    /// <summary>Secili dosya yolu - plugin de bunu kullanabiliyor.</summary>
    public string Yol
    {
        get => _yol.Text.Trim();
        set => _yol.Text = value;
    }

    /// <summary>Dosya secildiginde tetiklenir (cikti klasorunu onermek icin).</summary>
    public event Action? Secildi;

    public Control PanelOlustur()
    {
        var panel = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, AutoSize = true,
            Padding = new Padding(4),
        };
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        panel.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));

        _yol.Dock = DockStyle.Fill;
        panel.Controls.Add(_yol);

        var gozat = new Button { Text = "Gozat...", AutoSize = true };
        gozat.Click += (_, _) => Gozat();
        panel.Controls.Add(gozat);

        return panel;
    }

    private void Gozat()
    {
        using var dlg = new OpenFileDialog
        {
            Title = "ETABS export dosyasini sec",
            Filter = "Excel (*.xlsx;*.xlsm)|*.xlsx;*.xlsm|Tum dosyalar (*.*)|*.*",
        };

        if (dlg.ShowDialog() != DialogResult.OK) return;

        _yol.Text = dlg.FileName;
        Secildi?.Invoke();
    }

    public EtabsTables Yukle(Action<string> log)
    {
        string yol = Yol;
        if (yol.Length == 0) throw new GirdiYokException("ETABS export dosyasini secin.");
        if (!File.Exists(yol)) throw new GirdiYokException($"Dosya bulunamadi:\n{yol}");

        log($"ETABS export dosyasi okunuyor: {yol}");
        return FlexLoader.Load(yol);
    }

    public List<double> GenislikleriTara(Action<string> log)
    {
        string yol = Yol;
        if (yol.Length == 0) throw new GirdiYokException("ETABS export dosyasini secin.");
        if (!File.Exists(yol)) throw new GirdiYokException($"Dosya bulunamadi:\n{yol}");

        log($"Kesit genislikleri okunuyor (yalniz kesit tablolari): {yol}");

        using var kaynak = new XlsxTabloKaynagi(yol);
        return FlexLoader.GenislikleriTara(kaynak);
    }

    public string? VarsayilanCiktiKlasoru()
    {
        string yol = Yol;
        if (yol.Length == 0) return null;

        string? klasor = Path.GetDirectoryName(yol);
        return klasor == null ? null : Path.Combine(klasor, "done-cikti");
    }
}
