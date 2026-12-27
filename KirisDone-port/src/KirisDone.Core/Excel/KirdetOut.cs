using System.Globalization;
using System.Text;
using KirisDone.Core.Design;
using KirisDone.Core.Dxf;
using KirisDone.Core.Model;

namespace KirisDone.Core.Excel;

/// <summary>Bir katin kirdet ayarlari - arayuzdeki "Kirdet Ayarlari"ndan gelir.</summary>
public sealed class KirdetKat
{
    /// <summary>ETABS'taki kat adi ("1st", "R 4th"...). Eslesme anahtari.</summary>
    public string EtabsKat = "";

    /// <summary>kirdet kat kodu ("B24"). Ada ve dosya adina girer.</summary>
    public string Kod = "";

    /// <summary>Ust kot (m). Modelden okunur, kullanici degistirebilir.</summary>
    public double UstKotM = double.NaN;

    /// <summary>Bu kat kirdet'e yazilsin mi?</summary>
    public bool Yaz = true;
}

/// <summary>
/// kirdet CSV ciktisinin ayarlari.
///
/// Kiris adi: &lt;onek&gt; + "." + &lt;kat kodu&gt; + &lt;3 haneli sira&gt;
///   onek "T", kod "B24", sira 1  ->  "T.B24001"
/// Dosya adi: &lt;onek&gt; + "_" + &lt;kat kodu&gt; + ".csv"  ->  "T_B24.csv"
/// </summary>
public sealed class KirdetAyarlari
{
    /// <summary>Kiris adinin basina gelen harf - kullanicidan alinir.</summary>
    public string Onek { get; set; } = "T";

    public List<KirdetKat> Katlar { get; set; } = new();

    public KirdetKat? Kat(string etabsKat)
        => Katlar.FirstOrDefault(k => string.Equals(k.EtabsKat, etabsKat, StringComparison.Ordinal));

    /// <summary>Ayar dosyasinin cikti klasorundeki adi.</summary>
    public const string DosyaAdi = "kirdet-ayarlari.csv";

    /// <summary>
    /// Modelden varsayilan ayar uretir: her kat icin kod = ETABS kat adinin
    /// sadelestirilmisi, ust kot = o kattaki dugumlerin kotu.
    ///
    /// Kullanici "Kirdet Ayarlari"nda kodlari kendi duzenine cevirir
    /// ("1st" -> "B24"); kot da orada duzeltilebilir.
    /// </summary>
    public static KirdetAyarlari Varsayilan(Io.EtabsTables tables, IEnumerable<string> katlar)
    {
        var kot = new Dictionary<string, double>(StringComparer.Ordinal);

        foreach (var pt in tables.Points)
        {
            if (double.IsNaN(pt.Z)) continue;
            // Ayni kattaki dugumler ayni kotta olmali; guvenli taraf en buyugu.
            kot[pt.Story] = kot.TryGetValue(pt.Story, out double v) ? Math.Max(v, pt.Z) : pt.Z;
        }

        var a = new KirdetAyarlari();

        foreach (string k in katlar)
            a.Katlar.Add(new KirdetKat
            {
                EtabsKat = k,
                Kod = Dxf.DxfOut.SafeFilename(k).Replace(" ", ""),
                UstKotM = kot.TryGetValue(k, out double z) ? z : double.NaN,
            });

        return a;
    }

    // ==================================================================
    //  kalicilik - basit CSV; elle de duzenlenebilsin diye
    // ==================================================================

    public void Kaydet(string yol)
    {
        var sb = new StringBuilder();
        sb.Append("onek,").Append(Onek).Append("\r\n");
        sb.Append("etabs_kat,kod,ust_kot_m,yaz\r\n");

        foreach (var k in Katlar)
            sb.Append(Kacir(k.EtabsKat)).Append(',')
              .Append(Kacir(k.Kod)).Append(',')
              .Append(double.IsNaN(k.UstKotM) ? "" : Py.F(k.UstKotM, 3)).Append(',')
              .Append(k.Yaz ? "1" : "0").Append("\r\n");

        File.WriteAllText(yol, sb.ToString(), new UTF8Encoding(true));
    }

    public static KirdetAyarlari? Yukle(string yol)
    {
        if (!File.Exists(yol)) return null;

        var a = new KirdetAyarlari { Katlar = new List<KirdetKat>() };
        bool baslik = false;

        foreach (string satir in File.ReadAllLines(yol))
        {
            if (satir.Trim().Length == 0) continue;

            var h = Bol(satir);
            if (h.Count == 0) continue;

            if (h[0] == "onek") { a.Onek = h.Count > 1 ? h[1] : "T"; continue; }
            if (h[0] == "etabs_kat") { baslik = true; continue; }
            if (!baslik || h.Count < 2) continue;

            a.Katlar.Add(new KirdetKat
            {
                EtabsKat = h[0],
                Kod = h[1],
                UstKotM = h.Count > 2 && double.TryParse(h[2], NumberStyles.Float,
                    CultureInfo.InvariantCulture, out double z) ? z : double.NaN,
                Yaz = h.Count <= 3 || h[3] != "0",
            });
        }

        return a;
    }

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

/// <summary>
/// kirdet programinin bekledigi CSV - kat basina bir dosya.
///
/// Bicim gercek bir kirdet dosyasindan (T_B24.csv) BAYT DUZEYINDE cikarildi:
/// 28 alanlik baslik satiri, 29 alanlik veri satiri (sonda bir bos alan),
/// baslik metinlerinde Turkce harfler DUSURULMUS halde ("sim", "Aklk").
/// Basliklar oldugu gibi yazilir - kirdet'in bunlari okuyup okumadigi
/// bilinmiyor, oyleyse birebir ayni olmasi en guvenlisi.
///
/// Her SUREKLI DIZI kendi baslik satiriyla acilir; baslik parantez icinde
/// o dizideki kirislerin adlarini tasir.
/// </summary>
public static class KirdetOut
{
    private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

    /// <summary>Baslik satirinin 1. alandan sonraki kismi - birebir korunur.</summary>
    private static readonly string[] Basliklar =
    {
        "sim", "En", "Boy", "Aklk", "st Kot",
        "Sol Mesnet smi", "Sol Mesnet Boyu", "Sa Mesnet smi", "Sa Mesnet Boyu",
        "Sol Aks smi", "Sol Aks Mesafesi", "Sa Aks smi", "Sa Aks Mesafesi",
        "Sol Deme st Kotu", "Sol Deme", "Sa Deme st Kotu", "Sa Deme",
        "Eriye ap", "Etriye Aral", " Etriye",
        "st Donat", "Alt Donat", "Gvde Donats",
        "Sol st lave", "Sol Alt lave", "Sa st lave", "Sa Alt lave",
    };

    /// <summary>
    /// Kat basina bir kirdet dosyasi yazar. Doner: yazilan dosya yollari.
    /// </summary>
    public static List<string> Yaz(
        string outDir, List<DoneRow> done, DesignParams p, KirdetAyarlari ayar,
        IReadOnlyDictionary<(string, string, string), (double Derinlik, string Tip, string Ad)>? derinlikler,
        IReadOnlyDictionary<(string Story, string Point), MesnetBilgisi>? mesnetler = null,
        Action<string>? log = null)
    {
        Directory.CreateDirectory(outDir);

        var yollar = new List<string>();
        var diziler = BarLayout.KirisDizileri(done);

        // kat -> o kattaki diziler, ILK GORULME sirasiyla
        var katSirasi = new List<string>();
        var katDizileri = new Dictionary<string, List<Dizi>>(StringComparer.Ordinal);

        foreach (var d in diziler)
        {
            if (!katDizileri.TryGetValue(d.Story, out var liste))
            {
                katDizileri[d.Story] = liste = new List<Dizi>();
                katSirasi.Add(d.Story);
            }
            liste.Add(d);
        }

        foreach (string kat in katSirasi)
        {
            var kAyar = ayar.Kat(kat);
            if (kAyar is { Yaz: false }) continue;

            string kod = kAyar?.Kod is { Length: > 0 } k ? k : DxfOut.SafeFilename(kat);
            double kot = kAyar?.UstKotM ?? double.NaN;

            // Diziler MEKANSAL sirayla numaralanir: once asagidan yukari (Y),
            // esitse soldan saga (X) - plana bakan insanin sirasi. Boylece
            // ayni model her kosumda AYNI numaralari verir.
            var sirali = katDizileri[kat]
                .OrderBy(d => Py.Round(d.Aciklik.Min(a => Math.Min(a.Row.Yi, a.Row.Yj)), 2))
                .ThenBy(d => Py.Round(d.Aciklik.Min(a => Math.Min(a.Row.Xi, a.Row.Xj)), 2))
                .ThenBy(d => d.Ad, StringComparer.Ordinal)
                .ToList();

            var sb = new StringBuilder();
            int sira = 1;

            foreach (var dizi in sirali)
            {
                // dizideki her acikliga sirayla ad ver
                var adlar = dizi.Aciklik.Select(_ => Ad(ayar.Onek, kod, sira++)).ToList();

                sb.Append('(').Append(string.Join(" ", adlar)).Append(')');
                foreach (string b in Basliklar) sb.Append(',').Append(b);
                sb.Append("\r\n");

                for (int i = 0; i < dizi.Aciklik.Count; i++)
                    sb.Append(Satir(dizi.Aciklik[i], adlar[i], kot, p, derinlikler, mesnetler)).Append("\r\n");
            }

            string yol = Path.Combine(outDir, $"{ayar.Onek}_{kod}.csv");
            File.WriteAllText(yol, sb.ToString(), new UTF8Encoding(false));
            yollar.Add(yol);

            log?.Invoke($"  kirdet: {yol} ({sira - 1} kiris)");
        }

        return yollar;
    }

    private static string Ad(string onek, string kod, int sira)
        => $"{onek}.{kod}{sira.ToString("D3", Ci)}";

    /// <summary>Bir kirisin veri satiri - 29 alan (sonda bos alan dahil).</summary>
    private static string Satir(
        Aciklik a, string ad, double katKotM, DesignParams p,
        IReadOnlyDictionary<(string, string, string), (double Derinlik, string Tip, string Ad)>? derinlikler,
        IReadOnlyDictionary<(string Story, string Point), MesnetBilgisi>? mesnetler)
    {
        var r = a.Row;

        // Dizi yonune gore SOL/SAG ucun kirisin kendi I/J karsiligi
        string solUc = a.Ters ? "J" : "I";
        string sagUc = a.Ters ? "I" : "J";

        var (solTip, solBoy) = Mesnet(derinlikler, mesnetler, r, solUc);
        var (sagTip, sagBoy) = Mesnet(derinlikler, mesnetler, r, sagUc);

        var h = new List<string>
        {
            "",                                   // 0  - bos
            ad,                                   // 1  Isim
            Cm(r.BwMm), Cm(r.HMm),                // 2,3 En / Boy
            TamCm(a.Ln * 100.0),                  // 4  Aciklik (cm) - TAM SAYI
            Kot(katKotM),                         // 5  Ust Kot
            solTip, solBoy,                       // 6,7 Sol mesnet
            sagTip, sagBoy,                       // 8,9 Sag mesnet
            "", "", "", "",                       // 10-13 Aks - modelde yok
            "0", "", "0", "",                     // 14-17 Doseme - modelde yok
            Cm(p.EtriyeCapMm) is var ec && ec.Length > 0 ? Py.F(p.EtriyeCapMm, 0) : "",  // 18 etriye capi (mm)
            Etriye(p),                            // 19 Etriye Araligi "10-20-10"
            (double.IsNaN(r.CirozAdedi) || r.CirozAdedi <= 0) ? "0" : "1",               // 20 C Etriye
            Donati(r.MontajAdet, r.MontajCap),    // 21 Ust
            Donati(r.AltAdet, r.AltCap),          // 22 Alt
            Govde(r.GovdeAdet, r.GovdeCap),       // 23 Govde
            Ilave(r, solUc), "",                  // 24,25 Sol ust / alt ilave
            Ilave(r, sagUc), "",                  // 26,27 Sag ust / alt ilave
            "",                                   // 28 - sondaki bos alan
        };

        return string.Join(",", h);
    }

    /// <summary>
    /// Mesnet sutunlari. Gercek dosyada "Sol Mesnet Ismi" bir AD degil,
    /// "1" ya da bos: kirisin o ucu tasiyiciya (kolon/perde) oturuyorsa 1.
    /// Ayni ayrim bizde de var (tali kiris kurali), o yuzden oyle yaziliyor.
    /// Mesnet tablolari okunamamissa ikisi de bos kalir.
    /// </summary>
    private static (string Tip, string Boy) Mesnet(
        IReadOnlyDictionary<(string, string, string), (double Derinlik, string Tip, string Ad)>? derinlikler,
        IReadOnlyDictionary<(string Story, string Point), MesnetBilgisi>? mesnetler,
        DoneRow r, string uc)
    {
        if (derinlikler == null || !derinlikler.TryGetValue((r.Story, r.Beam, uc), out var m))
            return ("", "");

        bool tasiyici = m.Tip == "kolon" || m.Tip == "perde";

        // Olcu olarak kenetlenme derinligi DEGIL kesit boyutu yazilir: donmus
        // bir kolonda izdusum genisligi 70x70 icin 93'e kadar cikiyor ve
        // kirdet o sayiyi mesnet genisligi diye ciziyordu.
        double mm = double.NaN;
        string pt = uc == "I" ? r.UniquePtI : r.UniquePtJ;

        if (mesnetler != null && mesnetler.TryGetValue((r.Story, pt), out var bilgi))
        {
            double dx = r.Xj - r.Xi, dy = r.Yj - r.Yi;
            double L = Py.Hypot(dx, dy);

            if (L > 1e-9)
            {
                double ux = dx / L, uy = dy / L;
                if (uc == "J") { ux = -ux; uy = -uy; }
                mm = bilgi.PlanGenisligi(ux, uy);
            }
        }

        if (double.IsNaN(mm)) mm = m.Derinlik;

        // Perde boyunca giden kirislerde derinlik 1e6 doner - o bir olcu degil.
        string boy = double.IsNaN(mm) || mm > MesnetEnBuyukMm ? "" : Py.F(mm / 10.0, 0);

        return (tasiyici ? "1" : "", boy);
    }

    /// <summary>Bundan buyuk mesnet genisligi olcu degil, "sinirsiz" isaretidir.</summary>
    private const double MesnetEnBuyukMm = 3000.0;

    /// <summary>
    /// Tam cm. Gercek kirdet dosyalarinda bu alan daima tam sayi; ondalik
    /// birakilinca kirdet olcu zincirini 0.6 / 19.2 gibi artiklarla ciziyor.
    /// </summary>
    private static string TamCm(double cm)
        => double.IsNaN(cm) ? "" : Py.F(Py.Round(cm, 0), 0);

    /// <summary>"10-20-10" - sarilma / orta / sarilma araliklari (cm).</summary>
    private static string Etriye(DesignParams p)
        => $"{Py.F(p.SarilmaSMm / 10.0, 0)}-{Py.F(p.SMm / 10.0, 0)}-{Py.F(p.SarilmaSMm / 10.0, 0)}";

    /// <summary>"2-25" - adet-cap.</summary>
    private static string Donati(double adet, double cap)
        => double.IsNaN(adet) || double.IsNaN(cap) || adet <= 0
            ? ""
            : $"{Py.F(adet, 0)}-{Py.F(cap, 0)}";

    /// <summary>
    /// "1x2-12" - SIRA x 2 - cap. Govde donatisi iki yuze esit paylastirildigi
    /// icin toplam adet daima cifttir; sira sayisi adet/2'dir.
    /// </summary>
    private static string Govde(double adet, double cap)
    {
        if (double.IsNaN(adet) || double.IsNaN(cap) || adet <= 0) return "";

        int n = (int)adet;
        return $"{n / 2}x2-{Py.F(cap, 0)}";
    }

    private static string Ilave(DoneRow r, string uc)
    {
        double adet = uc == "I" ? r.IlaveAdetI : r.IlaveAdetJ;
        double cap = uc == "I" ? r.IlaveCapI : r.IlaveCapJ;
        return Donati(adet, cap);
    }

    private static string Cm(double mm) => double.IsNaN(mm) ? "" : Py.F(mm / 10.0, 0);

    /// <summary>Tam sayiysa ondaliksiz, degilse tek haneli - "775" / "572.5".</summary>
    private static string Say(double v)
    {
        if (double.IsNaN(v)) return "";
        double y = Py.Round(v, 1);
        return Math.Abs(y - Math.Round(y)) < 1e-9 ? Py.F(y, 0) : Py.F(y, 1);
    }

    /// <summary>"+103.7" - isaretli, tek ondalik.</summary>
    private static string Kot(double m)
        => double.IsNaN(m) ? "" : (m >= 0 ? "+" : "") + Py.F(m, 1);
}
