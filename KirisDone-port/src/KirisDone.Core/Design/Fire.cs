using KirisDone.Core.Model;

namespace KirisDone.Core.Design;

/// <summary>Bir cap icin 12 m stoktan kesim sonucu.</summary>
public sealed class FireSatiri
{
    public int Cap;
    public int CubukSayisi;        // kesilecek parca adedi
    public double IhtiyacM;        // net gereken toplam boy
    public int StokBoyAdedi;       // kac tane 12 m boy gerekti
    public double KullanilanM;     // StokBoyAdedi * 12
    public double FireM;
    public double FireOrani;       // 0..1
    public double FireKg;
}

/// <summary>
/// 12 m stok boyundan kesim ve FIRE hesabi.
///
/// Program cubuklari 12 m'ye gore boluyor ama artan parcayi hic gormuyordu;
/// gercek maliyetin onemli kismi orada. Klasik kesim-stok problemi:
/// azalan siraya diz, her parcayi sigdigi ILK boya koy (first-fit-decreasing).
/// Optimum degil ama ona cok yakin ve hizli.
/// </summary>
public static class Fire
{
    public const double StokBoyM = 12.0;
    public const double CelikYogunlukKgM3 = 7850.0;

    /// <summary>Bir capin metre basina agirligi (kg/m).</summary>
    public static double KgPerM(double capMm)
        => Math.PI / 4.0 * (capMm * capMm) / 1.0e6 * CelikYogunlukKgM3;

    /// <summary>
    /// Butun dizilerdeki boyuna cubuklari toplayip cap bazinda kesim yapar.
    /// </summary>
    public static List<FireSatiri> Hesapla(List<DoneRow> done, DesignParams p)
    {
        // cap -> tek tek parca boylari (m)
        var parcalar = new Dictionary<int, List<double>>();

        foreach (var dizi in BarLayout.KirisDizileri(done))
        {
            foreach (var c in BarLayout.Cubuklar(dizi, p))
            {
                if (c.Cap <= 0 || c.Boy <= 0) continue;

                if (!parcalar.TryGetValue(c.Cap, out var liste))
                    parcalar[c.Cap] = liste = new List<double>();

                // adet kadar ayni boyda parca
                for (int i = 0; i < c.Adet; i++) liste.Add(c.Boy);
            }
        }

        var sonuc = new List<FireSatiri>();

        foreach (var cap in parcalar.Keys.OrderBy(x => x))
        {
            var boylar = parcalar[cap];
            boylar.Sort((a, b) => b.CompareTo(a));   // azalan

            // first-fit-decreasing: her parcayi sigdigi ilk boya koy
            var kalanlar = new List<double>();

            foreach (double boy in boylar)
            {
                if (boy >= StokBoyM)
                {
                    // 12 m'yi asan tek parca zaten bolunmus olmali;
                    // yine de gelirse kendi boyuyla sayilir.
                    kalanlar.Add(0.0);
                    continue;
                }

                int yer = -1;
                for (int i = 0; i < kalanlar.Count; i++)
                {
                    if (kalanlar[i] >= boy - 1e-9) { yer = i; break; }
                }

                if (yer < 0) kalanlar.Add(StokBoyM - boy);
                else kalanlar[yer] -= boy;
            }

            double ihtiyac = boylar.Sum();
            int stok = kalanlar.Count;
            double kullanilan = stok * StokBoyM;
            double fire = kullanilan - ihtiyac;

            sonuc.Add(new FireSatiri
            {
                Cap = cap,
                CubukSayisi = boylar.Count,
                IhtiyacM = ihtiyac,
                StokBoyAdedi = stok,
                KullanilanM = kullanilan,
                FireM = fire,
                FireOrani = kullanilan > 0 ? fire / kullanilan : 0.0,
                FireKg = fire * KgPerM(cap),
            });
        }

        return sonuc;
    }

    /// <summary>Toplam fire (kg).</summary>
    public static double ToplamKg(List<FireSatiri> satirlar) => satirlar.Sum(s => s.FireKg);
}
