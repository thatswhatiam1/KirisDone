using System.Text.RegularExpressions;
using KirisDone.Core.Design;

namespace KirisDone.Core.Kalip;

/// <summary>Kalip planindaki bir kolon: merkez, plan olculeri, adi.</summary>
public sealed class PlanKolon
{
    public double X, Y;                 // cizim birimi
    public double B1, B2;               // dis hattan olculen plan boyutlari
    public string Ad = "";              // planda yaziliysa - cogu planda YARIM
    public string Katman = "";
    public bool Duz;                    // duz cizgi mi, kesik mi

    /// <summary>Etiket yazisindan okunan boyut - cizimden bagimsiz TANIK.</summary>
    public double YaziB1 = double.NaN, YaziB2 = double.NaN;

    public override string ToString()
        => $"{(Ad.Length > 0 ? Ad : "?")} {B1:F0}/{B2:F0} @({X:F0},{Y:F0})";
}

/// <summary>Kalip planindaki bir kiris etiketi: konum, dogrultu, ad, kesit.</summary>
public sealed class PlanKiris
{
    public double X, Y;                 // etiketin yerlestigi nokta
    public double Aci;                  // derece - etiketin donmesi = kiris dogrultusu
    public string Ad = "";
    public double Bw = double.NaN, H = double.NaN;   // BOYUT yazisindan
    public string HamBoyut = "";

    public (double X, double Y) Yon
    {
        get
        {
            double a = Aci * Math.PI / 180.0;
            return (Math.Cos(a), Math.Sin(a));
        }
    }

    public override string ToString() => $"{Ad} ({Bw:F0}/{H:F0}) @({X:F0},{Y:F0}) {Aci:F0}deg";
}

/// <summary>
/// Bir kalip planinin okunmus hali.
///
/// Bu sinif SADECE plani anlamaktan sorumlu; ETABS ile cakistirma ve
/// karsilastirma ayri adimlar. Boylece okuma hatasi ile eslesme hatasi
/// birbirine karismiyor.
/// </summary>
public sealed class KalipPlani
{
    public string Yol = "";
    public KalipProfili Profil = new();

    public List<PlanKolon> Kolonlar = new();
    public List<PlanKiris> Kirisler = new();

    /// <summary>Okuma sirasinda uretilen uyarilar - kullaniciya aynen gosterilir.</summary>
    public List<string> Notlar = new();

    /// <summary>Kolon adi bulunma orani - kullaniciya ne aldigini soylemek icin.</summary>
    public (int Adli, int Toplam) KolonAdKapsami
        => (Kolonlar.Count(k => k.Ad.Length > 0), Kolonlar.Count);

    // ==================================================================

    /// <summary>
    /// Plani okur. <paramref name="profil"/> verilmezse dosyaya bakip sezilir.
    /// </summary>
    public static KalipPlani Oku(string yol, KalipProfili? profil = null)
    {
        var varliklar = DxfOku.Varliklar(yol);
        var plan = new KalipPlani { Yol = yol };

        if (profil == null)
        {
            plan.Profil = KalipProfili.Sez(varliklar, out var notlar);
            plan.Notlar.AddRange(notlar);
        }
        else
        {
            plan.Profil = profil;
        }

        plan.KolonlariCikar(varliklar);
        plan.KirisleriCikar(varliklar);
        plan.TaniklariCakistir(varliklar);

        return plan;
    }

    // ------------------------------------------------------------------

    private void KolonlariCikar(IReadOnlyList<DxfVarlik> varliklar)
    {
        var katmanlar = new HashSet<string>(Profil.KolonKatmanlari, StringComparer.OrdinalIgnoreCase);

        foreach (var v in varliklar)
        {
            if (v.Tip != "LWPOLYLINE" || !katmanlar.Contains(v.Katman)) continue;

            var xs = v.Sayilar(10).ToList();
            var ys = v.Sayilar(20).ToList();
            if (xs.Count != 4 || ys.Count != 4) continue;

            double x0 = xs.Min(), x1 = xs.Max(), y0 = ys.Min(), y1 = ys.Max();
            double b1 = x1 - x0, b2 = y1 - y0;
            if (b1 <= 0 || b2 <= 0) continue;

            Kolonlar.Add(new PlanKolon
            {
                X = (x0 + x1) / 2.0,
                Y = (y0 + y1) / 2.0,
                B1 = b1,
                B2 = b2,
                Katman = v.Katman,
                Duz = !v.Katman.Contains("KESIK", StringComparison.OrdinalIgnoreCase),
            });
        }

        // Ayni kolon hem duz hem kesik katmanda cizilmis olabilir; merkezleri
        // cakisanlari tek kolona indiriyoruz. Esik kolonun kendi boyutundan
        // turuyor, sabit degil.
        Kolonlar = Tekillestir(Kolonlar);
    }

    private static List<PlanKolon> Tekillestir(List<PlanKolon> ham)
    {
        var outp = new List<PlanKolon>();

        foreach (var k in ham)
        {
            var esi = outp.FirstOrDefault(o =>
                Math.Abs(o.X - k.X) < Math.Min(o.B1, k.B1) * 0.25 &&
                Math.Abs(o.Y - k.Y) < Math.Min(o.B2, k.B2) * 0.25 &&
                Math.Abs(o.B1 - k.B1) < 1.0 && Math.Abs(o.B2 - k.B2) < 1.0);

            if (esi == null) outp.Add(k);
            else if (k.Duz) esi.Duz = true;     // duz cizim ust kata gore onceliklidir
        }

        return outp;
    }

    private void KirisleriCikar(IReadOnlyList<DxfVarlik> varliklar)
    {
        if (Profil.KirisBlok.Length == 0)
        {
            Notlar.Add("Kiris etiketi blogu belirlenemedi - plandan kiris okunamadi.");
            return;
        }

        foreach (var v in varliklar)
        {
            if (v.Tip != "INSERT" ||
                !string.Equals(v.BlokAdi, Profil.KirisBlok, StringComparison.OrdinalIgnoreCase))
                continue;

            var oz = v.OznitelikSozlugu();
            oz.TryGetValue(Profil.IsimOzniteligi, out string? ad);
            oz.TryGetValue(Profil.BoyutOzniteligi, out string? boyut);

            var (bw, h) = KesitAyristir(boyut);

            Kirisler.Add(new PlanKiris
            {
                X = v.Say(10),
                Y = v.Say(20),
                Aci = v.Say(50, 0.0),
                Ad = (ad ?? "").Trim(),
                Bw = bw,
                H = h,
                HamBoyut = (boyut ?? "").Trim(),
            });
        }

        int adsiz = Kirisler.Count(k => k.Ad.Length == 0);
        if (adsiz > 0)
            Notlar.Add($"{adsiz} kiris etiketinde ad bos - bu kirisler ada gore eslenemez.");

        int kesitsiz = Kirisler.Count(k => double.IsNaN(k.Bw));
        if (kesitsiz > 0)
            Notlar.Add($"{kesitsiz} kiris etiketinde kesit okunamadi.");
    }

    /// <summary>
    /// Kolon etiketlerini dis hatlarla eslestirir: ad ve YAZI boyutu buradan
    /// geliyor. Yazi ile cizim ayri iki tanik; ayrildiklarinda planin kendi
    /// ic tutarsizligini yakalamis oluyoruz.
    /// </summary>
    private void TaniklariCakistir(IReadOnlyList<DxfVarlik> varliklar)
    {
        if (Profil.KolonBlok.Length == 0 || Kolonlar.Count == 0) return;

        var celiski = new List<string>();

        var etiketler = varliklar.Where(v =>
            v.Tip == "INSERT" &&
            string.Equals(v.BlokAdi, Profil.KolonBlok, StringComparison.OrdinalIgnoreCase));

        foreach (var v in etiketler)
        {
            var oz = v.OznitelikSozlugu();
            oz.TryGetValue(Profil.IsimOzniteligi, out string? ad);
            oz.TryGetValue(Profil.BoyutOzniteligi, out string? boyut);

            double ex = v.Say(10), ey = v.Say(20);
            if (double.IsNaN(ex) || double.IsNaN(ey)) continue;

            // Etiket kolonun ustunde ya da hemen yaninda durur; en yakin
            // kolonu aliyoruz ama kolonun kendi boyutuyla siniri var.
            PlanKolon? en = null;
            double enD = double.MaxValue;

            foreach (var k in Kolonlar)
            {
                double d = Py.Hypot(k.X - ex, k.Y - ey);
                if (d < enD) { enD = d; en = k; }
            }

            if (en == null || enD > Math.Max(en.B1, en.B2) * 1.5) continue;

            if (ad is { Length: > 0 }) en.Ad = ad.Trim();

            var (yb1, yb2) = KesitAyristir(boyut);
            en.YaziB1 = yb1;
            en.YaziB2 = yb2;

            if (!double.IsNaN(yb1) &&
                !(Yakin(yb1, en.B1) && Yakin(yb2, en.B2)) &&
                !(Yakin(yb1, en.B2) && Yakin(yb2, en.B1)))
                celiski.Add($"{en.Ad}: yazi {yb1:F0}/{yb2:F0}, cizim {en.B1:F0}/{en.B2:F0}");
        }

        if (celiski.Count > 0)
            Notlar.Add($"PLANIN KENDI ICINDE CELISKI: {celiski.Count} kolonda etiket " +
                       $"yazisi ile cizilen dis hat uyusmuyor ({string.Join("; ", celiski.Take(5))}" +
                       (celiski.Count > 5 ? " ..." : "") + ").");

        var (adli, toplam) = KolonAdKapsami;
        if (adli < toplam)
            Notlar.Add($"{toplam} kolonun {adli} tanesinde ad bulundu. Adsiz kolonlara " +
                       "oturan kiris uclarinda mesnet adi bos kalacak.");
    }

    private static bool Yakin(double a, double b) => Math.Abs(a - b) < 1.0;

    // ------------------------------------------------------------------

    /// <summary>
    /// "(40/70)", "40/70", "40X70", "B40x70" -> (40, 70). Cozulemezse NaN.
    /// Ilk sayi genislik, ikincisi yukseklik kabul ediliyor - kalip
    /// planlarinda yerlesik yazim bu.
    /// </summary>
    public static (double Bw, double H) KesitAyristir(string? metin)
    {
        if (string.IsNullOrWhiteSpace(metin)) return (double.NaN, double.NaN);

        var m = Regex.Matches(metin, @"\d+(?:[.,]\d+)?");
        if (m.Count < 2) return (double.NaN, double.NaN);

        static double S(string s)
            => double.Parse(s.Replace(',', '.'), System.Globalization.CultureInfo.InvariantCulture);

        return (S(m[0].Value), S(m[1].Value));
    }
}
