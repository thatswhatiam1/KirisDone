using CSiAPIv1;
using KirisDone.Core.Io;

namespace KirisDone.Etabs;

/// <summary>ETABS API'si sifirdan farkli bir donus kodu verdi.</summary>
public sealed class EtabsApiException : Exception
{
    public EtabsApiException(string cagri, int kod)
        : base($"ETABS API cagrisi basarisiz: {cagri} -> donus kodu {kod}.") { }
}

/// <summary>
/// ACIK ETABS modelinden tablo kaynagi.
///
/// Birim kilidi: butun okumalar kN-mm-C'de yapilir, cikista kullanicinin
/// birim sistemi geri yuklenir. Bu bir tercih degil ZORUNLULUK -
/// GetTableForDisplayArray degerleri o anki birimde dondurur ve birim satiri
/// DONDURMEZ. kN-m-C olsaydi donati alani m2 gelir, FlexLoader onu cm2 sanip
/// 10 000 kat yanlis okurdu.
/// </summary>
public sealed class CanliTabloKaynagi : ITabloKaynagi
{
    private readonly cSapModel _model;
    private readonly eUnits _oncekiBirim;
    private List<(string Key, string Name)>? _mevcutTablolar;
    private bool _kapandi;

    public CanliTabloKaynagi(cSapModel model)
    {
        _model = model ?? throw new ArgumentNullException(nameof(model));

        _oncekiBirim = _model.GetPresentUnits();
        _model.SetPresentUnits(eUnits.kN_mm_C);
    }

    /// <summary>Canli modelde gereksiz - kaynak zaten ETABS.</summary>
    public void ProgramKontrolu() { }

    // ==================================================================

    /// <summary>Veri iceren tablolarin listesi (anahtar + goruntulenen ad).</summary>
    public IReadOnlyList<(string Key, string Name)> MevcutTablolar()
    {
        if (_mevcutTablolar != null) return _mevcutTablolar;

        int adet = 0;
        string[] anahtarlar = Array.Empty<string>();
        string[] adlar = Array.Empty<string>();
        int[] turler = Array.Empty<int>();

        Gunluk?.Invoke("  ETABS'tan tablo listesi isteniyor ...");
        int ret = _model.DatabaseTables.GetAvailableTables(
            ref adet, ref anahtarlar, ref adlar, ref turler);
        Gunluk?.Invoke($"  tablo listesi alindi: {adet} tablo");

        if (ret != 0) throw new EtabsApiException("cDatabaseTables.GetAvailableTables", ret);

        var liste = new List<(string, string)>(Math.Max(adet, 0));
        for (int i = 0; i < adet; i++)
            liste.Add((Guvenli(anahtarlar, i), Guvenli(adlar, i)));

        _mevcutTablolar = liste;
        return _mevcutTablolar;
    }

    /// <summary>
    /// Tablo anahtarini TAHMIN ETMEK yerine modelde arar: once tam eslesme,
    /// sonra alt-dizi. Bulunamazsa null (opsiyonel tablolar icin normal).
    /// </summary>
    private string? Coz(string[] adaylar, bool tamEslesme)
    {
        var mevcut = MevcutTablolar();

        foreach (var aday in adaylar)
            foreach (var (key, name) in mevcut)
                if (Esit(key, aday) || Esit(name, aday)) return key;

        if (tamEslesme) return null;

        foreach (var aday in adaylar)
            foreach (var (key, name) in mevcut)
                if (Icerir(key, aday) || Icerir(name, aday)) return key;

        return null;
    }

    /// <summary>
    /// Kuvvet tablosu YALNIZ bu kombinasyonlarla okunur (bos = ETABS'ta o an secili olanlarin hepsi).
    ///
    /// BUYUK MODEL (2026-11-04): "Element Forces - Beams" ETABS'ta CIKTI ICIN SECILI butun yuk
    /// durumu ve kombinasyonlarini tasir. Hepsi seciliyken buyuk modelde milyonlarca satir olur;
    /// ETABS tabloyu kendi ana is parcaciginda urettigi icin okuma bitene kadar ETABS da eklenti
    /// de donuyordu. Kesme hesabi yalniz secilen D'li zarfi (ve Mp bilgisi icin dusey
    /// kombinasyonu) kullaniyor. Secim okuma icin GECICI olarak daraltilir, sonra eski haline doner.
    /// (tests\EtabsToplu ayni seyi elle yapiyordu.)
    /// </summary>
    public IReadOnlyList<string> KuvvetKombinasyonlari { get; init; } = Array.Empty<string>();

    /// <summary>
    /// Her ETABS tablo isteginin ONCESINDE ve SONRASINDA gunluge yazar (sure + satir).
    /// ETABS bir tabloda takilirsa kullanici hangisi oldugunu gorur (2026-11-04).
    /// </summary>
    public Action<string>? Gunluk { get; init; }

    /// <summary>Kuvvet tablosundan programin KULLANDIGI alanlar (FlexLoader: Story, Beam, Output Case, Station, V2).</summary>
    private static readonly string[] KuvvetAlanlari = { "Story", "Beam", "OutputCase", "Station", "P", "V2", "M3" };

    private (string[] Alanlar, string[] Veri, int Satir) Oku(string anahtar)
    {
        bool kuvvet = anahtar.Contains("Element Forces", StringComparison.OrdinalIgnoreCase);
        if (!kuvvet) return HamOku(anahtar);

        var db = _model.DatabaseTables;

        if (KuvvetKombinasyonlari.Count == 0)
        {
            // Sinir verilmedi (kesme kombinasyonu secilmedi ya da ad listesi alinamadi).
            // ETABS'ta cikti icin cok sey seciliyse tablo OKUNMAZ: butun kombinasyonlarla
            // buyuk modelde ETABS kilitleniyor / eklenti kapaniyordu (2026-11-04).
            // FlexLoader bu tabloyu opsiyonel sayar; istisna uyariya cevrilir, kosum surer.
            int nD = 0, nK = 0;
            string[] d0 = Array.Empty<string>(), k0 = Array.Empty<string>();
            if (db.GetLoadCasesSelectedForDisplay(ref nD, ref d0) == 0 &&
                db.GetLoadCombinationsSelectedForDisplay(ref nK, ref k0) == 0 && nD + nK > 4)
                throw new EtabsFileException(
                    $"kuvvet tablosu ATLANDI - ETABS'ta cikti icin {nD} yuk durumu ve {nK} kombinasyon secili, " +
                    "kesme kombinasyonu ise secilmedi. Hepsiyle okumak buyuk modelde ETABS'i kilitler. " +
                    "1. sayfada 'TASARIM kesmesi' kutusundan zarfi secip tekrar uretin");
            return KuvvetOku(anahtar);
        }

        // Kullanicinin o anki secimi - okumadan sonra geri yuklenir.
        int nDurum = 0, nKomb = 0;
        string[] durumlar = Array.Empty<string>(), kombler = Array.Empty<string>();
        bool eskiVar = db.GetLoadCasesSelectedForDisplay(ref nDurum, ref durumlar) == 0 &&
                       db.GetLoadCombinationsSelectedForDisplay(ref nKomb, ref kombler) == 0;

        try
        {
            string[] bos = Array.Empty<string>();
            string[] secili = KuvvetKombinasyonlari.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();

            db.SetLoadCasesSelectedForDisplay(ref bos);
            int ret = db.SetLoadCombinationsSelectedForDisplay(ref secili);
            // EtabsFileException: FlexLoader kuvvet tablosunu opsiyonel sayar, kosum uyariyla surer.
            if (ret != 0)
                throw new EtabsFileException($"kombinasyon secimi ETABS'a verilemedi (SetLoadCombinationsSelectedForDisplay {ret}) - " +
                                             $"adlar: {string.Join(", ", secili)}");

            return KuvvetOku(anahtar);
        }
        finally
        {
            if (eskiVar)
            {
                string[] d = (durumlar ?? Array.Empty<string>()).Take(Math.Max(nDurum, 0)).ToArray();
                string[] k = (kombler ?? Array.Empty<string>()).Take(Math.Max(nKomb, 0)).ToArray();
                try
                {
                    db.SetLoadCasesSelectedForDisplay(ref d);
                    db.SetLoadCombinationsSelectedForDisplay(ref k);
                }
                catch { /* geri yukleme basarisizsa okuma sonucu yine gecerli */ }
            }
        }
    }

    /// <summary>
    /// Kuvvet tablosu YALNIZ kullanilan 5 alanla istenir (17 yerine): ETABS'in metne cevirip
    /// tasidigi veri ~uc kat azalir. ETABS bu alan listesini kabul etmezse ya da V2 donmezse
    /// eski tam okumaya donulur - sonuc ayni, yalniz daha yavas.
    /// </summary>
    private (string[] Alanlar, string[] Veri, int Satir) KuvvetOku(string anahtar)
    {
        try
        {
            var dar = HamOku(anahtar, KuvvetAlanlari);
            if (dar.Alanlar.Any(a => string.Equals(a, "V2", StringComparison.OrdinalIgnoreCase)) &&
                dar.Alanlar.Any(a => string.Equals(a, "Story", StringComparison.OrdinalIgnoreCase)))
                return dar;
            Gunluk?.Invoke("  dar alan listesi V2/Story dondurmedi - tam tablo isteniyor");
        }
        catch (EtabsFileException ex)
        {
            Gunluk?.Invoke($"  dar alan listesi kabul edilmedi ({ex.Message}) - tam tablo isteniyor");
        }
        return HamOku(anahtar);
    }

    private (string[] Alanlar, string[] Veri, int Satir) HamOku(string anahtar, string[]? alanlarIste = null)
    {
        Gunluk?.Invoke($"  ETABS'tan isteniyor: {anahtar}" +
                       (alanlarIste is { Length: > 0 } ? $" (yalniz {string.Join(", ", alanlarIste)})" : "") + " ...");
        var sure = System.Diagnostics.Stopwatch.StartNew();
        var sonuc = HamOkuIc(anahtar, alanlarIste);
        Gunluk?.Invoke($"  alindi: {anahtar} - {sonuc.Satir} satir, {sure.Elapsed.TotalSeconds:0.0} sn");
        return sonuc;
    }

    private (string[] Alanlar, string[] Veri, int Satir) HamOkuIc(string anahtar, string[]? alanlarIste = null)
    {
        // Bos dizi = butun alanlar. null degil: ETABS'a SURECDISI (COM) baglantida null dizi tasinamiyor (RPC_E_INVALID_PARAMETER)
        string[] alanAnahtarlari = alanlarIste is { Length: > 0 } ? (string[])alanlarIste.Clone() : Array.Empty<string>();
        int surum = 0;
        string[] alanlar = Array.Empty<string>();
        int kayit = 0;
        string[] veri = Array.Empty<string>();

        int ret = _model.DatabaseTables.GetTableForDisplayArray(
            anahtar, ref alanAnahtarlari, "All", ref surum, ref alanlar, ref kayit, ref veri);

        if (ret != 0)
        {
            // Analiz SONUCU tablolari, ETABS'ta CIKTI ICIN SECILI yuk
            // durumu/kombinasyonu yoksa hata doner - analiz kosmus olsa bile.
            // En sik sebep bu, o yuzden ayrica soyleniyor.
            bool sonucTablosu = anahtar.Contains("Element Forces", StringComparison.OrdinalIgnoreCase)
                             || anahtar.Contains("Joint Reactions", StringComparison.OrdinalIgnoreCase);

            string ipucu = sonucTablosu
                ? " EN SIK SEBEP: ETABS'ta cikti icin SECILI yuk durumu/kombinasyonu yok. " +
                  "Display > Show Tables penceresinde 'Select Load Cases...' ve " +
                  "'Select Combos...' ile en az bir tanesini secip tekrar deneyin. " +
                  "(Pencerede '0 of N Selected' yaziyorsa sebep budur.) " +
                  "Ikinci ihtimal: analiz kosturulmamis."
                : " Analiz veya beton tasarimi calistirilmamis olabilir.";

            throw new EtabsFileException(
                $"\"{anahtar}\" tablosu okunamadi (ETABS {ret} donus kodu verdi)." + ipucu);
        }

        if (alanlar == null || alanlar.Length == 0)
            throw new EtabsFileException($"\"{anahtar}\" tablosu sutun bilgisi dondurmedi.");

        veri ??= Array.Empty<string>();

        // ETABS'in bildirdigi kayit sayisi ile dizi uzunlugu uyusmazsa
        // diziye gore hesaplamak daha guvenli.
        int uzunluktan = alanlar.Length > 0 ? veri.Length / alanlar.Length : 0;
        int satir = Math.Min(kayit <= 0 ? uzunluktan : kayit, uzunluktan);

        return (alanlar, veri, satir);
    }

    // ==================================================================

    public ParsedTable? Bul(string baslik, string keyCol, IReadOnlyList<string> required)
    {
        var spec = TabloSpec.Bul(baslik)
            ?? throw new InvalidOperationException(
                $"'{baslik}' icin ETABS tablo tanimi yok - EtabsTabloSpec'e eklenmeli.");

        string? anahtar = Coz(spec.Adaylar, spec.TamEslesme);
        if (anahtar == null) return null;

        var (alanlar, veri, satirSayisi) = Oku(anahtar);
        if (satirSayisi == 0) return null;

        // --- sutunlari esle ---
        var basliklar = new List<string>(spec.Sutunlar.Count);
        var birimler = new Dictionary<string, string>(StringComparer.Ordinal);
        var indeksler = new List<int>(spec.Sutunlar.Count);
        var eksik = new List<string>();

        foreach (var s in spec.Sutunlar)
        {
            int i = AlanIndeksi(alanlar, s.Adaylar);
            if (i < 0 && !s.Opsiyonel) eksik.Add(s.Ad);

            basliklar.Add(s.Ad);
            indeksler.Add(i);
            if (s.Birim.Length > 0) birimler[s.Ad] = s.Birim;
        }

        // FlexLoader'in zorunlu tuttugu sutunlar gercekten var mi?
        var gercektenEksik = required.Where(c => eksik.Contains(c)).ToList();
        if (gercektenEksik.Count > 0)
            throw new EtabsFileException(
                $"'{anahtar}' tablosunda beklenen sutunlar eksik: " +
                $"[{string.Join(", ", gercektenEksik)}]\r\n" +
                $"Mevcut sutunlar: {string.Join(", ", alanlar)}");

        var satirlar = new List<string[]>(satirSayisi);
        for (int r = 0; r < satirSayisi; r++)
        {
            var kayit = new string[basliklar.Count];
            for (int c = 0; c < indeksler.Count; c++)
                kayit[c] = Hucre(veri, alanlar.Length, r, indeksler[c]);
            satirlar.Add(kayit);
        }

        return new ParsedTable
        {
            SheetName = anahtar,
            Headers = basliklar,
            Units = birimler,
            Rows = satirlar,
        };
    }

    public ParsedTable? BulTam(string baslik)
    {
        var spec = TabloSpec.Bul(baslik);
        if (spec == null || !spec.HamGec) return null;

        string? anahtar = Coz(spec.Adaylar, spec.TamEslesme);
        if (anahtar == null) return null;

        var (alanlar, veri, satirSayisi) = Oku(anahtar);
        if (satirSayisi == 0) return null;

        var satirlar = new List<string[]>(satirSayisi);
        for (int r = 0; r < satirSayisi; r++)
        {
            var kayit = new string[alanlar.Length];
            for (int c = 0; c < alanlar.Length; c++)
                kayit[c] = Hucre(veri, alanlar.Length, r, c);
            satirlar.Add(kayit);
        }

        return new ParsedTable
        {
            SheetName = anahtar,
            Headers = alanlar,
            Units = new Dictionary<string, string>(),
            Rows = satirlar,
        };
    }

    // ==================================================================
    //  tani
    // ==================================================================

    /// <summary>Bir tablonun modeldeki gercek hali.</summary>
    public sealed class TaniSatiri
    {
        public string Baslik = "";        // FlexLoader'in aradigi ad
        public string? Anahtar;           // modelde bulunan gercek anahtar
        public int Satir;
        public string[] Alanlar = Array.Empty<string>();
        public string[] EslesmeyenSutunlar = Array.Empty<string>();
        public string Hata = "";
    }

    /// <summary>
    /// Ihtiyac duyulan her tabloyu YOKLAR: modelde var mi, gercek anahtari ne,
    /// alan adlari neler, hangi sutunlarimiz eslesmedi.
    ///
    /// Sutun adlari surumden surume ve dosya/API arasinda degisiyor - dosya
    /// export'unda "Section Property" gorunen sutun canli modelde "SectProp"
    /// cikti. Tek tek hata alarak ilerlemek yerine hepsini bir kerede
    /// gormek icin var. (myTBDYplugin'de de ayni sebeple bir "Tablolar"
    /// sekmesi vardi.)
    /// </summary>
    public List<TaniSatiri> Tani()
    {
        var sonuc = new List<TaniSatiri>();

        foreach (var spec in TabloSpec.Hepsi)
        {
            var satir = new TaniSatiri { Baslik = spec.Baslik };

            try
            {
                satir.Anahtar = Coz(spec.Adaylar, spec.TamEslesme);
                if (satir.Anahtar == null)
                {
                    satir.Hata = "modelde bulunamadi";
                    sonuc.Add(satir);
                    continue;
                }

                var (alanlar, _, n) = Oku(satir.Anahtar);
                satir.Alanlar = alanlar;
                satir.Satir = n;

                if (!spec.HamGec)
                {
                    satir.EslesmeyenSutunlar = spec.Sutunlar
                        .Where(s => AlanIndeksi(alanlar, s.Adaylar) < 0)
                        .Select(s => s.Ad)
                        .ToArray();
                }
            }
            catch (Exception ex)
            {
                satir.Hata = ex.Message;
            }

            sonuc.Add(satir);
        }

        return sonuc;
    }

    // ==================================================================

    private static string Hucre(string[] veri, int sutunSayisi, int satir, int sutun)
    {
        if (sutun < 0) return "";
        int i = satir * sutunSayisi + sutun;
        return i >= 0 && i < veri.Length ? veri[i] ?? "" : "";
    }

    private static int AlanIndeksi(string[] alanlar, string[] adaylar)
    {
        foreach (var aday in adaylar)
            for (int i = 0; i < alanlar.Length; i++)
                if (Esit(alanlar[i], aday)) return i;
        return -1;
    }

    private static string Sadelestir(string? s)
        => (s ?? "").Replace(" ", "").Replace("_", "").Replace("-", "").Trim();

    private static bool Esit(string a, string b)
        => string.Equals(Sadelestir(a), Sadelestir(b), StringComparison.OrdinalIgnoreCase);

    private static bool Icerir(string samanlik, string igne)
        => Sadelestir(samanlik).IndexOf(Sadelestir(igne), StringComparison.OrdinalIgnoreCase) >= 0;

    private static string Guvenli(string[]? dizi, int i)
        => dizi != null && i < dizi.Length ? dizi[i] ?? "" : "";

    /// <summary>Kullanicinin birim sistemini geri yukler.</summary>
    public void Dispose()
    {
        if (_kapandi) return;
        _kapandi = true;

        // Geri yukleme en iyi cabadir; burada hata firlatmak asil hatayi gizler.
        try { _model.SetPresentUnits(_oncekiBirim); }
        catch { /* yut */ }
    }
}
