using System.Globalization;
using System.Text;

namespace KirisDone.Core.Kalip;

/// <summary>
/// Bir DXF varligi: tip adi ve grup kodlarinin listesi.
///
/// Ayni grup kodu bir varlikta BIRDEN COK gecebilir (LWPOLYLINE'in 10/20
/// kodlari her tepe icin tekrarlanir), o yuzden degerler liste tutuluyor.
/// </summary>
public sealed class DxfVarlik
{
    public string Tip = "";

    private readonly Dictionary<int, List<string>> _kod = new();

    /// <summary>Blok referansina (INSERT) bagli oznitelikler - ATTRIB'ler.</summary>
    public List<DxfVarlik> Oznitelikler = new();

    public void Ekle(int kod, string deger)
    {
        if (!_kod.TryGetValue(kod, out var liste)) _kod[kod] = liste = new List<string>();
        liste.Add(deger);
    }

    public IReadOnlyList<string> Hepsi(int kod)
        => _kod.TryGetValue(kod, out var l) ? l : Array.Empty<string>();

    public string? Str(int kod)
        => _kod.TryGetValue(kod, out var l) && l.Count > 0 ? l[0] : null;

    public double Say(int kod, double varsayilan = double.NaN)
        => _kod.TryGetValue(kod, out var l) && l.Count > 0 &&
           double.TryParse(l[0], NumberStyles.Float, CultureInfo.InvariantCulture, out double v)
            ? v : varsayilan;

    public IEnumerable<double> Sayilar(int kod)
    {
        foreach (string s in Hepsi(kod))
            if (double.TryParse(s, NumberStyles.Float, CultureInfo.InvariantCulture, out double v))
                yield return v;
    }

    /// <summary>Katman adi (kod 8).</summary>
    public string Katman => Str(8) ?? "";

    /// <summary>Blok adi (kod 2) - yalnizca INSERT'te anlamli.</summary>
    public string BlokAdi => Str(2) ?? "";

    /// <summary>Oznitelik etiketi -> degeri. ATTRIB'te 2 = etiket, 1 = deger.</summary>
    public Dictionary<string, string> OznitelikSozlugu()
    {
        var d = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var a in Oznitelikler)
        {
            string? etiket = a.Str(2);
            if (etiket is { Length: > 0 }) d[etiket] = a.Str(1) ?? "";
        }
        return d;
    }

    public override string ToString() => $"{Tip}@{Katman}";
}

/// <summary>
/// DXF OKUYUCU - yazici gibi, hicbir NuGet paketi kullanmadan.
///
/// Kalip plani okumak icin gerekenden fazlasini yapmiyor: ENTITIES bolumunu
/// grup kodu / deger ciftleri halinde geziyor ve varliklari donduruyor.
/// INSERT'i izleyen ATTRIB'ler o INSERT'e baglaniyor, cunku kalip planinda
/// isimlerin TAMAMI blok ozniteliklerinde duruyor; duz TEXT olarak tek bir
/// kiris ya da kolon adi yok. Blokları acmayan bir okuyucu bu planda
/// HICBIR SEY goremez.
///
/// Kapsam disi (bilerek): BLOCKS bolumu govdesi, XDATA, ikili (binary) DXF,
/// OLESCALE gibi ozel varliklar. Ihtiyac olursa eklenir.
/// </summary>
public static class DxfOku
{
    /// <summary>
    /// Dosyayi okur ve ENTITIES bolumundeki varliklari dondurur.
    /// Ikili DXF ise <see cref="DxfOkumaException"/> atar.
    /// </summary>
    public static List<DxfVarlik> Varliklar(string yol)
    {
        var satirlar = SatirlariOku(yol);
        var ciftler = Ciftler(satirlar);

        // ENTITIES bolumunun basi: (0, SECTION) ardindan (2, ENTITIES)
        int bas = -1;
        for (int i = 0; i + 1 < ciftler.Count; i++)
        {
            if (ciftler[i].Kod == 0 && ciftler[i].Deger == "SECTION" &&
                ciftler[i + 1].Kod == 2 && ciftler[i + 1].Deger == "ENTITIES")
            {
                bas = i + 2;
                break;
            }
        }

        if (bas < 0)
            throw new DxfOkumaException(
                "DXF dosyasinda ENTITIES bolumu bulunamadi. Dosya ikili (binary) DXF " +
                "olabilir; AutoCAD'de 'DXF (ASCII)' olarak kaydedin.");

        var ham = new List<DxfVarlik>();
        DxfVarlik? simdiki = null;

        for (int i = bas; i < ciftler.Count; i++)
        {
            var (kod, deger) = ciftler[i];

            if (kod == 0)
            {
                if (simdiki != null) ham.Add(simdiki);
                if (deger == "ENDSEC") { simdiki = null; break; }
                simdiki = new DxfVarlik { Tip = deger };
                continue;
            }

            simdiki?.Ekle(kod, deger);
        }

        if (simdiki != null) ham.Add(simdiki);

        return OznitelikleriBagla(ham);
    }

    /// <summary>
    /// ATTRIB'leri kendinden onceki INSERT'e baglar ve SEQEND'leri atar.
    /// DXF'te oznitelikler blok referansinin ICINDE degil, hemen ARDINDAN
    /// gelir; ayri varlik gibi okunursa hangi bloga ait olduklari kaybolur.
    /// </summary>
    private static List<DxfVarlik> OznitelikleriBagla(List<DxfVarlik> ham)
    {
        var outp = new List<DxfVarlik>(ham.Count);
        DxfVarlik? sonInsert = null;

        foreach (var v in ham)
        {
            switch (v.Tip)
            {
                case "ATTRIB":
                    sonInsert?.Oznitelikler.Add(v);
                    break;

                case "SEQEND":
                    sonInsert = null;
                    break;

                case "INSERT":
                    sonInsert = v;
                    outp.Add(v);
                    break;

                default:
                    sonInsert = null;
                    outp.Add(v);
                    break;
            }
        }

        return outp;
    }

    /// <summary>
    /// Grup kodu / deger ciftleri. DXF'te her kayit IKI satirdir: once kod,
    /// sonra deger. Kod satirinda bosluk olabilir, degerde OLDUGU GIBI birakilir
    /// (kiris adinda bosluk olabilir).
    /// </summary>
    private static List<(int Kod, string Deger)> Ciftler(List<string> satirlar)
    {
        var outp = new List<(int, string)>(satirlar.Count / 2);

        for (int i = 0; i + 1 < satirlar.Count; i += 2)
        {
            if (!int.TryParse(satirlar[i].Trim(), NumberStyles.Integer,
                              CultureInfo.InvariantCulture, out int kod))
                continue;

            outp.Add((kod, satirlar[i + 1].Trim()));
        }

        return outp;
    }

    /// <summary>
    /// Satirlari okur. Kodlama AutoCAD surumune gore degisiyor: yeni dosyalar
    /// UTF-8, eskiler Windows-1254 gibi bir kod sayfasi. BOM yoksa once UTF-8
    /// denenir, gecersiz bayt varsa 1254'e dusulur - yoksa Turkce kolon adlari
    /// bozulur.
    /// </summary>
    private static List<string> SatirlariOku(string yol)
    {
        if (!File.Exists(yol))
            throw new DxfOkumaException($"Kalip plani bulunamadi: {yol}");

        byte[] bayt = File.ReadAllBytes(yol);

        // Ikili DXF "AutoCAD Binary DXF" imzasiyla baslar.
        if (bayt.Length > 18 &&
            Encoding.ASCII.GetString(bayt, 0, 18) == "AutoCAD Binary DXF")
            throw new DxfOkumaException(
                "Bu dosya ikili (binary) DXF. AutoCAD'de 'DXF (ASCII)' olarak " +
                "kaydedip tekrar deneyin.");

        string metin;
        try
        {
            metin = new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bayt);
        }
        catch (DecoderFallbackException)
        {
            metin = KodSayfasi().GetString(bayt);
        }

        return metin.Split('\n').Select(s => s.TrimEnd('\r')).ToList();
    }

    private static Encoding KodSayfasi()
    {
        try
        {
            Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);
            return Encoding.GetEncoding(1254);      // Turkce
        }
        catch (Exception)
        {
            return Encoding.Latin1;
        }
    }
}

public sealed class DxfOkumaException : Exception
{
    public DxfOkumaException(string mesaj) : base(mesaj) { }
}
