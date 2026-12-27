namespace KirisDone.Core.Design;

/// <summary>
/// "Done duzenle" sekmesindeki adet x cap matrisinin TEK bir hucresi.
///
/// Hucre uygun degilse <see cref="Sebep"/> nedenini duz Turkce soyler; arayuz
/// bunu ipucu olarak gosterir ve hucreyi soluk kirmizi yazar.
/// </summary>
public readonly record struct DonatiHucresi(
    int Adet,
    int Cap,
    double AlanMm2,
    double GerekliMm2,
    int? Sira,
    bool Uygun,
    bool Secili,
    string Sebep)
{
    /// <summary>Saglanan / gerekli. 1.00 tam yeterli, 1.35 %35 fazla.</summary>
    public double Oran => GerekliMm2 > 0 ? AlanMm2 / GerekliMm2 : double.PositiveInfinity;

    public string AlanCm2 => Py.F(AlanMm2 / 100.0, 2);
}

/// <summary>
/// Bir kirisin bir donati rolu icin secilebilir adet x cap matrisi.
///
/// Matris SADECE secili kiris icin uretilir. Butun kirisler icin onceden
/// uretilseydi 1700 kirislik bir modelde on binlerce hucre bellekte
/// tutulurdu; arayuz bu yuzden istege bagli hesaplatiyor.
/// </summary>
public sealed class DonatiMatrisi
{
    public string Rol = "";                 // montaj | alt | ilave | govde
    public double GerekliMm2;
    public List<int> Adetler = new();
    public List<int> Caplar = new();
    public List<DonatiHucresi> Hucreler = new();

    public DonatiHucresi? Hucre(int adet, int cap)
    {
        foreach (var h in Hucreler)
            if (h.Adet == adet && h.Cap == cap) return h;
        return null;
    }
}

/// <summary>
/// "Done duzenle" sekmesinin cekirdegi: kullaniciya gosterilecek secenekleri
/// uretir ve her birinin neden uygun olup olmadigini soyler.
///
/// Burasi KARAR VERMEZ - karar kullanicinin. Programin kendi secimi yalnizca
/// <see cref="DonatiHucresi.Secili"/> ile isaretlenir.
/// </summary>
public static class DoneSecenek
{
    /// <summary>
    /// Matriste gosterilecek en cok cubuk adedi. 12'ydi; genis kiriste (80 cm'de 17O25) programin
    /// kendi secimi bile matriste gorunmuyordu (kullanici, 2026-11-09). Secili adet bundan buyukse
    /// matris onu da kapsar.
    /// </summary>
    public const int EnCokAdet = 25;

    /// <summary>Cubuk yerlesimi icin izin verilen en cok sira.</summary>
    public const int EnCokSira = 2;

    /// <summary>
    /// Bir rol icin matrisi kurar.
    /// </summary>
    /// <param name="rol">montaj | alt | ilave | govde</param>
    /// <param name="gerekliMm2">o rolun karsilamasi gereken alan</param>
    /// <param name="caplar">kullanicinin o rol icin isaretledigi caplar</param>
    /// <param name="adetTabani">
    /// Adet alt siniri. Montaj ve altta max(4, 2+ciroz); ilave ve govdede 1.
    /// </param>
    /// <param name="seciliAdet">programin sectigi adet - isaretlenir</param>
    /// <param name="seciliCap">programin sectigi cap - isaretlenir</param>
    public static DonatiMatrisi Kur(
        string rol, double gerekliMm2, IReadOnlyList<int> caplar,
        int adetTabani, double bwMm, double pasMm, double etrMm,
        double? seciliAdet = null, double? seciliCap = null,
        YerlesimKurali? kural = null,
        (int Adet, double Cap)? montaj = null, IReadOnlyList<int>? ilaveCaplar = null)
    {
        var m = new DonatiMatrisi
        {
            Rol = rol,
            GerekliMm2 = gerekliMm2,
            Caplar = caplar.OrderBy(c => c).ToList(),
        };

        // AZAMI ARALIK kurali (TS500 8.1.6) bir SIRADAKI butun cubuklar icindir. Ilave
        // cubuklari montajla ayni siraya, montaj cubuklarinin ARASINA girer; govde
        // donatisi yan yuzlerdedir. Ikisi icin kural tek basina uygulanirsa 50 cm
        // kiriste 1O14 / 2O14 "sigmiyor" diye KIRMIZI gorunuyordu - program ayni
        // hucreyi secmisken (B75, 2026-11-06). Program secimi de kurali ilaveye
        // uygulamiyor; matris artik ayni olcuyle bakar.
        if (rol is "ilave" or "govde")
            kural = (kural ?? YerlesimKurali.Varsayilan) with { AzamiAralik = 0 };
        var kr = kural ?? YerlesimKurali.Varsayilan;

        int tavan = Math.Max(Math.Max(adetTabani, EnCokAdet),
                             seciliAdet is { } sAdet && sAdet > 0 ? (int)Math.Round(sAdet) : 0);
        for (int n = Math.Max(1, adetTabani); n <= tavan; n++) m.Adetler.Add(n);

        // Govde donatisi iki yuze esit dagitilir - tek sayi anlamsiz.
        if (rol == "govde") m.Adetler = m.Adetler.Where(n => n % 2 == 0).ToList();

        // ILAVE ve GOVDE hic konmayabilir; kullanici bunu matristen secebilmeli
        // (kullanici karari). Montaj ve altta 0 anlamsiz - onlarin adet tabani
        // zaten max(4, 2+ciroz).
        if (SifirSecilebilir(rol)) m.Adetler.Insert(0, 0);

        foreach (int n in m.Adetler)
        foreach (int d in m.Caplar)
        {
            double alan = n * Bars.BarArea(d);
            int? sira = n == 0
                ? 1
                : Bars.RowsFor(n, d, bwMm, pasMm, etrMm, EnCokSira, kural);

            bool secili = seciliAdet is { } sa && seciliCap is { } sc &&
                          (int)Math.Round(sa) == n && (int)Math.Round(sc) == d;

            string sebep = "";
            bool uygun = true;

            if (n == 0)
            {
                // "Donati konmaz". Talep varsa KIRMIZI kalir ama yine de
                // secilebilir - son soz kullanicinin.
                uygun = gerekliMm2 <= 1e-6;
                sebep = uygun
                    ? "donati konmaz - zaten gerekmiyor"
                    : $"donati konmaz; hesap {Py.F(gerekliMm2 / 100.0, 2)} cm2 istiyor";
            }
            else if (sira == null)
            {
                uygun = false;
                int sirada = Bars.RowCapacity(bwMm, pasMm, etrMm, d, kr);
                sebep = sirada > 0 && n <= sirada * EnCokSira
                    // sigiyor ama cubuklar SEYREK kaliyor (azami aralik kurali)
                    ? $"{n}O{d} cok seyrek: bw {Py.F(bwMm, 0)} mm'de cubuk arasi azami " +
                      $"{Py.F(kr.AzamiAralik, 0)} mm'yi asiyor (sirada en az " +
                      $"{Bars.SiraEnAzAdet(bwMm, pasMm, etrMm, d, kr.AzamiAralik)} cubuk)"
                    : $"{n}O{d} kesite sigmiyor (bw {Py.F(bwMm, 0)} mm, cubuk arasi en az " +
                      $"{Py.F(Math.Max(d, kr.AsgariAralik), 0)} mm, en cok {EnCokSira} sira)";
            }
            else if (gerekliMm2 > 0 && alan + 1e-6 < gerekliMm2)
            {
                uygun = false;
                sebep = $"alan yetmiyor: {Py.F(alan / 100.0, 2)} < {Py.F(gerekliMm2 / 100.0, 2)} cm2";
            }
            else if (sira >= 2)
            {
                sebep = $"{sira} sira - yerlesimi kontrol edin";
            }
            else if (gerekliMm2 > 0 && alan > gerekliMm2 * FazlaCelikEsigi)
            {
                sebep = $"%{Py.F((alan / gerekliMm2 - 1.0) * 100.0, 0)} fazla celik";
            }

            // ILAVE: sira sayisi tek basina degil MONTAJLA BIRLIKTE (2026-11-04). Program
            // ilaveyi bu olcutle seciyor; matris ilavenin kendi sirasini gosterirse "tek sira"
            // gorunen hucre sahada montajla iki siraya cikar.
            if (rol == "ilave" && montaj is { Adet: > 0 } mt && n > 0 && uygun && sira != null)
            {
                int ust = Bars.TopRowsNeeded(bwMm, pasMm, etrMm, mt, (n, d), kural);
                var ek = new List<string>();
                if (ust >= 2) ek.Add($"montaj {mt.Adet}O{Py.F(mt.Cap, 0)} ile mesnet ustu {ust} SIRA");
                if (ilaveCaplar is { Count: > 0 } && d > Bars.IlaveCapTavani(ilaveCaplar, mt.Cap) + 1e-9)
                    ek.Add($"O{d} montajdan iki kademe+ buyuk");
                if (ek.Count > 0)
                    sebep = sebep.Length > 0 ? sebep + "; " + string.Join("; ", ek) : string.Join("; ", ek);
                sira = Math.Max(sira.Value, ust);
            }

            m.Hucreler.Add(new DonatiHucresi(
                n, d, alan, gerekliMm2, sira, uygun, secili, sebep));
        }

        return m;
    }

    /// <summary>Bunun uzerinde "fazla celik" notu dusulur.</summary>
    public const double FazlaCelikEsigi = 1.30;

    /// <summary>Bu rolde "hic donati koyma" (adet 0) secilebilir mi?</summary>
    public static bool SifirSecilebilir(string rol)
        => rol is "ilave" or "govde";
}
