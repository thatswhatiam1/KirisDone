using System.Globalization;

namespace KirisDone.Core.Model;

/// <summary>
/// 3. sekmedeki <see cref="Ayarlar"/> ile <see cref="Profil"/> arasindaki
/// kopru.
///
/// Arayuzden BAGIMSIZ tutuldu ki sinama pencere acmadan gidis-donus
/// yapabilsin. Kural her anahtarda ayni: dosyada yoksa programin o anki
/// varsayilani gecerlidir.
/// </summary>
public static class ProfilAyar
{
    public const string OnEk = "ayar.";

    public static void Yaz(Profil p, Ayarlar a)
    {
        p.Yaz(OnEk + "montaj_tabani_acik", a.MontajTabaniAcik);
        p.Yaz(OnEk + "montaj_adetleri", KuralYaz(a.MontajAdetleri));

        p.Yaz(OnEk + "uc_kesitli_cozum", a.UcKesitliCozum);
        p.Yaz(OnEk + "montaj_alt_esit", a.MontajAltEsit);
        p.Yaz(OnEk + "alt_ust_adet_farki", a.AltUstAdetFarkiEnCok);
        p.Yaz(OnEk + "ikinci_sira_yasak", a.IkinciSiraYasak);
        p.Yaz(OnEk + "adet_cift_olsun", a.AdetCiftOlsun);
        p.Yaz(OnEk + "alt_donati_surekli", a.AltDonatiSurekli);
        p.Yaz(OnEk + "montaj_surekli", a.MontajSurekli);

        p.Yaz(OnEk + "ciroz_tablosu_acik", a.CirozTablosuAcik);
        p.Yaz(OnEk + "ciroz_tablosu", CirozYaz(a.CirozTablosu));

        p.Yaz(OnEk + "sarilma_araligi_otomatik", a.SarilmaAraligiOtomatik);
        p.Yaz(OnEk + "sarilma_aralik_adimi", a.SarilmaAralikAdimiMm);

        p.Yaz(OnEk + "ilave_az_adet_tercihi", a.IlaveAzAdetTercihi);
        p.Yaz(OnEk + "ilave_az_adet_toleransi", a.IlaveAzAdetToleransi);
        p.Yaz(OnEk + "dikey_kol_aralik_en_cok", a.DikeyKolAralikEnCokMm);
        p.Yaz(OnEk + "kolon_yan_aralik", a.KolonYanAralikMm);
        p.Yaz(OnEk + "en_az_bir_ic_etriye", a.EnAzBirIcEtriye);

        p.Yaz(OnEk + "puanli_secim", a.PuanliSecim);
        p.Yaz(OnEk + "puan_profili", a.PuanProfili);
        p.Yaz(OnEk + "puan_gelismis", a.PuanGelismis);
        p.Yaz(OnEk + "cizimde_label", a.CizimdeLabel);
        p.Yaz(OnEk + "puan_metraj", a.PuanMetraj);
        p.Yaz(OnEk + "puan_yerlesim", a.PuanYerlesim);
        p.Yaz(OnEk + "puan_rahatlik", a.PuanRahatlik);
        p.Yaz(OnEk + "puan_uygulama", a.PuanUygulama);
    }

    /// <summary>
    /// Profildeki ayarlari okur. Anahtari bulunmayan her alan
    /// <paramref name="varsayilan"/>'daki degerini korur; varsayilan
    /// verilmezse programin kendi varsayilanlari kullanilir.
    /// </summary>
    public static Ayarlar Oku(Profil p, Ayarlar? varsayilan = null)
    {
        var v = varsayilan ?? new Ayarlar();

        var a = new Ayarlar
        {
            MontajTabaniAcik = p.Oku(OnEk + "montaj_tabani_acik", v.MontajTabaniAcik),
            UcKesitliCozum = p.Oku(OnEk + "uc_kesitli_cozum", v.UcKesitliCozum),
            MontajAltEsit = p.Oku(OnEk + "montaj_alt_esit", v.MontajAltEsit),
            AltUstAdetFarkiEnCok = p.Oku(OnEk + "alt_ust_adet_farki", v.AltUstAdetFarkiEnCok),
            IkinciSiraYasak = p.Oku(OnEk + "ikinci_sira_yasak", v.IkinciSiraYasak),
            AdetCiftOlsun = p.Oku(OnEk + "adet_cift_olsun", v.AdetCiftOlsun),
            AltDonatiSurekli = p.Oku(OnEk + "alt_donati_surekli", v.AltDonatiSurekli),
            MontajSurekli = p.Oku(OnEk + "montaj_surekli", v.MontajSurekli),
            CirozTablosuAcik = p.Oku(OnEk + "ciroz_tablosu_acik", v.CirozTablosuAcik),
            SarilmaAraligiOtomatik =
                p.Oku(OnEk + "sarilma_araligi_otomatik", v.SarilmaAraligiOtomatik),
            SarilmaAralikAdimiMm =
                p.Oku(OnEk + "sarilma_aralik_adimi", v.SarilmaAralikAdimiMm),
            IlaveAzAdetTercihi = p.Oku(OnEk + "ilave_az_adet_tercihi", v.IlaveAzAdetTercihi),
            IlaveAzAdetToleransi =
                p.Oku(OnEk + "ilave_az_adet_toleransi", v.IlaveAzAdetToleransi),
            DikeyKolAralikEnCokMm =
                p.Oku(OnEk + "dikey_kol_aralik_en_cok", v.DikeyKolAralikEnCokMm),
            KolonYanAralikMm = p.Oku(OnEk + "kolon_yan_aralik", v.KolonYanAralikMm),
            EnAzBirIcEtriye = p.Oku(OnEk + "en_az_bir_ic_etriye", v.EnAzBirIcEtriye),
            PuanliSecim = p.Oku(OnEk + "puanli_secim", v.PuanliSecim),
            PuanProfili = p.Oku(OnEk + "puan_profili", v.PuanProfili),
            PuanGelismis = p.Oku(OnEk + "puan_gelismis", v.PuanGelismis),
            CizimdeLabel = p.Oku(OnEk + "cizimde_label", v.CizimdeLabel),
            PuanMetraj = p.Oku(OnEk + "puan_metraj", v.PuanMetraj),
            PuanYerlesim = p.Oku(OnEk + "puan_yerlesim", v.PuanYerlesim),
            PuanRahatlik = p.Oku(OnEk + "puan_rahatlik", v.PuanRahatlik),
            PuanUygulama = p.Oku(OnEk + "puan_uygulama", v.PuanUygulama),
        };

        // Tablolar: anahtar YOKSA varsayilan tablo durur. Anahtar VARSA -
        // bos olsa bile - kullanicinin yazdigi sey gecerlidir.
        //
        // ESKI BICIM: 2026-09-12'den once tablo "20-35:4" gibi BANT
        // yaziyordu. O profiller hala aciliyor; bantlar 5 cm adimla tam
        // genisliklere aciliyor, boylece kullanici ayarini kaybetmiyor.
        a.MontajAdetleri = p.Var(OnEk + "montaj_adetleri")
            ? KuralOku(p.Oku(OnEk + "montaj_adetleri", ""))
            : p.Var(OnEk + "montaj_tablosu")
                ? EskiBanttanCevir(p.Oku(OnEk + "montaj_tablosu", ""))
                : v.MontajAdetleri;
        if (p.Var(OnEk + "montaj_adetleri") && p.Var(OnEk + "montaj_tablosu"))
            a.YokSayilanEskiTablo = p.Oku(OnEk + "montaj_tablosu", "");

        a.CirozTablosu = p.Var(OnEk + "ciroz_tablosu")
            ? CirozOku(p.Oku(OnEk + "ciroz_tablosu", ""))
            : v.CirozTablosu;

        return a;
    }

    // ==================================================================
    //  tablolar - "20-35:4 | 35-50:6"
    // ==================================================================

    private static string KuralYaz(IEnumerable<MontajAdetKurali> kurallar)
        => string.Join(" | ", kurallar.Select(k => $"{S(k.BwCm)}:{k.Adet}"));

    private static List<MontajAdetKurali> KuralOku(string metin)
    {
        var liste = new List<MontajAdetKurali>();

        foreach (string parca in metin.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            int iki = parca.IndexOf(':');
            if (iki <= 0) continue;

            if (!Say(parca[..iki], out double bw)) continue;
            if (!Say(parca[(iki + 1)..], out double adet)) continue;
            if (bw <= 0) continue;

            liste.Add(new MontajAdetKurali { BwCm = bw, Adet = (int)Math.Round(adet) });
        }

        return liste;
    }

    /// <summary>Eski bant bicimi ("20-35:4") - 5 cm adimla tam genisliklere.</summary>
    private static List<MontajAdetKurali> EskiBanttanCevir(string metin)
    {
        var liste = new List<MontajAdetKurali>();

        foreach (string parca in metin.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            int iki = parca.IndexOf(':');
            if (iki <= 0) continue;

            var aralik = parca[..iki].Split('-', StringSplitOptions.RemoveEmptyEntries);
            if (aralik.Length != 2) continue;

            if (!Say(aralik[0], out double alt)) continue;
            if (!Say(aralik[1], out double ust)) continue;
            if (!Say(parca[(iki + 1)..], out double adet)) continue;
            if (ust <= alt) continue;

            // Bandin UST ucu eskiden HARICTI - oyle kalsin.
            for (double bw = Math.Ceiling(alt / 5.0) * 5.0; bw < ust - 1e-9; bw += 5.0)
                liste.Add(new MontajAdetKurali { BwCm = bw, Adet = (int)Math.Round(adet) });
        }

        return liste;
    }

    private static string CirozYaz(IEnumerable<CirozBandi> bantlar)
        => string.Join(" | ", bantlar.Select(b => $"{S(b.BwCm)}:{b.Adet}"));

    private static List<CirozBandi> CirozOku(string metin)
    {
        var liste = new List<CirozBandi>();

        foreach (string parca in metin.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            int iki = parca.IndexOf(':');
            if (iki <= 0) continue;

            if (!Say(parca[..iki], out double bw)) continue;
            if (!Say(parca[(iki + 1)..], out double adet)) continue;

            liste.Add(new CirozBandi { BwCm = bw, Adet = (int)Math.Round(adet) });
        }

        return liste;
    }

    private static string S(double v)
        => v.ToString("0.######", CultureInfo.InvariantCulture);

    private static bool Say(string s, out double v)
        => double.TryParse(s.Trim().Replace(',', '.'), NumberStyles.Float,
                           CultureInfo.InvariantCulture, out v);
}
