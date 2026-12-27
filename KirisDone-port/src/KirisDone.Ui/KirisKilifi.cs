using KirisDone.Core.Model;

namespace KirisDone.Ui;

/// <summary>
/// Secili kirisin TEMSILI KILIFI (2026-11-04): iki mesnet arasinda kiris, ustte
/// sol ilave - montaj - sag ilave, ortada govde, altta alt donati. Her bolge
/// tiklanabilir; tiklanan bolgenin adet x cap matrisi sekmede acilir.
///
/// Gosterilen deger ETKIN degerdir: elle secim varsa o (uygulanmamis olsa bile),
/// yoksa programin secimi. Renk: elle = sari, uygulanmadi = turuncu.
/// </summary>
internal sealed class KirisKilifi : Control
{
    /// <summary>Tiklanan bolgenin rolu: montaj | alt | ilaveI | ilaveJ | govde.</summary>
    public event EventHandler<string>? BolgeSecildi;

    public string SeciliRol { get; private set; } = "montaj";

    /// <summary>Bir rolun gosterilecek hali.</summary>
    public readonly record struct Bolge(string Yazi, bool Elle, bool Bekliyor);

    private DoneRow? _r;
    private Func<string, Bolge>? _bolge;
    private readonly Dictionary<string, Rectangle> _kutular = new();

    private static readonly Color Cizgi = Color.FromArgb(0x5F, 0x5E, 0x5A);
    private static readonly Color Beton = Color.FromArgb(0xF1, 0xEF, 0xE8);
    private static readonly Color UstRenk = Color.FromArgb(0x0F, 0x6E, 0x56);
    private static readonly Color IlaveRenk = Color.FromArgb(0xD8, 0x5A, 0x30);
    private static readonly Color SeciliRenk = Color.FromArgb(0x18, 0x5F, 0xA5);
    private static readonly Color ElleZemin = Color.FromArgb(0xFF, 0xF3, 0xCD);
    private static readonly Color BekleyenZemin = Color.FromArgb(0xFF, 0xD9, 0x8A);

    public KirisKilifi()
    {
        SetStyle(ControlStyles.AllPaintingInWmPaint | ControlStyles.OptimizedDoubleBuffer |
                 ControlStyles.UserPaint | ControlStyles.ResizeRedraw, true);
        BackColor = Color.White;
        Font = new Font("Segoe UI", 9F);
        Height = 190;
        Cursor = Cursors.Hand;
    }

    /// <param name="bolge">rol -> gosterilecek yazi ve durum (sekme saglar)</param>
    public void Goster(DoneRow? r, Func<string, Bolge>? bolge)
    {
        _r = r;
        _bolge = bolge;
        Invalidate();
    }

    public void RolSec(string rol)
    {
        if (SeciliRol == rol) return;
        SeciliRol = rol;
        Invalidate();
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        var g = e.Graphics;
        g.Clear(BackColor);
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        _kutular.Clear();

        if (_r == null || _bolge == null)
        {
            TextRenderer.DrawText(g, "Plandan ya da listeden bir kiriş seçin.", Font, new Point(10, 10), Color.Gray);
            return;
        }

        // --- geometri ---
        int kolon = 22, kenar = 10;
        int x0 = kenar + kolon, x1 = Width - kenar - kolon;
        int ustKutu = 26, altKutu = 26;
        int yUst = 12 + ustKutu + 10;                  // kiris ust yuzu
        int yAlt = Height - 12 - altKutu - 10;         // kiris alt yuzu
        if (x1 - x0 < 120 || yAlt - yUst < 40) return;

        int L = x1 - x0;
        int ceyrek = (int)(L * 0.25);

        // mesnetler (kolon / perde temsili)
        using (var f = new SolidBrush(Color.FromArgb(0xD3, 0xD1, 0xC7)))
        using (var k = new Pen(Cizgi))
        {
            foreach (int x in new[] { kenar, x1 })
            {
                var m = new Rectangle(x, yUst - 14, kolon, yAlt - yUst + 28);
                g.FillRectangle(f, m);
                g.DrawRectangle(k, m);
            }
        }

        // kiris govdesi
        using (var f = new SolidBrush(Beton)) g.FillRectangle(f, x0, yUst, L, yAlt - yUst);
        using (var k = new Pen(Cizgi)) g.DrawRectangle(k, x0, yUst, L, yAlt - yUst);

        // --- donati cizgileri ---
        int pay = 7;
        using (var montaj = new Pen(UstRenk, 2.5f))
        {
            g.DrawLine(montaj, x0 - kolon + 4, yUst + pay, x1 + kolon - 4, yUst + pay);   // montaj (kenetlenme dahil)
            g.DrawLine(montaj, x0 - kolon + 4, yAlt - pay, x1 + kolon - 4, yAlt - pay);   // alt
        }
        using (var ilave = new Pen(IlaveRenk, 2.5f))
        {
            if (Var("ilaveI")) g.DrawLine(ilave, x0 - kolon / 2, yUst + pay + 5, x0 + ceyrek, yUst + pay + 5);
            if (Var("ilaveJ")) g.DrawLine(ilave, x1 - ceyrek, yUst + pay + 5, x1 + kolon / 2, yUst + pay + 5);
        }
        if (Var("govde"))
            using (var gv = new Pen(Color.FromArgb(0x88, 0x87, 0x80), 1.5f) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash })
            {
                int ym = (yUst + yAlt) / 2;
                g.DrawLine(gv, x0 + 4, ym - 6, x1 - 4, ym - 6);
                g.DrawLine(gv, x0 + 4, ym + 6, x1 - 4, ym + 6);
            }

        // --- tiklanabilir kutular ---
        int kw = Math.Min(150, (L - 24) / 3);
        Kutu(g, "ilaveI", new Rectangle(x0 + 2, 12, kw, ustKutu), "Sol ilave");
        Kutu(g, "montaj", new Rectangle(x0 + L / 2 - kw / 2, 12, kw, ustKutu), "Montaj");
        Kutu(g, "ilaveJ", new Rectangle(x1 - 2 - kw, 12, kw, ustKutu), "Sağ ilave");
        Kutu(g, "govde", new Rectangle(x0 + L / 2 - kw / 2, (yUst + yAlt) / 2 - 12, kw, 24), "Gövde");
        Kutu(g, "alt", new Rectangle(x0 + L / 2 - kw / 2, Height - 12 - altKutu, kw, altKutu), "Alt");

        // ln olcusu
        string ln = double.IsNaN(_r.LnM) ? "" : $"ln = {_r.LnM:0.00} m";
        TextRenderer.DrawText(g, ln, Font, new Point(x0 + 4, yAlt + 12), Color.FromArgb(0x88, 0x87, 0x80));
    }

    private bool Var(string rol) => _bolge is { } b && b(rol).Yazi is { Length: > 0 } y && y != "-";

    private void Kutu(Graphics g, string rol, Rectangle k, string baslik)
    {
        _kutular[rol] = k;
        var b = _bolge!(rol);
        bool secili = rol == SeciliRol;

        Color zemin = b.Bekliyor ? BekleyenZemin : b.Elle ? ElleZemin : Color.White;
        using (var f = new SolidBrush(zemin)) g.FillRectangle(f, k);
        using (var p = new Pen(secili ? SeciliRenk : Color.FromArgb(0xB4, 0xB2, 0xA9), secili ? 2.5f : 1f))
            g.DrawRectangle(p, k);

        TextRenderer.DrawText(g, $"{baslik}: {b.Yazi}", Font, k,
            secili ? SeciliRenk : Color.FromArgb(0x2C, 0x2C, 0x2A),
            TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.EndEllipsis);
    }

    protected override void OnMouseClick(MouseEventArgs e)
    {
        base.OnMouseClick(e);
        if (e.Button != MouseButtons.Left) return;

        foreach (var (rol, k) in _kutular)
        {
            var genis = Rectangle.Inflate(k, 4, 4);
            if (!genis.Contains(e.Location)) continue;
            SeciliRol = rol;
            Invalidate();
            BolgeSecildi?.Invoke(this, rol);
            return;
        }
    }
}
