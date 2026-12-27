using System.Text.RegularExpressions;

namespace KirisDone.Core.Design;

/// <summary>Bir uyarinin onemi: kirmizi / turuncu / gri.</summary>
public enum BayrakSeviye { Kritik = 0, Degisiklik = 1, Bilgi = 2 }

/// <summary>Kisa uyari maddesi; Tam = bayragin kendi metni (ipucunda gosterilir).</summary>
public readonly record struct BayrakMaddesi(BayrakSeviye Seviye, string Kisa, string Tam);

/// <summary>
/// Bayrak metnini (DoneRow.Flags) KISA, takip edilebilir maddelere cevirir (2026-11-06).
///
/// Kullanici: "uyarilar takip edilemiyor, basit oz bicimde olmali". Bayrak metinleri hesap
/// gunlugu gibi uzun; ekranda her uyari tek satir, onem sirasina gore, ayrinti ipucunda.
/// Bayrak metinleri DEGISMEZ (Excel ve sinamalar onlara bakiyor); bu yalniz gorunum.
/// </summary>
public static class BayrakOzeti
{
    public static List<BayrakMaddesi> Ozetle(string? flags)
    {
        var sonuc = new List<BayrakMaddesi>();
        foreach (var tam in Parcala(flags ?? ""))
        {
            var (sev, kisa) = Cevir(tam);
            if (kisa.Length == 0) continue;
            if (sonuc.Any(m => m.Kisa == kisa)) continue;
            sonuc.Add(new BayrakMaddesi(sev, kisa, tam));
        }
        return sonuc.OrderBy(m => m.Seviye).ToList();
    }

    /// <summary>
    /// "; " ve " | " ile ayrilmis bayraklari ayirir. Bir parca BUYUK harfle baslamiyorsa (ornegin
    /// puanli secimin "| 2. 10Ø14 ..." adaylari, kolon gibi notlari) oncekine eklenir.
    /// </summary>
    public static List<string> Parcala(string flags)
    {
        var parcalar = Regex.Split(flags, @"\s*(?:;|\|)\s+");
        var liste = new List<string>();
        foreach (var p in parcalar.Select(x => x.Trim()).Where(x => x.Length > 0))
        {
            bool yeni = Regex.IsMatch(p, @"^[A-ZÇĞİÖŞÜ][A-ZÇĞİÖŞÜ0-9 ]{2,}");
            if (yeni || liste.Count == 0) liste.Add(p);
            else liste[^1] += " | " + p;
        }
        return liste;
    }

    private static readonly string[] KritikKelime =
    {
        "ETABS ALTINDA", "SIGMIYOR", "YETERSIZ", "UYGULANMADI", "DELINDI", "ASILDI", "NOT OK",
        "YETMIYOR", "DONATISIZ", "GEVREK",
    };

    private static (BayrakSeviye, string) Cevir(string t)
    {
        Match m;
        string D(string s) => s.Replace("O", "Ø");   // 4O25 -> 4Ø25 (yalniz cap kaliplarinda kullan)

        if ((m = Regex.Match(t, @"^PUANLI SECIM \((\d+) aday\): secilen (\S+) = (\d+)")).Success)
            return (BayrakSeviye.Bilgi, $"Puanlı seçim: {m.Groups[2].Value} ({m.Groups[3].Value} puan, {m.Groups[1].Value} aday)");

        if ((m = Regex.Match(t, @"^MONTAJ KALINLASTIRILDI - (\d+O\d+) ile .*?, (\d+O\d+) ile ilave")).Success)
            return (BayrakSeviye.Degisiklik, $"Montaj kalınlaştı: {D(m.Groups[1].Value)} → {D(m.Groups[2].Value)} (ilave tek sıraya sığsın)");
        if ((m = Regex.Match(t, @"^MONTAJ KALINLASTIRILDI - (\d+O\d+) ile mesnet ilavesi kesite yerlesmiyordu, (\d+O\d+)")).Success)
            return (BayrakSeviye.Degisiklik, $"Montaj kalınlaştı: {D(m.Groups[1].Value)} → {D(m.Groups[2].Value)} (ilave sığmıyordu)");
        if (t.StartsWith("MONTAJ KALINLASTIRILDI"))
            return (BayrakSeviye.Degisiklik, "Montaj kalınlaştı: komşu kirişle ortak ilave sığsın");

        if ((m = Regex.Match(t, @"^(MONTAJ|ALT DONATI) DIZIDEN - (\S+) \((\S+) kirisinden; kendi secimi (\S+) idi")).Success)
            return (BayrakSeviye.Degisiklik,
                $"{(m.Groups[1].Value == "MONTAJ" ? "Montaj" : "Alt")} sürekli kiriş dizisinden: {m.Groups[4].Value} → {m.Groups[2].Value} ({m.Groups[3].Value})");
        if ((m = Regex.Match(t, @"^(MONTAJ|ALT DONATI) DIZIDEN - (\S+)")).Success)
            return (BayrakSeviye.Degisiklik, $"{(m.Groups[1].Value == "MONTAJ" ? "Montaj" : "Alt")} sürekli kiriş dizisinden: {m.Groups[2].Value}");

        if ((m = Regex.Match(t, @"^SECIMDEN SONRA DEGISTI - (.+?) \(")).Success)
            return (BayrakSeviye.Degisiklik, "Son hal: " + m.Groups[1].Value.Replace("->", "→"));

        if ((m = Regex.Match(t, @"^BILGI - kapasite kesmesi Ve=(\d+) kN.*?\(Vr=(\d+) kN\) yine de YETERLI")).Success)
            return (BayrakSeviye.Bilgi, $"Kesme yeterli: kapasite Ve {m.Groups[1].Value} kN ≤ Vr {m.Groups[2].Value} kN");
        if (t.StartsWith("KAPASITE KESMESI: dusey yuk kombinasyonu secilmedi"))
            return (BayrakSeviye.Bilgi, "Kesme: düşey yük kombinasyonu seçilmedi (Vdy = 0, yalnız bilgi)");

        if ((m = Regex.Match(t, @"^KOLON GIBI - N/\(Ac fck\) = (\S+) \((\w+)\).*?yan yuz (\d+)\+(\d+) Ø(\d+), sarilma Ø(\d+)/(\S+) cm")).Success)
            return (BayrakSeviye.Degisiklik,
                $"Kolon gibi kiriş: N/(Ac·fck) {m.Groups[1].Value} ({(m.Groups[2].Value == "cekme" ? "çekme" : "basınç")}); " +
                $"yan yüz {m.Groups[3].Value}+{m.Groups[4].Value}Ø{m.Groups[5].Value}, etriye Ø{m.Groups[6].Value}/{m.Groups[7].Value}" +
                (Regex.Match(t, @"P-M3 orani (\S+)") is { Success: true } pm ? $", P–M3 {pm.Groups[1].Value}" : ""));

        if ((m = Regex.Match(t, @"^P-M3 YETERSIZ - P-M3 orani (\S+) \((\w+): N=(\S+) kN, M=(\S+) kNm")).Success)
            return (BayrakSeviye.Kritik,
                $"P–M3 yetersiz: oran {m.Groups[1].Value} ({m.Groups[2].Value}: N {m.Groups[3].Value} kN, M {m.Groups[4].Value} kNm)");

        if ((m = Regex.Match(t, @"^ELLE SECILDI")).Success)
            return (BayrakSeviye.Degisiklik, "Elle seçildi (Done düzenle)");
        if ((m = Regex.Match(t, @"^ELLE ADET DEGISTI: (\S+) -> (\S+)")).Success)
            return (BayrakSeviye.Degisiklik, $"Elle adet değişti: {m.Groups[1].Value} → {m.Groups[2].Value} (etriye kollarını gözden geçirin)");
        if (t.StartsWith("ELLE SECIM ETKISI"))
            return (BayrakSeviye.Degisiklik, "Komşudaki elle seçim bu kirişi değiştirdi");

        if ((m = Regex.Match(t, @"^ETABS ALTINDA - (.+?)(?: \(|$)")).Success)
            return (BayrakSeviye.Kritik, "ETABS altında: " + m.Groups[1].Value);

        if ((m = Regex.Match(t, @"^CIROZ KESMEDEN GELDI - (\d+) adet \(genislik kurali (\d+) derdi\)")).Success)
            return (BayrakSeviye.Bilgi, $"Çiroz kesmeden: {m.Groups[1].Value} (genişlik kuralı {m.Groups[2].Value})");
        if ((m = Regex.Match(t, @"^(MONTAJ|ALT DONATI) IKI SIRA")).Success)
            return (BayrakSeviye.Bilgi, $"{(m.Groups[1].Value == "MONTAJ" ? "Montaj" : "Alt donatı")} iki sıra");
        if ((m = Regex.Match(t, @"^([IJ]) UCUNA BASKA KIRIS BAGLANMIYOR")).Success)
            return (BayrakSeviye.Bilgi, $"{m.Groups[1].Value} ucu boşta: konsol / serbest uç olabilir");
        if ((m = Regex.Match(t, @"^KESME: etriye araligi s=(\d+) mm > azami (\d+) mm \((\w)")).Success)
            return (BayrakSeviye.Kritik, $"Kesme: etriye aralığı {m.Groups[1].Value} mm > azami {m.Groups[2].Value} mm ({m.Groups[3].Value} bölgesi)");
        if ((m = Regex.Match(t, @"^KESME: Vmax ASILDI \((\w) bolgesi, Ve=(\d+) kN > Vmax=(\d+) kN")).Success)
            return (BayrakSeviye.Kritik, $"Kesit yetersiz (kesme): Ve {m.Groups[2].Value} > Vmax {m.Groups[3].Value} kN ({m.Groups[1].Value})");
        if (t.StartsWith("DERIN KIRIS OLABILIR"))
            return (BayrakSeviye.Bilgi, "Derin kiriş olabilir (ln < 5d) - TS500 8.5'e bakın");
        if (t.StartsWith("KISA KIRIS"))
            return (BayrakSeviye.Bilgi, "Kısa kiriş: gövde donatısı %30 kuralıyla büyütüldü");
        if ((m = Regex.Match(t, @"^MESNET ALTI DONATISI YETERSIZ.*? - (\S+) cm2 < (\S+) cm2")).Success)
            return (BayrakSeviye.Kritik, $"Mesnet altı yetersiz: {m.Groups[1].Value} < {m.Groups[2].Value} cm² (üstün yarısı)");

        if ((m = Regex.Match(t, @"^MONTAJ/ALT SIGMIYOR - (montaj|alt) (\S+) cm2 > sigan en cok (\S+) = (\S+) cm2")).Success)
            return (BayrakSeviye.Kritik,
                $"Kesit yetersiz: {m.Groups[1].Value} {m.Groups[2].Value} cm² > sığan en çok {m.Groups[3].Value} = {m.Groups[4].Value} cm² - donatı konmadı");
        if ((m = Regex.Match(t, @"^SUREKLI UST DONATI YETERSIZ \((?:ayar orani (\S+)|mesnet ustunun dortte biri sart)\) - (\S+) cm2 < (\S+) cm2")).Success)
            return (BayrakSeviye.Kritik,
                $"Sürekli üst (montaj) az: {m.Groups[2].Value} < {m.Groups[3].Value} cm² ({(m.Groups[1].Success ? "ayar oranı " + m.Groups[1].Value : "mesnet üstünün 1/4'ü")})");
        if (t.StartsWith("MONTAJ/ALT SIGMIYOR"))
            return (BayrakSeviye.Kritik, "Montaj/alt kesite sığmıyor - donatı konmadı (ayrıntı ipucunda)");
        if (t.StartsWith("IKINCI SIRA YASAGI DELINDI"))
            return (BayrakSeviye.Kritik, "İkinci sıra yasağı delindi: " + Kisalt(t[(t.IndexOf(" - ") + 3)..], 70));

        if ((m = Regex.Match(t, @"^MESNET USTU (\d) SIRA")).Success)
            return (BayrakSeviye.Bilgi, $"Mesnet üstü {m.Groups[1].Value} sıra (montaj + ilave tek sıraya sığmıyor)");

        // genel: bas kismi (ilk " - " ya da ":" oncesi) + kisa devami
        var sev = KritikKelime.Any(k => t.Contains(k)) || t.Contains("> azami") ? BayrakSeviye.Kritik
                : Regex.IsMatch(t, @"^(BILGI|NOT|KAPASITE)") ? BayrakSeviye.Bilgi
                : BayrakSeviye.Degisiklik;
        return (sev, Kisalt(Duzelt(t), 90));
    }

    /// <summary>"MONTAJ ADEDI YUKSELTILDI - ..." -> "Montaj adedi yukseltildi - ...".</summary>
    private static string Duzelt(string t)
    {
        var m = Regex.Match(t, @"^([A-Z0-9 ()/]+?)(\s*[-:]\s+|$)");
        if (!m.Success || m.Groups[1].Value.Length < 4) return t;
        string bas = m.Groups[1].Value.Trim();
        string kucuk = char.ToUpperInvariant(bas[0]) + bas[1..].ToLowerInvariant();
        return kucuk + (m.Groups[2].Value.Length > 0 ? ": " : "") + t[m.Length..];
    }

    private static string Kisalt(string s, int n) => s.Length <= n ? s : s[..(n - 1)] + "…";
}
