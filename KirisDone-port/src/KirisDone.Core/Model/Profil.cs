using System.Globalization;
using System.Text;

namespace KirisDone.Core.Model;

/// <summary>
/// Bir kullanicinin kendi ayarlari - "Ayarlarim" kutusundan kaydedilir.
///
/// TASARIM KARARI: bicim duz "anahtar = deger" metnidir, JSON ya da ikili
/// serilestirme DEGIL. Sebep kullanicinin sarti: "bu ayar sekmesi ne zaman
/// bir guncelleme olsa hic bozulmamali."
///
///   - Bilinmeyen anahtar okunurken YOK SAYILIR ve kaydederken AYNEN geri
///     yazilir. Yeni surumde eklenen bir ayar, eski surumde bir kez
///     kaydedilse bile kaybolmaz.
///   - Eksik anahtar hata degildir; programin o anki varsayilani gecerli
///     olur. Bir ayar eklendiginde eski profiller calismaya devam eder.
///   - Dosyalar PROGRAM KLASORUNDE DEGIL, kullanicinin kendi
///     %APPDATA%\KirisDone\profiller klasorundedir. Program silinip yeniden
///     kurulsa da profiller yerinde kalir.
///
/// Dosya adi kullanicinin adindan turetilir ama GORUNEN ad dosyanin icinde
/// "ad" anahtarinda durur - boylece Turkce harf, bosluk, nokta serbesttir.
/// </summary>
public sealed class Profil
{
    /// <summary>Bicim surumu. Okuma hicbir zaman buna BAKARAK reddetmez.</summary>
    public const int BicimSurumu = 1;

    private const string Uzanti = ".ayar";
    private const string SonDosyasi = "son.txt";

    private readonly Dictionary<string, string> _deger =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Anahtarlarin dosyadaki sirasi - kaydederken korunur.</summary>
    private readonly List<string> _sira = new();

    /// <summary>Kullanicinin gordugu ad ("Ofisim", "Ofis - dar kesit"...).</summary>
    public string Ad { get; private set; } = "";

    public Profil(string ad) => Ad = ad.Trim();

    // ==================================================================
    //  konum
    // ==================================================================

    /// <summary>
    /// Profillerin durdugu klasor. Sinamalar burayi gecici bir yere
    /// cevirebilsin diye degistirilebilir; program bunu hic degistirmez.
    /// </summary>
    public static string Klasor { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
        "KirisDone", "profiller");

    /// <summary>Ad -> dosya yolu. Dosya adinda gecersiz karakter birakmaz.</summary>
    public static string Yol(string ad)
    {
        var sb = new StringBuilder();
        foreach (char c in ad.Trim())
            sb.Append(Path.GetInvalidFileNameChars().Contains(c) ? '_' : c);

        string temiz = sb.ToString().Trim();
        if (temiz.Length == 0) temiz = "profil";

        return Path.Combine(Klasor, temiz + Uzanti);
    }

    /// <summary>Kayitli profillerin GORUNEN adlari, alfabetik.</summary>
    public static List<string> Adlar()
    {
        if (!Directory.Exists(Klasor)) return new List<string>();

        var liste = new List<string>();

        foreach (string yol in Directory.GetFiles(Klasor, "*" + Uzanti))
        {
            string? ad = DosyadakiAd(yol);
            if (ad is { Length: > 0 }) liste.Add(ad);
        }

        liste.Sort(StringComparer.CurrentCultureIgnoreCase);
        return liste;
    }

    private static string? DosyadakiAd(string yol)
    {
        try
        {
            foreach (string satir in File.ReadLines(yol))
            {
                var (k, v) = Ayir(satir);
                if (k == "ad" && v.Length > 0) return v;
            }
        }
        catch (IOException) { /* baskasi acik tutuyorsa dosya adina duseriz */ }
        catch (UnauthorizedAccessException) { }

        return Path.GetFileNameWithoutExtension(yol);
    }

    // ==================================================================
    //  son secilen
    // ==================================================================

    /// <summary>
    /// Programin bir sonraki acilista secili getirecegi ad. Kayitli profil
    /// yoksa bos doner.
    /// </summary>
    public static string SonSecilen
    {
        get
        {
            string yol = Path.Combine(Klasor, SonDosyasi);
            if (!File.Exists(yol)) return "";

            try { return File.ReadAllText(yol, Encoding.UTF8).Trim(); }
            catch (IOException) { return ""; }
            catch (UnauthorizedAccessException) { return ""; }
        }
        set
        {
            try
            {
                Directory.CreateDirectory(Klasor);
                File.WriteAllText(Path.Combine(Klasor, SonDosyasi),
                    value.Trim(), new UTF8Encoding(false));
            }
            catch (IOException) { }
            catch (UnauthorizedAccessException) { }
        }
    }

    // ==================================================================
    //  dosya
    // ==================================================================

    /// <summary>Kayitli profili okur; yoksa null.</summary>
    public static Profil? Yukle(string ad)
    {
        string yol = Yol(ad);
        if (!File.Exists(yol)) return null;

        var p = new Profil(ad);

        foreach (string satir in File.ReadAllLines(yol))
        {
            var (k, v) = Ayir(satir);
            if (k.Length == 0) continue;

            p.Koy(k, v);
        }

        // Gorunen ad dosyadan gelir - kullanici dosyayi elle adlandirmis
        // olabilir.
        if (p._deger.TryGetValue("ad", out string? dosyadaki) && dosyadaki.Length > 0)
            p.Ad = dosyadaki;

        return p;
    }

    /// <summary>
    /// Diske yazar. BILINMEYEN ANAHTARLAR da yazilir - baska (daha yeni)
    /// bir surumun ayarini silmeyelim diye.
    /// </summary>
    public void Kaydet()
    {
        Directory.CreateDirectory(Klasor);

        Koy("ad", Ad);
        Koy("bicim_surumu", BicimSurumu.ToString(CultureInfo.InvariantCulture));

        var sb = new StringBuilder();
        sb.Append("# KirisDone kullanici ayarlari\r\n");
        sb.Append("# Bu dosya elle de duzenlenebilir. Taninmayan satirlar\r\n");
        sb.Append("# yok sayilir, silinmez.\r\n\r\n");

        foreach (string k in _sira)
            sb.Append(k).Append(" = ").Append(_deger[k]).Append("\r\n");

        File.WriteAllText(Yol(Ad), sb.ToString(), new UTF8Encoding(true));
    }

    public static void Sil(string ad)
    {
        string yol = Yol(ad);
        if (File.Exists(yol)) File.Delete(yol);

        if (string.Equals(SonSecilen, ad, StringComparison.CurrentCultureIgnoreCase))
            SonSecilen = "";
    }

    private static (string Anahtar, string Deger) Ayir(string satir)
    {
        string s = satir.Trim();
        if (s.Length == 0 || s.StartsWith("#")) return ("", "");

        int i = s.IndexOf('=');
        if (i <= 0) return ("", "");

        return (s[..i].Trim(), s[(i + 1)..].Trim());
    }

    // ==================================================================
    //  yazma
    // ==================================================================

    private void Koy(string anahtar, string deger)
    {
        if (!_deger.ContainsKey(anahtar)) _sira.Add(anahtar);
        _deger[anahtar] = deger;
    }

    public void Yaz(string anahtar, string deger) => Koy(anahtar, deger);

    public void Yaz(string anahtar, bool deger) => Koy(anahtar, deger ? "1" : "0");

    public void Yaz(string anahtar, int deger)
        => Koy(anahtar, deger.ToString(CultureInfo.InvariantCulture));

    public void Yaz(string anahtar, double deger)
        => Koy(anahtar, double.IsNaN(deger)
            ? "" : deger.ToString("0.######", CultureInfo.InvariantCulture));

    public void YazCaplar(string anahtar, IEnumerable<int> caplar)
        => Koy(anahtar, string.Join(",", caplar));

    // ==================================================================
    //  okuma - anahtar yoksa VARSAYILAN doner
    // ==================================================================

    public bool Var(string anahtar) => _deger.ContainsKey(anahtar);

    public string Oku(string anahtar, string varsayilan)
        => _deger.TryGetValue(anahtar, out string? v) ? v : varsayilan;

    public bool Oku(string anahtar, bool varsayilan)
    {
        if (!_deger.TryGetValue(anahtar, out string? v)) return varsayilan;

        string s = v.Trim().ToLowerInvariant();
        return s is "1" or "evet" or "true" ? true
             : s is "0" or "hayir" or "false" ? false
             : varsayilan;
    }

    public double Oku(string anahtar, double varsayilan)
        => _deger.TryGetValue(anahtar, out string? v)
           && double.TryParse(v.Replace(',', '.'), NumberStyles.Float,
                              CultureInfo.InvariantCulture, out double x)
            ? x : varsayilan;

    public int Oku(string anahtar, int varsayilan)
    {
        double v = Oku(anahtar, (double)varsayilan);
        return double.IsNaN(v) ? varsayilan : (int)Math.Round(v);
    }

    /// <summary>Cap listesi. Anahtar yoksa null - "dokunma" demektir.</summary>
    public List<int>? OkuCaplar(string anahtar)
    {
        if (!_deger.TryGetValue(anahtar, out string? v)) return null;

        var liste = new List<int>();

        foreach (string parca in v.Split(',', StringSplitOptions.RemoveEmptyEntries))
            if (int.TryParse(parca.Trim(), NumberStyles.Integer,
                             CultureInfo.InvariantCulture, out int c))
                liste.Add(c);

        return liste;
    }
}
