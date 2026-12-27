using System.Numerics;

namespace KirisDone.Core.Design;

/// <summary>
/// Python'un davranisini birebir tasiyan kucuk yardimcilar.
///
/// Bunlar "C#'ta nasil yazilir" degil, "Python ne yapiyorsa aynisi" diye
/// yazildi: secim mantiginin sonucu bu ayrintilara bagli ve amac cikti
/// esitligi.
/// </summary>
public static class Py
{
    /// <summary>
    /// Python <c>min(iterable, key=...)</c> karsiligi.
    ///
    /// Anahtarlar demet (tuple) gibi karsilastirilir: eleman eleman, ilk fark
    /// karari verir. Esitlikte ILK gelen kazanir (Python'da da oyle) - bu
    /// yuzden "kucuk mu" testi KESIN kucukluk olmali, "kucuk esit" degil.
    /// </summary>
    public static T MinBy<T>(IEnumerable<T> source, Func<T, double[]> key)
    {
        bool bulundu = false;
        T best = default!;
        double[] bestKey = Array.Empty<double>();

        foreach (var item in source)
        {
            var k = key(item);
            if (!bulundu || Compare(k, bestKey) < 0)
            {
                best = item;
                bestKey = k;
                bulundu = true;
            }
        }

        if (!bulundu) throw new InvalidOperationException("MinBy: dizi bos.");
        return best;
    }

    /// <summary>
    /// Python <c>round(x, n)</c> karsiligi.
    ///
    /// DIKKAT - <c>Math.Round(double, int)</c> BU ISI GORMEZ. O, sayiyi 10^n
    /// ile carpip yuvarlayip geri boluyor; carpma sirasinda giren hata son
    /// basamakta yanlis sonuc veriyor. Gercek proje-A verisinde bu fark
    /// yakalandi: ln_m icin Python 6.753 derken C# 6.754 diyordu.
    ///
    /// Python ise sayinin TAM ikilik degerine bakip ondalik olarak yuvarlar
    /// (yarim degerde cift tarafa). Burada da oyle yapiliyor: double'in
    /// mantis/us degerleri alinip <see cref="BigInteger"/> ile TAM oran
    /// hesaplaniyor, yuvarlama o oran uzerinde yapiliyor. Hata payi yok.
    /// </summary>
    public static double Round(double v, int digits)
    {
        if (double.IsNaN(v) || double.IsInfinity(v)) return v;
        return double.Parse(F(v, Math.Max(digits, 0)),
            System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Python <c>f"{x:.Nf}"</c> karsiligi - tam degerden dogru yuvarlama.
    /// </summary>
    public static string F(double v, int decimals)
    {
        if (double.IsNaN(v)) return "nan";
        if (double.IsPositiveInfinity(v)) return "inf";
        if (double.IsNegativeInfinity(v)) return "-inf";

        var (q, neg) = ScaledRound(v, decimals);

        string s = q.ToString(System.Globalization.CultureInfo.InvariantCulture);
        if (decimals > 0)
        {
            s = s.PadLeft(decimals + 1, '0');
            s = s.Insert(s.Length - decimals, ".");
        }

        // Python isareti sifirda da korur: f"{-0.001:.2f}" -> "-0.00"
        return neg ? "-" + s : s;
    }

    /// <summary>
    /// |v| * 10^decimals degerini TAM olarak hesaplayip bankaci yuvarlamasiyla
    /// tam sayiya indirir. Doner: (yuvarlanmis mutlak deger, negatif miydi).
    /// </summary>
    private static (BigInteger Value, bool Negative) ScaledRound(double v, int decimals)
    {
        long bits = BitConverter.DoubleToInt64Bits(v);
        bool neg = bits < 0;

        int exp = (int)((bits >> 52) & 0x7FF);
        long man = bits & 0xF_FFFF_FFFF_FFFFL;

        if (exp == 0) exp = -1074;                  // ceyrek normal (subnormal)
        else { man |= 1L << 52; exp -= 1075; }      // gizli bit + us kaydirmasi

        // |v| = man * 2^exp  ->  |v| * 10^decimals = num / den
        BigInteger num = man;
        BigInteger den = BigInteger.One;

        BigInteger pow10 = BigInteger.Pow(10, Math.Abs(decimals));
        if (decimals >= 0) num *= pow10; else den *= pow10;

        if (exp >= 0) num <<= exp; else den <<= -exp;

        BigInteger q = BigInteger.DivRem(num, den, out BigInteger r);

        int cmp = (r * 2).CompareTo(den);
        if (cmp > 0 || (cmp == 0 && !q.IsEven)) q += BigInteger.One;

        return (q, neg);
    }

    /// <summary>
    /// Python <c>f"{x:g}"</c> karsiligi: 6 anlamli basamak, sondaki sifirlar
    /// atilir, us gosteriminde kucuk 'e' ve en az iki haneli us.
    /// (12.0 -> "12", 4.0 -> "4", 0.0001 -> "0.0001")
    /// </summary>
    public static string G(double v)
    {
        if (double.IsNaN(v)) return "nan";
        if (double.IsPositiveInfinity(v)) return "inf";
        if (double.IsNegativeInfinity(v)) return "-inf";

        string s = v.ToString("G6", System.Globalization.CultureInfo.InvariantCulture);

        int e = s.IndexOf('E');
        if (e < 0) return s;

        // "1E-05" -> "1e-05" ; C# zaten en az iki haneli us yaziyor
        string mant = s[..e];
        string us = s[(e + 1)..];
        char isaret = us[0] is '+' or '-' ? us[0] : '+';
        string rakam = us.TrimStart('+', '-').TrimStart('0');
        if (rakam.Length == 0) rakam = "0";
        if (rakam.Length < 2) rakam = "0" + rakam;

        return mant + "e" + isaret + rakam;
    }

    /// <summary>
    /// Python <c>math.hypot(x, y)</c> karsiligi - CPython'un algoritmasi.
    ///
    /// Ne <c>Math.Sqrt(x*x+y*y)</c> ne de .NET'in <c>double.Hypot</c>'u ayni
    /// sonucu veriyor; ucu de son bitte ayrilabiliyor. Gercek proje-A
    /// verisinde ikisi de yakalandi (yon kosinusu 0.02954632639689742 yerine
    /// ...426 cikiyordu).
    ///
    /// CPython (Modules/mathmodule.c, vector_norm): en buyuk bileseni 2'nin
    /// kuvvetiyle olcekler, kareleri hatasiz carpim (fma) ve telafi edilmis
    /// toplama ile biriktirir, sonra bir Newton duzeltmesi uygular. Sonuc
    /// dogru yuvarlanmis olur.
    /// </summary>
    public static double Hypot(double dx, double dy)
    {
        if (double.IsInfinity(dx) || double.IsInfinity(dy)) return double.PositiveInfinity;
        if (double.IsNaN(dx) || double.IsNaN(dy)) return double.NaN;

        double a = Math.Abs(dx), b = Math.Abs(dy);
        double max = Math.Max(a, b);
        if (max == 0.0) return max;

        // frexp: max = m * 2^maxE, 0.5 <= m < 1
        int maxE = Math.ILogB(max) + 1;

        if (maxE < -1023)
        {
            // Ceyrek normal sayilar: once olcekle, sonra geri al.
            const double dblMin = 2.2250738585072014e-308;
            return dblMin * Hypot(a / dblMin, b / dblMin);
        }

        double scale = Math.ScaleB(1.0, -maxE);
        double csum = 1.0, frac1 = 0.0, frac2 = 0.0;

        foreach (double v in stackalloc[] { a, b })
        {
            double x = v * scale;

            // dl_mul: hatasiz carpim
            double z = x * x;
            double zz = Math.FusedMultiplyAdd(x, x, -z);

            // dl_fast_sum: telafi edilmis toplama (|csum| >= |z| garantili)
            double s = csum + z;
            double e = (csum - s) + z;

            csum = s;
            frac1 += zz;
            frac2 += e;
        }

        double h = Math.Sqrt(csum - 1.0 + (frac1 + frac2));

        double z2 = -h * h;
        double zz2 = Math.FusedMultiplyAdd(-h, h, -z2);
        double s2 = csum + z2;
        double e2 = (csum - s2) + z2;

        csum = s2;
        frac1 += zz2;
        frac2 += e2;

        double duzeltme = csum - 1.0 + (frac1 + frac2);
        return (h + duzeltme / (2.0 * h)) / scale;
    }

    /// <summary>Demet karsilastirmasi: eleman eleman, ilk fark karar verir.</summary>
    public static int Compare(double[] a, double[] b)
    {
        int n = Math.Min(a.Length, b.Length);
        for (int i = 0; i < n; i++)
        {
            int c = a[i].CompareTo(b[i]);
            if (c != 0) return c;
        }
        return a.Length.CompareTo(b.Length);
    }

    /// <summary>
    /// collections.Counter karsiligi - EKLEME SIRASI korunur.
    ///
    /// Sira onemli: <c>most_common(1)</c> esit sayimlarda ILK eklenen anahtari
    /// dondurur (Python'un sorted'i kararlidir). Kat genelinde "en cok
    /// kullanilan cap" secimi buna bagli; sirayi kaybetmek berabere kalan iki
    /// capta farkli tercih uretirdi.
    /// </summary>
    public sealed class Counter<TKey> where TKey : notnull
    {
        private readonly Dictionary<TKey, int> _counts = new();
        private readonly List<TKey> _order = new();

        public int Count => _counts.Count;

        public void Add(TKey key, int adet = 1)
        {
            if (_counts.TryGetValue(key, out int v)) _counts[key] = v + adet;
            else { _counts[key] = adet; _order.Add(key); }
        }

        public int this[TKey key] => _counts.TryGetValue(key, out int v) ? v : 0;

        public IEnumerable<(TKey Key, int Count)> InOrder()
            => _order.Select(k => (k, _counts[k]));

        /// <summary>En cok gecen anahtar; bosluk halinde default.</summary>
        public TKey? MostCommon()
        {
            TKey? best = default;
            int bestCount = int.MinValue;

            foreach (var key in _order)
            {
                int c = _counts[key];
                if (c > bestCount) { best = key; bestCount = c; }
            }

            return best;
        }
    }
}
