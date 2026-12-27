using KirisDone.Core.Design;

namespace KirisDone.Core.Model;

/// <summary>
/// Belirli bir kesit genişliğinde İZİN VERİLEN bir montaj/alt donatı adedi.
///
/// Bu bir taban DEĞİL, kesin bir seçenektir (kullanıcı kararı, 2026-09-11).
/// Aynı genişlik için birden çok satır girilebilir; o genişlikteki kiriş
/// yalnızca girilen adetlerden birini alabilir, aradaki sayıları alamaz.
///
/// NEDEN ARALIK DEĞİL DE TAM GENİŞLİK (kullanıcı kararı, 2026-09-12):
/// "40-60" ve "60-70" diye iki satır yazıldığında 60 cm'lik kirişin hangi
/// kurala girdiği gözden kaçıyordu; aralıklar çakışıp boşluk bırakabiliyor
/// ve kullanıcı bunu FARK ETMEDEN sessiz bir sonuç alıyordu. Artık genişlik
/// projede gerçekten bulunan değerlerden seçiliyor, sınır diye bir şey yok.
/// </summary>
public sealed class MontajAdetKurali
{
    /// <summary>Kesit genişliği (cm). Kiriş TAM bu genişlikteyse uygulanır.</summary>
    public double BwCm;

    /// <summary>Bu genişlikte kullanılabilecek montaj/alt donatı adedi.</summary>
    public int Adet;

    public override string ToString() => $"{Py.G(BwCm)} cm: {Adet} adet";
}

/// <summary>Genişliğe bağlı zorunlu asgari çiroz adedi.</summary>
public sealed class CirozBandi
{
    /// <summary>Bu genişlikten (cm) itibaren, bu değer DAHİL.</summary>
    public double BwCm;

    /// <summary>Zorunlu asgari çiroz adedi.</summary>
    public int Adet;

    public override string ToString() => $"bw >= {Py.G(BwCm)} cm: {Adet} çiroz";
}

/// <summary>
/// KULLANICI TERCİHLERİ.
///
/// Buradaki her ayar, programın kendi kararlarından birini kullanıcıya
/// devreder. Hepsinin varsayılanı, ayar sayfası eklenmeden önceki davranışın
/// AYNISIDIR; hiçbirine dokunmazsanız çıktı değişmez.
///
/// DEĞİŞMEZ KURAL: hiçbir ayar yönetmelik sınırını gevşetemez. Ayarlar ya
/// tasarımı daha muhafazakâr yapar, ya da yönetmelik açısından eşdeğer olan
/// seçenekler arasında tercih ettirir. Bir ayar yönetmelik sınırıyla
/// çakışırsa yönetmelik kazanır ve durum bayraklanır.
///
/// Komşu kirişlerdeki mesnet ilavesinin ortaklaştırılması bilerek buraya
/// KONMADI - o bir tercih değil, sürekliliğin gereği (kullanıcı kararı,
/// 2026-09-11).
/// </summary>
public sealed class Ayarlar
{
    // ==================================================================
    //  1) Asgari montaj/alt adedi - genişlik bandına göre
    // ==================================================================

    /// <summary>Genişlik bandı tablosu uygulansın mı?</summary>
    public bool MontajTabaniAcik;

    /// <summary>
    /// İzin verilen adetler. Aynı genişlik için birden çok satır girilebilir.
    ///
    /// Bu tablo bir TABAN değil, KESİN bir listedir: o genişlikteki kiriş
    /// yalnız listedeki adetlerden birini alır. Program en KÜÇÜK adetten
    /// başlayıp yukarı doğru dener, ilk tutan kazanır.
    ///
    /// Programın kendi tabanı (2 + çiroz, ve en az 4) yine geçerlidir;
    /// listenin onu sağlamayan satırları o kiriş için ATLANIR.
    ///
    /// Listede HİÇ geçmeyen bir genişlik SERBESTTİR - o kirişler eskisi gibi
    /// seçilir. Arayüz, projede bulunup da listeye girmemiş genişlikleri
    /// ayrıca yazar ki bu sessiz kalmasın.
    ///
    /// Varsayılanı BOŞ: kural yazmadan tik açılırsa hiçbir kiriş
    /// kısıtlanmaz, yani yanlışlıkla bir kısıt doğmaz.
    /// </summary>
    public List<MontajAdetKurali> MontajAdetleri = new();

    /// <summary>
    /// Profilde hem yeni (tam genislik, "montaj_adetleri") hem eski (aralik, "montaj_tablosu") tablo varsa
    /// eskisi KULLANILMAZ; bu metin o durumu kullaniciya soylemek icin doludur (2026-10-10: kullanici aralikli
    /// tabloya bakiyordu, program tam genislik tablosunu kullaniyordu).
    /// </summary>
    public string YokSayilanEskiTablo = "";

    /// <summary>İki genişlik aynı sayılır mı? (cm)</summary>
    public const double GenislikToleransCm = 0.05;

    /// <summary>
    /// Bu kesit genişliği için İZİN VERİLEN adetler, küçükten büyüğe.
    /// Tablo kapalıysa ya da bu genişliği hiçbir bant kapsamıyorsa BOŞ döner
    /// ve serbest seçim geçerli kalır.
    /// </summary>
    public List<int> IzinliAdetler(double bwMm)
    {
        if (!MontajTabaniAcik) return new List<int>();

        double bwCm = bwMm / 10.0;

        return MontajAdetleri
            .Where(k => Math.Abs(bwCm - k.BwCm) < GenislikToleransCm)
            .Select(k => k.Adet)
            .Distinct()
            .OrderBy(x => x)
            .ToList();
    }

    /// <summary>
    /// Tablo bu genişlik için bir şey söylüyor mu? Söylemiyorsa kiriş
    /// serbest seçilir; "liste tükendi" hatası verilmez.
    /// </summary>
    public bool TabloKapsiyor(double bwMm) => IzinliAdetler(bwMm).Count > 0;

    /// <summary>
    /// Tasarımdan SONRA çalışan geçişler (süreklilik, eşitlik, adet farkı)
    /// adedi listenin dışına kaydırmasın diye: verilen adetten küçük olmayan
    /// EN KÜÇÜK izinli adet. Tablo bu genişliği kapsamıyorsa 0 döner ve
    /// çağıran taraf kendi sayısını kullanır.
    /// </summary>
    public int EnYakinIzinliUst(double bwMm, int adet)
    {
        foreach (int x in IzinliAdetler(bwMm))
            if (x >= adet) return x;
        return 0;
    }

    // ==================================================================
    //  2) Kaç kesitte çözülsün
    // ==================================================================

    /// <summary>
    /// Done, kiriş başına TEK kesit mi versin (varsayılan), yoksa baş / orta /
    /// son olmak üzere ÜÇ kesit mi?
    ///
    /// Tek kesitte bütün açıklık, üç istasyonun en ağır talebiyle
    /// donatılandırılır. Üç kesitte her bölge kendi donatısını alır, yani
    /// done üç ayrı kesit bilgisi verir.
    ///
    /// KIRDET çıktısı bunun dışındadır; orada kiriş başına tek satır kalır.
    ///
    /// HENÜZ BAĞLANMADI - arayüzdeki kutu bu yüzden kapalı.
    /// </summary>
    public bool UcKesitliCozum;

    // ==================================================================
    //  3) Montaj ve alt adedi eşitliği
    // ==================================================================

    /// <summary>
    /// Montaj adedi ile alt donatı adedi eşit tutulsun mu? Varsayılan evet.
    /// Kaldırılsa bile çiroz tabanı (2 + çiroz) HER İKİ yüze de uygulanır,
    /// çünkü çiroz üstteki bir çubuğu alttaki bir çubuğa bağlar.
    /// </summary>
    public bool MontajAltEsit = true;

    // ==================================================================
    //  4) İkinci sıra donatı
    // ==================================================================

    /// <summary>
    /// İkinci sıraya geçmek YASAK olsun mu? Açıkken tek sıraya sığmayan
    /// kiriş ikinci sıraya taşınmaz, bayraklanır ve kesit büyütülmesi
    /// istenir.
    /// </summary>
    public bool IkinciSiraYasak;

    // ==================================================================
    //  5) Adet çift sayı
    // ==================================================================

    /// <summary>
    /// Montaj, alt ve ilave adetleri çift sayıya yuvarlansın mı? Simetrik
    /// yerleşim için. Yuvarlama yalnız YUKARI yapılır.
    /// </summary>
    public bool AdetCiftOlsun;

    /// <summary>Çift sayı kuralı uygulanmış adet.</summary>
    public int Cift(int adet) => AdetCiftOlsun && adet % 2 == 1 ? adet + 1 : adet;

    // ==================================================================
    //  5b) Alt ile montaj adedi arasındaki fark
    // ==================================================================

    /// <summary>
    /// Montaj ile alt donatı adedi birbirinden EN ÇOK bu kadar uzaklaşabilir.
    /// Kural İKİ YÖNLÜ (kullanıcı kararı, 2026-09-11): ne alt montajı, ne
    /// montaj altı bu farktan fazla geçebilir.
    ///
    /// Kural kapatılamaz, yalnızca sayısı değiştirilebilir. Fark aşılırsa
    /// AZ OLAN yükseltilir; çok olan indirilmez, çünkü talebi karşılamak
    /// zorunda.
    /// </summary>
    public int AltUstAdetFarkiEnCok = 3;

    // ==================================================================
    //  6) Sürekli kirişte alt donatı
    // ==================================================================

    /// <summary>
    /// Sürekli bir dizideki bütün açıklıklarda ALT donatı aynı olsun mu?
    /// Açıkken dizinin en ağır seçimi bütün açıklıklara uygulanır ve alt
    /// donatı mesnetlerden kesilmeden geçer. Çelik artar, detay sadeleşir.
    /// Yalnızca artırır; hiçbir açıklık kendi talebinin altına inmez.
    /// </summary>
    public bool AltDonatiSurekli;

    /// <summary>
    /// Aynı kural MONTAJ donatısı için. Alttan bağımsız seçilebilir, çünkü
    /// biri istenip diğeri istenmeyebiliyor.
    /// </summary>
    public bool MontajSurekli;

    // ==================================================================
    //  7) Genişliğe bağlı zorunlu çiroz
    // ==================================================================

    /// <summary>Çiroz genişlik tablosu kullanıcıdan mı alınsın?</summary>
    public bool CirozTablosuAcik;

    /// <summary>
    /// Varsayılan tablo, programın bugüne kadarki gömülü kuralının
    /// AYNISIDIR: 70 cm'de 4, her +10 cm'de bir fazla; 70 cm altı 0.
    /// </summary>
    public List<CirozBandi> CirozTablosu = new()
    {
        new() { BwCm = 70, Adet = 4 },
        new() { BwCm = 80, Adet = 5 },
        new() { BwCm = 90, Adet = 6 },
        new() { BwCm = 100, Adet = 7 },
    };

    /// <summary>
    /// Bu genişlik için tablodan gelen zorunlu çiroz. Tablo kapalıysa NaN
    /// döner ve programın gömülü kuralı geçerli kalır.
    /// </summary>
    /// <summary>
    /// Genisligin zorunlu ciroz adedi: tablo aciksa tablo, degilse gomulu kural.
    /// Done secimi VE kesme tahkiki bunu kullanir - ikisi ayrisirsa tablo
    /// cirozu azaltamaz (2026-10-10 hatasi).
    /// </summary>
    public double ZorunluCiroz(double bwMm)
    {
        double t = CirozTablodan(bwMm);
        return double.IsNaN(t) ? KirisDone.Core.Design.Bars.MinCirozByWidth(bwMm) : t;
    }

    public double CirozTablodan(double bwMm)
    {
        if (!CirozTablosuAcik) return double.NaN;

        double bwCm = bwMm / 10.0;
        double en = 0.0;
        foreach (var b in CirozTablosu)
            if (bwCm + 1e-9 >= b.BwCm) en = Math.Max(en, b.Adet);
        return en;
    }

    // ==================================================================
    //  8) Sarılma bölgesi etriye aralığı
    // ==================================================================

    /// <summary>
    /// Sarılma bölgesi etriye aralığını program mı seçsin? Açıkken aralık,
    /// kesme ihtiyacından ve yönetmeliğin sarılma bölgesi üst sınırından
    /// çıkar; kullanıcının girdiği değer üst sınır olarak kullanılır,
    /// program onu ancak KÜÇÜLTÜR.
    /// </summary>
    public bool SarilmaAraligiOtomatik;

    /// <summary>Otomatik aralık bu adıma (mm) aşağı yuvarlanır.</summary>
    public double SarilmaAralikAdimiMm = 25.0;

    // ==================================================================
    //  9) Mesnet ilavesinde çubuk tercihi
    // ==================================================================

    /// <summary>
    /// Mesnet ilavesi MÜMKÜN MERTEBE AZ ADET, YÜKSEK ÇAP seçilsin mi?
    /// (kullanıcı kararı, 2026-09-11)
    ///
    /// Kapalıyken program en az çelikli seçeneği arar ve bu genellikle çok
    /// sayıda ince çubuk verir. Açıkken, seçili çap listesinden daha kalın
    /// bir çap daha az çubukla aynı alanı karşılıyorsa o tercih edilir;
    /// karşılığında bir miktar fazla çelik kabul edilir.
    ///
    /// "İlave çapı montaj çapını geçmesin" kuralı bu tercihin ÜSTÜNDEDİR.
    /// </summary>
    public bool IlaveAzAdetTercihi = true;

    /// <summary>
    /// Az adet tercihi için kabul edilen fazla çelik oranı. 1.35 = %35'e
    /// kadar fazla çeliğe razı olup çubuk sayısını düşür.
    /// </summary>
    public double IlaveAzAdetToleransi = 1.35;

    /// <summary>
    /// Dusey etriye kollari (dis etriye + ic etriye + ciroz) arasi EN COK yatay uzaklik, mm
    /// (2026-11-06). Konstruktif kural: kesme daha cok kol isterse o kazanir. 0 = kural yok.
    /// Varsayilan 350 mm: 40 cm kiriste ic etriye cikmaz, 50 cm'de bir ic etriye cikar.
    /// Kolon gibi kiriste yonetmelik siniri (25 x etriye capi) ayrica uygulanir.
    /// </summary>
    public double DikeyKolAralikEnCokMm = 350.0;

    /// <summary>
    /// KOLON GIBI kiriste yan yuz (govde) cubuklari arasi hedef aralik, mm (2026-11-06,
    /// kullanici: "govdeyi 13 cm araya koyacak kadar kolon gibi donatilandiririz"). Ust ve alt
    /// ETABS egilme donatisi aynen kalir. 25 x etriye capini gecemez.
    /// </summary>
    public double KolonYanAralikMm = 130.0;

    /// <summary>Her kiriste en az bir ic kapali etriye (4 dusey kol) - kullanici, 2026-11-06.</summary>
    public bool EnAzBirIcEtriye = true;

    // ==================================================================
    //  10) Puanli secim (kullanici istegi, 2026-10-10)
    // ==================================================================

    /// <summary>
    /// Montaj/alt ve ilave secimi PUANLA yapilsin mi? Kapaliyken eski sirali kural
    /// (sira sayisi -> adet -> celik) gecerli. Izin verilen adet tablosu acikken
    /// tablo adedi belirler; puan yalniz serbest secimde devreye girer.
    /// </summary>
    public bool PuanliSecim;

    /// <summary>Cizimlerde kiris adi olarak Label (B103) mi yazilsin? false = ETABS UniqueName (varsayilan).</summary>
    public bool CizimdeLabel;

    /// <summary>Proje tipi on ayari: "buyuk" (varsayilan) | "konut".</summary>
    public string PuanProfili = "buyuk";

    /// <summary>Gelismis: agirliklar elle (asagidaki dort sayi). Kapaliyken on ayar gecerli.</summary>
    public bool PuanGelismis;

    public double PuanMetraj = 23, PuanYerlesim = 42, PuanRahatlik = 24, PuanUygulama = 11;

    public Design.PuanAgirliklari? PuanAgirliklariEtkin()
    {
        if (!PuanliSecim) return null;
        var w = PuanGelismis
            ? new Design.PuanAgirliklari(PuanMetraj, PuanYerlesim, PuanRahatlik, PuanUygulama)
            : Design.PuanAgirliklari.OnAyar(PuanProfili);
        return w.Toplam > 0 ? w : null;
    }

    // ==================================================================
    //  Excel'e yazılan özet
    // ==================================================================

    /// <summary>
    /// Ayar sayfasının içeriği. Listeyi buradan üretmek, sayfanın gerçek
    /// ayarlarla ayrışmasını engelliyor.
    /// </summary>
    /// <summary>Excel ozet sayfasi icin: "25 cm: 4, 6; 40 cm: 6, 8".</summary>
    private string AdetOzeti()
        => MontajAdetleri.Count == 0
            ? "(kural yazilmamis - hicbir kiris kisitlanmiyor)"
            : string.Join("; ", MontajAdetleri
                .GroupBy(k => k.BwCm)
                .OrderBy(g => g.Key)
                .Select(g => $"{Py.G(g.Key)} cm: "
                           + string.Join(", ", g.Select(k => k.Adet).Distinct().OrderBy(x => x))));

    public List<(string Ad, string Deger, string Aciklama)> Ozet()
    {
        static string EvetHayir(bool v) => v ? "EVET" : "hayir";

        var o = new List<(string, string, string)>
        {
            ("Izin verilen montaj/alt adetleri", EvetHayir(MontajTabaniAcik),
             MontajTabaniAcik
                ? "yalniz bu adetler: " + AdetOzeti() +
                  "  (en kucukten baslanir; 2+ciroz tabanini saglamayan atlanir; "
                  + "listede olmayan genislik SERBESTTIR)"
                : "kapali - adet serbest, taban max(4, 2+ciroz)"),

            ("Done kesit sayisi", UcKesitliCozum ? "3 (bas/orta/son)" : "1 (tek kesit)",
             UcKesitliCozum
                ? "done her bolge icin ayri kesit veriyor (kirdet haric)"
                : "butun aciklik en agir talebe gore donatilandiriliyor"),

            ("Montaj adedi = alt adedi", EvetHayir(MontajAltEsit),
             MontajAltEsit
                ? "ikisi ayni adette tutuluyor"
                : "her biri kendi talebine gore; montaj sisirilmiyor, alt " +
                  "gerektiginde artiyor. Ciroz tabani (2+ciroz) her iki yuze de " +
                  "uygulanir."),

            ("Alt adedi montaji en cok su kadar gecebilir", AltUstAdetFarkiEnCok.ToString(),
             "kural KAPATILAMAZ. Fark asilirsa alt indirilmez, MONTAJ yukseltilir."),

            ("Ikinci sira donati", IkinciSiraYasak ? "YASAK" : "serbest",
             IkinciSiraYasak
                ? "tek siraya sigmayan kiris bayraklanir, ikinci siraya tasinmaz"
                : "sigmayinca ikinci siraya geciliyor"),

            ("Adetler cift sayi", EvetHayir(AdetCiftOlsun),
             AdetCiftOlsun
                ? "montaj, alt ve ilave yukari yuvarlanip ciftlenir - ANCAK " +
                  "izin verilen adet tablosu acikken montaj/alt icin TABLO gecerli"
                : "tek sayi adetlere izin var"),

            ("Surekli kiriste ALT donati", AltDonatiSurekli ? "DIZI BOYUNCA AYNI" : "acikliga gore",
             AltDonatiSurekli
                ? "dizinin en agir secimi butun acikliklara uygulanir, alt donati mesnetten kesilmez"
                : "her aciklik kendi talebiyle cozulur"),

            ("Surekli kiriste MONTAJ donatisi", MontajSurekli ? "DIZI BOYUNCA AYNI" : "acikliga gore",
             MontajSurekli
                ? "dizinin en agir secimi butun acikliklara uygulanir, montaj mesnetten kesilmez"
                : "her aciklik kendi talebiyle cozulur"),

            ("Ciroz genislik tablosu", EvetHayir(CirozTablosuAcik),
             CirozTablosuAcik
                ? string.Join("; ", CirozTablosu.Select(b => b.ToString()))
                : "kapali - 70 cm'de 4, her +10 cm'de +1"),

            ("Sarilma araligini program secsin", EvetHayir(SarilmaAraligiOtomatik),
             SarilmaAraligiOtomatik
                ? $"kesme ve yonetmelik ust sinirindan, {Py.G(SarilmaAralikAdimiMm)} mm adima yuvarlanarak"
                : "kullanicinin girdigi deger aynen kullaniliyor"),

            ("Puanli donati secimi", EvetHayir(PuanliSecim),
             PuanliSecim
                ? (PuanGelismis ? "GELISMIS (elle) " : $"on ayar {(PuanProfili == "konut" ? "KONUT" : "BUYUK PROJE")} ") +
                  $"- agirliklar {PuanAgirliklariEtkin()} (Done sayfasinda her kirisin PUANLI SECIM aciklamasi)"
                : "kapali - sira sayisi, sonra adet, sonra celik agirligi"),

            ("Cizimlerde kiris adi", CizimdeLabel ? "LABEL" : "UNIQUENAME",
             CizimdeLabel
                ? "acilim ve DONE paftasinda ETABS Label (B103) yazar - kat icinde tekrar edebilir"
                : "acilim ve DONE paftasinda ETABS UniqueName yazar (modelde Select by Unique Name ile bulunur)"),

            ("Komsu kirislerde ilave ortaklastirmasi", "HEP ACIK",
             "ayar degil - es dogrultulu kirisler mesnet ilavesini paylasir"),
        };

        return o.Select(x => (x.Item1, x.Item2, x.Item3)).ToList();
    }
}
