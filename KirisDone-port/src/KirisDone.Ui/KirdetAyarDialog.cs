using KirisDone.Core.Excel;

namespace KirisDone.Ui;

/// <summary>
/// kirdet CSV ciktisinin ayarlari.
///
/// Kiris adi &lt;onek&gt;.&lt;kat kodu&gt;&lt;3 haneli sira&gt; olarak kuruluyor
/// (T.B24001) ve dosya adi &lt;onek&gt;_&lt;kat kodu&gt;.csv oluyor. ETABS kat
/// adlari ("1st", "R 4th") kirdet'in kat kodlarina burada cevriliyor.
///
/// Ust kot modelden (Point Object Connectivity 'Z') okunur; yanlissa
/// buradan duzeltilebilir.
/// </summary>
public sealed class KirdetAyarDialog : Form
{
    private readonly KirdetAyarlari _ayar;
    private readonly TextBox _onek = new() { Width = 60 };
    private readonly DataGridView _izgara = new();
    private readonly Label _ornek = new();

    public KirdetAyarDialog(KirdetAyarlari ayar)
    {
        _ayar = ayar;

        Text = "Kirdet Ayarlari";
        StartPosition = FormStartPosition.CenterParent;
        EkranaSigdir.Uygula(this, new Size(680, 520), new Size(620, 460));
        AutoScroll = true;
        Font = new Font("Segoe UI", 9F);
        MinimizeBox = false;
        MaximizeBox = false;

        Kur();
        Doldur();
    }

    private void Kur()
    {
        var kok = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 4, Padding = new Padding(10),
        };
        kok.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        kok.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        kok.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        kok.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        kok.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        // --- onek ---
        var ust = new FlowLayoutPanel { AutoSize = true, WrapContents = false, Dock = DockStyle.Fill };
        ust.Controls.Add(new Label
        {
            Text = "Kiris adinin basina gelen harf:", AutoSize = true,
            Margin = new Padding(0, 6, 4, 0),
        });
        _onek.Text = _ayar.Onek;
        _onek.Margin = new Padding(0, 3, 12, 3);
        _onek.TextChanged += (_, _) => OrnekGoster();
        ust.Controls.Add(_onek);

        _ornek.AutoSize = true;
        _ornek.Margin = new Padding(0, 6, 0, 0);
        _ornek.ForeColor = Color.FromArgb(0x33, 0x33, 0x33);
        ust.Controls.Add(_ornek);
        kok.Controls.Add(ust);

        kok.Controls.Add(new Label
        {
            Text = "Her kat icin kirdet kat kodunu girin. Kat kodu hem kiris adina " +
                   "hem dosya adina girer.\r\n" +
                   "Ust kot modelden okundu; yanlissa duzeltin. Isaretsiz katlar " +
                   "kirdet klasorune yazilmaz.",
            ForeColor = Color.FromArgb(0x55, 0x55, 0x55),
            AutoSize = true, MaximumSize = new Size(620, 0), Margin = new Padding(0, 8, 0, 6),
        });

        // --- kat tablosu ---
        _izgara.Dock = DockStyle.Fill;
        _izgara.AllowUserToAddRows = false;
        _izgara.AllowUserToDeleteRows = false;
        _izgara.RowHeadersVisible = false;
        _izgara.SelectionMode = DataGridViewSelectionMode.CellSelect;
        _izgara.AutoSizeColumnsMode = DataGridViewAutoSizeColumnsMode.Fill;
        _izgara.EditMode = DataGridViewEditMode.EditOnEnter;

        _izgara.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "etabs", HeaderText = "ETABS kati", ReadOnly = true, FillWeight = 34,
        });
        _izgara.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "kod", HeaderText = "kirdet kat kodu", FillWeight = 28,
        });
        _izgara.Columns.Add(new DataGridViewTextBoxColumn
        {
            Name = "kot", HeaderText = "Ust kot (m)", FillWeight = 22,
        });
        _izgara.Columns.Add(new DataGridViewCheckBoxColumn
        {
            Name = "yaz", HeaderText = "Yaz", FillWeight = 16,
        });

        _izgara.CellValueChanged += (_, e) => { if (e.RowIndex >= 0) OrnekGoster(); };
        kok.Controls.Add(_izgara);

        // --- dugmeler ---
        var alt = new FlowLayoutPanel
        {
            FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, AutoSize = true,
        };
        var iptal = new Button { Text = "Iptal", DialogResult = DialogResult.Cancel, AutoSize = true };
        var tamam = new Button { Text = "Tamam", DialogResult = DialogResult.OK, AutoSize = true };
        tamam.Click += (_, _) => Uygula();
        alt.Controls.Add(iptal);
        alt.Controls.Add(tamam);
        kok.Controls.Add(alt);

        AcceptButton = tamam;
        CancelButton = iptal;
        Controls.Add(kok);
    }

    private void Doldur()
    {
        _izgara.Rows.Clear();

        foreach (var k in _ayar.Katlar)
            _izgara.Rows.Add(
                k.EtabsKat,
                k.Kod,
                double.IsNaN(k.UstKotM) ? "" : k.UstKotM.ToString("0.###",
                    System.Globalization.CultureInfo.InvariantCulture),
                k.Yaz);

        OrnekGoster();
    }

    private void OrnekGoster()
    {
        string onek = _onek.Text.Trim();
        string kod = _izgara.Rows.Count > 0
            ? (_izgara.Rows[0].Cells["kod"].Value?.ToString() ?? "").Trim()
            : "";

        _ornek.Text = onek.Length > 0 && kod.Length > 0
            ? $"ornek:  {onek}.{kod}001     dosya:  {onek}_{kod}.csv"
            : "ornek:  (onek ve kat kodu girin)";
    }

    /// <summary>Izgaradaki degerleri ayara yazar.</summary>
    private void Uygula()
    {
        _ayar.Onek = _onek.Text.Trim() is { Length: > 0 } o ? o : "T";

        for (int i = 0; i < _izgara.Rows.Count && i < _ayar.Katlar.Count; i++)
        {
            var satir = _izgara.Rows[i];
            var kat = _ayar.Katlar[i];

            string kod = (satir.Cells["kod"].Value?.ToString() ?? "").Trim();
            // Bos birakilirsa ETABS kat adi kullanilir - dosya adsiz kalmasin.
            kat.Kod = kod.Length > 0 ? kod : kat.EtabsKat.Replace(" ", "");

            string kot = (satir.Cells["kot"].Value?.ToString() ?? "").Trim().Replace(',', '.');
            kat.UstKotM = double.TryParse(kot, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double z)
                ? z
                : double.NaN;

            kat.Yaz = satir.Cells["yaz"].Value is bool b && b;
        }
    }
}
