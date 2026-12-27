using KirisDone.Core.Design;
using KirisDone.Core.Model;

namespace KirisDone.Core.Io;

/// <summary>
/// Modelde GERÇEKTEN bulunan kiriş kesit genişlikleri.
///
/// Ayarlar sayfasındaki "izin verilen adet" kuralları bu listeden seçilir.
/// Kullanıcı elle bir aralık yazmadığı için çakışma ya da boşluk olamaz;
/// yazdığı genişlik projede vardır, olmayan bir genişliğe kural yazarsa
/// arayüz bunu ayrıca söyler.
/// </summary>
public static class KesitTarama
{
    /// <summary>
    /// Kesit adlarından çözülebilen genişlikler (cm), küçükten büyüğe.
    ///
    /// Ölçü, tasarımla AYNI yoldan çözülür: önce ETABS'in kesit tanım
    /// tablosu, sonra ad ayrıştırması (bkz. KesitOlcusu). Kesit adı iki
    /// kaynaktan toplanır: eğilme zarfı ve atanmış kesit özelliği.
    /// Böylece buradaki liste kirişlerin gerçekten alacağı genişlikleri
    /// verir.
    /// </summary>
    public static List<double> GenislikleriBul(EtabsTables t)
    {
        var adlar = new HashSet<string>(StringComparer.Ordinal);

        // Atanmış kesit tablosu YALNIZCA zarfta kesit adı boş kalan
        // kirişler için yedektir - tasarımdaki sıranın aynısı (bkz. Prepare).
        // Kolon ve perde kesitleri böylece kiriş genişliği listesine girmez.
        var eksikKiris = new HashSet<(string, string)>();

        foreach (var f in t.Flex)
        {
            if (f.Section.Length > 0) adlar.Add(f.Section);
            else eksikKiris.Add((f.Story, f.Beam));
        }

        foreach (var s in t.Sections)
        {
            if (t.Flex.Count > 0 && !eksikKiris.Contains((s.Story, s.Beam))) continue;
            if (s.SectionProperty.Length > 0) adlar.Add(s.SectionProperty);
        }

        var genislik = new SortedSet<double>();

        foreach (string ad in adlar)
        {
            double bw = KesitOlcusu.Genislik(ad, t.FrameSections);
            if (double.IsNaN(bw) || bw <= 0) continue;

            // mm -> cm, 0.1 cm'e yuvarlanır: aynı kesit iki farklı ondalıkla
            // iki ayrı satır gibi görünmesin.
            genislik.Add(Py.Round(bw / 10.0, 1));
        }

        return genislik.ToList();
    }
}
