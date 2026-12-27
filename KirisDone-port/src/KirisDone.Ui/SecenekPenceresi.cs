using System.Text;
using KirisDone.Core;
using KirisDone.Core.Design;
using KirisDone.Core.Model;

namespace KirisDone.Ui;

/// <summary>
/// "Doneler ile oyna" sonuc penceresi.
///
/// Secenekleri TOPLAM AGIRLIGA gore sirali gosterir. Yalnizca en hafifi
/// one cikarmaz: yanindaki sutunlar (uyarili kiris, kesme yetersiz, fazlalik,
/// cap cesidi) her kazancin BEDELINI de gosterir - karar muhendisin.
/// </summary>
internal static class SecenekPenceresi
{
    /// <summary>Doner: kullanicinin uygulamak istedigi params, yoksa null.</summary>
    public static DesignParams? Goster(IWin32Window sahip, List<Secenek> secenekler)
    {
        using var pencere = new Form
        {
            Text = "Doneler ile oyna - secenek karsilastirmasi",
            StartPosition = FormStartPosition.CenterParent,
            Font = new Font("Segoe UI", 9F),
        };
        EkranaSigdir.Uygula(pencere, new Size(1100, 600), new Size(640, 400));

        var liste = new ListView
        {
            Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true,
            GridLines = true, MultiSelect = false, Font = new Font("Consolas", 9F),
        };

        liste.Columns.Add("Secenek", 260);
        liste.Columns.Add("Celik (t)", 85, HorizontalAlignment.Right);
        liste.Columns.Add("Fire (t)", 80, HorizontalAlignment.Right);
        liste.Columns.Add("TOPLAM (t)", 95, HorizontalAlignment.Right);
        liste.Columns.Add("Fark (t)", 85, HorizontalAlignment.Right);
        liste.Columns.Add("Uyarili", 75, HorizontalAlignment.Right);
        liste.Columns.Add("Kesme yetersiz", 110, HorizontalAlignment.Right);
        liste.Columns.Add("Fazlalik", 80, HorizontalAlignment.Right);
        liste.Columns.Add("Cap/kat", 75, HorizontalAlignment.Right);

        foreach (var s in secenekler)
        {
            var oge = new ListViewItem(s.Ad);

            if (s.Hata.Length > 0)
            {
                oge.SubItems.Add("HATA: " + s.Hata);
                oge.ForeColor = Color.Firebrick;
            }
            else
            {
                oge.SubItems.Add(Py.F(s.CelikKg / 1000.0, 1));
                oge.SubItems.Add(Py.F(s.FireKg / 1000.0, 1));
                oge.SubItems.Add(Py.F(s.ToplamKg / 1000.0, 1));
                oge.SubItems.Add(s.FarkKg == 0 ? "—" : Py.F(s.FarkKg / 1000.0, 1));
                oge.SubItems.Add(s.UyariliKiris.ToString());
                oge.SubItems.Add(s.KesmeYetersiz.ToString());
                oge.SubItems.Add(Py.F(s.FazlalikOrt, 3));
                oge.SubItems.Add(Py.F(s.CapCesidiKatBasi, 1));

                if (s.Ad.StartsWith("TABAN", StringComparison.Ordinal))
                {
                    oge.BackColor = Color.FromArgb(0xEF, 0xEF, 0xF2);
                    oge.Font = new Font(liste.Font, FontStyle.Bold);
                }
                // Kazancli ama BEDELI olan secenekler isaretlenir: metraj
                // dusuyor ama uyari sayisi artiyorsa korü korune secilmesin.
                else if (s.FarkKg < 0 && s.UyariliKiris > secenekler[0].UyariliKiris)
                    oge.ForeColor = Color.DarkGoldenrod;
                else if (s.FarkKg < 0)
                    oge.ForeColor = Color.DarkGreen;
            }

            oge.Tag = s;
            liste.Items.Add(oge);
        }

        var alt = new FlowLayoutPanel
        {
            Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.RightToLeft,
            Padding = new Padding(6),
        };

        DesignParams? secilen = null;

        var uygula = new Button { Text = "Bu secenegi uygula", AutoSize = true };
        uygula.Click += (_, _) =>
        {
            if (liste.SelectedItems.Count == 0)
            {
                MessageBox.Show(pencere, "Once bir satir secin.", pencere.Text,
                    MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }

            secilen = ((Secenek)liste.SelectedItems[0].Tag!).Params;
            pencere.DialogResult = DialogResult.OK;
        };

        var kapat = new Button { Text = "Kapat", AutoSize = true };
        kapat.Click += (_, _) => pencere.DialogResult = DialogResult.Cancel;

        var kopyala = new Button { Text = "Panoya kopyala", AutoSize = true };
        kopyala.Click += (_, _) => Clipboard.SetText(Metin(secenekler));

        alt.Controls.Add(uygula);
        alt.Controls.Add(kapat);
        alt.Controls.Add(kopyala);

        var bilgi = new Label
        {
            Dock = DockStyle.Top, AutoSize = false, Height = 46,
            Padding = new Padding(6, 4, 6, 4),
            ForeColor = Color.FromArgb(0x44, 0x44, 0x44),
            Text = "Kurallar esnetilmedi: montaj/alt adet esitligi, adet tabani 4, " +
                   "ortak mesnet ilavesi ve sira sinirlari her secenekte aynen gecerli.\r\n" +
                   "Yesil = daha hafif.  Sari = daha hafif AMA uyarili kiris sayisi artiyor.",
        };

        pencere.Controls.Add(liste);
        pencere.Controls.Add(alt);
        pencere.Controls.Add(bilgi);

        return pencere.ShowDialog(sahip) == DialogResult.OK ? secilen : null;
    }

    private static string Metin(List<Secenek> secenekler)
    {
        var sb = new StringBuilder();
        sb.AppendLine("Secenek\tCelik(t)\tFire(t)\tToplam(t)\tFark(t)\tUyarili\tKesmeYetersiz\tFazlalik\tCap/kat");

        foreach (var s in secenekler)
        {
            if (s.Hata.Length > 0) { sb.AppendLine($"{s.Ad}\tHATA: {s.Hata}"); continue; }

            sb.AppendLine($"{s.Ad}\t{Py.F(s.CelikKg / 1000, 1)}\t{Py.F(s.FireKg / 1000, 1)}\t" +
                          $"{Py.F(s.ToplamKg / 1000, 1)}\t{Py.F(s.FarkKg / 1000, 1)}\t" +
                          $"{s.UyariliKiris}\t{s.KesmeYetersiz}\t{Py.F(s.FazlalikOrt, 3)}\t" +
                          $"{Py.F(s.CapCesidiKatBasi, 1)}");
        }

        return sb.ToString();
    }
}
