using System.Globalization;
using System.Text;

namespace KirisDone.Core.Kalip;

/// <summary>
/// Bir ofisin kalip plani cizim duzeni.
///
/// Her buro kendi blok ve katman adlarini kullanir. Okuyucu bunlara SABIT
/// baglanirsa yalnizca tek bir ofisin planini okur. Bu yuzden adlar burada
/// tutuluyor: program dosyaya bakip kendi seziyor (<see cref="Sez"/>), tutmazsa
/// kullanici bir kere duzeltip kaydediyor.
///
/// Ornek plan (U2508D316) sezilen degerleri:
///   kiris etiketi blogu : "KIRIS ETIKET_ULK", oznitelikler ISIM / BOYUT
///   kolon etiketi blogu : "KOLON ETIKET_ULK", oznitelikler ISIM / BOYUT
///   kolon dis hatti     : "KOLON CIZGI DUZ_ULK", "KOLON CIZGI KESIK_ULK"
/// </summary>
public sealed class KalipProfili
{
    /// <summary>Kiris adini tasiyan blogun adi.</summary>
    public string KirisBlok = "";

    /// <summary>Kolon adini tasiyan blogun adi. Bos olabilir - her planda yok.</summary>
    public string KolonBlok = "";

    /// <summary>Ad ozniteliginin etiketi.</summary>
    public string IsimOzniteligi = "ISIM";

    /// <summary>Kesit/boyut ozniteliginin etiketi.</summary>
    public string BoyutOzniteligi = "BOYUT";

    /// <summary>Kolon dis hatlarinin bulundugu katmanlar.</summary>
    public List<string> KolonKatmanlari = new();

    /// <summary>Kiris kenar cizgilerinin bulundugu katmanlar.</summary>
    public List<string> KirisKatmanlari = new();

    /// <summary>
    /// Cizim birimi -> metre carpani. Kalip planlari genelde cm cizilir.
    /// Cakistirma bunu dogrulayacak; tutmuyorsa cakistirma reddedilir.
    /// </summary>
    public double BirimMetre = 0.01;

    public const string DosyaAdi = "kalip-profili.csv";

    /// <summary>
    /// Dosyaya bakip duzeni sezer. Ad ESLESMESI degil, YAPI eslemesi yapiyor:
    /// "hangi blok cok sayida ornekle geciyor ve icinde ad + boyut ozniteligi
    /// tasiyor" diye bakiyor. Boylece "KIRIS ETIKET_ULK" adini bilmeyen bir
    /// ofisin plani da okunabiliyor.
    /// </summary>
    public static KalipProfili Sez(IReadOnlyList<DxfVarlik> varliklar, out List<string> notlar)
    {
        notlar = new List<string>();
        var p = new KalipProfili();

        // --- adayi olan bloklar: ornek sayisi ve oznitelik etiketleri ---
        var blokSayisi = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var blokEtiketleri = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        foreach (var v in varliklar)
        {
            if (v.Tip != "INSERT" || v.Oznitelikler.Count == 0) continue;

            string ad = v.BlokAdi;
            blokSayisi[ad] = blokSayisi.GetValueOrDefault(ad) + 1;

            if (!blokEtiketleri.TryGetValue(ad, out var et))
                blokEtiketleri[ad] = et = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (var a in v.Oznitelikler)
                if (a.Str(2) is { Length: > 0 } e) et.Add(e);
        }

        // Ad ve boyut ozniteligini birlikte tasiyan bloklar
        var adaylar = blokSayisi.Keys
            .Where(a => blokEtiketleri[a].Any(IsimGibi) && blokEtiketleri[a].Any(BoyutGibi))
            .OrderByDescending(a => blokSayisi[a])
            .ToList();

        p.KirisBlok = adaylar.FirstOrDefault(a => Icerir(a, "KIRIS", "BEAM", "KIRIŞ")) ?? "";
        p.KolonBlok = adaylar.FirstOrDefault(a => Icerir(a, "KOLON", "COLUMN", "PERDE")) ?? "";

        // Ad ipucu yoksa en kalabalik blogu kiris etiketi say - planda kiris
        // her zaman kolondan coktur.
        if (p.KirisBlok.Length == 0 && adaylar.Count > 0)
        {
            p.KirisBlok = adaylar[0];
            notlar.Add($"Kiris etiketi blogu ADINDAN taninamadi; en kalabalik " +
                       $"etiketli blok secildi: '{p.KirisBlok}' ({blokSayisi[p.KirisBlok]} ornek). " +
                       "Yanlissa Kalip Ayarlari'ndan degistirin.");
        }

        if (p.KirisBlok.Length > 0)
        {
            var et = blokEtiketleri[p.KirisBlok];
            p.IsimOzniteligi = et.FirstOrDefault(IsimGibi) ?? "ISIM";
            p.BoyutOzniteligi = et.FirstOrDefault(BoyutGibi) ?? "BOYUT";
        }

        // --- kolon dis hatlari: KOLON gecen katmanlardaki kapali dortgenler ---
        var kapali = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var cizgi = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var v in varliklar)
        {
            string k = v.Katman;
            if (k.Length == 0) continue;

            if (v.Tip == "LWPOLYLINE" && v.Hepsi(10).Count == 4 && ((int)v.Say(70, 0) & 1) == 1)
                kapali[k] = kapali.GetValueOrDefault(k) + 1;
            else if (v.Tip == "LINE")
                cizgi[k] = cizgi.GetValueOrDefault(k) + 1;
        }

        p.KolonKatmanlari = kapali.Keys
            .Where(k => Icerir(k, "KOLON", "COLUMN", "PERDE"))
            .OrderByDescending(k => kapali[k]).ToList();

        p.KirisKatmanlari = cizgi.Keys
            .Where(k => Icerir(k, "KIRIS", "BEAM", "KIRIŞ"))
            .OrderByDescending(k => cizgi[k]).ToList();

        if (p.KolonKatmanlari.Count == 0)
            notlar.Add("Kolon dis hatlarini tasiyan katman bulunamadi. Kapali " +
                       "dortgen ariyorum; kolonlar bloga gomuluyse veya taramayla " +
                       "cizildiyse Kalip Ayarlari'ndan katmani gosterin.");

        if (p.KolonBlok.Length == 0)
            notlar.Add("Kolon adi tasiyan blok bulunamadi - mesnet adlari bos kalacak.");

        return p;
    }

    private static bool IsimGibi(string e)
        => Icerir(e, "ISIM", "İSİM", "AD", "NAME", "POZ");

    private static bool BoyutGibi(string e)
        => Icerir(e, "BOYUT", "KESIT", "KESİT", "SIZE", "OLCU", "ÖLÇÜ");

    private static bool Icerir(string s, params string[] parcalar)
        => parcalar.Any(p => s.Contains(p, StringComparison.OrdinalIgnoreCase));

    // ==================================================================
    //  kalicilik - kirdet ayarlari gibi duz CSV, elle de duzenlenebilsin
    // ==================================================================

    public void Kaydet(string yol)
    {
        var sb = new StringBuilder();
        sb.Append("anahtar,deger\r\n");
        sb.Append("kiris_blok,").Append(Kacir(KirisBlok)).Append("\r\n");
        sb.Append("kolon_blok,").Append(Kacir(KolonBlok)).Append("\r\n");
        sb.Append("isim_ozniteligi,").Append(Kacir(IsimOzniteligi)).Append("\r\n");
        sb.Append("boyut_ozniteligi,").Append(Kacir(BoyutOzniteligi)).Append("\r\n");
        sb.Append("birim_metre,").Append(BirimMetre.ToString("0.######", CultureInfo.InvariantCulture)).Append("\r\n");

        foreach (string k in KolonKatmanlari) sb.Append("kolon_katmani,").Append(Kacir(k)).Append("\r\n");
        foreach (string k in KirisKatmanlari) sb.Append("kiris_katmani,").Append(Kacir(k)).Append("\r\n");

        File.WriteAllText(yol, sb.ToString(), new UTF8Encoding(true));
    }

    public static KalipProfili? Yukle(string yol)
    {
        if (!File.Exists(yol)) return null;

        var p = new KalipProfili();

        foreach (string satir in File.ReadAllLines(yol))
        {
            var h = Bol(satir);
            if (h.Count < 2) continue;

            switch (h[0])
            {
                case "kiris_blok": p.KirisBlok = h[1]; break;
                case "kolon_blok": p.KolonBlok = h[1]; break;
                case "isim_ozniteligi": p.IsimOzniteligi = h[1]; break;
                case "boyut_ozniteligi": p.BoyutOzniteligi = h[1]; break;
                case "kolon_katmani": p.KolonKatmanlari.Add(h[1]); break;
                case "kiris_katmani": p.KirisKatmanlari.Add(h[1]); break;
                case "birim_metre":
                    if (double.TryParse(h[1], NumberStyles.Float,
                                        CultureInfo.InvariantCulture, out double b) && b > 0)
                        p.BirimMetre = b;
                    break;
            }
        }

        return p.KirisBlok.Length > 0 ? p : null;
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
