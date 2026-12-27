namespace KirisDone.Core.Design;

/// <summary>Kesitteki bir cubuk (grubu): ust yuzden derinlik (mm) ve alan (mm2).</summary>
public readonly record struct KesitCubugu(double Y, double As);

/// <summary>Bir talep noktasinin kontrol sonucu.</summary>
public readonly record struct PMSonuc(double Oran, double NKN, double MKNm, double MrKNm, string Bolge);

/// <summary>
/// DIKDORTGEN KESIT P-M3 ETKILESIMI (TS500, 2026-11-06).
///
/// Kolon gibi kiriste (eksenel kuvveti Ac fck'nin %10'unu asan) kurulan GERCEK kesit (ust + alt +
/// ilave + yan yuz cubuklari) icin, secilen kombinasyonlarin uclardaki ve aciklik ortasindaki
/// (P, M3) noktalari egrinin icinde mi diye bakilir. Kullanicinin sorusu: "yan yuze donati koyup
/// boyle tasarladigimizda mesnetteki basit kirisin momentini karsiliyor muyuz?" - P'nin kucuk
/// oldugu kombinasyon da bu noktalardan biri.
///
/// Kabuller: fcd = fck/1.5, fyd = fyk/1.15, Es = 200 GPa, eps_cu = 0.003, esdeger dikdortgen
/// gerilme blogu 0.85 fcd x k1 c (TS500 7.1, k1 = 0.85 - 0.006 (fck - 25), 0.70 alt sinir).
/// Isaretler: N basinc POZITIF (ETABS P'nin tersi), M3 pozitif = aciklik momenti (alt cekme).
/// Kontrol sabit N'de yapilir: oran = |Md| / Mr(Nd).
/// </summary>
public static class PMEtkilesim
{
    public const double Es = 200000.0, EpsCu = 0.003;

    public static double K1(double fck) => Math.Clamp(0.85 - 0.006 * (fck - 25.0), 0.70, 0.85);

    /// <summary>
    /// Ust yuz basincta (ustBasinc=true, pozitif moment) ya da alt yuz basincta egriyi kurar.
    /// Doner: N'ye gore artan (N kN, M kNm >= 0) noktalari.
    /// </summary>
    public static List<(double N, double M)> Egri(double b, double h, IReadOnlyList<KesitCubugu> cubuklar,
                                                    double fck, double fyk, bool ustBasinc)
    {
        double fcd = fck / 1.5, fyd = fyk / 1.15, k1 = K1(fck);
        var cub = ustBasinc ? cubuklar.ToList() : cubuklar.Select(c => new KesitCubugu(h - c.Y, c.As)).ToList();

        var nokta = new List<(double N, double M)>();
        double asTop = cub.Sum(c => c.As);

        // saf cekme
        nokta.Add((-fyd * asTop / 1000.0, cub.Sum(c => -fyd * c.As * (h / 2 - c.Y)) / 1e6));

        // tarafsiz eksen derinligi: 1 mm'den 3h'ye (son nokta saf basinca yakin)
        for (int i = 1; i <= 400; i++)
        {
            double c = h * 3.0 * i / 400.0;
            double a = Math.Min(k1 * c, h);
            double fc = 0.85 * fcd * b * a;                     // N
            double n = fc, m = fc * (h / 2 - a / 2);            // N, N.mm
            foreach (var bar in cub)
            {
                double eps = EpsCu * (c - bar.Y) / c;
                double sig = Math.Clamp(Es * eps, -fyd, fyd);
                if (bar.Y < a) sig -= 0.85 * fcd;               // cubugun kapladigi beton
                n += sig * bar.As;
                m += sig * bar.As * (h / 2 - bar.Y);
            }
            nokta.Add((n / 1000.0, m / 1e6));
        }

        // saf basinc
        double n0 = 0.85 * fcd * (b * h - asTop) + fyd * asTop;
        nokta.Add((n0 / 1000.0, 0.0));

        return nokta.OrderBy(p => p.N).ToList();
    }

    /// <summary>Egride verilen N'deki moment kapasitesi (kNm); N aralik disindaysa 0.</summary>
    public static double Mr(List<(double N, double M)> egri, double nKN)
    {
        if (nKN < egri[0].N || nKN > egri[^1].N) return 0.0;
        double enBuyuk = 0.0;
        // egri N'ye gore tam monoton olmayabilir; N'yi kesen butun parcalarin en buyugu
        for (int i = 0; i + 1 < egri.Count; i++)
        {
            var (n1, m1) = egri[i];
            var (n2, m2) = egri[i + 1];
            if ((nKN - n1) * (nKN - n2) > 0) continue;
            double t = Math.Abs(n2 - n1) < 1e-9 ? 0.5 : (nKN - n1) / (n2 - n1);
            enBuyuk = Math.Max(enBuyuk, m1 + t * (m2 - m1));
        }
        return Math.Max(enBuyuk, 0.0);
    }

    /// <summary>
    /// Bir bolgenin talep noktalarini kontrol eder; en kritik (en buyuk oranli) noktayi doner.
    /// </summary>
    public static PMSonuc Kontrol(double b, double h, IReadOnlyList<KesitCubugu> cubuklar, double fck, double fyk,
                                  IEnumerable<(double NKN, double MKNm)> talepler, string bolge)
    {
        var ust = Egri(b, h, cubuklar, fck, fyk, ustBasinc: true);    // pozitif moment
        var alt = Egri(b, h, cubuklar, fck, fyk, ustBasinc: false);   // negatif moment
        var en = new PMSonuc(0, 0, 0, 0, bolge);
        foreach (var (n, m) in talepler)
        {
            double mr = Mr(m >= 0 ? ust : alt, n);
            double oran = mr <= 1e-9 ? (Math.Abs(m) < 1e-6 && n <= ust[^1].N && n >= ust[0].N ? 0 : 99) : Math.Abs(m) / mr;
            if (oran > en.Oran) en = new PMSonuc(oran, n, m, mr, bolge);
        }
        return en;
    }
}
