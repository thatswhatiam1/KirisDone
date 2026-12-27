namespace KirisDone.Ui;

/// <summary>
/// Pencereyi acildigi ekranin KULLANILABILIR alanina sigdirir (kullanici, 2026-10-13: "acilan pencereye
/// tumu sigmiyor"). Eskiden ana pencere sabit 1360x900 aciliyor ve EN AZ 1000x760'a kilitliydi: dizustu /
/// %125-150 olcekli ekranda pencere ekrandan buyuk kaliyor, kucultulemiyor, alt kisim gorunmuyordu.
///
/// Kural: istenen boyut ekrana sigiyorsa aynen; sigmiyorsa pencere ekrani doldurur (tam ekran). En kucuk
/// boyut hicbir zaman ekrandan buyuk olamaz. Icerik pencereden buyukse sayfalar KAYDIRILIR (AutoScroll).
/// </summary>
internal static class EkranaSigdir
{
    public static void Uygula(Form f, Size istenen, Size enAz)
    {
        void Sigdir()
        {
            var wa = Screen.FromPoint(Cursor.Position).WorkingArea;
            f.MinimumSize = new Size(Math.Min(enAz.Width, wa.Width), Math.Min(enAz.Height, wa.Height));
            var boyut = new Size(Math.Min(istenen.Width, wa.Width), Math.Min(istenen.Height, wa.Height));
            f.Size = boyut;
            bool tasiyor = istenen.Width > wa.Width || istenen.Height > wa.Height;
            if (tasiyor && f.FormBorderStyle == FormBorderStyle.Sizable) f.WindowState = FormWindowState.Maximized;
            else f.StartPosition = FormStartPosition.CenterScreen;
        }

        Sigdir();
        // DPI olceklemesi Load'da netlesir; o an bir kez daha bak.
        f.Load += (_, _) =>
        {
            var wa = Screen.FromControl(f).WorkingArea;
            if (f.WindowState == FormWindowState.Normal && (f.Width > wa.Width || f.Height > wa.Height))
            {
                f.MinimumSize = new Size(Math.Min(f.MinimumSize.Width, wa.Width), Math.Min(f.MinimumSize.Height, wa.Height));
                if (f.FormBorderStyle == FormBorderStyle.Sizable) f.WindowState = FormWindowState.Maximized;
                else f.Size = new Size(Math.Min(f.Width, wa.Width), Math.Min(f.Height, wa.Height));
            }
        };
    }
}
