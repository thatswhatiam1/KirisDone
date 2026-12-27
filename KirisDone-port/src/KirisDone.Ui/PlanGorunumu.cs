using KirisDone.Core.Model;

namespace KirisDone.Ui;

/// <summary>
/// "Done duzenle" sekmesindeki KAT PLANI (2026-11-04).
///
/// Kirisler ETABS dugum koordinatlarindan cizgi olarak cizilir; renk kirisin
/// durumunu gosterir (temiz / sorunlu / elle / bekleyen / komsu etkisi).
///
///   sol tik            kirisi sec
///   Ctrl + sol tik     coklu secime ekle / cikar (kopyala-yapistir hedefleri)
///   tekerlek           imlecin oldugu yer etrafinda yakinlastir / uzaklastir
///   surukle            kaydir (sol tusla bos yerde, ya da sag / orta tusla her yerde)
///   bos yere cift tik  kati pencereye sigdir
/// </summary>
internal sealed class PlanGorunumu : Control
{
    public enum Durum { Temiz, Sorunlu, Etkilenen, Elle, Bekliyor }

    /// <summary>Etkin kiris ya da coklu secim degisti.</summary>
    public event EventHandler? SecimDegisti;

    /// <summary>Kirisin rengini belirleyen durum - sekme saglar.</summary>
    public Func<DoneRow, Durum> DurumBul { get; set; } = _ => Durum.Temiz;

    /// <summary>Son tiklanan kiris: kilifta ve matriste gosterilen.</summary>
    public DoneRow? Etkin { get; private set; }

    /// <summary>Coklu secim (etkin kiris dahil).</summary>
    public IReadOnlyCollection<DoneRow> Secililer => _secili;

    public string Kat { get; private set; } = "";

    private List<DoneRow> _kirisler = new();
    private readonly HashSet<DoneRow> _secili = new(ReferenceEqualityComparer.Instance);

    // ekran = (dunya - merkez) * olcek + pencere ortasi;  y ekseni ters
    private double _olcek = 1.0, _cx, _cy;
    private Point _basma;
    private bool _kaydiriyor;
    private bool _sigdi;   // kat ilk gosterildiginde pencereye sigdirildi mi
    private MouseButtons _tus;

    private static readonly Color Zemin = Color.White;
    private static readonly Color SeciliRenk = Color.FromArgb(0x18, 0x5F, 0xA5);

    private static readonly (Durum D, Color Renk, string Ad)[] Lejant =
    {
        (Durum.Temiz, Color.FromArgb(0x88, 0x87, 0x80), "temiz"),
        (Durum.Sorunlu, Color.FromArgb(0xC0, 0x39, 0x2B), "sorunlu"),
        (Durum.Etkilenen, Color.FromArgb(0x7F, 0x77, 0xDD), "elle seçim etkisi"),
        (Durum.Elle, Color.FromArgb(0xBA, 0x75, 0x17), "elle seçilmiş"),
        (Durum.Bekliyor, Color.FromArgb(0xD4, 0x53, 0x7E), "uygulanmadı"),
    };

    public PlanGorunumu()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
        BackColor = Zemin;
        Font = new Font("Segoe UI", 8F);
    }

    // ==================================================================

    /// <summary>Bir katin kirislerini yukler ve pencereye sigdirir.</summary>
    public void Yukle(string kat, List<DoneRow> kirisler)
    {
        bool yeniKat = kat != Kat;
        Kat = kat;
        _kirisler = kirisler.Where(Cizilebilir).ToList();

        // Secim yeni listede yoksa birakilir (yeni kosumda nesneler degisir).
        var anahtar = _kirisler.GroupBy(r => (r.Story, r.Beam)).ToDictionary(g => g.Key, g => g.First());
        var eski = _secili.ToList();
        _secili.Clear();
        foreach (var r in eski)
            if (anahtar.TryGetValue((r.Story, r.Beam), out var y)) _secili.Add(y);
        Etkin = Etkin is { } e && anahtar.TryGetValue((e.Story, e.Beam), out var ye) ? ye : null;

        if (yeniKat) { _sigdi = false; Sigdir(); }
        Invalidate();
    }

    /// <summary>Disaridan (listeden) secim: coklu secimi bu kirisle degistirir.</summary>
    public void Sec(DoneRow? r)
    {
        var bul = r == null ? null : _kirisler.FirstOrDefault(k => k.Story == r.Story && k.Beam == r.Beam);
        if (ReferenceEquals(bul, Etkin) && _secili.Count <= 1) return;
        _secili.Clear();
        Etkin = bul;
        if (bul != null) _secili.Add(bul);
        Invalidate();
    }

    public void Sigdir()
    {
        if (_kirisler.Count == 0 || Width < 20 || Height < 20) { Invalidate(); return; }

        double x0 = _kirisler.Min(r => Math.Min(r.Xi, r.Xj)), x1 = _kirisler.Max(r => Math.Max(r.Xi, r.Xj));
        double y0 = _kirisler.Min(r => Math.Min(r.Yi, r.Yj)), y1 = _kirisler.Max(r => Math.Max(r.Yi, r.Yj));
        double bx = Math.Max(x1 - x0, 1e-6), by = Math.Max(y1 - y0, 1e-6);
        const int kenar = 30;

        _olcek = Math.Min((Width - 2 * kenar) / bx, (Height - 2 * kenar - 20) / by);
        if (_olcek <= 0 || double.IsInfinity(_olcek)) _olcek = 1.0;
        _cx = (x0 + x1) / 2;
        _cy = (y0 + y1) / 2;
        _sigdi = true;
        Invalidate();
    }

    // ==================================================================
    //  cizim
    // ==================================================================

    private static bool Cizilebilir(DoneRow r)
        => !double.IsNaN(r.Xi) && !double.IsNaN(r.Yi) && !double.IsNaN(r.Xj) && !double.IsNaN(r.Yj);

    private PointF Ekran(double x, double y)
        => new((float)((x - _cx) * _olcek + Width / 2.0), (float)(Height / 2.0 - (y - _cy) * _olcek));

    private (double X, double Y) Dunya(Point p)
        => ((p.X - Width / 2.0) / _olcek + _cx, (Height / 2.0 - p.Y) / _olcek + _cy);

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(Zemin);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;

        if (_kirisler.Count == 0)
        {
            TextRenderer.DrawText(g, "Kat planı için önce done üretin (koordinatı olmayan kirişler çizilmez).",
                Font, new Point(10, 10), Color.Gray);
            return;
        }

        var renk = Lejant.ToDictionary(l => l.D, l => l.Renk);

        // Once secili olmayanlar, sonra secililer (ustte kalsin).
        foreach (bool ustte in new[] { false, true })
            foreach (var r in _kirisler)
            {
                bool secili = _secili.Contains(r);
                if (secili != ustte) continue;

                var a = Ekran(r.Xi, r.Yi);
                var b = Ekran(r.Xj, r.Yj);
                var d = DurumBul(r);

                using var kalem = new Pen(secili ? SeciliRenk : renk[d],
                    ReferenceEquals(r, Etkin) ? 6f : secili ? 5f : d == Durum.Temiz ? 2.5f : 3.5f)
                {
                    StartCap = System.Drawing.Drawing2D.LineCap.Round,
                    EndCap = System.Drawing.Drawing2D.LineCap.Round,
                };
                g.DrawLine(kalem, a, b);
            }

        // Dugumler
        using (var f = new SolidBrush(Color.FromArgb(0x44, 0x44, 0x41)))
            foreach (var r in _kirisler)
                foreach (var p in new[] { Ekran(r.Xi, r.Yi), Ekran(r.Xj, r.Yj) })
                    g.FillRectangle(f, p.X - 2.5f, p.Y - 2.5f, 5f, 5f);

        // Kiris adlari: yalniz yeterince buyuk cizildiyse (kalabalik olmasin)
        foreach (var r in _kirisler)
        {
            var a = Ekran(r.Xi, r.Yi);
            var b = Ekran(r.Xj, r.Yj);
            double boy = Math.Sqrt((a.X - b.X) * (a.X - b.X) + (a.Y - b.Y) * (a.Y - b.Y));
            if (boy < 70 && !ReferenceEquals(r, Etkin)) continue;

            var orta = new Point((int)((a.X + b.X) / 2) + 3, (int)((a.Y + b.Y) / 2) + 2);
            TextRenderer.DrawText(g, r.Beam, Font, orta,
                ReferenceEquals(r, Etkin) ? SeciliRenk : Color.FromArgb(0x5F, 0x5E, 0x5A));
        }

        // Lejant ve ipucu - yakinlastirinca kirislerin ustune binmesin diye beyaz serit uzerinde
        using (var serit = new SolidBrush(Color.FromArgb(235, Zemin)))
        {
            g.FillRectangle(serit, 0, 0, Width, 20);
            g.FillRectangle(serit, 0, Height - 24, Width, 24);
        }
        int x = 6;
        foreach (var (_, c, ad) in Lejant)
        {
            using var k = new Pen(c, 3f);
            g.DrawLine(k, x, Height - 12, x + 16, Height - 12);
            var olcu = TextRenderer.MeasureText(ad, Font);
            TextRenderer.DrawText(g, ad, Font, new Point(x + 19, Height - 19), Color.FromArgb(0x44, 0x44, 0x41));
            x += 26 + olcu.Width;
        }
        TextRenderer.DrawText(g, $"{Kat}   ·   Ctrl+tık: çoklu seçim   ·   tekerlek: yakınlaştır   ·   çift tık: sığdır",
            Font, new Point(6, 4), Color.FromArgb(0x88, 0x87, 0x80));
    }

    // ==================================================================
    //  fare
    // ==================================================================

    private DoneRow? Bul(Point p, float tolerans = 7f)
    {
        DoneRow? enYakin = null;
        double enAz = tolerans;

        foreach (var r in _kirisler)
        {
            var a = Ekran(r.Xi, r.Yi);
            var b = Ekran(r.Xj, r.Yj);
            double d = NoktaDogru(p.X, p.Y, a.X, a.Y, b.X, b.Y);
            if (d < enAz) { enAz = d; enYakin = r; }
        }
        return enYakin;
    }

    /// <summary>Noktanin dogru PARCASINA uzakligi (piksel).</summary>
    private static double NoktaDogru(double px, double py, double ax, double ay, double bx, double by)
    {
        double dx = bx - ax, dy = by - ay;
        double L2 = dx * dx + dy * dy;
        double t = L2 < 1e-9 ? 0 : Math.Clamp(((px - ax) * dx + (py - ay) * dy) / L2, 0, 1);
        double qx = ax + t * dx - px, qy = ay + t * dy - py;
        return Math.Sqrt(qx * qx + qy * qy);
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        Focus();
        _basma = e.Location;
        _tus = e.Button;
        _kaydiriyor = false;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (e.Button == MouseButtons.None) return;

        int dx = e.X - _basma.X, dy = e.Y - _basma.Y;
        if (!_kaydiriyor && Math.Abs(dx) + Math.Abs(dy) < 5) return;

        // Sol tusla kiris ustunde baslayan hareket kaydirma sayilmaz (yanlislikla).
        if (!_kaydiriyor && _tus == MouseButtons.Left && Bul(_basma) != null) return;

        _kaydiriyor = true;
        _cx -= dx / _olcek;
        _cy += dy / _olcek;
        _basma = e.Location;
        Cursor = Cursors.SizeAll;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        Cursor = Cursors.Default;
        if (_kaydiriyor || e.Button != MouseButtons.Left) { _kaydiriyor = false; return; }

        var r = Bul(e.Location);
        bool ctrl = (ModifierKeys & Keys.Control) != 0;

        if (r == null)
        {
            if (ctrl) return;
            _secili.Clear();
            Etkin = null;
        }
        else if (ctrl)
        {
            if (!_secili.Add(r)) _secili.Remove(r);
            Etkin = _secili.Contains(r) ? r : _secili.FirstOrDefault();
        }
        else
        {
            _secili.Clear();
            _secili.Add(r);
            Etkin = r;
        }

        Invalidate();
        SecimDegisti?.Invoke(this, EventArgs.Empty);
    }

    protected override void OnMouseDoubleClick(MouseEventArgs e)
    {
        base.OnMouseDoubleClick(e);
        if (e.Button == MouseButtons.Left && Bul(e.Location) == null) Sigdir();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        var (wx, wy) = Dunya(e.Location);              // imlecin altindaki nokta yerinde kalsin
        double k = e.Delta > 0 ? 1.2 : 1 / 1.2;
        _olcek = Math.Clamp(_olcek * k, 1e-3, 1e5);
        _cx = wx - (e.X - Width / 2.0) / _olcek;
        _cy = wy - (Height / 2.0 - e.Y) / _olcek;
        Invalidate();
    }

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (!_sigdi) Sigdir();   // ilk gosterimde denetimin eni henuz yoktu
    }
}
