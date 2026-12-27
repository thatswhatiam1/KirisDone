using System.Globalization;
using System.Text;

namespace KirisDone.Core.Model;

/// <summary>
/// Tek bir kiris icin kullanicinin elle verdigi done.
///
/// Bos birakilan alan "programin secimi kalsin" demektir; null olmayan her
/// alan programin secimini EZER. Boylece kullanici yalnizca dokundugu yeri
/// degistirir, gerisi hesaba birakilir.
///
/// Montaj ve alt ADEDI burada AYRI tutuluyor (kullanici karari). Otomatik
/// secimde ikisi hala ortak; ayrilma yalnizca elle mudahalede gecerli.
/// </summary>
public sealed class KirisOverride
{
    public string Story = "";
    public string Beam = "";

    public int? MontajAdet, MontajCap;
    public int? AltAdet, AltCap;
    public int? GovdeAdet, GovdeCap;

    /// <summary>
    /// Mesnet ilavesi. Ilave AYNI MESNETTE bulusan es dogrultulu kirisler
    /// arasinda ORTAK secildigi icin (kullanici karari), buradaki degisiklik
    /// komsu kirise de yansir. Anahtar kirisin kendi I / J ucu.
    /// </summary>
    public int? IlaveAdetI, IlaveCapI, IlaveAdetJ, IlaveCapJ;

    /// <summary>Bagimsiz kopya (geri al / yinele ve kopyala-yapistir icin).</summary>
    public KirisOverride Kopya() => (KirisOverride)MemberwiseClone();

    public bool BosMu =>
        MontajAdet is null && MontajCap is null &&
        AltAdet is null && AltCap is null &&
        GovdeAdet is null && GovdeCap is null &&
        IlaveAdetI is null && IlaveCapI is null &&
        IlaveAdetJ is null && IlaveCapJ is null;
}

/// <summary>
/// Butun elle mudahaleler. Cikti klasorune CSV olarak yazilir ve sonraki
/// kosumda geri okunur; boylece "Uygula" ile uretilen done BASSIZ kosumda da
/// (toplu kosum, eklenti) aynen tekrarlanabilir.
/// </summary>
public sealed class DoneOverrideSeti
{
    public const string DosyaAdi = "done-elle.csv";

    private readonly Dictionary<(string, string), KirisOverride> _liste = new();

    public int Sayi => _liste.Count;

    public IEnumerable<KirisOverride> Hepsi => _liste.Values;

    public KirisOverride? Bul(string story, string beam)
        => _liste.TryGetValue((story, beam), out var o) ? o : null;

    public KirisOverride Al(string story, string beam)
    {
        if (!_liste.TryGetValue((story, beam), out var o))
            _liste[(story, beam)] = o = new KirisOverride { Story = story, Beam = beam };
        return o;
    }

    public void Sil(string story, string beam) => _liste.Remove((story, beam));

    /// <summary>Butun secimlerin bagimsiz kopyasi (geri al yiginina konur).</summary>
    public DoneOverrideSeti Klon()
    {
        var k = new DoneOverrideSeti();
        foreach (var o in _liste.Values) k._liste[(o.Story, o.Beam)] = o.Kopya();
        return k;
    }

    /// <summary>
    /// Icerigi baska bir setinkiyle DEGISTIRIR. Nesnenin kendisi degismez: pencere ve
    /// 2. sayfa ayni seti paylasiyor, yenisi atansaydi biri eskisini tutmaya devam ederdi.
    /// </summary>
    public void IcerigiAl(DoneOverrideSeti diger)
    {
        _liste.Clear();
        foreach (var o in diger._liste.Values) _liste[(o.Story, o.Beam)] = o.Kopya();
    }

    /// <summary>
    /// Su anki icerigin kiris bazinda ozeti. Arayuz bunu bir kosumdan SONRA
    /// saklar ve sonra karsilastirir; boylece "uygulanmis secim" ile
    /// "henuz uygulanmamis degisiklik" birbirinden ayrilir.
    /// </summary>
    public Dictionary<(string Story, string Beam), string> Anlik()
    {
        var d = new Dictionary<(string, string), string>();

        foreach (var o in _liste.Values)
        {
            if (o.BosMu) continue;

            d[(o.Story, o.Beam)] = string.Join("|",
                o.MontajAdet, o.MontajCap, o.AltAdet, o.AltCap,
                o.GovdeAdet, o.GovdeCap,
                o.IlaveAdetI, o.IlaveCapI, o.IlaveAdetJ, o.IlaveCapJ);
        }

        return d;
    }

    /// <summary>Bos kalmis kayitlari atar - dosyada gurultu birakmasin.</summary>
    public void Temizle()
    {
        foreach (var k in _liste.Where(kv => kv.Value.BosMu).Select(kv => kv.Key).ToList())
            _liste.Remove(k);
    }

    // ==================================================================

    private static readonly string[] Basliklar =
    {
        "kat", "kiris",
        "montaj_adet", "montaj_cap", "alt_adet", "alt_cap",
        "govde_adet", "govde_cap",
        "ilave_adet_I", "ilave_cap_I", "ilave_adet_J", "ilave_cap_J",
    };

    public void Kaydet(string yol)
    {
        Temizle();

        var sb = new StringBuilder();
        sb.Append(string.Join(",", Basliklar)).Append("\r\n");

        foreach (var o in _liste.Values
                     .OrderBy(o => o.Story, StringComparer.Ordinal)
                     .ThenBy(o => o.Beam, StringComparer.Ordinal))
        {
            sb.Append(Kacir(o.Story)).Append(',').Append(Kacir(o.Beam)).Append(',')
              .Append(S(o.MontajAdet)).Append(',').Append(S(o.MontajCap)).Append(',')
              .Append(S(o.AltAdet)).Append(',').Append(S(o.AltCap)).Append(',')
              .Append(S(o.GovdeAdet)).Append(',').Append(S(o.GovdeCap)).Append(',')
              .Append(S(o.IlaveAdetI)).Append(',').Append(S(o.IlaveCapI)).Append(',')
              .Append(S(o.IlaveAdetJ)).Append(',').Append(S(o.IlaveCapJ)).Append("\r\n");
        }

        File.WriteAllText(yol, sb.ToString(), new UTF8Encoding(true));
    }

    public static DoneOverrideSeti Yukle(string yol)
    {
        var set = new DoneOverrideSeti();
        if (!File.Exists(yol)) return set;

        bool ilk = true;

        foreach (string satir in File.ReadAllLines(yol))
        {
            if (satir.Trim().Length == 0) continue;

            var h = Bol(satir);
            if (ilk) { ilk = false; if (h.Count > 0 && h[0] == "kat") continue; }
            if (h.Count < 12) continue;

            var o = set.Al(h[0], h[1]);
            o.MontajAdet = I(h[2]); o.MontajCap = I(h[3]);
            o.AltAdet = I(h[4]); o.AltCap = I(h[5]);
            o.GovdeAdet = I(h[6]); o.GovdeCap = I(h[7]);
            o.IlaveAdetI = I(h[8]); o.IlaveCapI = I(h[9]);
            o.IlaveAdetJ = I(h[10]); o.IlaveCapJ = I(h[11]);
        }

        set.Temizle();
        return set;
    }

    private static string S(int? v) => v?.ToString(CultureInfo.InvariantCulture) ?? "";

    private static int? I(string s)
        => int.TryParse(s.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out int v)
            ? v : null;

    private static string Kacir(string s)
        => s.Contains(',') || s.Contains('"') ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;

    private static List<string> Bol(string satir)
    {
        var liste = new List<string>();
        var sb = new StringBuilder();
        bool tirnak = false;

        foreach (char c in satir)
        {
            if (c == '"') { tirnak = !tirnak; continue; }
            if (c == ',' && !tirnak) { liste.Add(sb.ToString().Trim()); sb.Clear(); continue; }
            sb.Append(c);
        }

        liste.Add(sb.ToString().Trim());
        return liste;
    }
}
