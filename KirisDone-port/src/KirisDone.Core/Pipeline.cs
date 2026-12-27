using KirisDone.Core.Design;
using KirisDone.Core.Io;
using KirisDone.Core.Model;
using KirisDone.Core.Shear;

namespace KirisDone.Core;

/// <summary>
/// Boru hattinin kullaniciya SORDUGU noktalar. Arayuz bunlari diyalogla,
/// baslik/toplu kosumlar sabit kararla cevaplar - is mantigi ikisini de
/// ayni sekilde gorur.
/// </summary>
public interface IKararlar
{
    /// <summary>
    /// Montaj cap listesi bazi kirislerde ust talebi karsilamiyor. Kabul
    /// edilirse gereken cap(lar) listeye eklenir ve secim tekrarlanir;
    /// reddedilirse o kirisler "MONTAJ CAPI YETERSIZ" ile isaretli kalir.
    ///
    /// Bu bir AZALTMA degil, eksigi kapatmadir.
    /// </summary>
    bool MontajOnerileriniKabulEt(IReadOnlyList<(int Cap, int Adet, string Neden)> oneriler,
                                  IReadOnlyList<int> mevcutCaplar);

    /// <summary>
    /// Secilen caplardan daha INCE caplara da izin verilirse metraj su kadar
    /// dusuyor. Kabul edilirse alternatif secim benimsenir.
    /// </summary>
    bool InceCaplariKabulEt(double mevcutKg, double altKg, double kazanc,
                            IReadOnlyDictionary<string, List<int>> adaylar,
                            int etkilenenKiris, int uyariMevcut, int uyariAlt);

    /// <summary>
    /// Kapasite kesmesindeki Vdy icin dusey yuk kombinasyonu. Girilen ad
    /// dosyada YOKSA (veya bos ise) sorulur; dosyadaki GERCEK adlar verilir.
    ///
    /// null donerse Vdy=0 alinir - Ve oldugundan KUCUK cikar ve bu bayraklanir,
    /// bu yuzden sessizce sifir kabul edilmez.
    /// </summary>
    /// <param name="amac">Ne icin soruldugu - diyalog metnini belirler.</param>
    string? KombinasyonSec(IReadOnlyList<string> adaylar, string girilen, string amac);

    void Log(string mesaj);
}

/// <summary>Hicbir sey sormayan, hepsini KABUL eden karar verici.</summary>
public sealed class HepsiniKabulEt : IKararlar
{
    private readonly Action<string>? _log;

    public HepsiniKabulEt(Action<string>? log = null) => _log = log;

    public bool MontajOnerileriniKabulEt(
        IReadOnlyList<(int, int, string)> o, IReadOnlyList<int> m) => true;

    public bool InceCaplariKabulEt(double a, double b, double c,
        IReadOnlyDictionary<string, List<int>> d, int e, int f, int g) => true;

    /// <summary>
    /// Bassiz kosumda kombinasyon secme SORULAMAZ - sessizce Vdy=0'a dusmek
    /// yerine acikca patliyoruz. (Python tarafinda ayni tuzak var: gizli
    /// pencerede bekleyen bir diyalog bir kez 20 dakika kilitlemisti.)
    /// </summary>
    public string? KombinasyonSec(IReadOnlyList<string> adaylar, string girilen, string amac)
        => throw new InvalidOperationException(
            $"{amac} kombinasyonu '{girilen}' dosyada yok. Mevcut adlar: " +
            string.Join(", ", adaylar));

    public void Log(string mesaj) => _log?.Invoke(mesaj);
}

/// <summary>Boru hattinin ciktisi.</summary>
public sealed class PipelineSonucu
{
    public required List<DoneRow> Done { get; init; }
    public required Dictionary<(string Story, string Point, int Cluster), SupportLabel> Supports { get; init; }
    public required DesignParams Params { get; init; }

    /// <summary>
    /// Dugumlerdeki kolon/perde bilgisi - acilimda kolon adlarini yazmak ve
    /// kenetlenme icin gomme derinligi hesaplamak icin. Tablolar yoksa bos.
    /// </summary>
    public required Dictionary<(string Story, string Point), MesnetBilgisi> Mesnetler { get; init; }

    /// <summary>Kiris uclarindaki gomme derinlikleri (mm) - kanca kararinin girdisi.</summary>
    public required Dictionary<(string, string, string), (double Derinlik, string Tip, string Ad)> Derinlikler { get; init; }

    public List<ShearRow>? KesmeDetay { get; init; }
    public List<ShearRow>? KesmeOzet { get; init; }
    public List<BeamProps>? KesmeProps { get; init; }
    public List<KapasiteSonucu>? Kapasite { get; init; }
    public List<CirozSonucu>? Ciroz { get; init; }

    public required List<SectionDim> SectionDims { get; init; }
}

/// <summary>
/// gui_done._run_worker'in is mantigi - arayuzden bagimsiz.
///
/// Sira onemli ve bilerek boyle: once kesme (ciroz adedi boyuna donati
/// adedini belirler), sonra donati secimi, sonra ilave uzlastirma, sonra
/// SECILEN donatiyla tam kesme tahkiki, en sonda kapasite kesmesi.
/// </summary>
/// <summary>
/// Bir tam kosumdan artan, ELLE MUDAHALE kosumunda yeniden hesaplanmasi
/// gerekmeyen sonuclar.
///
/// Kullanici karari: "kesme hesabini tekrarlamaya gerek yok, minimumu zaten
/// sectik; sadece uretilen doneler ve onlara bagli degerler degissin."
/// Ciroz adedi (44 bin kuvvet satiri taranarak bulunuyor) ve kesme tahkiki
/// bu yuzden onbellekten geliyor; ikinci kosum yalnizca donati secimini,
/// mesnet ilavesini ve ciktilari yeniliyor.
///
/// DIKKAT: boyuna donati buyurse kapasite kesmesi Ve = Vdy + (Mpi+Mpj)/ln de
/// buyur. Onbellekli kosum bunu YENIDEN HESAPLAMAZ; done listesindeki kesme
/// sutunlari bir onceki tam kosumun degerleridir. Cubuk adedi degistiginde
/// arayuz bunu ayrica uyariyor.
/// </summary>
public sealed class PipelineOnbellek
{
    public List<CirozSonucu>? Ciroz;
    public Dictionary<(string, string), (double? Ciroz, bool KesitYetersiz)>? CirozByBeam;
    public List<ShearRow>? KesmeDetay, KesmeOzet;
    public List<BeamProps>? KesmeProps;
    public List<KapasiteSonucu>? Kapasite;

    public bool Dolu => CirozByBeam != null;
}

public static class Pipeline
{
    /// <summary>Ince cap alternatifi bu orandan az kazandiriyorsa sorulmaz.</summary>
    public const double FazlaCelikEsigi = 0.05;

    /// <summary>
    /// Modeldeki BUTUN kesitlerin sagladigi en buyuk sarilma bolgesi etriye
    /// araligi (mm).
    ///
    /// Sinir yalnizca geometriye ve en kucuk boyuna cubuk capina bagli, kesme
    /// talebine degil - o yuzden donati secilmeden once hesaplanabiliyor.
    /// En kucuk cap olarak kullanicinin sectigi listelerin en incesi alinir;
    /// gercek secim bundan kalin cikarsa sinir yalnizca GENISLER, yani bu
    /// taraf emniyetlidir.
    ///
    /// Tek bir deger uretir, kiris basina degil: cikti dosyalari (kirdet,
    /// Revit, pafta) sarilma araligini model geneli tek sayi olarak yaziyor.
    /// </summary>
    private static (double Aralik, string Belirleyen) SarilmaAraliginiSec(
        List<SectionDim> sectionDims, DesignParams p)
    {
        var caplar = p.MontajCaplar.Concat(p.AltCaplar).ToList();
        double dbMin = caplar.Count > 0 ? caplar.Min() : 0.0;

        double enKucuk = p.SarilmaSMm;
        string belirleyen = "kullanicinin girdigi deger";

        foreach (var sec in sectionDims)
        {
            if (double.IsNaN(sec.HMm) || sec.HMm <= 0) continue;

            double d = sec.HMm - p.PaspayiMm - p.EtriyeCapMm - dbMin / 2.0;
            double sinir = p.Yonetmelik.SarilmaAralikSiniri(d, dbMin, sec.HMm);
            if (double.IsInfinity(sinir) || sinir <= 0) continue;

            if (sinir < enKucuk)
            {
                enKucuk = sinir;
                belirleyen = $"{sec.SectionProperty} (h={Py.F(sec.HMm, 0)} mm)";
            }
        }

        // Adima ASAGI yuvarla - yukari yuvarlamak siniri asardi.
        double adim = Math.Max(p.Ayarlar.SarilmaAralikAdimiMm, 1.0);
        double yuvarli = Math.Floor(enKucuk / adim) * adim;

        return (Math.Max(yuvarli, adim), belirleyen);
    }

    public static PipelineSonucu Calistir(EtabsTables tables, DesignParams p, IKararlar kararlar,
                                          PipelineOnbellek? onbellek = null)
    {
        var merged = Prepare.Run(tables);
        var sectionDims = ShearDesign.SectionDimsTable(merged);

        // Kullanici tercihi: sarilma bolgesi etriye araligini program secsin.
        // Yalnizca KUCULTUR - girilen deger ust sinirdir. Kapasite zaten
        // ciroz tasarimindan geliyor; burada bakilan tek sey yonetmeligin
        // sarilma bolgesi aralik ust siniridir.
        if (p.Ayarlar.SarilmaAraligiOtomatik)
        {
            double onceki = p.SarilmaSMm;
            var (yeni, belirleyen) = SarilmaAraliginiSec(sectionDims, p);
            if (yeni < onceki - 1e-9)
            {
                p.SarilmaSMm = yeni;
                kararlar.Log($"  Sarilma araligi {Py.G(onceki)} mm'den {Py.G(yeni)} mm'ye " +
                             $"indirildi (ayar: program secsin; belirleyen {belirleyen}).");
            }
            else
            {
                kararlar.Log($"  Sarilma araligi {Py.G(onceki)} mm olarak kaldi - " +
                             "yonetmelik ust siniri bunun altina inmiyor.");
            }
        }

        // --- kesme kolu hesabinin kuvvetleri: YALNIZ secilen D'li kombinasyon ---
        // Kullanici karari (2026-10-13): "kesme kolu hesabi yalnizca sectigim D'li degerden almali".
        // Eskiden ciroz adedi ve kesme tahkiki OKUNAN BUTUN kombinasyonlarin |V2| zarfini kullaniyordu;
        // ETABS'ta baska kombinasyonlar da gorunur seciliyse ciroz onlardan gelebiliyordu.
        IReadOnlyList<ForceRow>? kesmeKuvvetleri = tables.Forces;
        if (tables.Forces != null && onbellek is not { Dolu: true })
        {
            var adaylarK = Capacity.KombinasyonListesi(tables.Forces);
            p.KesmeKombinasyonu = KombinasyonlariDogrula(p.KesmeKombinasyonu, adaylarK, kararlar,
                "Kesme tasarimi (D ile artirilmis)");
            kesmeKuvvetleri = KesmeKuvvetleri(tables.Forces, p.KesmeKombinasyonu);
            kararlar.Log(kesmeKuvvetleri.Count > 0 && p.KesmeKombinasyonu.Length > 0
                ? $"Kesme kolu (ciroz) hesabi yalniz '{p.KesmeKombinasyonu}' kombinasyonundan ({kesmeKuvvetleri.Count} satir)."
                : "UYARI: D'li kombinasyon secilmedi/bulunamadi - kesme kolu hesabi okunan BUTUN kombinasyonlarin zarfindan.");
            if (kesmeKuvvetleri.Count == 0) kesmeKuvvetleri = tables.Forces;
        }

        // --- dusey yuk kombinasyonu ve deprem payi (TBDY 7.4.5.3, 2026-12-27) ---
        // Sarilma bolgesinde deprem kesmesi toplamin yarisini asarsa Vc = 0. Pay dusey yuk
        // kombinasyonunu ister; bu yuzden dogrulama ciroz tasarimindan ONCE yapilir (eskiden
        // yalniz kapasite kesmesinden once yapiliyordu).
        DepremPayi? pay = null;
        if (tables.Forces != null && onbellek is not { Dolu: true })
        {
            p.DuseyKombinasyon = DuseyKombinasyonuDogrula(p.DuseyKombinasyon, tables.Forces, kararlar);
            if (p.Yonetmelik is { DepremdeVcSifir: true, VcSifirDepremPayi: > 0 } yd)
            {
                pay = DepremPayi.Kur(kesmeKuvvetleri!, tables.Forces, p.DuseyKombinasyon, yd.VcSifirDepremPayi);
                if (p.DuseyKombinasyon.Length == 0)
                    kararlar.Log("UYARI: dusey yuk kombinasyonu secilmedi - deprem payi bilinmiyor, sarilma " +
                                 $"bolgelerinin HEPSINDE Vc = 0 alindi ({yd.Madde.VcSifir}, guvenli taraf).");
            }
        }
        if (kesmeKuvvetleri != null)
            kesmeKuvvetleri = ShearCore.BolgeSiniriEkle(kesmeKuvvetleri, sectionDims, p.SarilmaKatsayi);

        // --- kesme tahkiki: ciroz adedini belirle ---
        List<CirozSonucu>? cirozDf = null;
        Dictionary<(string, string), (double? Ciroz, bool KesitYetersiz)>? cirozByBeam = null;

        if (onbellek is { Dolu: true } ob)
        {
            // Elle mudahale kosumu: ciroz adedi bir onceki tam kosumdan geliyor.
            cirozDf = ob.Ciroz;
            cirozByBeam = ob.CirozByBeam;
            kararlar.Log("Kesme tahkiki ATLANDI - ciroz adedi onceki kosumdan aliniyor.");
        }
        else if (tables.Forces != null)
        {
            kararlar.Log($"Kesme tahkiki calisiyor ({tables.Forces.Count} kuvvet satiri, " +
                         $"fck={Py.G(p.Fck)} fyk={Py.G(p.Fyk)} s={Py.G(p.SMm)}mm)...");

            cirozDf = ShearDesign.DesignCiroz(kesmeKuvvetleri!, sectionDims, p, pay);
            cirozByBeam = ShearDesign.CirozByBeam(cirozDf);

            int yetersiz = cirozDf.Count(c => c.KesitYetersiz);
            kararlar.Log($"  Ciroz adedi {cirozDf.Count} kiris icin belirlendi" +
                         (yetersiz > 0 ? $"; {yetersiz} kiriste Vmax asildi (KESIT BUYUTULMELI)." : "."));
        }

        // --- EKSENEL KUVVET: kolon gibi kiris (TBDY 7.4.1.2, 2026-11-06) ---
        // Ayri kombinasyon listesi (egilme kombinasyonlari); basinc da cekme de. Kolon gibi
        // kirislerde Ash ve 25Ø dusey kol ihtiyaci SECIMDEN ONCE ciroz adedine islenir ki
        // boyuna cubuk adedi (2 + ciroz) buna gore secilsin.
        var eksenel = new Dictionary<(string, string), (double Bas, double Cek)>();
        if (tables.Forces != null && p.EksenelKombinasyonu.Trim().Length > 0)
        {
            var adaylarE = Capacity.KombinasyonListesi(tables.Forces);
            p.EksenelKombinasyonu = KombinasyonlariDogrula(p.EksenelKombinasyonu, adaylarE, kararlar,
                "Eksenel kuvvet (egilme kombinasyonlari)");
            eksenel = EnineDuzen.EksenelOzet(tables.Forces, p.EksenelKombinasyonu);
            kararlar.Log($"Eksenel kuvvet '{p.EksenelKombinasyonu}' kombinasyon(lar)indan: {eksenel.Count} kiris.");
            if (eksenel.Count > 0 && cirozByBeam != null)
            {
                int artan = EnineDuzen.OnTasarim(cirozByBeam, sectionDims, eksenel, p);
                if (artan > 0)
                    kararlar.Log($"  {artan} KOLON GIBI kiriste dusey kol (ciroz) Ash / 25Ø icin arttirildi.");
            }
        }
        else if (p.EksenelKombinasyonu.Trim().Length == 0)
        {
            kararlar.Log("Eksenel kombinasyon secilmedi - kolon gibi kiris kontrolu YAPILMADI.");
        }

        // --- donati secimi ---
        kararlar.Log("Donati secimi yapiliyor...");
        var res = DesignRunner.Run(tables, p, cirozByBeam);

        // --- montaj capi onerileri ---
        if (res.Suggestions.Count > 0 &&
            kararlar.MontajOnerileriniKabulEt(res.Suggestions, p.MontajCaplar))
        {
            var eklenen = res.Suggestions.Select(s => s.Cap).ToList();
            p.MontajCaplar = p.MontajCaplar.Concat(eklenen).Distinct().OrderBy(x => x).ToList();

            kararlar.Log("Montaj cap listesine eklendi: " +
                         string.Join(", ", eklenen.OrderBy(x => x).Select(d => $"Ø{d}")) +
                         " - secim tekrarlaniyor...");

            res = DesignRunner.Run(tables, p, cirozByBeam);
        }

        // --- secilen caplar gereginden kalin mi? ---
        (res, p) = IncealtErnatif(tables, p, cirozByBeam, res, kararlar);

        // --- adet tablosu ne kadarini kapsiyor (2026-10-10) ---
        // Tablo TAM genislikle eslesir; kapsanmayan genislikte adet serbest secilir. Bunu soylemeden
        // birakmak kullaniciya "tikledim ama calismiyor" dedirtiyordu.
        if (p.Ayarlar.YokSayilanEskiTablo.Length > 0)
            kararlar.Log("  UYARI: profilde eski ARALIKLI adet tablosu da var (" + p.Ayarlar.YokSayilanEskiTablo +
                         ") - KULLANILMIYOR; gecerli olan tam genislik tablosu: " +
                         string.Join(" | ", p.Ayarlar.MontajAdetleri.Select(k => $"{Py.G(k.BwCm)}:{k.Adet}")));
        if (p.Ayarlar.MontajTabaniAcik)
        {
            var kapsanmayan = res.Done.Where(r => !double.IsNaN(r.BwMm) && !p.Ayarlar.TabloKapsiyor(r.BwMm))
                .GroupBy(r => Py.F(r.BwMm / 10.0, 0)).OrderBy(g => g.Key).ToList();
            if (kapsanmayan.Count > 0)
                kararlar.Log("  UYARI: izin verilen adet tablosu su genislikleri KAPSAMIYOR (tablo tam genislikle " +
                             "eslesir): " + string.Join(", ", kapsanmayan.Select(g => $"{g.Key} cm ({g.Count()} kiris)")) +
                             " - bu kirislerde adet serbest secildi.");
        }

        // --- mesnet geometrisi: kolon adlari + gomme derinligi ---
        // Derinlik bilinmiyorsa DUZ kenetlenme varsayilir (kanca cizilmez);
        // ne kaybedildigini soyleyen uyarilar gunluge yazilir.
        var (mesnetler, mesnetUyari) = Supports.MesnetleriKur(tables);
        foreach (var u in mesnetUyari) kararlar.Log("  " + u);

        var derinlikler = Supports.DugumDerinlikleri(res.Done, mesnetler);

        // Tali kirislerden mesnet ilavesi kaldirilir - ReconcileIlave'den ONCE,
        // yoksa komsudan gelen deger geri yazilir.
        int tali = TaliKirisleriIsle(res.Done, derinlikler, mesnetler.Count > 0, p.Override);
        if (tali > 0)
            kararlar.Log($"  {tali} TALI kiris bulundu (iki ucu da kolon/perdeye " +
                         "oturmuyor); mesnette ihtiyac olmayanlarda ilave kaldirildi, ihtiyac olanlarda KORUNDU.");

        // Acilim DWG'sinin dizi ic dugumlerde uyguladigi "farkliysa buyugu"
        // kuralini done satirlarina da yansit - aksi halde Excel, DWG'de
        // cizilenden farkli (kucuk) bir ilave degeri gosterir.
        BarLayout.ReconcileIlave(res.Done);

        // DONE DXF'i mesnet ilavesini res.Supports'tan yazar; tali kurali yalniz done
        // satirini siliyordu -> paftada ilave var, Excel'de yok (proje-B eski done: 427 mesnet).
        int silinen = MesnetEtiketleriniEsitle(res.Done, res.Supports);
        if (silinen > 0)
            kararlar.Log($"  {silinen} mesnet etiketi done ile esitlenmek uzere paftadan kaldirildi (kumedeki tum kirislerde ilave yok).");

        // --- enine duzen: dusey kollar (ic etriye + ciroz), kolon gibi kirisler ---
        int kolonGibi = EnineDuzen.Uygula(res.Done, eksenel, p, tables.Forces);
        kararlar.Log($"Enine duzen kuruldu (dusey kollar arasi en cok " +
                     $"{(p.Ayarlar.DikeyKolAralikEnCokMm > 0 ? Py.G(p.Ayarlar.DikeyKolAralikEnCokMm) + " mm" : "kural yok")})" +
                     (kolonGibi > 0 ? $"; {kolonGibi} kiris KOLON GIBI donatildi (bayraklara bakin)." : "."));

        // --- kesme tahkiki: SECILEN ciroz/govde ile tam kontrol ---
        List<ShearRow>? detay = null, ozet = null;
        List<BeamProps>? props = null;
        List<KapasiteSonucu>? kap = null;

        if (onbellek is { Dolu: true } ob2)
        {
            // Kesme sutunlari onceki tam kosumun degerleri - kullanici karari.
            detay = ob2.KesmeDetay;
            ozet = ob2.KesmeOzet;
            props = ob2.KesmeProps;
            kap = ob2.Kapasite;

            if (ozet is { Count: > 0 })
            {
                var uyarilar = ShearDesign.KesmeUyarilari(ozet, p.SMm, p.Yonetmelik);
                ShearDesign.UyarilariIsle(res.Done, uyarilar);
            }

            if (kap is { Count: > 0 }) Capacity.FlagleriIsle(res.Done, kap);

            kararlar.Log("Kapasite kesmesi ATLANDI - kesme sutunlari onceki kosumdan.");
        }
        else if (tables.Forces != null)
        {
            kararlar.Log("Kesme tahkiki secilen ciroz/govde ile dogrulaniyor...");
            (detay, ozet, props) = ShearDesign.CheckShear(kesmeKuvvetleri!, sectionDims, res.Done, p, pay);

            if (ozet.Count > 0)
            {
                var uyarilar = ShearDesign.KesmeUyarilari(ozet, p.SMm, p.Yonetmelik);
                ShearDesign.UyarilariIsle(res.Done, uyarilar);

                int gevrek = ozet.Count(r => r.Durum == "GEVREK");
                kararlar.Log($"  {ozet.Count} kiris-bolgesi kontrol edildi; GEVREK: " +
                             $"{gevrek} ({uyarilar.Count} kiris done listesinde bayraklandi).");

                var vcSifir = detay.Where(r => r.VcSifir).Select(r => (r.Story, r.Beam)).Distinct().Count();
                if (p.Yonetmelik.DepremdeVcSifir)
                    kararlar.Log($"  Sarilma bolgesinde Vc = 0 alinan kiris: {vcSifir} ({p.Yonetmelik.Madde.VcSifir}).");

                var adaylar = Capacity.KombinasyonListesi(tables.Forces);

                // TASARIM kesmesinin alinacagi D'li kombinasyon. Adi modelden
                // modele degistigi icin burada soruluyor.
                p.KesmeKombinasyonu = KombinasyonlariDogrula(p.KesmeKombinasyonu, adaylar, kararlar,
                    "Kesme tasarimi (D ile artirilmis)");

                kararlar.Log(p.KesmeKombinasyonu.Length > 0
                    ? $"Tasarim kesmesi '{p.KesmeKombinasyonu}' kombinasyonundan alinacak."
                    : "D'li kombinasyon secilmedi - tasarim kesmesi Mp'den (TBDY 7.4.5) alinacak.");

                kararlar.Log("Kapasite kesmesi hesaplaniyor (Ve = Vdy + (Mpi+Mpj)/ln, " +
                             $"Mp = {Py.G(p.MpMr)} x Mr, dusey yuk: " +
                             $"{(p.DuseyKombinasyon.Length > 0 ? p.DuseyKombinasyon : "SECILMEDI -> Vdy=0")})...");

                // Tasarim kesmesi D'li kombinasyondansa KENDI istasyonunun Vr'siyle, Mp'den
                // geliyorsa uclardaki en kucuk Vr ile karsilastirilir (Vc istasyona gore degisir).
                var vr = p.KesmeKombinasyonu.Length > 0 ? Capacity.VrTasarim(detay) : Capacity.VrByBeam(detay);

                kap = Capacity.KapasiteKontrolu(res.Done, tables.Forces, p,
                    p.DuseyKombinasyon, p.MpMr, vr);
                Capacity.FlagleriIsle(res.Done, kap);

                int kotu = kap.Count(k => k.KesmeYeterli == "NOT OK!");
                int temel = kap.Count(k => k.KapasiteKontrol == "NOT OK!");
                kararlar.Log($"  {kap.Count} kiris: Ve(kapasite) > Ve(elastik) olan {temel}; " +
                             $"bunlardan saglanan Vr'nin YETMEDIGI {kotu}.");
            }
        }

        // --- konsol tespiti ve modelleme hatasi adaylari (kullanici istegi, 2026-10-13) ---
        if (mesnetler.Count > 0)
        {
            var ks = KonsolTespit.Isle(res.Done, derinlikler, mesnetler, tables, p.DuseyKombinasyon);
            kararlar.Log($"  Konsol: {ks.Konsol} kiris. Modelleme hatasi adayi: iki ucu serbest {ks.IkiUcSerbest}, " +
                         $"serbest uca yakin bagli olmayan eleman {ks.YakinDugum}, kirise saplanan konsol {ks.KiriseSaplanan}, " +
                         $"serbest ucta kesme {ks.SerbestUctaKesme} (Done sayfasi 'konsol', 'uc_tipi_I/J' ve MODEL? bayraklari).");
        }

        return new PipelineSonucu
        {
            Done = res.Done,
            Supports = res.Supports,
            Params = p,
            Mesnetler = mesnetler,
            Derinlikler = derinlikler,
            KesmeDetay = detay,
            KesmeOzet = ozet,
            KesmeProps = props,
            Kapasite = kap,
            Ciroz = cirozDf,
            SectionDims = sectionDims,
        };
    }

    /// <summary>
    /// TALI (ikincil) kirisleri isaretler ve mesnet ilavelerini kaldirir.
    ///
    /// Tanim (kullanici karari, 2026-09-08): iki ucunun HICBIRI dogrudan
    /// kolona ya da perdeye oturmayan kiris talidir - baska kirislere
    /// saplanir, ikincil tasiyicidir. Boyle bir elemanda montaj + govde +
    /// alt donati yeterlidir; mesnet ustu ilavesi konmaz.
    ///
    /// KRITIK: bu karar ancak mesnet tablolari OKUNABILDIYSE verilir.
    /// Tablolar yoksa her ucun tipi "yok" gorunur ve BUTUN kirisler tali
    /// sanilirdi - ilave tamamen kaybolurdu. O yuzden
    /// <paramref name="mesnetBilgisiVar"/> false ise hicbir sey yapilmaz.
    /// </summary>
    private static int TaliKirisleriIsle(
        List<DoneRow> done,
        IReadOnlyDictionary<(string, string, string), (double Derinlik, string Tip, string Ad)> derinlikler,
        bool mesnetBilgisiVar,
        DoneOverrideSeti? elle = null)
    {
        if (!mesnetBilgisiVar) return 0;

        int sayi = 0;

        foreach (var r in done)
        {
            if (Tasiyici(derinlikler, r, "I") || Tasiyici(derinlikler, r, "J")) continue;

            // DUZELTME (kullanici, 2026-10-10: "k1018 sag ilave yok, o sirada komple yok"): mesnette
            // ihtiyac varsa (montaj talebi karsilamiyorsa) ilave SILINMEZ - silmek eksik donati demekti.
            // Tali kurali yalniz ihtiyac sifirken ilaveyi kaldirir.
            bool ihtiyac = (!double.IsNaN(r.NeedIMm2) && r.NeedIMm2 > 0.5) || (!double.IsNaN(r.NeedJMm2) && r.NeedJMm2 > 0.5);
            if (ihtiyac)
            {
                r.TaliKiris = true;
                sayi++;
                string kor = "TALI KIRIS - iki ucu da kolona/perdeye oturmuyor; ama mesnette ihtiyac var " +
                             $"(I {Py.F(double.IsNaN(r.NeedIMm2) ? 0 : r.NeedIMm2, 0)}, J {Py.F(double.IsNaN(r.NeedJMm2) ? 0 : r.NeedJMm2, 0)} mm2), " +
                             "mesnet ilavesi KORUNDU. Kontrol edin.";
                r.Flags = r.Flags.Length > 0 ? r.Flags + "; " + kor : kor;
                continue;
            }

            // ELLE verilen ilave tali kuraliyla SILINMEZ (2026-11-09, elle secim sinamasi: kullanicinin
            // 1O32 ilavesi montaj kalinlasinca ihtiyac sifirlandi ve tali kurali onu sessizce sildi).
            var ov = elle?.Bul(r.Story, r.Beam);
            bool elleI = ov?.IlaveAdetI is > 0, elleJ = ov?.IlaveAdetJ is > 0;

            bool vardi = (!elleI && !double.IsNaN(r.IlaveAdetI)) || (!elleJ && !double.IsNaN(r.IlaveAdetJ));

            if (!elleI) { r.IlaveAdetI = r.IlaveCapI = r.IlaveSiraI = double.NaN; r.IlaveI = ""; }
            if (!elleJ) { r.IlaveAdetJ = r.IlaveCapJ = r.IlaveSiraJ = double.NaN; r.IlaveJ = ""; }
            r.TaliKiris = true;
            sayi++;

            string not = "TALI KIRIS - iki ucu da kolona/perdeye oturmuyor; " +
                         "ikincil tasiyici sayildi" +
                         (vardi ? ", mesnet ilavesi KALDIRILDI" : "") +
                         (elleI || elleJ ? ", ELLE verilen ilave korundu." : ".");

            r.Flags = r.Flags.Length > 0 ? r.Flags + "; " + not : not;
        }

        return sayi;
    }

    /// <summary>
    /// Mesnet etiketlerini done satirlariyla esitler: kumedeki HICBIR kiris ucunda ilave
    /// kalmadiysa etiket silinir; kalan ilaveler etiketten farkliysa etiket en buyuk alana
    /// cekilir. Doner: silinen etiket sayisi.
    /// </summary>
    internal static int MesnetEtiketleriniEsitle(
        List<DoneRow> done, Dictionary<(string Story, string Point, int Cluster), SupportLabel> supports)
    {
        var satir = new Dictionary<(string, string), DoneRow>();
        foreach (var r in done) satir.TryAdd((r.Story, r.Beam), r);

        int silinen = 0;
        foreach (var key in supports.Keys.ToList())
        {
            var s = supports[key];
            if (s.Uclar.Count == 0) continue;

            var kalan = new List<(int N, int D)>();
            foreach (var (beam, uc) in s.Uclar)
            {
                if (!satir.TryGetValue((key.Story, beam), out var r)) continue;
                double n = uc == "I" ? r.IlaveAdetI : r.IlaveAdetJ;
                double d = uc == "I" ? r.IlaveCapI : r.IlaveCapJ;
                if (!double.IsNaN(n) && n > 0 && !double.IsNaN(d)) kalan.Add(((int)n, (int)d));
            }

            if (kalan.Count == 0)
            {
                // Sigmiyor etiketi (N=null) de done'da ilavesiz gorunur; o uyari silinmesin.
                if (s.N == null) continue;
                supports.Remove(key);
                silinen++;
                continue;
            }

            var buyuk = kalan.OrderByDescending(k => k.N * k.D * k.D).First();
            if (s.N != null && (s.N != buyuk.N || s.D != buyuk.D))
            {
                s.N = buyuk.N;
                s.D = buyuk.D;
            }
        }
        return silinen;
    }

    /// <summary>
    /// Kesme kolu hesabi icin yalniz secilen kombinasyon(lar)in kuvvet satirlari (bos = bos liste).
    /// Birden cok kombinasyon ';' ile ayrilir; satirlarin hepsi alinir, hesap en buyugunu kullanir.
    /// </summary>
    internal static List<ForceRow> KesmeKuvvetleri(IReadOnlyList<ForceRow> forces, string kombinasyon)
    {
        var k = Capacity.KombinasyonKumesi(kombinasyon);
        if (k.Count == 0) return new List<ForceRow>();
        return forces.Where(f => k.Contains(f.OutputCase.Trim())).ToList();
    }

    /// <summary>
    /// Kutudaki kombinasyon(lar) kuvvet tablosunda var mi? Olmayanlar atilir ve yazilir; hicbiri
    /// yoksa kullaniciya sorulur. Doner: gecerli adlar, '; ' ile.
    /// </summary>
    private static string KombinasyonlariDogrula(string metin, IReadOnlyList<string> adaylar,
                                                 IKararlar kararlar, string amac)
    {
        var istenen = Capacity.KombinasyonKumesi(metin);
        var mevcut = new HashSet<string>(adaylar, StringComparer.OrdinalIgnoreCase);
        var gecerli = adaylar.Where(a => istenen.Contains(a)).ToList();   // tablodaki yazimla

        foreach (var eksik in istenen.Where(x => !mevcut.Contains(x)))
            kararlar.Log($"UYARI: '{eksik}' kombinasyonu kuvvet tablosunda yok - {amac} icin atlandi.");

        if (gecerli.Count > 0) return string.Join("; ", gecerli);
        return kararlar.KombinasyonSec(adaylar, metin.Trim(), amac) ?? "";
    }

    /// <summary>
    /// Dusey yuk kombinasyonu: girilen ad dosyada yoksa kullaniciya sorulur, sessizce
    /// Vdy = 0'a dusulmez. Kullanici secmezse bos doner.
    /// </summary>
    private static string DuseyKombinasyonuDogrula(string metin, IReadOnlyList<ForceRow> forces,
                                                   IKararlar kararlar)
    {
        var adaylar = Capacity.KombinasyonListesi(forces);
        string girilen = metin.Trim();
        return girilen.Length > 0 && adaylar.Contains(girilen, StringComparer.OrdinalIgnoreCase)
            ? girilen
            : kararlar.KombinasyonSec(adaylar, girilen, "Dusey yuk (Vdy)") ?? "";
    }

    /// <summary>Kirisin bu ucu dogrudan kolona ya da perdeye mi oturuyor?</summary>
    private static bool Tasiyici(
        IReadOnlyDictionary<(string, string, string), (double Derinlik, string Tip, string Ad)> derinlikler,
        DoneRow r, string uc)
        => derinlikler.TryGetValue((r.Story, r.Beam, uc), out var m)
           && (m.Tip == "kolon" || m.Tip == "perde");

    /// <summary>
    /// Secilen caplarla, daha ince caplara da izin verilen alternatifi olcup
    /// karsilastirir; kayda deger fark varsa kullaniciya sorar.
    ///
    /// Engellemez, yargilamaz: cap secimi stok/uygulama tercihi olabilir.
    /// Sadece olculen farki rakamla soyler ve karari kullaniciya birakir.
    /// </summary>
    private static (DesignResult, DesignParams) IncealtErnatif(
        EtabsTables tables, DesignParams p,
        Dictionary<(string, string), (double? Ciroz, bool KesitYetersiz)>? cirozByBeam,
        DesignResult res, IKararlar kararlar)
    {
        var aday = DesignRunner.KucukCapAdaylari(p);
        if (aday.Count == 0 || res.Done.Count == 0) return (res, p);

        double mevcutKg = DesignRunner.CelikMetrajKg(res.Done);
        if (mevcutKg <= 0) return (res, p);

        var altParams = p.Clone();
        foreach (var (rol, kucukler) in aday)
        {
            var birlesim = p.CaplarFor(rol).Concat(kucukler).Distinct().OrderBy(x => x).ToList();
            switch (rol)
            {
                case "montaj": altParams.MontajCaplar = birlesim; break;
                case "alt": altParams.AltCaplar = birlesim; break;
                case "ilave": altParams.IlaveCaplar = birlesim; break;
                case "govde": altParams.GovdeCaplar = birlesim; break;
            }
        }

        kararlar.Log("Daha ince caplarla alternatif metraj olculuyor...");

        DesignResult alt;
        try
        {
            alt = DesignRunner.Run(tables, altParams, cirozByBeam);
        }
        catch (Exception exc)
        {
            kararlar.Log($"Alternatif metraj olculemedi ({exc.Message}) - atlandi.");
            return (res, p);
        }

        double altKg = DesignRunner.CelikMetrajKg(alt.Done);
        double kazanc = mevcutKg > 0 ? (mevcutKg - altKg) / mevcutKg : 0.0;

        kararlar.Log($"  Mevcut secim ~{Py.F(mevcutKg / 1000.0, 1)} t, daha ince caplarla " +
                     $"~{Py.F(altKg / 1000.0, 1)} t (fark %{Py.F(kazanc * 100, 1)}).");

        if (kazanc < FazlaCelikEsigi) return (res, p);

        // Secim yapilamamis kirislerde iki tarafta da NaN vardir; ham
        // karsilastirma bunlari "degisti" sayardi.
        int etkilenen;
        if (alt.Done.Count == res.Done.Count)
        {
            etkilenen = 0;
            for (int i = 0; i < res.Done.Count; i++)
            {
                if (Degisti(res.Done[i].MontajCap, alt.Done[i].MontajCap) ||
                    Degisti(res.Done[i].AltCap, alt.Done[i].AltCap))
                    etkilenen++;
            }
        }
        else
        {
            etkilenen = alt.Done.Count;
        }

        int uyariMevcut = res.Done.Count(r => r.Flags.Length > 0);
        int uyariAlt = alt.Done.Count(r => r.Flags.Length > 0);

        if (kararlar.InceCaplariKabulEt(mevcutKg, altKg, kazanc, aday,
                                        etkilenen, uyariMevcut, uyariAlt))
        {
            kararlar.Log("Daha ince caplarla uretilen secim benimsendi.");
            return (alt, altParams);
        }

        kararlar.Log("Kullanici mevcut cap secimini korudu.");
        return (res, p);

        static bool Degisti(double a, double b)
            => !(double.IsNaN(a) && double.IsNaN(b)) && a != b;
    }
}
