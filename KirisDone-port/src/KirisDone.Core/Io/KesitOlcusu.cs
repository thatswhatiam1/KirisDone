namespace KirisDone.Core.Io;

/// <summary>Bir kesitin ölçüsü ve bu ölçünün NEREDEN geldiği.</summary>
public readonly record struct KesitOlcu(double BwMm, double HMm, bool TablodanMi)
{
    public bool Cozuldu => !double.IsNaN(BwMm) && !double.IsNaN(HMm);

    public static readonly KesitOlcu Yok = new(double.NaN, double.NaN, false);
}

/// <summary>
/// Kesit ölçüsünün TEK kaynağı.
///
/// Kullanıcı kuralı (2026-09-12): "kaynağımız isim olmamalı, kaynağımız
/// section'dan okumalı yani ETABS nasıl okuyorsa biz de öyle okumalıyız,
/// yazılımın her yerinde geçerli bu."
///
/// Sıra:
///   1. ETABS'in KESİT TANIM tablosundaki gerçek ölçüler (t2 / t3 / tw).
///   2. Tabloda yoksa kesit ADINDAN ayrıştırma ("B40X60").
///
/// İkincisi bir yedektir, tercih değil. Eski bir export'ta tanım tablosu
/// bulunmayabiliyor; o zaman program eskisi gibi çalışır ama bunu UYARI
/// olarak söyler, sessizce isme düşmez.
/// </summary>
public static class KesitOlcusu
{
    public static KesitOlcu Coz(
        string? ad, IReadOnlyDictionary<string, KesitOlcu>? tanimlar)
    {
        string anahtar = (ad ?? "").Trim();

        if (anahtar.Length > 0 && tanimlar != null
            && tanimlar.TryGetValue(anahtar, out var o) && o.Cozuldu)
            return o;

        var (bw, h) = SectionName.Parse(anahtar);
        return new KesitOlcu(bw, h, false);
    }

    /// <summary>Kısayol: yalnız genişlik (mm).</summary>
    public static double Genislik(string? ad, IReadOnlyDictionary<string, KesitOlcu>? tanimlar)
        => Coz(ad, tanimlar).BwMm;
}
