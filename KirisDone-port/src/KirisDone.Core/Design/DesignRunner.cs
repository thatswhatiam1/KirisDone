using KirisDone.Core.Io;
using KirisDone.Core.Model;

namespace KirisDone.Core.Design;

/// <summary>Bir kiris ucunun mesnet ilavesi kaydi (design.py end_records).</summary>
public sealed class EndRecord
{
    public string Story = "";
    public string Beam = "";
    public string End = "";      // "I" | "J"
    public string Point = "";
    public double X = double.NaN;
    public double Y = double.NaN;
    public double Ux = double.NaN;
    public double Uy = double.NaN;
    public double Boy;
    public double Need;
    public double Bw;
    public int MontajAdet;
    public int MontajCap;
}

/// <summary>
/// Mesnet ilavesi secimi: ya bir secim, ya "SIGMIYOR", ya da hic yok (null).
/// Python'da bu uc durum sirasiyla tuple / "SIGMIYOR" / None idi.
/// </summary>
public sealed class IlaveSel
{
    public bool Sigmiyor { get; init; }
    public int N { get; init; }
    public int D { get; init; }
    public int Rows { get; init; }
    public int TopRows { get; init; }

    /// <summary>Elle verilen ilave ETABS talebini karsilamadigi icin UYGULANMADIYSA nedeni.</summary>
    public string ElleRed { get; init; } = "";

    /// <summary>Secime dair kullaniciya soylenmesi gereken not (bayrak olarak yazilir).</summary>
    public string Not { get; init; } = "";

    public static readonly IlaveSel SigmiyorSel = new() { Sigmiyor = true };

    public double Area => Sigmiyor ? 0.0 : N * Bars.BarArea(D);

    public bool Equals(IlaveSel? o)
        => o != null && Sigmiyor == o.Sigmiyor && N == o.N && D == o.D
           && Rows == o.Rows && TopRows == o.TopRows;
}

/// <summary>DXF icin mesnet ilavesi etiketi.</summary>
public sealed class SupportLabel
{
    public double X, Y;
    public int? N, D, Rows, TopRows;
    public double Ux, Uy, Yon, Boy;

    /// <summary>Etiketin ait oldugu kume: (kiris, uc). Tasarim SONRASI ilave degisirse
    /// (tali kurali) etiket done satirlariyla esitlenebilsin diye (2026-10-10).</summary>
    public List<(string Beam, string End)> Uclar = new();
}

/// <summary>run_design ciktisi.</summary>
public sealed class DesignResult
{
    public required List<DoneRow> Done { get; init; }
    public required Dictionary<(string Story, string Point, int Cluster), SupportLabel> Supports { get; init; }
    public required Dictionary<(string Story, string Beam, string End), IlaveSel?> BeamIlave { get; init; }

    /// <summary>Montaj cap listesi yetersiz kalinca onerilenler: cap -> kac kiris.</summary>
    public required List<(int Cap, int Adet, string Neden)> Suggestions { get; init; }
}

/// <summary>
/// design.py'nin tasarim akisi.
///
/// Oncelik sirasi (kullanici ile mutabik):
/// 1) Yeterlilik: ETABS As taleplerinin altina ASLA dusulmez.
/// 2) Fiziksel sigma.
/// 3) Uygulanabilirlik: montaj ve alt donati ADEDI ESITTIR, adet en az
///    (2+ciroz) ve her halukarda en az 4.
/// 4) Metraj: yukaridakiler saglandiktan sonra en az celik.
/// </summary>
public static class DesignRunner
{
    // TBDY 2018 sunek kiris detaylandirma oranlari. Bu kurallar SAGLANAN
    // donati uzerinden isler; cubuk yuvarlamasi ve ORTAK ilave yuzunden
    // saglanan ust donati talebin uzerine ciktigi icin secim sonrasi ayrica
    // dogrulanir.
    /// <summary>
    /// GERIYE DONUK: yonetmelik profiline tasindi
    /// (<see cref="Yonetmelik.SurekliUstOran"/>). Yalnizca varsayilan
    /// deger ve taban kontrolu icin duruyor.
    /// </summary>
    public const double TbdySurekliUstOran = 0.25;

    /// <summary>
    /// Mesnet ALTI donatisinin ayni mesnetteki ust donatiya asgari orani
    /// (1/2). TBDY 7.4.2 boyuna donati kosullari. Madde numarasi icin
    /// yukaridaki nota bakin.
    /// </summary>
    public const double TbdyMesnetAltOran = 0.50;
    public const int TbdyDuzeltmeTuru = 6;

    // Azami boyuna donati orani (TBDY 7.4.2.4); donati ekleyerek saglanamaz - kesit buyutulmeli.
    public const double TbdyRoMax = 0.02;

    private static readonly double CollinearCos = Math.Cos(20.0 * Math.PI / 180.0);

    // ==================================================================

    public static DesignResult Run(EtabsTables tables, DesignParams p,
        IReadOnlyDictionary<(string, string), (double? Ciroz, bool KesitYetersiz)>? cirozByBeam = null)
    {
        var sonuc = RunTek(tables, p, cirozByBeam);

        // ELLE SECIMIN YAN ETKILERI (2026-11-04). Elle verilen bir deger baska yerleri de
        // degistirebilir: ortak mesnet ilavesi komsuya gecer, saglanan mesnet ustu buyuyunce
        // surekli ust orani komsunun montajini buyutur, esitlik kurali kendi montajini
        // degistirir. Bunlar KURAL GEREGI dogru olabilir ama SESSIZ olmamali. Elle secim
        // olmadan da cozulur ve kullanicinin dokunmadigi her degisiklik yazilir.
        if (p.Override is { Sayi: > 0 } ov)
        {
            var temizP = p.Clone();
            temizP.Override = null;
            var temiz = RunTek(tables, temizP, cirozByBeam);
            YanEtkileriYaz(sonuc.Done, temiz.Done, ov);
        }

        return sonuc;
    }

    /// <summary>
    /// Elle secimli cozum ile elle secimsiz cozum arasindaki farklari, KULLANICININ
    /// DOKUNMADIGI alanlar icin bayrak olarak yazar.
    /// </summary>
    private static void YanEtkileriYaz(List<DoneRow> elle, List<DoneRow> temiz, DoneOverrideSeti ov)
    {
        var t = temiz.ToDictionary(r => (r.Story, r.Beam));

        static string Dn(double n, double d)
            => double.IsNaN(n) || double.IsNaN(d) ? "-" : $"{Py.F(n, 0)}O{Py.F(d, 0)}";

        foreach (var r in elle)
        {
            if (!t.TryGetValue((r.Story, r.Beam), out var o)) continue;
            var k = ov.Bul(r.Story, r.Beam);
            var fark = new List<string>();

            void Bak(string ad, string once, string simdi, bool elleVerildi)
            {
                if (!elleVerildi && once != simdi) fark.Add($"{ad} {once} -> {simdi}");
            }

            Bak("montaj", Dn(o.MontajAdet, o.MontajCap), Dn(r.MontajAdet, r.MontajCap),
                k is { MontajAdet: not null } || k is { MontajCap: not null });
            Bak("alt", Dn(o.AltAdet, o.AltCap), Dn(r.AltAdet, r.AltCap),
                k is { AltAdet: not null } || k is { AltCap: not null });
            Bak("ilave I", o.IlaveI, r.IlaveI, k is { IlaveAdetI: not null });
            Bak("ilave J", o.IlaveJ, r.IlaveJ, k is { IlaveAdetJ: not null });
            Bak("govde", Dn(o.GovdeAdet, o.GovdeCap), Dn(r.GovdeAdet, r.GovdeCap),
                k is { GovdeAdet: not null } || k is { GovdeCap: not null });

            if (fark.Count == 0) continue;

            string msg = (k is null
                    ? "ELLE SECIM ETKISI - bu kirise dokunulmadi ama komsudaki elle secim yuzunden degisti: "
                    : "ELLE SECIM ETKISI - dokunmadiginiz degerler de degisti: ")
                + string.Join(", ", fark);
            r.Flags = r.Flags.Length > 0 ? r.Flags + "; " + msg : msg;
        }
    }

    private static DesignResult RunTek(EtabsTables tables, DesignParams p,
        IReadOnlyDictionary<(string, string), (double? Ciroz, bool KesitYetersiz)>? cirozByBeam)
    {
        var merged = Prepare.Run(tables);

        var points = new Dictionary<string, PointRow>(StringComparer.Ordinal);
        foreach (var pt in tables.Points) points.TryAdd(pt.Point, pt);

        // Ortak mesnet ilavesi sigmayan kirislerde montaj capi TABANI (bkz. asagidaki tur).
        var montajCapTabani = new Dictionary<(string, string), int>();
        var konsollar = KonsolTespit.OnTespit(tables);

        (List<DoneRow>, List<EndRecord>, CapOnerisi) Gecis(
            Dictionary<string, Dictionary<string, int?>>? prefer,
            Dictionary<(string, string), double>? topFloor)
            => DesignPass(merged, points, p, prefer, topFloor, cirozByBeam, montajCapTabani, konsollar);

        // --- 1. gecis: serbest secim ---
        var (rows1, ends1, sugg1) = Gecis(null, null);
        SureklilikVeFark(rows1, ends1, p);
        var (_, ilave1) = SelectIlave(ends1, p, null);

        // --- 2. gecis: kat genelinde cap standartlastirmasi ---
        var prefer = DominantDiameters(rows1, ilave1);
        var (rows2, ends2, sugg2) = Gecis(prefer, null);
        SureklilikVeFark(rows2, ends2, p);
        var (supports, beamIlave) = SelectIlave(ends2, p, prefer);

        // --- 3. gecis(ler): TBDY oranlarini SAGLANAN donatiya gore duzelt ---
        // Taban TURLAR BOYUNCA YALNIZ BUYUR (2026-11-05). Eskiden her tur yalniz bir
        // onceki turun saglanan donatisina bakiyordu; secim iki hal arasinda gidip
        // geliyor (5O20 / 4O20 / 5O20 ...) ve dongu hangi turda biterse o kaliyordu.
        // Son turun ust donatisi alt donatinin tasarlandigi degerden buyuk cikinca
        // "MESNET ALTI DONATISI YETERSIZ" bayragi doguyordu (proje-A: 19 kiris).
        // Biriken taban monoton oldugu icin dongu oturur.
        var birikenTaban = new Dictionary<(string, string), double>();
        Dictionary<(string, string), double> TabanBiriktir(Dictionary<(string, string), double> yeni)
        {
            foreach (var (k, v) in yeni)
                birikenTaban[k] = birikenTaban.TryGetValue(k, out double eski) ? Math.Max(eski, v) : v;
            return new Dictionary<(string, string), double>(birikenTaban);
        }

        void TbdyDuzelt()
        {
        for (int tur = 0; tur < TbdyDuzeltmeTuru; tur++)
        {
            var floor = TabanBiriktir(ProvidedTopByBeam(rows2, beamIlave));
            var (rows3, ends3, sugg3) = Gecis(prefer, floor);
            SureklilikVeFark(rows3, ends3, p);
            var (sup3, ilave3) = SelectIlave(ends3, p, prefer);

            if (SameSelection(rows2, rows3) && SameIlave(ilave3, beamIlave)) break;

            rows2 = rows3;
            ends2 = ends3;
            sugg2 = sugg3;
            supports = sup3;
            beamIlave = ilave3;

            // DUZELTME (2026-11-09): dongu "ayni secim" olana dek degil, YENI ilaveyle mesnet ustu
            // kullanilan tabani asmayana dek doner. Komsu kirisin degisen ortak ilavesi son turda
            // buyuyordu (proje-A B197, puanli: 1O14 -> 3O14) ve alt donati eski tabana gore kalip
            // "MESNET ALTI YETERSIZ" doguyordu; 3 tur sinirinda dongu bunu goremeden bitiyordu.
            var yeniUst = ProvidedTopByBeam(rows2, beamIlave);
            if (yeniUst.All(kv => !floor.TryGetValue(kv.Key, out double f0) || kv.Value <= f0 + 0.5)) break;
        }
        }
        TbdyDuzelt();

        // --- 4. gecis(ler): ORTAK ILAVE SIGMIYORSA INCE MONTAJI KALINLASTIR (2026-11-04) ---
        // Mesnet ilavesi es dogrultulu komsularla ORTAK secilir ve her kirisin kendi
        // montajiyla birlikte sigmalidir. Komsulardan birinin montaji inceyse ilave
        // hicbirine sigmaz ve mesnet ETABS talebinin ALTINDA kalirdi ("ikinci sira yasak"
        // acikken gercek modelde 87 kiris). Kumede EN INCE montajli kirisin capi bir
        // kademe buyutulur ve cozum tekrarlanir.
        bool kalinlasti = false;
        for (int tur = 0; tur < 4; tur++)
        {
            var satir = rows2.ToDictionary(r => (r.Story, r.Beam));
            bool degisti = false;

            var sorunlu = ends2
                .Where(e => Get(beamIlave, (e.Story, e.Beam, e.End)) is { Sigmiyor: true })
                .GroupBy(e => (e.Story, e.Point));

            foreach (var g in sorunlu)
            {
                var uyeler = g.Where(e => satir.TryGetValue((e.Story, e.Beam), out var r)
                                          && !double.IsNaN(r.MontajCap)).ToList();
                if (uyeler.Count == 0) continue;

                double enInce = uyeler.Min(e => satir[(e.Story, e.Beam)].MontajCap);
                foreach (var e in uyeler.Where(e => satir[(e.Story, e.Beam)].MontajCap == enInce))
                {
                    var buyuk = p.MontajCaplar.Where(d => d > enInce).OrderBy(d => d).ToList();
                    if (buyuk.Count == 0) continue;
                    montajCapTabani[(e.Story, e.Beam)] = buyuk[0];
                    degisti = true;
                }
            }

            if (!degisti) break;

            var floor4 = TabanBiriktir(ProvidedTopByBeam(rows2, beamIlave));
            var (rows4, ends4, sugg4) = Gecis(prefer, floor4);
            SureklilikVeFark(rows4, ends4, p);
            var (sup4, ilave4) = SelectIlave(ends4, p, prefer);

            rows2 = rows4;
            ends2 = ends4;
            sugg2 = sugg4;
            supports = sup4;
            beamIlave = ilave4;
            kalinlasti = true;
        }

        // DUZELTME (2026-11-09, sentetik sinama): kalinlasan montaj mesnet ustunu buyutur; TBDY
        // tabani (mesnet alti >= ust/2, surekli ust) bu yeni hale gore YENIDEN kurulur. Eskiden
        // kurulmuyordu: proje-A B197 (puanli) 4O16 -> 4O20 sonrasi "MESNET ALTI YETERSIZ" kaliyordu.
        if (kalinlasti) TbdyDuzelt();

        // --- ilave sutunlari + son kontroller ---
        if (rows2.Count > 0)
        {
            foreach (var r in rows2)
            {
                var selI = Get(beamIlave, (r.Story, r.Beam, "I"));
                var selJ = Get(beamIlave, (r.Story, r.Beam, "J"));

                r.IlaveI = FmtIlave(selI);
                r.IlaveJ = FmtIlave(selJ);
                r.IlaveAdetI = selI is { Sigmiyor: false } a ? a.N : double.NaN;
                r.IlaveCapI = selI is { Sigmiyor: false } b ? b.D : double.NaN;
                r.IlaveAdetJ = selJ is { Sigmiyor: false } c ? c.N : double.NaN;
                r.IlaveCapJ = selJ is { Sigmiyor: false } d ? d.D : double.NaN;
            }

            FinalChecks(rows2, beamIlave, p);
        }

        var sugg = sugg2.Count > 0 ? sugg2 : sugg1;

        return new DesignResult
        {
            Done = rows2,
            Supports = supports,
            BeamIlave = beamIlave,
            Suggestions = sugg.Sayac.InOrder()
                .Select(x => (x.Item1, x.Item2,
                              sugg.Neden.TryGetValue(x.Item1, out var nd)
                                  ? string.Join("; ", nd) : ""))
                .ToList(),
        };
    }

    /// <summary>
    /// Tasarim gecisinden SONRA, ilave secilmeden ONCE calisir.
    ///
    /// Sira onemli: sureklilik montaji yukseltebiliyor; ilave montaj
    /// alanindan turedigi icin once montaj oturmali, ilave sonra
    /// secilmeli. Aksi halde montaj buyurken ilave eski (buyuk) halinde
    /// kalirdi.
    /// </summary>
    private static void SureklilikVeFark(List<DoneRow> rows, List<EndRecord> ends,
                                         DesignParams p)
    {
        bool dokunuldu = false;

        // SURekLILIK ile ESITLIK birbirini tetikliyor: sureklilik tek bir
        // yuzu degistirince esitlik bozulur, esitlik onu duzeltince dizi
        // bozulur. Ikisi de yalnizca ARTIRDIGI icin dongu monotondur ve
        // birkac turda oturur; oturmazsa (sigma sinirina dayanmissa) son
        // durum bayrakli kalir.
        //
        // Ara turlarin bayraklari yaniltici olurdu ("dizi boyunca esitlendi"
        // deyip sonra bozulmus olurdu), o yuzden her turun basinda kendi
        // yazdigimiz notlar temizleniyor.
        const int EnCokTur = 4;

        // Secimden gelen hal: sonda "ne degisti" notu bununla kiyaslanir.
        var ilkHal = rows.ToDictionary(r => r, r => (r.MontajAdet, r.MontajCap, r.AltAdet, r.AltCap));

        // Her turun notu tur sonunda TOPLANIR, sonra silinir. Eskiden her tur kendinden
        // oncekinin notunu siliyordu; degisiklik yapmayan SON tur not yazmadigi icin
        // "MONTAJ DIZIDEN" gibi notlar kayboluyor, kiris sebepsiz 8O28 gorunuyordu
        // (B55, 2026-11-05). Ayni turden not geldikce sonuncusu kalir.
        var toplanan = new Dictionary<DoneRow, Dictionary<string, string>>();

        for (int tur = 0; tur < EnCokTur; tur++)
        {
            if (tur > 0) NotlariTopla(rows, toplanan);

            bool turdaDegisti = false;

            if (p.Ayarlar.AltDonatiSurekli)
            {
                var (d, _) = BarLayout.BoyunaDonatiyiSurdur(rows, alt: true, p);
                turdaDegisti |= d > 0;
            }

            if (p.Ayarlar.MontajSurekli)
            {
                var (d, _) = BarLayout.BoyunaDonatiyiSurdur(rows, alt: false, p);
                turdaDegisti |= d > 0;
            }

            turdaDegisti |= EsitligiKoru(rows, p);
            turdaDegisti |= AdetFarkiniUygula(rows, p);

            dokunuldu |= turdaDegisti;
            if (!turdaDegisti) break;
        }

        NotlariTopla(rows, toplanan);

        foreach (var r in rows)
        {
            var notlar = toplanan.TryGetValue(r, out var t) ? t.Values.ToList() : new List<string>();

            // Secilen ile son hal farkliysa bunu ACIKCA yaz: secim bayragi (PUANLI SECIM,
            // MONTAJ KALINLASTIRILDI ...) eski degeri soyluyor, kullanici ikisini
            // karsilastirabilmeli.
            var (ma, mc, aa, ac) = ilkHal[r];
            var fark = new List<string>();
            if (!AyniDonati(ma, mc, r.MontajAdet, r.MontajCap))
                fark.Add($"montaj {Donati(ma, mc)} -> {Donati(r.MontajAdet, r.MontajCap)}");
            if (!AyniDonati(aa, ac, r.AltAdet, r.AltCap))
                fark.Add($"alt {Donati(aa, ac)} -> {Donati(r.AltAdet, r.AltCap)}");
            if (fark.Count > 0)
                notlar.Add("SECIMDEN SONRA DEGISTI - " + string.Join(", ", fark) +
                           " (sureklilik / esitlik / adet farki tercihleri; ustteki secim notu eski degeri gosterir)");

            if (notlar.Count > 0)
                r.Flags = (r.Flags.Length > 0 ? r.Flags + " | " : "") + string.Join(" | ", notlar);
        }

        if (dokunuldu) EndKayitlariniTazele(rows, ends);

        static bool AyniDonati(double n1, double d1, double n2, double d2)
            => (double.IsNaN(n1) && double.IsNaN(n2)) || (n1 == n2 && d1 == d2);
        static string Donati(double n, double d)
            => double.IsNaN(n) ? "-" : $"{(int)n}Ø{(int)d}";
    }

    /// <summary>
    /// Bu asamanin notlarini satirdan ALIR (silerek) ve turune gore biriktirir;
    /// ayni turden yeni not eskisinin yerine gecer.
    /// </summary>
    private static void NotlariTopla(List<DoneRow> rows, Dictionary<DoneRow, Dictionary<string, string>> toplanan)
    {
        foreach (var r in rows)
        {
            foreach (var x in r.Flags.Split('|').Select(x => x.Trim()))
            {
                string? tur = KendiNotOnekleri.FirstOrDefault(o => x.StartsWith(o));
                if (tur == null) continue;
                if (!toplanan.TryGetValue(r, out var d)) toplanan[r] = d = new Dictionary<string, string>();
                d[tur] = x;
            }
        }
        NotlariTemizle(rows);
    }

    private static readonly string[] KendiNotOnekleri =
    {
        "MONTAJ DIZIDEN", "ALT DONATI DIZIDEN",
        "ESITLIK KORUNDU", "ESITLIK SAGLANAMADI",
        "MONTAJ ADEDI YUKSELTILDI", "ALT ADEDI YUKSELTILDI",
        "ADET FARKI KAPANAMADI",
    };

    /// <summary>
    /// Bu asamanin KENDI yazdigi notlari siler. Dongu tekrarlaninca ara
    /// turlarin notu yerinde kalirsa cikti "esitlendi" deyip esit olmayan
    /// bir done gosterir.
    /// </summary>
    private static void NotlariTemizle(List<DoneRow> rows)
    {
        var onekler = KendiNotOnekleri;

        foreach (var r in rows)
        {
            if (r.Flags.Length == 0) continue;

            var kalan = r.Flags.Split('|')
                .Select(x => x.Trim())
                .Where(x => x.Length > 0 && !onekler.Any(o => x.StartsWith(o)))
                .ToList();

            r.Flags = string.Join(" | ", kalan);
        }
    }

    /// <summary>
    /// "Montaj adedi = alt adedi" tercihini SAGLANAN donati uzerinden geri
    /// kurar.
    ///
    /// AZ olan yukseltilir; cap degismez, dolayisiyla alan yalnizca BUYUR ve
    /// hicbir talep karsilanmamis kalmaz. Yukseltme kesite sigmazsa adetler
    /// esit BIRAKILAMAZ; o zaman durum bayraklanir, sessiz gecilmez.
    /// </summary>
    private static bool EsitligiKoru(List<DoneRow> rows, DesignParams p)
    {
        if (!p.Ayarlar.MontajAltEsit) return false;

        var kural = p.YerlesimKurali();
        bool dokunuldu = false;

        foreach (var r in rows)
        {
            if (double.IsNaN(r.MontajAdet) || double.IsNaN(r.AltAdet)) continue;
            if (r.MontajAdet == r.AltAdet) continue;

            // Elle adet verilmis kiris: montaj ve alt adedi BILEREK ayrilmis olabilir
            // (KirisOverride notu). Eskiden bu kural elle verilen adedi geri eziyordu
            // (2026-11-04: alt 4 denince 5'te kaliyordu).
            if (ElleAdetVar(p, r)) continue;

            bool montajAz = r.MontajAdet < r.AltAdet;
            int hedef = (int)Math.Max(r.MontajAdet, r.AltAdet);
            double cap = montajAz ? r.MontajCap : r.AltCap;

            // Izin verilen adet tablosu acikken adet listenin DISINA
            // kaydirilamaz; en yakin izinli ust deger alinir.
            int izinli = p.Ayarlar.EnYakinIzinliUst(r.BwMm, hedef);
            if (izinli > 0) hedef = izinli;

            string rolAd = montajAz ? "MONTAJ" : "ALT DONATI";
            bool diziBozuldu = r.Flags.Contains($"{rolAd} DIZIDEN");

            int? sira = Bars.RowsFor(hedef, cap, r.BwMm, p.PaspayiMm, p.EtriyeCapMm, 2, kural);
            bool sigar = sira != null && !(kural.TekSira && sira >= 2);

            if (!sigar)
            {
                r.Flags = (r.Flags.Length > 0 ? r.Flags + " | " : "") +
                          $"ESITLIK SAGLANAMADI - montaj {(int)r.MontajAdet}, " +
                          $"alt {(int)r.AltAdet}; esitlemek icin gereken " +
                          $"{hedef}Ø{(int)cap} kesite sigmiyor";
                continue;
            }

            if (montajAz)
            {
                r.MontajAdet = hedef;
                r.MontajSira = sira.Value;
            }
            else
            {
                r.AltAdet = hedef;
                r.AltSira = sira.Value;
            }

            r.Flags = (r.Flags.Length > 0 ? r.Flags + " | " : "") +
                      $"ESITLIK KORUNDU - {(montajAz ? "montaj" : "alt")} adedi " +
                      $"{hedef} yapildi (dizi esitlemesi iki yuzu ayirmisti)" +
                      (diziBozuldu ? "; DIZI ESITLEMESI BOZULDU" : "");
            dokunuldu = true;
        }

        return dokunuldu;
    }

    /// <summary>
    /// "Montaj ile alt adedi birbirinden en cok N uzaklasabilir" kuralini
    /// SAGLANAN donatiya uygular. Cok olan indirilmez (talebi karsiliyor),
    /// AZ olan yukseltilir; yukseltme kesite sigmazsa bayrak kalir.
    /// </summary>
    private static bool AdetFarkiniUygula(List<DoneRow> rows, DesignParams p)
    {
        int enCok = Math.Max(p.Ayarlar.AltUstAdetFarkiEnCok, 0);
        var kural = p.YerlesimKurali();
        bool dokunuldu = false;

        foreach (var r in rows)
        {
            if (double.IsNaN(r.MontajAdet) || double.IsNaN(r.AltAdet)) continue;

            double fark = r.AltAdet - r.MontajAdet;
            if (Math.Abs(fark) <= enCok) continue;
            if (ElleAdetVar(p, r)) continue;   // elle verilen adet ezilmez (bkz. EsitligiKoru)

            bool montajAz = fark > 0;
            double cap = montajAz ? r.MontajCap : r.AltCap;
            int hedef = (int)(montajAz ? r.AltAdet - enCok : r.MontajAdet - enCok);

            // Izin verilen adet tablosu, cift sayi tercihini EZER (kullanici
            // karari, 2026-09-11): liste kesin, cift sayi tercihi degil.
            int izinliHedef = p.Ayarlar.EnYakinIzinliUst(r.BwMm, hedef);
            if (izinliHedef > 0) hedef = izinliHedef;
            else if (p.Ayarlar.AdetCiftOlsun && hedef % 2 == 1) hedef++;

            int? sira = Bars.RowsFor(hedef, cap, r.BwMm, p.PaspayiMm, p.EtriyeCapMm, 2, kural);
            bool sigar = sira != null && !(kural.TekSira && sira >= 2);

            if (!sigar)
            {
                r.Flags = (r.Flags.Length > 0 ? r.Flags + " | " : "") +
                          $"ADET FARKI KAPANAMADI - montaj {(int)r.MontajAdet}, " +
                          $"alt {(int)r.AltAdet}; fark en cok {enCok} olmali ama " +
                          $"{hedef}Ø{(int)cap} kesite sigmiyor";
                continue;
            }

            // Bu satira dizi esitlemesi dokunmus muydu? Dokunmussa adet
            // farki kurali onu BOZUYOR demektir; sert kural kazanir ama
            // bunun yazilmasi gerekir, yoksa "dizi boyunca esitlendi"
            // bayragi ortada yalan olarak kalir.
            string rol = montajAz ? "MONTAJ" : "ALT";
            bool diziBozuldu = r.Flags.Contains($"{rol} DIZIDEN");

            if (montajAz) r.MontajAdet = hedef; else r.AltAdet = hedef;

            r.Flags = (r.Flags.Length > 0 ? r.Flags + " | " : "") +
                      $"{rol} ADEDI YUKSELTILDI - adet farki en cok {enCok} " +
                      $"olabildigi icin {hedef} yapildi" +
                      (diziBozuldu ? "; DIZI ESITLEMESI BOZULDU" : "");
            dokunuldu = true;
        }

        return dokunuldu;
    }

    /// <summary>Bu kiriste montaj ya da alt ADEDI elle verilmis mi?</summary>
    private static bool ElleAdetVar(DesignParams p, DoneRow r)
        => p.Override?.Bul(r.Story, r.Beam) is { } ov &&
           (ov.MontajAdet is not null || ov.AltAdet is not null);

    /// <summary>
    /// Montaj degistiyse mesnet ilavesi ihtiyaci da degisir. Uc kayitlari
    /// yeni montaja gore tazelenir ki ilave secimi dogru talep gorsun.
    /// </summary>
    private static void EndKayitlariniTazele(List<DoneRow> rows, List<EndRecord> ends)
    {
        var indeks = new Dictionary<(string, string), DoneRow>();
        foreach (var r in rows) indeks[(r.Story, r.Beam)] = r;

        foreach (var e in ends)
        {
            if (!indeks.TryGetValue((e.Story, e.Beam), out var r)) continue;
            if (double.IsNaN(r.MontajAdet) || double.IsNaN(r.MontajCap)) continue;

            double montajArea = r.MontajAdet * Bars.BarArea(r.MontajCap);
            double asTop = Cm2ToMm2(e.End == "I" ? r.AsTopICm2 : r.AsTopJCm2);

            double yeniNeed = Math.Max(0.0, asTop - montajArea);

            e.Need = yeniNeed;
            e.MontajAdet = (int)r.MontajAdet;
            e.MontajCap = (int)r.MontajCap;

            // Satirdaki "gereken ilave" de tazelenmeli. Bu sayi 2. sayfada
            // ve Excel'de GORUNUYOR; montaj buyudukten sonra eski degerde
            // kalirsa kullanici konulan ilaveyle tutmayan bir talep gorur.
            if (e.End == "I") r.NeedIMm2 = yeniNeed; else r.NeedJMm2 = yeniNeed;
        }
    }

    /// <summary>
    /// Bir adedin neden tutmadigini kullanicinin duzeltebilecegi bicimde
    /// yazar: hangi kutuyu degistirecegini bilmeli.
    /// </summary>
    private static string AdetNedeni(int adet, Bars.AdetSonucu sonuc,
                                     int gerekenMontajCap, int gerekenAltCap,
                                     DesignParams p, double montajNeed = double.NaN,
                                     double altNeed = double.NaN)
    {
        static string Liste(IEnumerable<int> c) => string.Join(",", c.OrderBy(x => x));

        // gereken cap 0 = HICBIR standart cap bu adette yetmiyor. Eskiden "en az Ø0"
        // yaziyordu (2026-10-10, kullanici: "6 koymuyor, niye olmuyor ogrenmek isterim").
        string Yetmez(string ne, int gereken, IReadOnlyList<int> caplar, double need)
        {
            if (gereken > 0)
                return $"{adet} adet: {ne} icin en az Ø{gereken} gerekiyor, " +
                       $"secili {ne} caplari ({Liste(caplar)}) yetmiyor";
            int enKalin = caplar.Count > 0 ? caplar.Max() : Bars.StdCaplar.Max();
            string sayi = double.IsNaN(need) ? "" :
                $" ({adet}Ø{enKalin} = {Py.F(adet * Bars.BarArea(enKalin) / 100.0, 1)} cm2 < gereken {Py.F(need / 100.0, 1)} cm2)";
            return $"{adet} adet {ne} icin EN KALIN capla bile yetmiyor{sayi} - daha cok adet gerekir";
        }

        return sonuc switch
        {
            Bars.AdetSonucu.MontajCapiYetmez => Yetmez("montaj", gerekenMontajCap, p.MontajCaplar, montajNeed),

            Bars.AdetSonucu.AltCapiYetmez => Yetmez("alt donati", gerekenAltCap, p.AltCaplar, altNeed),

            Bars.AdetSonucu.Sigmaz =>
                $"{adet} adet: cubuklar kesite iki siraya bile sigmiyor",

            Bars.AdetSonucu.IkinciSiraYasak =>
                $"{adet} adet: ikinci sira gerekiyor ama 'ikinci siraya izin verme' acik",

            _ => $"{adet} adet: bilinmeyen sebep",
        };
    }

    /// <summary>
    /// Bu montaj secimiyle mesnet ilavesi kesite YERLESIYOR mu?
    ///
    /// Izin verilen adet tablosunda kullanilir: kucuk montaj secmek ilaveyi
    /// buyutur ve mesnet ustu iki siraya tasabilir. Burada yalnizca KIRISIN
    /// KENDI uclari yoklanir; komsu kirislerle ortak secim daha sonra
    /// yapiliyor, o yuzden bu bir ON ELEME.
    /// </summary>
    private static bool IlaveYerlesirMi(MontajAltSel sel, double asTopI, double asTopJ,
                                        double bw, DesignParams p)
    {
        double montajAlan = sel.N * Bars.BarArea(sel.MontajCap);

        var caplar = p.IlaveCapiMontajiGecmesin
            ? Bars.IlaveCaplariSinirla(p.IlaveCaplar, sel.MontajCap)
            : p.IlaveCaplar;

        var baglam = new[] { (bw, (sel.N, (double)sel.MontajCap)) };

        foreach (double asTop in new[] { asTopI, asTopJ })
        {
            double need = Math.Max(0.0, asTop - montajAlan);
            if (need <= 0) continue;

            // Cap kisiti talebi karsilamiyorsa kural zaten gevsiyor ve durum
            // ayrica bayraklaniyor; burada TAM cap listesiyle yoklanir ki
            // adet listesi gereksiz yere yukari kaymasin.
            var liste = caplar.Count > 0 ? caplar : p.IlaveCaplar;

            if (Bars.ChooseBars(need, liste, 1, bw, p.PaspayiMm, p.EtriyeCapMm,
                                null, 2, baglam, p.IlaveYerlesimKurali()) == null &&
                Bars.ChooseBars(need, p.IlaveCaplar, 1, bw, p.PaspayiMm, p.EtriyeCapMm,
                                null, 2, baglam, p.IlaveYerlesimKurali()) == null)
                return false;
        }

        return true;
    }

    /// <summary>
    /// Bu montajla iki uctaki mesnet ilavesi montajla AYNI siraya (tek sira) sigiyor mu?
    /// Yalniz KIRISIN KENDI uclari; komsuyla ortak secim sonra yapilir (on eleme).
    /// </summary>
    private static bool IlaveTekSirada(MontajAltSel sel, double asTopI, double asTopJ,
                                       double bw, DesignParams p)
    {
        double montajAlan = sel.N * Bars.BarArea(sel.MontajCap);
        var caplar = p.IlaveCapiMontajiGecmesin
            ? Bars.IlaveCaplariSinirla(p.IlaveCaplar, sel.MontajCap)
            : p.IlaveCaplar;
        if (caplar.Count == 0) caplar = p.IlaveCaplar;
        var baglam = new[] { (bw, (sel.N, (double)sel.MontajCap)) };

        foreach (double asTop in new[] { asTopI, asTopJ })
        {
            double need = Math.Max(0.0, asTop - montajAlan);
            if (need <= 0.5) continue;
            var bs = Bars.ChooseBars(need, caplar, 1, bw, p.PaspayiMm, p.EtriyeCapMm,
                                     null, 2, baglam, p.IlaveYerlesimKurali());
            if (bs is not { TopRows: 1 }) return false;
        }
        return true;
    }

    private static string FmtIlave(IlaveSel? sel)
    {
        if (sel == null) return "";
        if (sel.Sigmiyor) return "SIGMIYOR!";
        return $"{sel.N}Ø{sel.D}";
    }

    // ==================================================================
    //  bir tasarim gecisi
    // ==================================================================

    private static (List<DoneRow>, List<EndRecord>, CapOnerisi) DesignPass(
        List<PreparedBeam> merged,
        Dictionary<string, PointRow> points,
        DesignParams p,
        Dictionary<string, Dictionary<string, int?>>? preferByStory,
        Dictionary<(string, string), double>? topFloor,
        IReadOnlyDictionary<(string, string), (double? Ciroz, bool KesitYetersiz)>? cirozByBeam,
        IReadOnlyDictionary<(string, string), int>? montajCapTabani = null,
        IReadOnlySet<(string Story, string Beam)>? konsollar = null)
    {
        preferByStory ??= new();
        topFloor ??= new();
        cirozByBeam ??= new Dictionary<(string, string), (double?, bool)>();

        double pas = p.PaspayiMm;
        double etr = p.EtriyeCapMm;

        var rows = new List<DoneRow>(merged.Count);
        var endRecords = new List<EndRecord>(merged.Count * 2);
        var suggestions = new CapOnerisi();

        foreach (var r in merged)
        {
            if (double.IsNaN(r.BwMm) || double.IsNaN(r.HMm))
            {
                rows.Add(RowBase(r, "KESIT ADI COZULEMEDI"));
                continue;
            }

            double bw = r.BwMm, h = r.HMm;
            preferByStory.TryGetValue(r.Story, out var prefer);
            var flags = new List<string>();

            // --- ciroz adedi: genislik kurali + kesme kapasitesi ---
            // Genislige bagli zorunlu ciroz: kullanici tablosu varsa o,
            // yoksa programin gomulu kurali (70 cm'de 4, her +10 cm'de +1).
            double cirozTablo = p.Ayarlar.CirozTablodan(bw);
            int cirozGenislik = double.IsNaN(cirozTablo)
                ? Bars.MinCirozByWidth(bw)
                : (int)cirozTablo;
            cirozByBeam.TryGetValue((r.Story, r.Beam), out var cb);
            double? cirozKesme = cb.Ciroz;
            bool kesitYetersiz = cb.KesitYetersiz;

            if (kesitYetersiz)
                flags.Add("KESME: Vmax asildi -> ciroz adedi belirlenemedi, genislik " +
                          "kuralina dusuldu; boyuna donati adedi yetersiz kalabilir");

            bool cirozVar = cirozKesme.HasValue && !double.IsNaN(cirozKesme.Value);
            int ciroz = Math.Max(
                Math.Max(cirozGenislik, p.DefaultCiroz),
                cirozVar ? (int)cirozKesme!.Value : 0);

            if (cirozVar && cirozKesme!.Value > cirozGenislik)
                flags.Add($"CIROZ KESMEDEN GELDI - {(int)cirozKesme.Value} adet (genislik kurali " +
                          $"{cirozGenislik} derdi); boyuna donati adedi buna gore artti");

            int nMin = Math.Max(Bars.MinMontajAltAdetFor(bw), 2 + ciroz);

            // Kullanicinin IZIN VERILEN ADET tablosu. Taban degil, kesin
            // liste: bu genisligi kapsiyorsa kiris yalniz listedeki
            // adetlerden birini alabilir. 2+ciroz tabanini saglamayan
            // satirlar o kiris icin atlanir.
            var izinliAdetler = p.Ayarlar.IzinliAdetler(bw)
                                 .Where(x => x >= nMin).ToList();
            bool tabloKapsiyor = p.Ayarlar.TabloKapsiyor(bw);

            if (tabloKapsiyor && izinliAdetler.Count == 0)
                flags.Add($"ADET TABLOSU KULLANILAMADI - {Py.F(bw / 10.0, 0)} cm bandindaki " +
                          $"adetlerin hicbiri (2+ciroz) tabanini saglamiyor, taban {nMin}");

            double asTopI = Cm2ToMm2(r.AsTopI);
            double asTopM = Cm2ToMm2(r.AsTopMiddle);
            double asTopJ = Cm2ToMm2(r.AsTopJ);
            double asBotI = Cm2ToMm2(r.AsBotI);
            double asBotM = Cm2ToMm2(r.AsBotMiddle);
            double asBotJ = Cm2ToMm2(r.AsBotJ);

            double asBotMax = NanMax(asBotI, asBotM, asBotJ, 0.0);

            // Mesnet ustu esas alani: ETABS talebi ile bir onceki turda FIILEN
            // yerlestirilen ust donatinin buyugu.
            topFloor.TryGetValue((r.Story, r.Beam), out double onceki);
            double asTopMesnet = Math.Max(NanMax(asTopI, asTopJ, 0.0), onceki);

            // TBDY 7.4.2.1 - asgari donati orani (yaklasik d ile)
            double dYaklasik = Math.Max(h - pas - etr - 10.0, 1.0);
            double asRoMin = p.Yonetmelik.AsgariDonatiAlani(bw, dYaklasik, p.Fck, p.Fyk);

            // BURULMA ARTIK BURADA EKLENMEZ (kullanici karari, 2026-09-12).
            //
            // Talep dogrudan ETABS'in AsTopTotal / AsBotTotal sutunlarindan,
            // istasyon bolgesi bazinda okunuyor (bkz. Prepare.BurulmayiEkle);
            // burulma o sayilarin ICINDE. Ayrica eklemek CIFTE SAYMA olurdu.
            //
            // Bu deger yalnizca EKRANA yazmak icin duruyor.
            double burUst = Cm2ToMm2(r.BurulmaUstCm2);

            // Surekli ust donati orani: yonetmelik tabani 0.25, kullanici
            // buyutebilir. Buyudukce montaj buyur, mesnet ilavesi kuculur.
            double surekliOran = Math.Max(p.Yonetmelik.SurekliUstOran, p.SurekliUstOran);

            double montajNeed = Math.Max(Math.Max(asTopM, surekliOran * asTopMesnet), asRoMin);

            // Sayinin NEREDEN geldigi - 2. sayfada ipucu olarak gosteriliyor.
            string montajAciklama =
                $"gerekli {Py.F(montajNeed / 100.0, 2)} cm2 = "
                + $"en buyugu( aciklik ortasi {Py.F(asTopM / 100.0, 2)} ; "
                + $"{Py.G(surekliOran)} x mesnet ustu {Py.F(asTopMesnet / 100.0, 2)} "
                + $"= {Py.F(surekliOran * asTopMesnet / 100.0, 2)} ; "
                + $"asgari donati {Py.F(asRoMin / 100.0, 2)} )"
                + (burUst > 0.5
                    ? $"{Environment.NewLine}Bu sayilar ETABS'in TOPLAM talebidir "
                      + $"(egilme + burulma); bu kiriste burulma payi en cok "
                      + $"{Py.F(burUst / 100.0, 2)} cm2 ve ZATEN ICINDE."
                    : "")
                + $"{Environment.NewLine}Mesnet ustu, ETABS talebi ile bir onceki turda "
                + "FIILEN yerlestirilen ust donatinin buyugudur: yonetmelik acikligi "
                + "bastan basa gecen ust donatiyi MESNETTEKI ust donatiya baglar "
                + $"({p.Yonetmelik.Madde.OranGrubu})."
                + $"{Environment.NewLine}Orani 1. sayfadaki \"Surekli ust / mesnet ustu "
                + "orani\" kutusu belirler; yonetmelik tabani "
                + $"{Py.G(p.Yonetmelik.SurekliUstOran)}, altina inilemez."; 
            double altNeed = Math.Max(
                Math.Max(asBotMax, p.MesnetAltOranEtkin() * asTopMesnet), asRoMin);

            MontajAltSel? sel;

            if (izinliAdetler.Count > 0)
            {
                // IZIN VERILEN ADET TABLOSU. Adet artik aranmaz, denenir:
                // en kucukten baslanip yukari gidilir, ilk tutan kazanir.
                //
                // Her adayda mesnet ILAVESI de yoklanir: montaj kucuk
                // kalirsa ilave buyur ve kesite sigmayabilir. O durumda
                // listenin bir ustune gecilir - montaj buyudukce ilave
                // kuculur (kullanici karari, 2026-09-11).
                sel = null;
                var nedenler = new List<string>();

                foreach (int adet in izinliAdetler)
                {
                    var sonuc = Bars.AdetiDene(adet, montajNeed, altNeed, bw, pas, etr,
                        p.MontajCaplar, p.AltCaplar, p.YerlesimKurali(),
                        out int gerekenM, out int gerekenA);

                    if (sonuc != Bars.AdetSonucu.Tutar)
                    {
                        nedenler.Add(AdetNedeni(adet, sonuc, gerekenM, gerekenA, p, montajNeed, altNeed));
                        continue;
                    }

                    var aday = Bars.AdetIcinSec(adet, montajNeed, altNeed, bw, pas, etr,
                        p.MontajCaplar, p.AltCaplar, p.YerlesimKurali())!.Value;

                    if (!IlaveYerlesirMi(aday, asTopI, asTopJ, bw, p))
                    {
                        nedenler.Add($"{adet} adet: montaj {aday.N}Ø{aday.MontajCap} olurdu " +
                                     "ama mesnet ilavesi kesite yerlesmiyor");
                        continue;
                    }

                    sel = aday;
                    break;
                }

                if (sel == null)
                {
                    // Liste tukendi: kirisi DONATISIZ birakmak yerine (pafta "donati yok" der) taban
                    // durumundaki gibi serbest secime dusulur ve yuksek sesle bildirilir (2026-10-10).
                    sel = Bars.ChooseMontajAlt(montajNeed, altNeed, nMin, bw, pas, etr,
                        p.MontajCaplar, p.AltCaplar, prefer, p.YerlesimKurali());
                    flags.Add("ADET TABLOSU KULLANILAMADI - listedeki adetlerin hicbiri yetmedi" +
                              (sel is { } fs ? $", tablo DISI {fs.N} adet secildi" : "") + ": " +
                              string.Join("; ", nedenler));
                }
            }
            else
            {
                var kural = p.YerlesimKurali() with
                {
                    PuanMesnetUstMm2 = NanMax(asTopI, asTopJ, 0.0),
                    PuanIlaveCaplar = p.IlaveCaplar,
                    PuanIlaveCapSiniri = p.IlaveCapiMontajiGecmesin,
                };
                sel = Bars.ChooseMontajAlt(montajNeed, altNeed, nMin, bw, pas, etr,
                    p.MontajCaplar, p.AltCaplar, prefer, kural);

                string puanNotu = Bars.PuanAciklamasi(montajNeed, altNeed, nMin, bw, pas, etr,
                    p.MontajCaplar, p.AltCaplar, prefer, kural);
                if (puanNotu.Length > 0) flags.Add(puanNotu);
            }

            // ILAVE YERLESMIYORSA MONTAJ KALINLASTIRILIR (2026-11-04).
            // Ozellikle "ikinci sira yasak" acikken: 40 cm kesitte bir siraya 5 cubuk sigar,
            // 4 cubukluk ince montaj ilaveye tek bosluk birakir ve mesnet ETABS talebinin
            // ALTINDA kaliyordu (gercek modelde yuzlerce mesnet). Adet ayni kalir, montaj
            // capi listeden bir bir buyutulur; ilk yerlesen alinir.
            if (sel is { } s0 && !IlaveYerlesirMi(s0, asTopI, asTopJ, bw, p))
            {
                var yk = p.YerlesimKurali();
                foreach (int dm in p.MontajCaplar.Where(d => d > s0.MontajCap).OrderBy(d => d))
                {
                    int? ms = Bars.RowsFor(s0.N, dm, bw, pas, etr, 2, yk);
                    if (ms is null || (yk.TekSira && ms >= 2)) continue;

                    var aday = s0 with { MontajCap = dm, MontajSira = ms };
                    if (!IlaveYerlesirMi(aday, asTopI, asTopJ, bw, p)) continue;

                    flags.Add($"MONTAJ KALINLASTIRILDI - {s0.N}O{s0.MontajCap} ile mesnet ilavesi " +
                              $"kesite yerlesmiyordu, {s0.N}O{dm} secildi");
                    sel = aday;
                    break;
                }
            }

            // MESNET USTU TEK SIRA ICIN MONTAJ KALINLASTIRMA (2026-11-05, kullanici kurali:
            // "ikinci sira son care"). Bu montajla mesnet ilavesi montajla AYNI siraya sigmiyorsa
            // montaj capi listeden bir bir buyutulur; iki ucta da tek siraya sigan ilk cap alinir.
            // Kalin montaj ilave ihtiyacini dusurur (ornek: 50/70, 4O20 + 8O16 iki/uc sira ->
            // 4O25 + 2O25 tek sira). Hicbiri yetmezse montaj oldugu gibi kalir, ikinci sira kullanilir.
            if (sel is { } s2 && !IlaveTekSirada(s2, asTopI, asTopJ, bw, p))
            {
                var yk = p.YerlesimKurali();
                foreach (int dm in p.MontajCaplar.Where(d => d > s2.MontajCap).OrderBy(d => d))
                {
                    int? ms = Bars.RowsFor(s2.N, dm, bw, pas, etr, 2, yk);
                    if (ms is not 1) continue;

                    var aday = s2 with { MontajCap = dm, MontajSira = ms };
                    if (!IlaveTekSirada(aday, asTopI, asTopJ, bw, p)) continue;

                    flags.Add($"MONTAJ KALINLASTIRILDI - {s2.N}O{s2.MontajCap} ile mesnet ustu iki siraya " +
                              $"cikiyordu, {s2.N}O{dm} ile ilave montajla ayni siraya sigiyor");
                    sel = aday;
                    break;
                }
            }

            // ONCELIK: ETABS talebi > "ikinci sira yasak" (2026-11-04). Tek sirada hicbir
            // montaj/alt secenegi talebi karsilamiyorsa kiris DONATISIZ birakilmaz.
            if (sel is null && p.Ayarlar.IkinciSiraYasak)
            {
                sel = Bars.ChooseMontajAlt(montajNeed, altNeed, nMin, bw, pas, etr,
                    p.MontajCaplar, p.AltCaplar, prefer, p.YerlesimKurali() with { TekSira = false });
                if (sel is not null)
                    flags.Add("IKINCI SIRA YASAGI DELINDI - montaj/alt donati ETABS talebini tek sirada " +
                              "karsilayamiyor (kesit genisletilmeli ya da ikinci sira kabul edilmeli)");
            }

            // Komsuyla ORTAK ilave sigmadigi icin onceki turda konan montaj capi tabani.
            if (sel is { } s1 && montajCapTabani != null &&
                montajCapTabani.TryGetValue((r.Story, r.Beam), out int taban) && s1.MontajCap < taban)
            {
                var yk = p.YerlesimKurali();
                foreach (int dm in p.MontajCaplar.Where(d => d >= taban).OrderBy(d => d))
                {
                    int? ms = Bars.RowsFor(s1.N, dm, bw, pas, etr, 2, yk);
                    if (ms is null || (yk.TekSira && ms >= 2)) continue;
                    flags.Add($"MONTAJ KALINLASTIRILDI - komsu kirisle ORTAK mesnet ilavesi " +
                              $"{s1.N}O{s1.MontajCap} ile sigmiyordu, {s1.N}O{dm} secildi");
                    sel = s1 with { MontajCap = dm, MontajSira = ms };
                    break;
                }
            }

            double n, montajCap, altCap, montajSira, altSira, montajArea;
            double altAdet = double.NaN;   // otomatik secimde n'e esit, elle ayrilabilir

            if (sel == null)
            {
                int? oneri = Bars.SuggestMontajCap(montajNeed, altNeed, nMin, bw, pas, etr,
                    p.AltCaplar, p.YerlesimKurali());
                if (oneri is { } o && !p.MontajCaplar.Contains(o))
                {
                    string neden = OneriNedeni(o, bw, p);
                    suggestions.Ekle(o, neden);

                    flags.Add($"MONTAJ CAPI YETERSIZ - en az Ø{o} gerekiyor" +
                              (neden.Length > 0 ? " (" + neden + ")" : ""));
                }
                else
                {
                    // "Kesit veya cap listesi gozden gecir" tek basina
                    // kullaniciya hangi kutuyu duzeltecegini soylemiyordu.
                    //
                    // Teshis GERCEKTEN DENENEN ilk adette yapilir: cift sayi
                    // tercihi acikken taban yukari yuvarlanir ve tek sayilar
                    // hic denenmez. nMin uzerinden bakarsak "tutuyor" der ve
                    // sebep kaybolur.
                    var kural = p.YerlesimKurali();
                    int basAdet = kural.CiftAdet && nMin % 2 == 1 ? nMin + 1 : nMin;

                    var neden = Bars.AdetiDene(basAdet, montajNeed, altNeed, bw, pas, etr,
                        p.MontajCaplar, p.AltCaplar, kural,
                        out int gerekenM, out int gerekenA);

                    string metin = neden == Bars.AdetSonucu.Tutar
                        ? $"{basAdet} adet kesite sigiyor ama daha buyuk adetlerin " +
                          "hicbiri tutmadi"
                        : AdetNedeni(basAdet, neden, gerekenM, gerekenA, p, montajNeed, altNeed);

                    if (basAdet != nMin)
                        metin += $"; taban {nMin} idi, 'adetler cift sayi' tercihi " +
                                 $"{basAdet}'e yuvarladi ve {nMin} hic denenmedi";

                    // Asil engel kesitin TASIYABILECEGI en cok donatiysa onu soyle (2026-11-09, sentetik
                    // sinama): "4 adet montaj icin en kalin capla bile yetmiyor - daha cok adet gerekir"
                    // yaziyordu; 8O32 montaji karsiliyordu, sigmayan ALT idi ve cozum kesit buyutmekti.
                    {
                        int satirSay = kural.TekSira ? 1 : 2;
                        var asan = new List<string>();
                        foreach (var (ad, need, caplar) in new[] { ("montaj", montajNeed, p.MontajCaplar), ("alt", altNeed, p.AltCaplar) })
                        {
                            if (caplar.Count == 0 || double.IsNaN(need)) continue;
                            int dmax = caplar.Max();
                            int kap = Bars.RowCapacity(bw, pas, etr, dmax, kural);
                            double enCok = satirSay * kap * Bars.BarArea(dmax);
                            if (need > enCok + 0.5)
                                asan.Add($"{ad} {Py.F(need / 100.0, 1)} cm2 > sigan en cok {satirSay * kap}Ø{dmax} = " +
                                         $"{Py.F(enCok / 100.0, 1)} cm2");
                        }
                        if (asan.Count > 0)
                            metin = string.Join(", ", asan) + $" ({satirSay} sira) - KESIT BUYUTULMELI";
                    }

                    flags.Add("MONTAJ/ALT SIGMIYOR - " + metin);
                }

                n = montajCap = altCap = montajSira = altSira = double.NaN;
                montajArea = 0.0;
            }
            else
            {
                var s = sel.Value;
                n = s.N;
                montajCap = s.MontajCap;
                altCap = s.AltCap;
                montajSira = s.MontajSira ?? double.NaN;
                altSira = s.AltSira ?? double.NaN;
                montajArea = s.N * Bars.BarArea(s.MontajCap);
                altAdet = s.N;

                // Kullanici "montaj adedi = alt adedi" tercihini kapattiysa
                // HER IKI yuz kendi talebine kadar iner. Caplar degismez;
                // taban nMin'dir ve altina inilmez (ciroz her iki yuze de
                // cubuk ister).
                //
                // Kullanici kurali (2026-09-11): montaj SISIRILMEZ. Pratikte
                // montaj talebi daha dusuk kaliyor; eskiden alt yuzu
                // indiriyorduk, yanlis tarafti.
                if (!p.Ayarlar.MontajAltEsit)
                {
                    var kural = p.YerlesimKurali();

                    int nMontaj = Bars.EnAzAdet(montajNeed, (int)s.MontajCap, s.N, nMin,
                        bw, pas, etr, kural, izinliAdetler);
                    int nAlt = Bars.EnAzAdet(altNeed, (int)s.AltCap, s.N, nMin,
                        bw, pas, etr, kural, izinliAdetler);

                    // "Altta ustekinden adet olarak N'den fazla olmasin."
                    // Alt indirilemez (talebi karsiliyor), o yuzden MONTAJ
                    // yukseltilir.
                    int enCokFark = Math.Max(p.Ayarlar.AltUstAdetFarkiEnCok, 0);
                    if (nAlt - nMontaj > enCokFark)
                    {
                        int gerekli = nAlt - enCokFark;

                        // Yukseltilen adet DIGER kurallara da uymali: izin
                        // verilen adet listesi varsa ona, yoksa "adetler cift
                        // sayi" tercihine. Bu yuvarlama eksikti ve montaj
                        // 9 gibi TEK sayida kalabiliyordu - hem de sessizce
                        // (LOJISTIK-CIKTI, 2026-09-12).
                        int izinliG = p.Ayarlar.EnYakinIzinliUst(bw, gerekli);
                        if (izinliG > 0) gerekli = izinliG;
                        else if (p.Ayarlar.AdetCiftOlsun && gerekli % 2 == 1) gerekli++;

                        flags.Add($"MONTAJ ADEDI YUKSELTILDI - alt {nAlt}, montaj {nMontaj} " +
                                  $"olacakti; fark en cok {enCokFark} olabildigi icin " +
                                  $"montaj {gerekli} yapildi");
                        nMontaj = gerekli;
                    }

                    if (nMontaj != s.N || nAlt != s.N)
                    {
                        n = nMontaj;
                        montajArea = nMontaj * Bars.BarArea(s.MontajCap);
                        montajSira = Bars.RowsFor(nMontaj, s.MontajCap, bw, pas, etr, 2, kural)
                                     ?? montajSira;
                        altAdet = nAlt;
                        altSira = Bars.RowsFor(nAlt, s.AltCap, bw, pas, etr, 2, kural)
                                  ?? altSira;

                        flags.Add($"ADETLER AYRILDI - montaj {nMontaj}, alt {nAlt} " +
                                  "(esitlik tercihi kapali)");
                    }
                }

                if (s.AltSira is >= 2) flags.Add("ALT DONATI IKI SIRA");
                if (s.MontajSira is >= 2) flags.Add("MONTAJ IKI SIRA");
            }

            // --- govde donatisi ---
            double lengthOrZero = double.IsNaN(r.Length) ? 0.0 : r.Length;
            double lnM = lengthOrZero - (r.OffsetI + r.OffsetJ);
            double lnMm = Math.Max(lnM, 0.0) * 1000.0;

            // Konsola kisa kiris kurali uygulanmaz (kullanici karari, 2026-11-09).
            bool kisa = p.Yonetmelik.KisaKirisKatsayi > 0
                        && lnMm > 0 && lnMm < p.Yonetmelik.KisaKirisKatsayi * h
                        && !(konsollar?.Contains((r.Story, r.Beam)) ?? false);
            double dEff = h - pas - etr - 10.0;

            // Derin kiris sinirini TS 500 faydali yukseklikle, ACI toplam
            // yukseklikle olcer - olcu profilden geliyor.
            double derinOlcu = p.Yonetmelik.DerinKirisYuksekligeGore ? h : dEff;
            bool derin = lnMm > 0 && derinOlcu > 0
                         && lnMm < p.Yonetmelik.DerinKirisKatsayi * derinOlcu;

            double govdeNeed = p.Yonetmelik.GovdeOran * bw * h;
            var govdeCaplar = new List<int>(p.GovdeCaplar);

            if (kisa)
            {
                double mesnetToplam = NanMax(asTopI + asBotI, asTopJ + asBotJ);
                govdeNeed = Math.Max(govdeNeed,
                    p.Yonetmelik.KisaKirisGovdeOran * mesnetToplam);

                var buyuk = govdeCaplar.Where(d => d >= 12).ToList();
                govdeCaplar = buyuk.Count > 0 ? buyuk : new List<int> { 12 };

                flags.Add($"KISA KIRIS ({p.Yonetmelik.Madde.KisaKiris}) - govde donatisi " +
                          "%30 kuralina gore buyutuldu");
            }

            if (derin)
                // TS500 8.5 sadece bir yuzunden mesnetlenip KARSI yuzunden
                // yuklenen kirisler icin gecerlidir. ETABS ciktisi yukleme
                // bicimini soylemez; program karar VERMEZ, sorar.
                flags.Add($"DERIN KIRIS OLABILIR (ln<{Py.G(p.Yonetmelik.DerinKirisKatsayi)}" +
                          $"{(p.Yonetmelik.DerinKirisYuksekligeGore ? "h" : "d")}) - " +
                          $"{p.Yonetmelik.Madde.DerinKiris} YALNIZCA bir yuzunden " +
                          "mesnetlenip karsi yuzunden yuklenen kirisler icin gecerlidir. " +
                          "Bu kiris normal sekilde ustten yuklenip alttan mesnetleniyorsa " +
                          "madde UYGULANMAZ, done gecerlidir; degilse ozel hesap gerekir");

            // Sunek cerceve kirisi GEOMETRI kosullari (ACI 318 18.6.2.1).
            // TS 500 profilinde bu alanlar 0'dir ve hicbir sey yapilmaz.
            if (p.Yonetmelik.AsgariAciklikDCarpani > 0 && lnMm > 0 && dEff > 0
                && lnMm + 1e-6 < p.Yonetmelik.AsgariAciklikDCarpani * dEff)
            {
                flags.Add($"ACI 318 18.6.2.1 SAGLANMADI - temiz aciklik " +
                          $"{Py.F(lnMm, 0)} mm < " +
                          $"{Py.G(p.Yonetmelik.AsgariAciklikDCarpani)}d = " +
                          $"{Py.F(p.Yonetmelik.AsgariAciklikDCarpani * dEff, 0)} mm; " +
                          "bu kiris OZEL MOMENT CERCEVESI kirisi sayilmaz");
            }

            if (p.Yonetmelik.AsgariGenislikHOran > 0)
            {
                double bwGerek = Math.Min(p.Yonetmelik.AsgariGenislikHOran * h,
                                          p.Yonetmelik.AsgariGenislikMm);
                if (bw + 1e-6 < bwGerek)
                    flags.Add($"ACI 318 18.6.2.1 SAGLANMADI - govde genisligi " +
                              $"{Py.F(bw, 0)} mm < min(0.3h, " +
                              $"{Py.G(p.Yonetmelik.AsgariGenislikMm)}) = " +
                              $"{Py.F(bwGerek, 0)} mm");
            }

            // Govde donatisi HER kirise konmaz:
            //  - kisa kiris (TBDY 7.4.1.1c) ise ZORUNLU, esikten bagimsiz
            //  - kullanici kapattiysa ya da h esigin altindaysa KONMAZ
            bool govdeGerekli = kisa
                || (!p.GovdeKapali && (p.GovdeHEsigiMm <= 0 || h >= p.GovdeHEsigiMm));

            (int Adet, int Cap) govde = (0, 0);
            string govdeBayrak = "";

            if (govdeGerekli)
            {
                (govde, govdeBayrak) = GovdeSecim.Sec(
                    govdeNeed, h, pas, altCap, govdeCaplar,
                    Bars.Pref(prefer, "govde"), p.Yonetmelik);
            }
            else
            {
                govdeNeed = 0.0;
            }

            if (govdeBayrak.Length > 0) flags.Add(govdeBayrak);

            // --- ELLE MUDAHALE ---
            // "Done duzenle" sekmesindeki secimler programin secimini EZER.
            // Kontroller (FinalChecks) bundan SONRA calisir, yani kullanicinin
            // secimi de yonetmelik sinamalarindan gecer ve gerekirse bayraklanir.
            if (p.Override?.Bul(r.Story, r.Beam) is { } ov)
            {
                var oncekiN = n;

                // ETABS alt siniri icin geri donus noktasi (asagida).
                var otoMontaj = (n, montajCap, montajSira, montajArea);
                var otoAlt = (altCap, altAdet, altSira);

                if (ov.MontajCap is { } mc) montajCap = mc;
                if (ov.AltCap is { } ac) altCap = ac;

                // Montaj ve alt adedi otomatik secimde ORTAK; elle mudahalede
                // AYRILABILIR (kullanici karari). DoneRow tek bir 'n' tasidigi
                // icin montaj adedi ana adet sayiliyor, alt adedi ayrica.
                if (ov.MontajAdet is { } ma) n = ma;
                if (ov.AltAdet is { } aa) altAdet = aa;
                else if (ov.MontajAdet is not null && double.IsNaN(altAdet)) altAdet = n;

                if (!double.IsNaN(montajCap) && !double.IsNaN(n))
                {
                    montajArea = n * Bars.BarArea(montajCap);
                    montajSira = Bars.RowsFor((int)n, montajCap, bw, pas, etr,
                                              DoneSecenek.EnCokSira,
                                              p.YerlesimKurali()) ?? double.NaN;
                }

                double altN = double.IsNaN(altAdet) ? n : altAdet;
                if (!double.IsNaN(altCap) && !double.IsNaN(altN))
                    altSira = Bars.RowsFor((int)altN, altCap, bw, pas, etr,
                                           DoneSecenek.EnCokSira,
                                           p.YerlesimKurali()) ?? double.NaN;

                if (ov.GovdeAdet is { } ga || ov.GovdeCap is { } gc2)
                {
                    // Programin kendi sectigi govde - bayragi buna gore kuruyoruz.
                    double oncekiGovde = double.IsNaN(govde.Adet) ? 0.0 : govde.Adet;

                    govde = (ov.GovdeAdet ?? (int)oncekiGovde,
                             ov.GovdeCap ?? (int)(double.IsNaN(govde.Cap) ? 0 : govde.Cap));

                    // Otomatik govde secimine ait bayraklar artik gecersiz -
                    // "cap O16'ya buyutuldu" yazip govdeyi 0 birakmak yaniltir.
                    flags.RemoveAll(x => x.StartsWith("GOVDE ARALIGI", StringComparison.Ordinal));

                    // Zaten govde konmamis bir kirise "elle kaldirildi" demek
                    // yaniltici; bayrak yalnizca GERCEKTEN kaldirildiysa.
                    if (govde.Adet <= 0 && oncekiGovde > 0)
                        flags.Add("GOVDE DONATISI ELLE KALDIRILDI");
                }

                // ETABS ALT SINIRI (kullanici kurali, 2026-11-04): elle verilen montaj
                // aciklik ortasindaki, elle verilen alt donati herhangi bir kesitteki ETABS
                // talebinin altindaysa UYGULANMAZ - programin secimi kalir.
                if (!double.IsNaN(n) && !double.IsNaN(montajCap) &&
                    n * Bars.BarArea(montajCap) + 0.5 < asTopM)
                {
                    flags.Add($"ELLE MONTAJ UYGULANMADI ({Py.F(n, 0)}O{Py.F(montajCap, 0)} = " +
                              $"{Py.F(n * Bars.BarArea(montajCap) / 100.0, 2)} cm2 < ETABS aciklik " +
                              $"{Py.F(asTopM / 100.0, 2)} cm2) - programin secimi kaldi");
                    (n, montajCap, montajSira, montajArea) = otoMontaj;
                }

                double altNKontrol = double.IsNaN(altAdet) ? n : altAdet;
                if (!double.IsNaN(altCap) && !double.IsNaN(altNKontrol) &&
                    altNKontrol * Bars.BarArea(altCap) + 0.5 < asBotMax)
                {
                    flags.Add($"ELLE ALT UYGULANMADI ({Py.F(altNKontrol, 0)}O{Py.F(altCap, 0)} = " +
                              $"{Py.F(altNKontrol * Bars.BarArea(altCap) / 100.0, 2)} cm2 < ETABS " +
                              $"{Py.F(asBotMax / 100.0, 2)} cm2) - programin secimi kaldi");
                    (altCap, altAdet, altSira) = otoAlt;
                    if (double.IsNaN(altAdet)) altAdet = otoMontaj.n;
                }

                flags.Add("ELLE SECILDI - done 'Done duzenle' sekmesinden verildi");

                if (!double.IsNaN(oncekiN) && !double.IsNaN(n) && Math.Abs(oncekiN - n) > 0.5)
                    flags.Add($"ELLE ADET DEGISTI: {Py.F(oncekiN, 0)} -> {Py.F(n, 0)} " +
                              "(ciroz ve etriye kollari bu adede gore GOZDEN GECIRILMELI)");
            }

            // MESNET USTU TALEBI = egilme + BURULMA payi.
            //
            // Burulmanin boyuna payi montajNeed'e ekleniyordu ama mesnet
            // ilavesine EKLENMIYORDU. Sonuc: burulmali kiriste mesnet ustu
            // tam burulma payi kadar EKSIK kaliyordu ve bu hicbir yerde
            // gorunmuyordu (kullanici 2026-09-12'de fark etti: ETABS 38.37
            // diyor, program 34.25 okuyordu; fark 4.12 = burulma payi).
            // asTopI / asTopJ zaten o UCTAKI TOPLAM talep (egilme + burulma).
            double needI = Math.Max(0.0, asTopI - montajArea);
            double needJ = Math.Max(0.0, asTopJ - montajArea);

            // DEGISIKLIK (kullanici, 2026-10-10: "50 genislik icin 6 adet diyorum, 6 koymuyor - olmuyorsa
            // NIYE olmuyor ogrenmek isterim"): tablo bu genisligi kapsiyor ve tablodaki bir adet SECILMEDIYSE
            // her adedin neden elendigi yazilir. (Bayrak metninde ';' yok - bayraklar '; ' ile ayrilir.)
            {
                var tumIzinli = p.Ayarlar.IzinliAdetler(bw);
                if (tumIzinli.Count > 0)
                {
                    var nedenler = new List<string>();
                    foreach (int a in tumIzinli)
                    {
                        if (!double.IsNaN(n) && (int)n == a) continue;
                        if (a < nMin)
                        {
                            nedenler.Add($"{a} adet: taban 2+ciroz = {nMin} " +
                                         $"(ciroz {ciroz}" + (cirozVar && cirozKesme!.Value > cirozGenislik ? ", KESMEDEN geldi" : "") + ")");
                            continue;
                        }
                        var sonucA = Bars.AdetiDene(a, montajNeed, altNeed, bw, pas, etr,
                            p.MontajCaplar, p.AltCaplar, p.YerlesimKurali(), out int gm, out int ga);
                        nedenler.Add(sonucA == Bars.AdetSonucu.Tutar
                            ? $"{a} adet: kesite sigiyor ve talebi karsiliyor ama daha az celikli/uygun aday secildi"
                            : AdetNedeni(a, sonucA, gm, ga, p, montajNeed, altNeed));
                    }
                    if (nedenler.Count > 0)
                        flags.Add($"ADET TABLOSU ({Py.F(bw / 10.0, 0)} cm: {string.Join("/", tumIzinli)}) - secilen " +
                                  (double.IsNaN(n) ? "YOK" : ((int)n).ToString()) + ". Kullanilmayanlar: " +
                                  string.Join(" | ", nedenler));
                }
            }

            double xi, yi, xj, yj;
            if (points.TryGetValue(r.UniquePtI, out var pi) &&
                points.TryGetValue(r.UniquePtJ, out var pj))
            {
                xi = pi.X; yi = pi.Y; xj = pj.X; yj = pj.Y;
            }
            else
            {
                xi = yi = xj = yj = double.NaN;
                // Koordinat SADECE cizim ve sureklilik kumelemesi icindir;
                // mesnet ilavesi yine de hesaplanir.
                // NOT: bayrak metinlerinde ';' kullanilmaz - flags '; ' ile ayrilir.
                flags.Add("KOORDINAT BULUNAMADI - DXF'te cizilemez, mesnet ilavesi komsu " +
                          "kirislerle ORTAKLASTIRILAMADI ve bu kirise ozel secildi");
            }

            rows.Add(new DoneRow
            {
                Story = r.Story,
                Beam = r.Beam,
                UniqueName = r.UniqueName,
                Section = r.Section,
                BurulmaUstCm2 = r.BurulmaUstCm2,
                BurulmaAltCm2 = r.BurulmaAltCm2,
                BurulmaEnineCm2M = r.BurulmaEnineCm2M,
                EnineToplamCm2M = r.EnineToplamCm2M,
                BwMm = bw,
                HMm = h,
                LnM = Py.Round(lnM, 3),
                CirozAdedi = ciroz,
                NMin = nMin,
                MontajAdet = n,
                MontajCap = montajCap,
                MontajSira = montajSira,
                AltAdet = double.IsNaN(altAdet) ? n : altAdet,
                AltCap = altCap,
                AltSira = altSira,
                GovdeAdet = govde.Adet,
                GovdeCap = govde.Cap,
                AsTopICm2 = Mm2ToCm2(asTopI),
                AsTopMCm2 = Mm2ToCm2(asTopM),
                AsTopJCm2 = Mm2ToCm2(asTopJ),
                AsBotMaxCm2 = Mm2ToCm2(asBotMax),
                MontajGerekCm2 = Mm2ToCm2(montajNeed),
                MontajGerekAciklama = montajAciklama,
                AltGerekCm2 = Mm2ToCm2(altNeed),
                GovdeGerekCm2 = Mm2ToCm2(govdeNeed),
                NeedIMm2 = needI,
                NeedJMm2 = needJ,
                UniquePtI = r.UniquePtI,
                UniquePtJ = r.UniquePtJ,
                Xi = xi, Yi = yi, Xj = xj, Yj = yj,
                KisaKiris = kisa,
                DerinKiris = derin,
                Flags = string.Join("; ", flags),
            });

            // Mesnet ilavesi HER kiris icin uretilir. Koordinat yoksa dogrultu
            // bilinemez; boyle uclar hicbir kumeye girmez.
            double ux, uy;
            if (double.IsNaN(xi))
            {
                ux = uy = double.NaN;
            }
            else
            {
                double dx = xj - xi, dy = yj - yi;
                // math.hypot - ne sqrt(dx*dx+dy*dy) ne de double.Hypot.
                // Ucu de son bitte ayrilabiliyor ve yon kosinusleri Python'la
                // tutmuyor; gercek veride ikisi de yakalandi (bkz. Py.Hypot).
                double L = Py.Hypot(dx, dy);
                if (L == 0.0) L = 1.0;   // Python: "or 1.0"
                ux = dx / L;
                uy = dy / L;
            }

            foreach (var (end, px, py, need) in new[]
                     {
                         ("I", xi, yi, needI),
                         ("J", xj, yj, needJ),
                     })
            {
                endRecords.Add(new EndRecord
                {
                    Story = r.Story,
                    Beam = r.Beam,
                    End = end,
                    Point = end == "I" ? r.UniquePtI : r.UniquePtJ,
                    X = px, Y = py, Ux = ux, Uy = uy,
                    Boy = Math.Max(lnM, 0.0),
                    Need = need,
                    Bw = bw,
                    MontajAdet = double.IsNaN(n) ? 0 : (int)n,
                    MontajCap = double.IsNaN(n) ? 0 : (int)montajCap,
                });
            }
        }

        return (rows, endRecords, suggestions);
    }

    /// <summary>
    /// Onerilen cap ve NEDENI. Kullanici "listemde Ø28 isaretli, nasil olur
    /// da Ø26 gerekiyor?" diye sordu; cevabi diyalogda yazmak icin sebep de
    /// tasiniyor.
    /// </summary>
    private sealed class CapOnerisi
    {
        public readonly Py.Counter<int> Sayac = new();
        public readonly Dictionary<int, SortedSet<string>> Neden = new();

        public int Count => Sayac.Count;

        public void Ekle(int cap, string neden)
        {
            Sayac.Add(cap);
            if (neden.Length == 0) return;

            if (!Neden.TryGetValue(cap, out var k))
                Neden[cap] = k = new SortedSet<string>(StringComparer.Ordinal);

            k.Add(neden);
        }
    }

    /// <summary>
    /// Listede ONERILENDEN BUYUK capler isaretliyken neden yetmiyor?
    ///
    /// Tek sebep kaldi: kalin cubuklar siraya sigmiyor. (bw/N cap siniri
    /// 2026-09-12'de yazilimdan tamamen kaldirildi.)
    /// </summary>
    private static string OneriNedeni(int oneri, double bw, DesignParams p)
    {
        var buyukler = p.MontajCaplar.Where(c => c > oneri).OrderBy(c => c).ToList();
        if (buyukler.Count == 0) return "listede daha buyuk cap yok";

        return $"listedeki Ø{string.Join("/Ø", buyukler)} bu kesitte siraya "
             + $"sigmiyor (bw={Py.F(bw, 0)} mm)";
    }

    // ==================================================================
    //  mesnet ilavesi ortaklastirmasi
    // ==================================================================

    /// <summary>
    /// Mesnet ilavelerini, ayni dugumu paylasan ES DOGRULTULU kirisler icin
    /// ORTAK olacak sekilde secer.
    /// </summary>
    private static (Dictionary<(string, string, int), SupportLabel>,
                    Dictionary<(string, string, string), IlaveSel?>)
        SelectIlave(List<EndRecord> endRecords, DesignParams p,
                    Dictionary<string, Dictionary<string, int?>>? preferByStory)
    {
        var supports = new Dictionary<(string, string, int), SupportLabel>();
        var beamIlave = new Dictionary<(string, string, string), IlaveSel?>();

        if (endRecords.Count == 0) return (supports, beamIlave);

        // groupby(["Story","point"]) - anahtarlar SIRALI gezilir, grup icinde
        // satir sirasi korunur.
        var gruplar = new Dictionary<(string, string), List<EndRecord>>();
        foreach (var e in endRecords)
        {
            var key = (e.Story, e.Point);
            if (!gruplar.TryGetValue(key, out var liste))
                gruplar[key] = liste = new List<EndRecord>();
            liste.Add(e);
        }

        foreach (var key in gruplar.Keys
                     .OrderBy(k => k.Item1, StringComparer.Ordinal)
                     .ThenBy(k => k.Item2, StringComparer.Ordinal))
        {
            var (story, point) = key;
            var grp = gruplar[key];

            int? prefer = null;
            if (preferByStory != null && preferByStory.TryGetValue(story, out var pd))
                prefer = Bars.Pref(pd, "ilave");

            var clusters = CollinearClusters(grp);

            for (int ci = 0; ci < clusters.Count; ci++)
            {
                var cluster = clusters[ci];
                double need = cluster.Max(e => e.Need);
                double bwMin = cluster.Min(e => e.Bw);

                // Her kiris KENDI genisligi + KENDI montaji ile degerlendirilir
                var contexts = cluster
                    .Select(e => (e.Bw, (e.MontajAdet, (double)e.MontajCap)))
                    .ToList();

                IlaveSel? sel;
                if (need <= 0)
                {
                    sel = null;
                }
                else
                {
                    // ILAVE CAPI MONTAJDAN EN COK BIR KADEME BUYUK (kullanici kurali).
                    // Ilave mesnette ORTAK secildigi icin baglayici olan
                    // kumedeki EN KUCUK montaj capidir.
                    var ilaveCaplar = p.IlaveCaplar;
                    bool capKisitiDustu = false;

                    if (p.IlaveCapiMontajiGecmesin)
                    {
                        var kisitli = Bars.IlaveCaplariSinirla(p.IlaveCaplar, cluster.Min(e => e.MontajCap));

                        if (kisitli.Count > 0 &&
                            Bars.ChooseBars(need, kisitli, 1, bwMin, p.PaspayiMm,
                                            p.EtriyeCapMm, prefer, 2, contexts,
                                            p.IlaveYerlesimKurali()) != null)
                            ilaveCaplar = kisitli;
                        else
                            capKisitiDustu = true;
                    }

                    var bs = Bars.ChooseBars(need, ilaveCaplar, 1, bwMin,
                        p.PaspayiMm, p.EtriyeCapMm, prefer, 2, contexts,
                        p.IlaveYerlesimKurali());

                    // Bir kademe buyuk cap YALNIZ tek siraya sigdirmak icindir. Secim yine iki
                    // sira cikiyorsa montaj capini gecmeyen caplarla secilir: aksi halde "az
                    // adet / yuksek cap" tercihi 4O16 yerine 3O20 secip sira kazandirmadan
                    // celigi %17 artiriyordu (gercek modelde ~5 t).
                    if (bs is { TopRows: >= 2 } && p.IlaveCapiMontajiGecmesin)
                    {
                        double enInceMontaj = cluster.Min(e => e.MontajCap);
                        var esit = ilaveCaplar.Where(d => d <= enInceMontaj + 1e-9).ToList();
                        if (esit.Count > 0 && Bars.ChooseBars(need, esit, 1, bwMin, p.PaspayiMm,
                                p.EtriyeCapMm, prefer, 2, contexts, p.IlaveYerlesimKurali()) is { } be
                            && be.TopRows <= bs.Value.TopRows)
                            bs = be;
                    }

                    // COK CUBUKLU ILAVE (kullanici, 2026-11-06: "9O20 montaj, ilave 11O20 cikiyor -
                    // capi artirip adedi dusurebiliriz"). Ilave montaj araliklarina sigmiyor ve zaten
                    // ikinci siraya iniyorsa, cap TAVANI artik bir sey kazandirmiyor: butun ilave
                    // caplari denenir, sira sayisini kotulestirmeyen ve en cok %15 fazla celikle
                    // EN AZ cubuklu secenek alinir (11O20 = 34.6 -> 6O28 = 36.9 cm2).
                    if (bs is { TopRows: >= 2 } cur && cur.N > cluster.Min(e => e.MontajAdet) - 1)
                    {
                        var kr = p.IlaveYerlesimKurali();
                        double curAlan = cur.N * Bars.BarArea(cur.D);
                        (int N, int D, int Rows, int TRows, double Alan)? enIyi = null;
                        foreach (int d in p.IlaveCaplar.Distinct().OrderBy(x => x))
                        {
                            int nn = Math.Max(1, (int)Math.Ceiling(need / Bars.BarArea(d) - 1e-9));
                            if (kr.CiftAdet && nn % 2 == 1) nn++;
                            double alan = nn * Bars.BarArea(d);
                            if (alan > curAlan * 1.15 + 1e-6) continue;
                            if (Bars.RowsFor(nn, d, bwMin, p.PaspayiMm, p.EtriyeCapMm, 2, kr) is not { } rr) continue;
                            int tr = contexts.Max(c => Bars.TopRowsNeeded(c.Bw, p.PaspayiMm, p.EtriyeCapMm,
                                                                          c.Item2, (nn, (double)d), kr));
                            if (tr > cur.TopRows) continue;
                            if (enIyi is null || nn < enIyi.Value.N ||
                                (nn == enIyi.Value.N && alan < enIyi.Value.Alan))
                                enIyi = (nn, d, rr, tr, alan);
                        }
                        if (enIyi is { } ei && ei.N < cur.N)
                            bs = new BarSel(ei.N, ei.D, ei.Rows, ei.TRows);
                    }

                    // Kural gevsedi ise bunu FinalChecks bayrakliyor; burada
                    // ayrica kayit tutmuyoruz ki tek bir dogruluk kaynagi olsun.
                    _ = capKisitiDustu;

                    sel = bs is { } b
                        ? new IlaveSel { N = b.N, D = b.D, Rows = b.Rows, TopRows = b.TopRows }
                        : IlaveSel.SigmiyorSel;

                    // ONCELIK SIRASI: ETABS talebi > "ikinci sira yasak" tercihi (2026-11-04).
                    // Tek sirada karsilanamiyorsa mesnet eksik BIRAKILMAZ; ikinci siraya
                    // gecilir ve bu acikca yazilir.
                    if (sel.Sigmiyor && p.Ayarlar.IkinciSiraYasak)
                    {
                        var gevsek = p.IlaveYerlesimKurali() with { TekSira = false };
                        var bs2 = Bars.ChooseBars(need, ilaveCaplar, 1, bwMin, p.PaspayiMm,
                                      p.EtriyeCapMm, prefer, 2, contexts, gevsek)
                               ?? Bars.ChooseBars(need, p.IlaveCaplar, 1, bwMin, p.PaspayiMm,
                                      p.EtriyeCapMm, prefer, 2, contexts, gevsek);
                        if (bs2 is { } b2)
                            sel = new IlaveSel
                            {
                                N = b2.N, D = b2.D, Rows = b2.Rows, TopRows = b2.TopRows,
                                Not = "IKINCI SIRA YASAGI DELINDI - ETABS talebi tek sirada " +
                                      "karsilanamiyor (kesit genisletilmeli ya da ikinci sira kabul edilmeli)",
                            };
                    }
                }

                // ELLE MUDAHALE: kumedeki herhangi bir kirise ilave verilmisse
                // kumenin TAMAMI onu alir. Ilave zaten mesnette ortak seciliyor
                // (kullanici karari), o yuzden tek bir secim butun kumeyi baglar.
                foreach (var e in cluster)
                {
                    if (p.Override?.Bul(story, e.Beam) is not { } ov) continue;

                    int? oAdet = e.End == "I" ? ov.IlaveAdetI : ov.IlaveAdetJ;
                    int? oCap = e.End == "I" ? ov.IlaveCapI : ov.IlaveCapJ;
                    if (oAdet is not { } na || oCap is not { } nd) continue;

                    // ETABS ALT SINIRI (kullanici kurali, 2026-11-04): elle ilave, mesnette
                    // ETABS'in istedigi alani (montaj dustukten sonra kalan) karsilamiyorsa
                    // UYGULANMAZ, program kendi secimini korur. Eskiden uygulanip yalniz
                    // "ELLE SECILDI" yaziliyordu - mesnet sessizce eksik kaliyordu.
                    double elleAlan = na <= 0 ? 0.0 : na * Bars.BarArea(nd);
                    if (elleAlan + 0.5 < need)
                    {
                        string neden = $"ELLE ILAVE UYGULANMADI ({e.Beam} {e.End}: " +
                                       (na <= 0 ? "ilavesiz" : $"{na}O{nd}") +
                                       $" = {Py.F(elleAlan / 100.0, 2)} cm2 < gereken {Py.F(need / 100.0, 2)} cm2, " +
                                       "ETABS talebinin altina inilemez) - programin secimi kaldi";
                        sel = sel is null
                            ? null
                            : new IlaveSel { Sigmiyor = sel.Sigmiyor, N = sel.N, D = sel.D,
                                             Rows = sel.Rows, TopRows = sel.TopRows, ElleRed = neden };
                        break;
                    }

                    sel = na <= 0
                        ? null
                        : new IlaveSel
                        {
                            N = na,
                            D = nd,
                            Rows = Bars.RowsFor(na, nd, bwMin, p.PaspayiMm, p.EtriyeCapMm,
                                                DoneSecenek.EnCokSira,
                                                p.YerlesimKurali()) ?? 1,

                            // TopRows onceden 1 SABIT yaziliyordu; elle secilen
                            // ilavede "montaj + ilave ayni ust siraya sigmiyor"
                            // uyarisi (paftadaki '*' ve UYARI katmani) sessizce
                            // kayboluyordu. Otomatik secimdeki hesabin AYNISI:
                            // kumedeki her kiris kendi montaji ile degerlendirilir,
                            // en kotusu gecerlidir.
                            TopRows = contexts.Max(c => Bars.TopRowsNeeded(
                                c.Bw, p.PaspayiMm, p.EtriyeCapMm, c.Item2,
                                (na, (double)nd), p.YerlesimKurali())),
                        };
                    break;
                }

                foreach (var e in cluster)
                    beamIlave[(story, e.Beam, e.End)] = sel;

                // Koordinati olmayan uclar cizilemez; supports yalnizca DXF icin.
                bool hasXy = !double.IsNaN(cluster[0].X) && !double.IsNaN(cluster[0].Y);
                if (sel != null && hasXy)
                {
                    // Etiket, kumenin ILK kirisinin govdesine dogru yazilir.
                    double yon = cluster[0].End == "I" ? 1.0 : -1.0;
                    supports[(story, point, ci)] = new SupportLabel
                    {
                        X = cluster[0].X,
                        Y = cluster[0].Y,
                        N = sel.Sigmiyor ? null : sel.N,
                        D = sel.Sigmiyor ? null : sel.D,
                        Rows = sel.Sigmiyor ? null : sel.Rows,
                        TopRows = sel.Sigmiyor ? null : sel.TopRows,
                        Ux = cluster[0].Ux,
                        Uy = cluster[0].Uy,
                        Yon = yon,
                        Boy = cluster[0].Boy,
                        Uclar = cluster.Select(e => (e.Beam, e.End)).ToList(),
                    };
                }
            }
        }

        return (supports, beamIlave);
    }

    /// <summary>
    /// Ayni noktada birlesen kiris uclarini yaklasik ayni dogrultuda olanlar
    /// bir arada olacak sekilde kumeler.
    /// </summary>
    private static List<List<EndRecord>> CollinearClusters(List<EndRecord> items)
    {
        var clusters = new List<List<EndRecord>>();

        foreach (var e in items)
        {
            // Dogrultusu bilinmeyen uc hicbir kumeye katilmaz ve baska uclari
            // da kendine cekmez - kendi basina degerlendirilir.
            if (double.IsNaN(e.Ux) || double.IsNaN(e.Uy))
            {
                clusters.Add(new List<EndRecord> { e });
                continue;
            }

            bool placed = false;
            foreach (var cl in clusters)
            {
                var refE = cl[0];
                if (double.IsNaN(refE.Ux)) continue;

                if (Math.Abs(e.Ux * refE.Ux + e.Uy * refE.Uy) >= CollinearCos)
                {
                    cl.Add(e);
                    placed = true;
                    break;
                }
            }

            if (!placed) clusters.Add(new List<EndRecord> { e });
        }

        return clusters;
    }

    // ==================================================================
    //  cap standartlastirmasi ve yakinsama
    // ==================================================================

    /// <summary>Her kat icin en cok kullanilan caplar (standartlastirma hedefi).</summary>
    private static Dictionary<string, Dictionary<string, int?>> DominantDiameters(
        List<DoneRow> rows, Dictionary<(string, string, string), IlaveSel?> supportsByBeam)
    {
        var byStory = new Dictionary<string, Dictionary<string, Py.Counter<int>>>(StringComparer.Ordinal);
        var storyOrder = new List<string>();

        Dictionary<string, Py.Counter<int>> Al(string story)
        {
            if (!byStory.TryGetValue(story, out var d))
            {
                d = new Dictionary<string, Py.Counter<int>>(StringComparer.Ordinal)
                {
                    ["montaj"] = new(), ["alt"] = new(), ["govde"] = new(), ["ilave"] = new(),
                };
                byStory[story] = d;
                storyOrder.Add(story);
            }
            return d;
        }

        foreach (var row in rows)
        {
            var d = Al(row.Story);
            foreach (var (rol, cap) in new[]
                     {
                         ("montaj", row.MontajCap), ("alt", row.AltCap), ("govde", row.GovdeCap),
                     })
            {
                if (!double.IsNaN(cap)) d[rol].Add((int)cap);
            }
        }

        foreach (var kv in supportsByBeam)
        {
            if (kv.Value is { Sigmiyor: false } sel)
                Al(kv.Key.Item1)["ilave"].Add(sel.D);
        }

        var prefer = new Dictionary<string, Dictionary<string, int?>>(StringComparer.Ordinal);
        foreach (var story in storyOrder)
        {
            var counters = byStory[story];
            prefer[story] = counters.ToDictionary(
                kv => kv.Key,
                kv => kv.Value.Count > 0 ? (int?)kv.Value.MostCommon() : null,
                StringComparer.Ordinal);
        }

        return prefer;
    }

    /// <summary>Her kiris icin FIILEN yerlestirilen en buyuk mesnet ustu alani (mm2).</summary>
    private static Dictionary<(string, string), double> ProvidedTopByBeam(
        List<DoneRow> rows, Dictionary<(string, string, string), IlaveSel?> beamIlave)
    {
        var outp = new Dictionary<(string, string), double>();

        foreach (var row in rows)
        {
            if (double.IsNaN(row.MontajAdet)) continue;

            double montajArea = row.MontajAdet * Bars.BarArea(row.MontajCap);
            double best = 0.0;

            foreach (var end in new[] { "I", "J" })
            {
                double ilave = Get(beamIlave, (row.Story, row.Beam, end))?.Area ?? 0.0;
                best = Math.Max(best, montajArea + ilave);
            }

            outp[(row.Story, row.Beam)] = best;
        }

        return outp;
    }

    private static bool SameSelection(List<DoneRow> a, List<DoneRow> b)
    {
        if (a.Count != b.Count) return false;

        for (int i = 0; i < a.Count; i++)
        {
            if (!Ayni(a[i].MontajAdet, b[i].MontajAdet)) return false;
            if (!Ayni(a[i].MontajCap, b[i].MontajCap)) return false;
            if (!Ayni(a[i].AltCap, b[i].AltCap)) return false;
            if (!Ayni(a[i].GovdeAdet, b[i].GovdeAdet)) return false;
            if (!Ayni(a[i].GovdeCap, b[i].GovdeCap)) return false;
        }

        return true;

        // Python: ikisi de NaN ise ESIT sayilir (pd.isna kontrolu).
        static bool Ayni(double x, double y)
            => (double.IsNaN(x) && double.IsNaN(y)) || x == y;
    }

    private static bool SameIlave(
        Dictionary<(string, string, string), IlaveSel?> a,
        Dictionary<(string, string, string), IlaveSel?> b)
    {
        if (a.Count != b.Count) return false;

        foreach (var kv in a)
        {
            if (!b.TryGetValue(kv.Key, out var other)) return false;
            if (kv.Value == null && other == null) continue;
            if (kv.Value == null || other == null) return false;
            if (!kv.Value.Equals(other)) return false;
        }

        return true;
    }

    // ==================================================================
    //  yardimcilar
    // ==================================================================

    private static IlaveSel? Get(Dictionary<(string, string, string), IlaveSel?> d,
                                 (string, string, string) key)
        => d.TryGetValue(key, out var v) ? v : null;

    /// <summary>np.nanmax karsiligi: NaN'lar goz ardi edilir.</summary>
    private static double NanMax(params double[] xs)
    {
        double best = double.NaN;
        foreach (var x in xs)
        {
            if (double.IsNaN(x)) continue;
            if (double.IsNaN(best) || x > best) best = x;
        }
        return best;
    }

    private static double Cm2ToMm2(double v) => double.IsNaN(v) ? 0.0 : v * 100.0;

    private static double Mm2ToCm2(double v) => double.IsNaN(v) ? double.NaN : Py.Round(v / 100.0, 2);

    private static DoneRow RowBase(PreparedBeam r, string flag) => new()
    {
        Story = r.Story,
        Beam = r.Beam,
        UniqueName = r.UniqueName,
        Section = r.Section,
        BurulmaUstCm2 = r.BurulmaUstCm2,
        BurulmaAltCm2 = r.BurulmaAltCm2,
        BurulmaEnineCm2M = r.BurulmaEnineCm2M,
        EnineToplamCm2M = r.EnineToplamCm2M,
        UniquePtI = "",
        UniquePtJ = "",
        KisaKiris = false,
        DerinKiris = false,
        Flags = flag,
    };

    // ==================================================================
    //  son kontroller (SAGLANAN donati uzerinden)
    // ==================================================================

    private static void FinalChecks(List<DoneRow> done,
        Dictionary<(string, string, string), IlaveSel?> beamIlave, DesignParams p)
    {
        double pas = p.PaspayiMm, etr = p.EtriyeCapMm;

        // Tek bir kirisin baglandigi dugum = serbest uc olabilir (konsol/balkon).
        var derece = new Dictionary<(string, string), int>();
        foreach (var r in done)
        {
            Say((r.Story, r.UniquePtI));
            Say((r.Story, r.UniquePtJ));
        }

        void Say((string, string) k)
            => derece[k] = derece.TryGetValue(k, out int v) ? v + 1 : 1;

        foreach (var r in done)
        {
            var f = new List<string>();

            foreach (var (end, pt) in new[] { ("I", r.UniquePtI), ("J", r.UniquePtJ) })
            {
                if (pt.Length > 0 && derece.TryGetValue((r.Story, pt), out int c) && c == 1)
                    f.Add($"{end} UCUNA BASKA KIRIS BAGLANMIYOR - konsol/serbest uc " +
                          "olabilir; kisa kiris kurali ve mesnet ilavesi elle kontrol edilmeli");
            }

            if (double.IsNaN(r.MontajAdet))
            {
                r.Flags = Birlestir(r.Flags, string.Join("; ", f));
                continue;
            }

            int n = (int)r.MontajAdet, dm = (int)r.MontajCap, da = (int)r.AltCap;
            double montajArea = n * Bars.BarArea(dm);
            // DUZELTME (2026-10-10): 'montaj adedi = alt adedi' kapaliyken alt kendi adedini alir; alan MONTAJ
            // adediyle hesaplaniyordu ve oran bayragi yanlis cikiyordu (D1-V52 B4: 4 yerine 5 O16, 0.0025 'saglanmadi').
            double altArea = (double.IsNaN(r.AltAdet) ? n : (int)r.AltAdet) * Bars.BarArea(da);

            // DUZELTME (2026-11-09, sentetik sinama): sureklilik / esitlik montaji ya da alti KOMSU
            // kirisin (adet, cap) degeriyle degistirdiginde sira sayisi eskisi kaliyordu: 30 cm'lik
            // kiriste 5O16 "1 sira" yaziliyordu (2 sira gerekir). Sira burada kendi genisligiyle yenilenir.
            foreach (bool altMi in new[] { false, true })
            {
                int adet = altMi ? (double.IsNaN(r.AltAdet) ? n : (int)r.AltAdet) : n;
                int cap = altMi ? da : dm;
                int kap = Bars.RowCapacity(r.BwMm, pas, etr, cap, p.YerlesimKurali());
                if (kap <= 0 || adet <= 0) continue;
                int sira = (int)Math.Ceiling(adet / (double)kap);
                double eski = altMi ? r.AltSira : r.MontajSira;
                if (!double.IsNaN(eski) && (int)eski == sira) continue;
                if (altMi) r.AltSira = sira; else r.MontajSira = sira;
                string ad = altMi ? "ALT DONATI" : "MONTAJ";
                if (sira >= 2 && !r.Flags.Contains($"{ad} IKI SIRA")) f.Add($"{ad} IKI SIRA");
                if (sira >= 2 && p.Ayarlar.IkinciSiraYasak)
                    f.Add($"IKINCI SIRA YASAGI DELINDI - {ad.ToLowerInvariant()} {adet}Ø{cap} komsu kiristen " +
                          $"geldi, {Py.F(r.BwMm / 10, 0)} cm'de {kap} cubuk sigiyor");
            }

            int rowsTop = 1;
            foreach (var end in new[] { "I", "J" })
            {
                var sel = Get(beamIlave, (r.Story, r.Beam, end));
                double sira = sel is { Sigmiyor: false } s ? s.Rows : double.NaN;

                if (end == "I") r.IlaveSiraI = sira; else r.IlaveSiraJ = sira;

                if (sel is { Sigmiyor: false } t)
                {
                    // Sira sayisi BU kirisin kendi genisligi ve kendi montaji ile
                    // yeniden hesaplanir (sel.TopRows ortak kumenin en kotu hali).
                    rowsTop = Math.Max(rowsTop,
                        Bars.TopRowsNeeded(r.BwMm, pas, etr, (n, dm), (t.N, t.D),
                                           p.YerlesimKurali()));

                    if (t.Rows >= 2) f.Add($"ILAVE {end} UCUNDA IKI SIRA");
                }
                else if (sel is { Sigmiyor: true })
                {
                    // Ilave SIGMIYOR durumu su ana kadar yalnizca "Ilave I/J"
                    // sutununda "SIGMIYOR!" yazisi olarak gorunuyordu; bayraga
                    // dusmedigi icin Uyarilar sayfasina ve paftaya gecmiyordu.
                    // Gereken donatinin konulamamasi sessiz gecilemez.
                    f.Add($"MESNET ILAVESI {end} SIGMIYOR - gereken donati kesite " +
                          "yerlestirilemedi; KESIT BUYUTULMELI veya cap listesi " +
                          "gozden gecirilmeli");
                }
            }

            r.MesnetUstSira = rowsTop;
            if (rowsTop >= 2)
                f.Add($"MESNET USTU {rowsTop} SIRA (montaj+ilave tek siraya sigmiyor)");

            // --- ETABS TALEBI ALT SINIRI (kullanici kurali, 2026-11-04) ---
            // "ETABS'taki cm2'den asla dusuge inmemeliyiz." Son guvenlik agi: secim nereden
            // gelirse gelsin (otomatik, sureklilik, elle) konan alan I / orta / J'de ETABS
            // talebiyle karsilastirilir. Burada bir bayrak cikmasi PROGRAM HATASIDIR.
            foreach (var end in new[] { "I", "J" })
            {
                var sel = Get(beamIlave, (r.Story, r.Beam, end));
                if (sel is { ElleRed.Length: > 0 } red) f.Add(red.ElleRed);
                if (sel is { Not.Length: > 0 } nt && !f.Contains(nt.Not)) f.Add(nt.Not);

                double ust = montajArea + (sel?.Area ?? 0.0);
                double etabs = Cm2ToMm2(end == "I" ? r.AsTopICm2 : r.AsTopJCm2);
                if (ust + 0.5 < etabs)
                    f.Add($"ETABS ALTINDA - {end} ucu ust: konan {Py.F(ust / 100.0, 2)} < " +
                          $"ETABS {Py.F(etabs / 100.0, 2)} cm2");
            }
            if (montajArea + 0.5 < Cm2ToMm2(r.AsTopMCm2))
                f.Add($"ETABS ALTINDA - aciklik ust: konan {Py.F(montajArea / 100.0, 2)} < " +
                      $"ETABS {Py.F(r.AsTopMCm2, 2)} cm2");
            if (altArea + 0.5 < Cm2ToMm2(r.AsBotMaxCm2))
                f.Add($"ETABS ALTINDA - alt: konan {Py.F(altArea / 100.0, 2)} < " +
                      $"ETABS {Py.F(r.AsBotMaxCm2, 2)} cm2");

            double topMax = Math.Max(
                montajArea + (Get(beamIlave, (r.Story, r.Beam, "I"))?.Area ?? 0.0),
                montajArea + (Get(beamIlave, (r.Story, r.Beam, "J"))?.Area ?? 0.0));

            // DTS 3-4'te oran %30 (tasarimin kullandigi MesnetAltOranEtkin ile AYNI olmali; 2026-11-09
            // denetiminde bu kontrol hep %50'ye bakiyordu - DTS 3-4'te yersiz uyari).
            double altOran = p.MesnetAltOranEtkin();
            if (altArea + 1e-6 < altOran * topMax)
                f.Add($"MESNET ALTI DONATISI YETERSIZ (ust donatinin %{Py.F(altOran * 100, 0)}'i sart) - " +
                      $"{Py.F(altArea / 100, 2)} cm2 < " +
                      $"{Py.F(altOran * topMax / 100, 2)} cm2");

            if (montajArea + 1e-6 < p.Yonetmelik.SurekliUstOran * topMax)
                f.Add($"SUREKLI UST DONATI YETERSIZ (mesnet ustunun dortte biri sart) - " +
                      $"{Py.F(montajArea / 100, 2)} cm2 < " +
                      $"{Py.F(p.Yonetmelik.SurekliUstOran * topMax / 100, 2)} cm2 (mesnet ustu/4)");
            // Kullanicinin surekli ust ORANI (1. sayfa) secimde hedeftir; ilave sonradan buyurse
            // saglanamayabilir. Yarim cubuk payindan fazla aciksa soylenir (2026-11-09, sentetik sinama).
            else if (p.SurekliUstOran > p.Yonetmelik.SurekliUstOran + 1e-9 &&
                     montajArea + 0.5 * Bars.BarArea(dm) < p.SurekliUstOran * topMax)
                f.Add($"SUREKLI UST DONATI YETERSIZ (ayar orani {Py.G(p.SurekliUstOran)}) - " +
                      $"{Py.F(montajArea / 100, 2)} cm2 < {Py.F(p.SurekliUstOran * topMax / 100, 2)} cm2 " +
                      "(ilave buyudu ya da montaj kesite sigmadi)");

            // Ilave capi montaj capindan cok buyukse mesnet ustunde cubuk
            // araligi ve kenetlenme zorlasir; oran kurali alani dengeliyor
            // ama capi dengelemiyor, o yuzden ayrica soyleniyor.
            if (!double.IsNaN(r.MontajCap))
                foreach (string end in new[] { "I", "J" })
                {
                    var t = Get(beamIlave, (r.Story, r.Beam, end));
                    // Bir kademe buyuk izinli (kullanici kurali); bayrak yalniz TAVAN asilinca.
                    // Ikinci siradaki cok cubuklu ilave bilerek kalinlastirilir (adet azalsin) - bayrak yok.
                    if (t is { Sigmiyor: false, TopRows: < 2 } && t.D > Bars.IlaveCapTavani(p.IlaveCaplar, r.MontajCap) + 1e-9)
                        f.Add($"ILAVE {end} CAPI MONTAJDAN IKI KADEME+ BUYUK " +
                              $"(montaj O{Py.F(r.MontajCap, 0)}, ilave O{Py.F(t.D, 0)}) - " +
                              "izinli caplarla gereken alan kesite sigmadi");
                }

            // --- BURULMA ---
            if (r.BurulmaVar)
            {
                var parca = new List<string>();
                if (r.BurulmaUstCm2 > 0.005) parca.Add($"ust +{Py.F(r.BurulmaUstCm2, 2)} cm2");
                if (r.BurulmaAltCm2 > 0.005) parca.Add($"alt +{Py.F(r.BurulmaAltCm2, 2)} cm2");

                if (parca.Count > 0)
                    f.Add("BURULMA - boyuna donatiya eklendi: " + string.Join(", ", parca));

                // Enine kisim OTOMATIK karsilanmaz: burulmayi yalnizca KAPALI
                // dis etriye tasir, ciroz (ic kollar) katki vermez. Bu yuzden
                // kol sayisini artirmak burulmayi cozmez - aralik sikilastirmak
                // ya da kesit buyutmek gerekir. Karar muhendise birakiliyor.
                if (r.BurulmaEnineCm2M > 0.005)
                    f.Add($"BURULMA ENINE DONATI - ETABS {Py.F(r.BurulmaEnineCm2M, 2)} cm2/m " +
                          $"burulma etriyesi istiyor (toplam enine ihtiyac " +
                          $"{Py.F(r.EnineToplamCm2M, 2)} cm2/m). Program bunu OTOMATIK " +
                          "karsilamaz: burulmayi yalnizca KAPALI dis etriye tasir, " +
                          "ciroz saymaz. Etriye araligi elle kontrol edilmeli.");
            }

            // "Altta ustekinden adet olarak N'den fazla olmasin" kurali
            // SAGLANAN donati uzerinden de bakilir: elle mudahale, dizi
            // esitlemesi ya da cift sayi yuvarlamasi sonradan bozabilir.
            if (!double.IsNaN(r.AltAdet) && !double.IsNaN(r.MontajAdet))
            {
                int enCokFark = Math.Max(p.Ayarlar.AltUstAdetFarkiEnCok, 0);
                if (Math.Abs(r.AltAdet - r.MontajAdet) > enCokFark + 1e-9)
                    f.Add($"ADET FARKI ASILDI - montaj {(int)r.MontajAdet}, " +
                          $"alt {(int)r.AltAdet}; fark en cok {enCokFark} olmali");
            }

            // Boyuna donati orani sinirlari, SAGLANAN donati ve gercek
            // faydali yukseklik uzerinden. Asgari oran fck/fyk'den hesaplanir.
            double roMinEtkin = p.Yonetmelik.RoMinEtkin(p.Fck, p.Fyk);
            foreach (var uc in new[] { "I", "J" })
            {
                var sel = Get(beamIlave, (r.Story, r.Beam, uc));
                double ust = montajArea + (sel?.Area ?? 0.0);
                double capUst = Math.Max(dm, sel is { Sigmiyor: false } s2 ? s2.D : 0);
                double dUst = Math.Max(r.HMm - pas - etr - capUst / 2.0, 1.0);
                double ro = ust / (r.BwMm * dUst);

                if (ro > p.Yonetmelik.RoMaxEtkin(p.Fyk))
                    f.Add($"{p.Yonetmelik.Madde.RoMax} ASILDI - {uc} ucunda mesnet ustu donati orani " +
                          $"{Py.F(ro, 4)} > {p.Yonetmelik.RoMaxEtkin(p.Fyk)}; donati ekleyerek cozulmez, " +
                          "KESIT BUYUTULMELI");
            }

            double dAlt = Math.Max(r.HMm - pas - etr - da / 2.0, 1.0);
            double roAlt = altArea / (r.BwMm * dAlt);

            if (roAlt > p.Yonetmelik.RoMaxEtkin(p.Fyk))
                f.Add($"{p.Yonetmelik.Madde.RoMax} ASILDI - alt donati orani {Py.F(roAlt, 4)} > " +
                      $"{p.Yonetmelik.RoMaxEtkin(p.Fyk)}; KESIT BUYUTULMELI");
            else if (roAlt + 1e-9 < roMinEtkin)
                f.Add($"{p.Yonetmelik.Madde.RoMin} SAGLANMADI - alt donati orani " +
                      $"{Py.F(roAlt, 5)} < {Py.F(roMinEtkin, 5)}");

            // Fazlalik orani = SAGLANAN / GEREKLI toplam boyuna celik alani.
            double govdeArea = double.IsNaN(r.GovdeAdet) ? 0.0 : r.GovdeAdet * Bars.BarArea(r.GovdeCap);
            double ilaveSaglanan = Math.Max(
                Get(beamIlave, (r.Story, r.Beam, "I"))?.Area ?? 0.0,
                Get(beamIlave, (r.Story, r.Beam, "J"))?.Area ?? 0.0);

            double saglanan = montajArea + altArea + govdeArea + ilaveSaglanan;
            double gerekli = Cm2ToMm2(r.MontajGerekCm2) + Cm2ToMm2(r.AltGerekCm2)
                             + Cm2ToMm2(r.GovdeGerekCm2)
                             + Math.Max(Sifir(r.NeedIMm2), Sifir(r.NeedJMm2));

            r.FazlalikOrani = gerekli > 0 ? Py.Round(saglanan / gerekli, 3) : double.NaN;

            r.Flags = Birlestir(r.Flags, string.Join("; ", f));
        }

        static double Sifir(double v) => double.IsNaN(v) ? 0.0 : v;

        static string Birlestir(string a, string b)
            => string.Join("; ", new[] { a, b }.Where(x => x.Length > 0));
    }

    // ==================================================================
    //  metraj
    // ==================================================================

    /// <summary>
    /// Mesnet ilavesi her uca yaklasik ln/4 girer. Ilave cubugu iki komsu kiris
    /// tarafindan PAYLASILIR ve her iki kirise de ln/4 uzanir; kiris-ucu basina
    /// saymak cift saymaya yol acmaz.
    /// </summary>
    public const double IlaveBoyOrani = 0.25;
    public const double CelikYogunlukKgMm3 = 7.85e-6;

    /// <summary>Projedeki yaklasik boyuna celik metraji (kg).</summary>
    public static double CelikMetrajKg(List<DoneRow> done)
    {
        if (done.Count == 0) return 0.0;

        double toplamMm3 = 0.0;

        foreach (var r in done)
        {
            double lnMm = double.IsNaN(r.LnM) ? 0.0 : r.LnM * 1000.0;
            if (lnMm <= 0) continue;

            foreach (var (adet, cap, boy) in new[]
                     {
                         (r.MontajAdet, r.MontajCap, lnMm),
                         (r.AltAdet, r.AltCap, lnMm),
                         (r.GovdeAdet, r.GovdeCap, lnMm),
                         (r.IlaveAdetI, r.IlaveCapI, lnMm * IlaveBoyOrani),
                         (r.IlaveAdetJ, r.IlaveCapJ, lnMm * IlaveBoyOrani),
                     })
            {
                if (double.IsNaN(adet) || double.IsNaN(cap)) continue;
                toplamMm3 += adet * Bars.BarArea(cap) * boy;
            }
        }

        return toplamMm3 * CelikYogunlukKgMm3;
    }

    /// <summary>
    /// Kullanicinin isaretlemedigi, secili en kucuk captan DAHA KUCUK standart
    /// caplari rol bazinda listeler. "Secilen caplar gereginden buyuk mu?"
    /// sorusu ancak boyle bir alternatif varsa sorulabilir.
    /// </summary>
    public static Dictionary<string, List<int>> KucukCapAdaylari(DesignParams p)
    {
        var aday = new Dictionary<string, List<int>>(StringComparer.Ordinal);

        foreach (var rol in new[] { "montaj", "alt", "ilave", "govde" })
        {
            var secili = p.CaplarFor(rol);
            if (secili.Count == 0) continue;

            var kucukler = Bars.StdCaplar.Where(d => d < secili.Min()).ToList();
            if (rol == "govde") kucukler = kucukler.Where(d => d >= 12).ToList();

            // Montaj ve alt donatida O12 ONERILMEZ (kullanici karari).
            if (rol is "montaj" or "alt")
                kucukler = kucukler.Where(d => d >= Bars.AsgariOnerilenMontajAltCap).ToList();

            if (kucukler.Count > 0) aday[rol] = kucukler;
        }

        return aday;
    }
}
