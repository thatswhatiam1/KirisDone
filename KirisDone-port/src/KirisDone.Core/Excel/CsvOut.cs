using System.Globalization;
using System.Text;
using KirisDone.Core.Design;
using KirisDone.Core.Model;
using KirisDone.Core.Shear;

namespace KirisDone.Core.Excel;

/// <summary>
/// Cizim programi icin makine-okunur CSV cikti semasi (csv_out.py portu)
/// ve kesme tahkiki detay CSV'si.
///
/// Koordinat sistemleri:
///   - kirisler.csv'deki x/y ETABS PLAN koordinatlaridir (m)
///   - donatilar.csv ve etriyeler.csv'deki x DIZI YEREL eksenidir
///   - ikisi 'dizi_id' + kirisler.csv'deki 'x0_dizi_m' ile birbirine cevrilir
///
/// Dosyalar utf-8-sig (BOM'lu) yazilir: Excel'de dogrudan acildiginda Turkce
/// karakterler bozulmasin diye.
/// </summary>
public static class CsvOut
{
    private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

    /// <param name="derinlikler">
    /// Kiris uclarindaki gomme derinlikleri. Acilim DXF'i ile AYNI degeri
    /// vermek zorunda: kenetlenme karari cubugun boyunu degistiriyor.
    /// </param>
    public static (Dictionary<string, string> Yollar, int DiziSayisi) Yaz(
        string outDir, List<DoneRow> done, DesignParams p,
        Dictionary<(string, string, string), (double Derinlik, string Tip, string Ad)>? derinlikler = null)
    {
        Directory.CreateDirectory(outDir);
        var diziler = BarLayout.KirisDizileri(done);

        var dSat = new List<string[]>();
        var kSat = new List<string[]>();
        var bSat = new List<string[]>();
        var eSat = new List<string[]>();

        for (int i = 0; i < diziler.Count; i++)
        {
            var dz = diziler[i];
            string did = $"D{(i + 1).ToString("D5", Ci)}";

            dSat.Add(new[]
            {
                did, dz.Story, dz.Ad, dz.Aciklik.Count.ToString(Ci),
                PyStr(Py.Round(dz.Boy, 3)),
                string.Join(" ", dz.Dugumler.Select(v => Py.F(v, 3))),
            });

            for (int s = 0; s < dz.Aciklik.Count; s++)
            {
                var a = dz.Aciklik[s];
                var r = a.Row;

                kSat.Add(new[]
                {
                    did, (s + 1).ToString(Ci), dz.Story, r.Beam,
                    r.Section, S(r.BwMm), S(r.HMm),
                    PyStr(Py.Round(a.La, 3)), PyStr(Py.Round(a.Ln, 3)),
                    PyStr(Py.Round(a.X0, 3)), PyStr(Py.Round(a.X1, 3)),
                    (a.Ters ? 1 : 0).ToString(Ci),
                    S(r.Xi), S(r.Yi), S(r.Xj), S(r.Yj),
                    r.UniquePtI, r.UniquePtJ,
                    S(r.MontajAdet), S(r.MontajCap), S(r.AltAdet), S(r.AltCap),
                    S(r.GovdeAdet), S(r.GovdeCap), S(r.CirozAdedi),
                    // cizim programi uyarili kirisleri isaretleyebilsin
                    r.Flags.Replace("\n", " "),
                });
            }

            foreach (var c in BarLayout.Cubuklar(dz, p, derinlikler))
            {
                bSat.Add(new[]
                {
                    did, dz.Story, c.Rol, c.Adet.ToString(Ci), c.Cap.ToString(Ci),
                    PyStr(c.XBas), PyStr(c.XSon), PyStr(c.Boy),
                    c.Sira.ToString(Ci), c.AciklikAd,
                    c.Aciklama.Replace("%%c", "O"),
                    PyStr(c.KancaBasMm), PyStr(c.KancaSonMm), PyStr(c.ToplamMm),
                });
            }

            foreach (var b in BarLayout.EtriyeBolgeleri(dz, p))
            {
                eSat.Add(new[]
                {
                    did, dz.Story, b.AciklikAd,
                    PyStr(b.XBas), PyStr(b.XSon),
                    b.Cap.ToString(Ci), b.AralikMm.ToString(Ci),
                    b.Ciroz.ToString(Ci), b.Bolge,
                    b.Adet.ToString(Ci), PyStr(b.IlkMm),
                });
            }
        }

        var yollar = new Dictionary<string, string>(StringComparer.Ordinal);

        Yaz2(outDir, "diziler", DiziKolon, dSat, yollar);
        Yaz2(outDir, "kirisler", KirisKolon, kSat, yollar);
        Yaz2(outDir, "donatilar", DonatiKolon, bSat, yollar);
        Yaz2(outDir, "etriyeler", EtriyeKolon, eSat, yollar);

        return (yollar, diziler.Count);
    }

    private static void Yaz2(string outDir, string ad, string[] kolon,
                             List<string[]> satirlar, Dictionary<string, string> yollar)
    {
        string p = Path.Combine(outDir, $"{ad}.csv");
        YazCsv(p, kolon, satirlar);
        yollar[ad] = p;
    }

    private static readonly string[] DiziKolon =
        { "dizi_id", "kat", "ad", "aciklik_sayisi", "boy_m", "dugumler_m" };

    private static readonly string[] KirisKolon =
    {
        "dizi_id", "sira", "kat", "kiris", "kesit", "bw_mm", "h_mm",
        "La_m", "ln_m", "x0_dizi_m", "x1_dizi_m", "ters",
        "xi", "yi", "xj", "yj", "dugum_I", "dugum_J",
        "montaj_adet", "montaj_cap", "alt_adet", "alt_cap",
        "govde_adet", "govde_cap", "ciroz_adedi", "uyarilar",
    };

    private static readonly string[] DonatiKolon =
    {
        "dizi_id", "kat", "rol", "adet", "cap_mm",
        "x_bas_m", "x_son_m", "boy_m", "sira", "ait_oldugu", "aciklama",
        "kanca_bas_mm", "kanca_son_mm", "toplam_mm",
    };

    private static readonly string[] EtriyeKolon =
    {
        "dizi_id", "kat", "kiris", "x_bas_m", "x_son_m",
        "cap_mm", "aralik_mm", "ciroz_adedi", "bolge",
        "etriye_adedi", "ilk_etriye_mm",
    };

    // ==================================================================
    //  kesme tahkiki detayi
    // ==================================================================

    /// <summary>
    /// shear_design.detay_sayfasi + to_csv karsiligi: tum kombinasyon/istasyon
    /// satirlari, ozet sayfasiyla AYNI sutun seti ve etiketlerle.
    /// </summary>
    public static string YazKesmeDetay(string path, List<ShearRow> detay)
    {
        var kolon = new[]
        {
            "Kat", "Kiris", "Bolge", "Station (m)", "Kombinasyon", "Kesit Adi",
            "bw (mm)", "h (mm)", "Phi (mm)", "s (mm)",
            "Etriye Kol Sayisi", "Dis Etriye Adedi", "Ciroz Adedi",
            "V2 Efektif Kol (etriye+2xDisEt+Ciroz)", "V2 (kN)",
            "Vc (kN)", "Vw (kN)", "Vr (kN)", "Vmax (kN)",
            "Kapasite OK", "Ust Sinir OK", "Asgari Donati OK",
            "Azami Aralik Siniri (mm)", "Aralik Sinir OK",
            "Onerilen Toplam Kol Sayisi", "Ciroz Asgari (Genislik Kurali)",
            "Govde Cap (mm)", "Govde Adet",
            "Govde Gerekli (mm2)", "Govde Verilen (mm2)", "Govde OK",
            "Genel Durum", "Kritiklik Orani (Ve/Vr)", "Vc = 0 (deprem)",
        };

        // DIKKAT: detay sayfasinda mantiksallar OK!/NOT OK!'e CEVRILMEZ -
        // o donusum yalnizca ozet sayfasinda var (shear_design.ozet_sayfasi).
        // Burada Python'un bool metni yazilir.
        static string Ok(bool v) => v ? "True" : "False";

        var satirlar = new List<string[]>(detay.Count);

        foreach (var r in detay)
        {
            satirlar.Add(new[]
            {
                r.Story, r.Beam, r.Zone, PyStr(r.Station), r.OutputCase, r.SectionProperty,
                PyStr(r.BwMm), PyStr(r.HMm), PyStr(r.PhiMm), PyStr(r.SMm),
                PyStr(r.EtriyeKolSayisi), PyStr(r.DisEtriyeAdedi), PyStr(r.CirozAdedi),
                PyStr(r.V2KolEfektif), PyStr(r.V2),
                PyStr(r.V2VcKN), PyStr(r.V2VwKN), PyStr(r.V2VrKN), PyStr(r.V2VmaxKN),
                Ok(r.V2KapasiteOk), Ok(r.V2UstSinirOk), Ok(r.V2AsgariDonatiOk),
                PyStr(r.V2SLimitMm), Ok(r.V2AralikUstSinirOk),
                PyStr(r.OnerilenKolSayisi), PyStr(r.CirozMinGerekli),
                PyStr(r.GovdeCapMm), PyStr(r.GovdeAdet),
                PyStr(r.GovdeGerekliMm2), PyStr(r.GovdeVerilenMm2), Ok(r.GovdeOk),
                r.Durum, PyStr(r.KritiklikOrani), Ok(r.VcSifir),
            });
        }

        YazCsv(path, kolon, satirlar);
        return path;
    }

    // ==================================================================
    //  yardimcilar
    // ==================================================================

    /// <summary>
    /// csv modulunun QUOTE_MINIMAL davranisi: alan icinde ayrac, tirnak,
    /// satir sonu varsa tirnaklanir; icerideki tirnak ikilenir.
    /// Satir sonu \r\n (Windows), dosya BOM'lu UTF-8.
    /// </summary>
    private static void YazCsv(string path, string[] kolon, List<string[]> satirlar)
    {
        var sb = new StringBuilder();

        sb.Append(string.Join(",", kolon.Select(Alan))).Append("\r\n");
        foreach (var s in satirlar)
            sb.Append(string.Join(",", s.Select(Alan))).Append("\r\n");

        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(true));
    }

    private static string Alan(string? v)
    {
        string s = v ?? "";
        if (s.IndexOf(',') < 0 && s.IndexOf('"') < 0 && s.IndexOf('\r') < 0 && s.IndexOf('\n') < 0)
            return s;
        return "\"" + s.Replace("\"", "\"\"") + "\"";
    }

    /// <summary>
    /// csv_out._s karsiligi: NaN -> bos hucre; tam degerli float -> tam sayi.
    /// </summary>
    private static string S(double v)
    {
        if (double.IsNaN(v)) return "";
        if (v == Math.Floor(v) && !double.IsInfinity(v)) return ((long)v).ToString(Ci);
        return PyStr(v);
    }

    /// <summary>Python str(float) - repr ile ayni (tam sayilar ".0" ile biter).</summary>
    private static string PyStr(double v)
    {
        if (double.IsNaN(v)) return "";
        if (double.IsPositiveInfinity(v)) return "inf";
        if (double.IsNegativeInfinity(v)) return "-inf";

        string s = v.ToString("R", Ci);
        if (s.IndexOf('.') < 0 && s.IndexOf('E') < 0 && s.IndexOf('e') < 0) s += ".0";
        return s.Replace("E+", "e+").Replace("E-", "e-");
    }
}
