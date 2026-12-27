namespace KirisDone.Ui;

/// <summary>
/// Dusey yuk kombinasyonu secme penceresi (gui_done._sec_kombinasyon portu).
///
/// Ve = Vdy + (Mpi+Mpj)/ln formulundeki Vdy, kirise DUSEY yuklerden gelen
/// kesme kuvvetidir. Secilmezse Vdy = 0 alinir; Ve olmasi gerekenden KUCUK
/// cikar ve kapasite kontrolu oldugundan iyimser olur - bu yuzden sessizce
/// gecilmez, acikca sorulur.
/// </summary>
internal static class KombinasyonPenceresi
{
    /// <summary>Doner: secilen ad veya null (Vdy=0).</summary>
    public static string? Sec(IWin32Window sahip, IReadOnlyList<string> adaylar,
                              string girilen, string amac)
    {
        using var pencere = new Form
        {
            Text = $"Kombinasyon secimi - {amac}",
            StartPosition = FormStartPosition.CenterParent,
            // 2026-10-13: sabit boyutlu diyalog kucuk ekranda tasiyordu - boyutlanabilir ve ekrana sigar.
            FormBorderStyle = FormBorderStyle.Sizable,
            MinimizeBox = false,
            MaximizeBox = false,
            AutoScroll = true,
            Font = new Font("Segoe UI", 9F),
        };
        EkranaSigdir.Uygula(pencere, new Size(580, 460), new Size(420, 300));

        var kok = new TableLayoutPanel
        {
            Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12),
        };
        kok.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        kok.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        kok.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        kok.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        bool dKombinasyonu = amac.Contains("D ile", StringComparison.OrdinalIgnoreCase);

        string aciklama =
            (girilen.Length > 0
                ? $"Girdiginiz '{girilen}' kombinasyonu dosyada bulunamadi.\r\n\r\n"
                : "")
            + (dKombinasyonu
                ? "TASARIM KESMESI bu kombinasyondan alinacak.\r\n\r\n" +
                  "Deprem etkisinin D (dayanim fazlaligi katsayisi) ile buyutuldugu " +
                  "birlesimi secin. TBDY 7.4.5'e gore kapasite kesmesinin bu degerden " +
                  "buyuk alinmasi gerekmez.\r\n\r\n" +
                  "Secmezseniz tasarim, plastik momentlerden hesaplanan " +
                  "Ve = Vdy + (Mpi+Mpj)/ln degerine gore yapilir - o da genellikle " +
                  "cok daha BUYUK cikar."
                : "Ve = Vdy + (Mpi+Mpj)/ln formulundeki Vdy, kirise DUSEY yuklerden " +
                  "gelen kesme kuvvetidir. Asagidan G+Q (zati + hareketli) " +
                  "niteligindeki kombinasyonu secin.\r\n\r\n" +
                  "Secmezseniz Vdy = 0 alinir; Mp'den hesaplanan Ve oldugundan " +
                  "KUCUK cikar.");

        kok.Controls.Add(new Label
        {
            Text = aciklama, AutoSize = true, MaximumSize = new Size(520, 0),
            Margin = new Padding(0, 0, 0, 8),
        });

        var liste = new ListBox { Dock = DockStyle.Fill, IntegralHeight = false };
        liste.Items.AddRange(adaylar.Cast<object>().ToArray());
        if (liste.Items.Count > 0) liste.SelectedIndex = 0;
        kok.Controls.Add(liste);

        var dugmeler = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft,
        };

        string? sonuc = null;

        var atla = new Button { Text = "Secmeden devam (Vdy = 0)", AutoSize = true };
        atla.Click += (_, _) => { sonuc = null; pencere.DialogResult = DialogResult.OK; };

        var sec = new Button { Text = "Sec", AutoSize = true };
        sec.Click += (_, _) =>
        {
            sonuc = liste.SelectedItem as string;
            pencere.DialogResult = DialogResult.OK;
        };

        dugmeler.Controls.Add(sec);
        dugmeler.Controls.Add(atla);
        kok.Controls.Add(dugmeler);

        pencere.Controls.Add(kok);
        pencere.AcceptButton = sec;

        pencere.ShowDialog(sahip);
        return sonuc;
    }

    /// <summary>
    /// BIRDEN COK kombinasyon secimi (2026-11-04). Kuvvet tablosu yalniz secilenlerle okunur,
    /// tasarim kesmesi secilenlerin EN BUYUGUNDEN alinir. Doner: '; ' ile birlesmis adlar,
    /// vazgecilirse null.
    /// </summary>
    public static string? CokluSec(IWin32Window sahip, IReadOnlyList<string> adaylar,
                                   string secili, string amac)
    {
        using var pencere = new Form
        {
            Text = $"Kombinasyon secimi - {amac}",
            StartPosition = FormStartPosition.CenterParent,
            FormBorderStyle = FormBorderStyle.Sizable,
            MinimizeBox = false, MaximizeBox = false,
            Font = new Font("Segoe UI", 9F),
        };
        EkranaSigdir.Uygula(pencere, new Size(560, 520), new Size(420, 320));

        var kok = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 1, RowCount = 3, Padding = new Padding(12) };
        kok.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        kok.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        kok.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        kok.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));

        kok.Controls.Add(new Label
        {
            Text = "Kuvvet tablosu (Element Forces) YALNIZ işaretlediğiniz kombinasyonlarla okunur; " +
                   "tasarım kesmesi bunların EN BÜYÜĞÜNDEN alınır." + Environment.NewLine + Environment.NewLine +
                   "D ile artırılmış deprem kombinasyonlarını ve 1.4G+1.6Q'yu işaretleyin (ya da hepsini " +
                   "içeren tek bir zarf kombinasyonunu). Az kombinasyon = hızlı okuma.",
            AutoSize = true, MaximumSize = new Size(500, 0), Margin = new Padding(0, 0, 0, 8),
        });

        var onceki = Core.Shear.Capacity.KombinasyonKumesi(secili);
        var liste = new CheckedListBox { Dock = DockStyle.Fill, CheckOnClick = true, IntegralHeight = false };
        foreach (var a in adaylar) liste.Items.Add(a, onceki.Contains(a));
        kok.Controls.Add(liste);

        var dugmeler = new FlowLayoutPanel { Dock = DockStyle.Fill, AutoSize = true, FlowDirection = FlowDirection.RightToLeft };
        string? sonuc = null;

        var tamam = new Button { Text = "Tamam", AutoSize = true };
        tamam.Click += (_, _) =>
        {
            sonuc = string.Join("; ", liste.CheckedItems.Cast<string>());
            pencere.DialogResult = DialogResult.OK;
        };
        var vazgec = new Button { Text = "Vazgeç", AutoSize = true };
        vazgec.Click += (_, _) => { sonuc = null; pencere.DialogResult = DialogResult.Cancel; };
        var temizle = new Button { Text = "Hiçbiri", AutoSize = true };
        temizle.Click += (_, _) => { for (int i = 0; i < liste.Items.Count; i++) liste.SetItemChecked(i, false); };

        dugmeler.Controls.Add(tamam);
        dugmeler.Controls.Add(vazgec);
        dugmeler.Controls.Add(temizle);
        kok.Controls.Add(dugmeler);

        pencere.Controls.Add(kok);
        pencere.AcceptButton = tamam;
        pencere.CancelButton = vazgec;
        pencere.ShowDialog(sahip);
        return sonuc;
    }
}
