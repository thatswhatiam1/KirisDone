using KirisDone.Core.Design;
using KirisDone.Core.Model;

namespace KirisDone.Core.Shear;

/// <summary>
/// TBDY 7.4.5.3 ölçüsü (2026-12-27): bir istasyonda YALNIZ depremden gelen kesme, depremli
/// durumdaki toplam kesmenin yarısını (<see cref="Yonetmelik.VcSifirDepremPayi"/>) aşıyor mu?
/// Aşıyorsa sarılma bölgesinde Vc = 0 alınır.
///
/// Deprem kesmesi tabloda ayrı yazmaz; iki yoldan çıkarılır, biri "evet" derse yeter:
///   1) ± çift: aynı istasyondaki kesme satırlarının (Max/Min ya da E+/E-) yarı farkı VE, ortası Vg'dir.
///   2) Tek yönlü kombinasyon: en büyük |V| ile düşey yük kombinasyonunun farkı.
/// Düşey yük kombinasyonu seçilmemişse ya da kiriş orada yoksa pay BİLİNMEZ; sessizce Vc saymak
/// yerine güvenli taraf (Vc = 0) alınır.
/// </summary>
public sealed class DepremPayi
{
    private readonly record struct Yer(string Story, string Beam, long Istasyon, int Eleman);
    private readonly record struct Aralik(double Min, double Max);

    private readonly Dictionary<Yer, Aralik> _kesme;
    private readonly Dictionary<Yer, Aralik> _dusey;
    private readonly double _esik;

    private DepremPayi(Dictionary<Yer, Aralik> kesme, Dictionary<Yer, Aralik> dusey, double esik)
        => (_kesme, _dusey, _esik) = (kesme, dusey, esik);

    /// <param name="kesme">Kesme tasarımının kuvvet satırları (D'li kombinasyonlar), TABLO SIRASIYLA.</param>
    /// <param name="tumu">Düşey yük kombinasyonunun da içinde olduğu tablo.</param>
    public static DepremPayi Kur(IReadOnlyList<ForceRow> kesme, IReadOnlyList<ForceRow>? tumu,
                                 string? duseyKombinasyon, double esik)
    {
        var ad = Capacity.KombinasyonKumesi(duseyKombinasyon);
        var dusey = tumu == null || ad.Count == 0
            ? new Dictionary<Yer, Aralik>()
            : Topla(tumu.Where(f => ad.Contains(f.OutputCase.Trim())));
        return new DepremPayi(Topla(kesme), dusey, esik);
    }

    /// <summary>
    /// Sarılma bölgesindeki bu kuvvet satırında deprem kesmesi baskın mı? Eleman sınırında aynı
    /// istasyonda iki elemanın satırı bulunur; satırın hangisine ait olduğu V2'sinden anlaşılır.
    /// </summary>
    public bool Baskin(string story, string beam, double station, double v2)
    {
        bool bulundu = false;
        for (int k = 0; ; k++)
        {
            var yer = new Yer(story, beam, Anahtar(station), k);
            if (!_kesme.TryGetValue(yer, out var a)) break;
            if (v2 < a.Min - 1e-9 || v2 > a.Max + 1e-9) continue;
            bulundu = true;
            if (Baskin(yer, a)) return true;
        }
        return !bulundu;      // satır tanınmadı: pay bilinmiyor, güvenli taraf
    }

    /// <summary>Bu satırda Vc sıfır alınacak mı? Yönetmelik, bölge ve deprem payı birlikte.</summary>
    public static bool VcSifirMi(Yonetmelik yn, bool sarilma, ForceRow f, DepremPayi? pay)
        => sarilma && yn.DepremdeVcSifir
           && (yn.VcSifirDepremPayi <= 0 || pay == null || pay.Baskin(f.Story, f.Beam, f.Station, f.V2));

    private bool Baskin(Yer yer, Aralik a)
    {
        double ve = (a.Max - a.Min) / 2.0, vg = Math.Abs(a.Max + a.Min) / 2.0;
        if (ve > _esik * (ve + vg) + 1e-9) return true;

        if (!_dusey.TryGetValue(yer, out var g) &&
            !_dusey.TryGetValue(yer with { Eleman = 0 }, out g)) return true;

        // Yalnız depremin kesmeyi BÜYÜTTÜĞÜ yön: düşey 1.4G+1.6Q seçilmişse |V| ondan küçük
        // kalabilir, bu fark deprem değildir.
        double v = Math.Abs(a.Max) >= Math.Abs(a.Min) ? a.Max : a.Min;
        double dusey = v >= 0 ? g.Min : -g.Max;
        return Math.Abs(v) - dusey > _esik * Math.Abs(v) + 1e-9;
    }

    private static long Anahtar(double station) => (long)Math.Round(station * 1e4);

    /// <summary>
    /// İstasyon başına V2 aralığı. ETABS bir kombinasyonun satırlarını istasyon sırasıyla yazar;
    /// eleman sınırında istasyon TEKRAR eder (iki eleman), Max'tan Min'e geçerken GERİ döner.
    /// </summary>
    private static Dictionary<Yer, Aralik> Topla(IEnumerable<ForceRow> satirlar)
    {
        var sonuc = new Dictionary<Yer, Aralik>();
        var son = new Dictionary<(string, string, string), (long Istasyon, int Eleman)>();
        foreach (var f in satirlar)
        {
            var seri = (f.Story, f.Beam, f.OutputCase);
            long x = Anahtar(f.Station);
            int k = son.TryGetValue(seri, out var s) && s.Istasyon == x ? s.Eleman + 1 : 0;
            son[seri] = (x, k);

            var yer = new Yer(f.Story, f.Beam, x, k);
            sonuc[yer] = sonuc.TryGetValue(yer, out var a)
                ? new Aralik(Math.Min(a.Min, f.V2), Math.Max(a.Max, f.V2))
                : new Aralik(f.V2, f.V2);
        }
        return sonuc;
    }
}
