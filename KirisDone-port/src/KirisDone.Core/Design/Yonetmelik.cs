namespace KirisDone.Core.Design;

/// <summary>
/// Güvenlik formatı - yönetmelikler bunu iki farklı yoldan kurar.
/// </summary>
public enum GuvenlikFormati
{
    /// <summary>
    /// MALZEME katsayısı: dayanımlar bölünür (fcd = fck/γc, fyd = fyk/γs).
    /// TS 500 ve Eurocode böyle çalışır.
    /// </summary>
    MalzemeKatsayisi,

    /// <summary>
    /// DAYANIM AZALTMA: nominal kapasite hesaplanır, sonra φ ile çarpılır
    /// (φMn, φVn). ACI 318 böyle çalışır.
    /// </summary>
    DayanimAzaltma,
}

/// <summary>
/// Kullanıcıya GÖRÜNEN madde numaraları. Yönetmelik değişince çıktıda
/// yanlış madde numarası kalmasın diye profile bağlandı.
///
/// Buraya yalnızca DOĞRULANMIŞ madde numarası yazılır. Emin olunmayan yere
/// numara yazmak, hiç yazmamaktan kötüdür.
/// </summary>
public sealed record MaddeAdlari
{
    /// <summary>Kısa etiket, pencere başlığında ve parametre sayfasında.</summary>
    public required string Etiket { get; init; }

    public required string RoMin { get; init; }
    public required string RoMax { get; init; }
    public required string OranGrubu { get; init; }

    /// <summary>
    /// Açıklığı baştan başa geçen sürekli ÜST donatı oranı.
    /// TBDY 7.4.3.1(a) metni kullanıcı tarafından doğrulandı (2026-09-12).
    /// </summary>
    public required string SurekliUst { get; init; }

    /// <summary>
    /// Mesnetteki ALT donatının aynı mesnetteki üst donatıya oranı.
    /// TBDY 7.4.2.3 metni kullanıcı tarafından doğrulandı (2026-09-12).
    /// </summary>
    public required string MesnetAlt { get; init; }
    public required string KisaKiris { get; init; }
    public required string DerinKiris { get; init; }
    public required string Sarilma { get; init; }
    public required string KapasiteKesmesi { get; init; }
    public required string KesmeUstSinir { get; init; }

    /// <summary>İkinci kesme üst sınırı (0.85·√fck·bw·d). Tanımlı olmayan profilde boş.</summary>
    public string KesmeUstSinirKok { get; init; } = "";

    /// <summary>Sarılma bölgesinde Vc = 0 kuralı.</summary>
    public string VcSifir { get; init; } = "";
    public required string AzamiAralik { get; init; }

    /// <summary>Plastik/olası moment için kısa açıklama.</summary>
    public required string PlastikMoment { get; init; }
}

/// <summary>
/// Kesme bağıntısının BİÇİMİ. Katsayı değil biçim farkı olduğu için ayrı
/// bir anahtar gerekiyor.
/// </summary>
public enum KesmeFormu
{
    /// <summary>TS 500 8.1: Vcr = 0.65·fctd·bw·d, Vc = 0.8·Vcr, Vmax = 0.22·fcd·bw·d.</summary>
    Ts500,

    /// <summary>ACI 318 22.5: Vc = 0.17·λ·√f'c·bw·d, üst sınır Vc + 0.66·√f'c·bw·d.</summary>
    Aci318,
}

/// <summary>
/// TEK BİR YÖNETMELİK PROFİLİ.
///
/// Programın kullandığı bütün yönetmelik sayıları burada toplanır. Önce bu
/// sayılar yedi ayrı dosyaya dağılmış <c>const</c>'lardı; ikinci bir
/// yönetmelik (ACI 318) eklenebilmesi için tek yere alındı.
///
/// KURAL: buraya yalnızca YÖNETMELİKTEN gelen sayılar girer. Şantiye
/// alışkanlığı (stok boyu 12 m), algoritma ayarı (tolerans %5) ve kullanıcı
/// tercihi (etriye aralığı) buraya girmez - onlar
/// <see cref="Model.DesignParams"/> içindedir.
///
/// Bir profil eklerken: aşağıdaki her alanın o yönetmelikteki karşılığını
/// bulun. Karşılığı yoksa alanı 0 bırakıp ilgili kuralı kapatın, sessizce
/// TS 500 değerini bırakmayın.
/// </summary>
public sealed class Yonetmelik
{
    public required string Ad { get; init; }
    public required string Surum { get; init; }

    /// <summary>Çıktılarda gösterilecek madde numaraları.</summary>
    public required MaddeAdlari Madde { get; init; }

    // ==================================================================
    //  1) GÜVENLİK FORMATI
    // ==================================================================

    public GuvenlikFormati Format { get; init; } = GuvenlikFormati.MalzemeKatsayisi;

    /// <summary>Beton malzeme katsayısı γc. Yalnız malzeme katsayısı formatında.</summary>
    public double GammaC { get; init; } = 1.5;

    /// <summary>Çelik malzeme katsayısı γs. Yalnız malzeme katsayısı formatında.</summary>
    public double GammaS { get; init; } = 1.15;

    /// <summary>Eğilme dayanım azaltma katsayısı φ. Yalnız ACI formatında.</summary>
    public double PhiEgilme { get; init; } = 1.0;

    /// <summary>Kesme dayanım azaltma katsayısı φ. Yalnız ACI formatında.</summary>
    public double PhiKesme { get; init; } = 1.0;

    // ==================================================================
    //  2) BOYUNA DONATI ORANLARI
    // ==================================================================

    /// <summary>
    /// Açıklığı baştan başa geçen üst donatının, mesnet üstü donatısına
    /// asgari oranı. TS 500 / TBDY: 1/4. ACI 318 18.6.3.2: aynı, 1/4.
    /// </summary>
    public double SurekliUstOran { get; init; } = 0.25;

    /// <summary>
    /// Mesnet ALTI donatısının, aynı mesnetteki üst donatıya asgari oranı.
    ///
    /// TBDY 7.4.2.3: DTS 1, 1a, 2, 2a için %50; diğer durumlarda %30'a
    /// indirilebilir. Buradaki değer YÜKSEK sınıfın oranıdır; düşük sınıf
    /// için <see cref="MesnetAltOranDusuk"/> kullanılır.
    /// </summary>
    public double MesnetAltOran { get; init; } = 0.50;

    /// <summary>
    /// DTS 3, 3a, 4, 4a için indirilebilen oran (TBDY 7.4.2.3: %30).
    /// Böyle bir ayrım tanımayan yönetmelikte <see cref="MesnetAltOran"/>
    /// ile aynı bırakılır, yani seçim hiçbir şeyi değiştirmez.
    /// </summary>
    public double MesnetAltOranDusuk { get; init; } = 0.30;

    /// <summary>
    /// Asgari boyuna donatı oranı ρmin (bw·d'ye göre), SABİT olarak. İki hazır
    /// profil de <see cref="RoMinHesapli"/> kullanır; bu yalnız formülü
    /// olmayan bir profil içindir.
    /// </summary>
    public double RoMin { get; init; } = 0.003;

    /// <summary>
    /// ρmin fck / fyk'den hesaplanıyorsa buraya konur; null ise
    /// <see cref="RoMin"/> sabiti geçerlidir.
    /// ACI 318 9.6.1.2:  max(0.25·√f'c , 1.4) / fy
    /// TBDY 7.4.2.1 Denk.(7.8):  0.8·fctd / fyd  (2026-12-27'ye kadar sabit 0.003'tü)
    /// </summary>
    public Func<double, double, double>? RoMinHesapli { get; init; }

    /// <summary>Azami çekme donatısı oranı ρmax. Aşılırsa bayraklanır.</summary>
    public double RoMax { get; init; } = 0.02;

    /// <summary>
    /// ρmax çelik sınıfına bağlıysa buraya konur; null ise <see cref="RoMax"/>
    /// sabiti geçerlidir. ACI 318-19 18.6.3.1 sınırı S420 için 0.025,
    /// daha yüksek sınıflarda 0.02'dir.
    /// </summary>
    public Func<double, double>? RoMaxHesapli { get; init; }

    // ==================================================================
    //  3) SARILMA BÖLGESİ ve ETRİYE
    // ==================================================================

    /// <summary>Sarılma bölgesi boyu = bu katsayı × h, mesnet YÜZÜNDEN.</summary>
    public double SarilmaKatsayi { get; init; } = 2.0;

    /// <summary>İlk etriyenin mesnet yüzüne uzaklığı (mm).</summary>
    public double IlkEtriyeMm { get; init; } = 50.0;

    // ==================================================================
    //  4) KESME
    // ==================================================================

    /// <summary>Vcr = bu katsayı × fctd × bw × d. TS 500 Denklem 8.1.</summary>
    public double VcrKatsayi { get; init; } = 0.65;

    /// <summary>Vc = bu katsayı × Vcr. TS 500 8.4.</summary>
    public double VcVcrOrani { get; init; } = 0.80;

    /// <summary>Vmax = bu katsayı × fcd × bw × d. TS 500 8.7.</summary>
    public double VmaxKatsayi { get; init; } = 0.22;

    /// <summary>
    /// Kesmenin İKİNCİ üst sınırı: Ve ≤ bu katsayı × bw × d × √fck. TBDY 7.4.5.2: 0.85.
    /// <see cref="VmaxKatsayi"/> sınırıyla birlikte geçerlidir, küçüğü belirler (C35 ve üstünde bu).
    /// 0 ise sınır yok.
    /// </summary>
    public double VmaxKokKatsayi { get; init; }

    /// <summary>(Asw/s)min = bu katsayı × (fctd/fywd) × bw. TS 500 8.6.</summary>
    public double AsgariKesmeDonatiKatsayi { get; init; } = 0.30;

    /// <summary>
    /// SARILMA bölgesinde deprem kesmesi baskınken beton katkısı sıfır alınır mı?
    /// TBDY 7.4.5.3 ve ACI 318 18.6.5.2'de EVET (koşullar sağlanırsa).
    /// TBDY kuralı süneklik düzeyi YÜKSEK kirişler içindir; sınırlıda yoktur (7.8.5.3).
    /// </summary>
    public bool DepremdeVcSifir { get; init; }

    /// <summary>
    /// "Baskın" ölçüsü: yalnız depremden gelen kesme / depremli durumdaki toplam kesme bu orandan
    /// büyükse Vc = 0. TBDY 7.4.5.3: yarısı. 0 ise pay sorulmaz, sarılma bölgesinde hep Vc = 0
    /// (ACI profilinde bugüne kadarki davranış).
    /// </summary>
    public double VcSifirDepremPayi { get; init; }

    /// <summary>Kesme bağıntısının biçimi.</summary>
    public KesmeFormu KesmeBicimi { get; init; } = KesmeFormu.Ts500;

    // --- yalnız ACI biçiminde kullanılan katsayılar ---

    /// <summary>Vc = bu katsayı × λ × √f'c × bw × d. ACI 318 22.5.5.1: 0.17.</summary>
    public double AciVcKatsayi { get; init; } = 0.17;

    /// <summary>Üst sınır: Vn ≤ Vc + bu katsayı × √f'c × bw × d. ACI 22.5.1.2: 0.66.</summary>
    public double AciVsUstSinirKatsayi { get; init; } = 0.66;

    /// <summary>(Av/s)min'in √f'c'li kolu. ACI 318 9.6.3.4: 0.062·√f'c·bw/fyt.</summary>
    public double AciAvMinKokKatsayi { get; init; } = 0.062;

    /// <summary>(Av/s)min'in sabit kolu. ACI 318 9.6.3.4: 0.35·bw/fyt.</summary>
    public double AciAvMinTabanKatsayi { get; init; } = 0.35;

    /// <summary>Hafif beton katsayısı λ. Normal betonda 1.0. ACI 19.2.4.</summary>
    public double Lambda { get; init; } = 1.0;

    // --- sarılma bölgesi etriye aralığı üst sınırları ---
    // Sıfır bırakılan kural KAPALIDIR; sessizce başka bir yönetmeliğin
    // değeri kullanılmaz.

    /// <summary>
    /// Sarılma bölgesinde s ≤ ölçü / bu bölen.
    /// TBDY 7.4.4: h/4. ACI 318 18.6.4.4: d/4.
    /// </summary>
    public double SarilmaAralikDBolen { get; init; }

    /// <summary>
    /// Yukarıdaki bölen TOPLAM yüksekliğe mi uygulanır? TBDY evet (h/4),
    /// ACI hayır (d/4).
    /// </summary>
    public bool SarilmaAralikYuksekligeGore { get; init; }

    /// <summary>
    /// Sarılma bölgesinde s ≤ bu katsayı × en küçük boyuna çap.
    /// TBDY 7.4.4: 8. ACI 318 18.6.4.4: 6.
    /// </summary>
    public double SarilmaAralikCapCarpani { get; init; }

    /// <summary>Sarılma bölgesinde s ≤ bu değer (mm). İki yönetmelikte de 150.</summary>
    public double SarilmaAralikUstMm { get; init; }

    // ==================================================================
    //  5) KAPASİTE KESMESİ
    // ==================================================================

    /// <summary>
    /// Plastik momentin taşıma gücü momentine oranı, Mp ≈ katsayı × Mr.
    /// TBDY 7.4.5: 1.4. ACI 318'de bunun yerine Mpr, 1.25·fy ile hesaplanır.
    /// </summary>
    public double MpMrOrani { get; init; } = 1.40;

    /// <summary>
    /// Mpr hesabında akma dayanımı çarpanı. ACI 318 18.6.5.1: 1.25.
    /// 0 ise bu yol kullanılmaz ve <see cref="MpMrOrani"/> geçerlidir.
    /// </summary>
    public double MprAkmaCarpani { get; init; }

    // ==================================================================
    //  6) YERLEŞİM
    // ==================================================================

    /// <summary>
    /// İki çubuk arasındaki net aralığın MUTLAK alt sınırı (mm).
    /// TS 500 ve ACI 318 25.2.1: 25 mm. Kullanıcı bunu büyütebilir,
    /// küçültemez.
    /// </summary>
    public double AsgariNetAralikMm { get; init; } = 25.0;

    /// <summary>İkinci sıra donatının düşey net aralığı (mm).</summary>
    public double SiraArasiMm { get; init; } = 25.0;

    /// <summary>Kenetlenme boyu = bu katsayı × çap.</summary>
    public double KenetlenmeCap { get; init; } = 40.0;

    /// <summary>Bindirme boyu = bu katsayı × çap.</summary>
    public double BindirmeCap { get; init; } = 50.0;

    /// <summary>
    /// Kenetlenme boyu çaptan değil FORMÜLDEN geliyorsa buraya konur;
    /// null ise <see cref="KenetlenmeCap"/> geçerlidir. İmza:
    /// (fck, fyk, çapMm, üstDonatıMı) → çap katsayısı ℓd/db.
    ///
    /// ÜST DONATI ayrı geçiliyor, çünkü ACI 318 25.4.2.5'te altında 300 mm'den
    /// fazla taze beton kalan çubuk için ψt = 1.3 uygulanır; kirişin montaj ve
    /// mesnet üstü donatısı bu tanıma girer.
    /// </summary>
    public Func<double, double, double, bool, double>? KenetlenmeHesapli { get; init; }

    /// <summary>
    /// Bindirme boyu formülden geliyorsa buraya konur. ACI 318 25.5.2.1:
    /// B sınıfı bindirme = 1.3 × ℓd.
    /// </summary>
    public Func<double, double, double, bool, double>? BindirmeHesapli { get; init; }

    /// <summary>
    /// Kenetlenme boyunun mutlak alt sınırı (mm). ACI 318 25.4.2.1: 300 mm.
    /// 0 ise sınır yok.
    /// </summary>
    public double KenetlenmeAsgariMm { get; init; }

    /// <summary>Bindirme boyunun mutlak alt sınırı (mm). ACI 318 25.5.2.1: 300 mm.</summary>
    public double BindirmeAsgariMm { get; init; }

    /// <summary>Kanca kuyruğunun asgari boyu = bu katsayı × çap.</summary>
    public double KancaKuyrukCap { get; init; } = 12.0;

    // ==================================================================
    //  7) GÖVDE (yan yüz) DONATISI
    // ==================================================================

    /// <summary>Gövde donatısı oranı (bw·h'ye göre).</summary>
    public double GovdeOran { get; init; } = 0.001;

    /// <summary>Gövde çubukları arasındaki en az aralık (mm).</summary>
    public double GovdeAralikMinMm { get; init; } = 150.0;

    /// <summary>Gövde çubukları arasındaki en çok aralık (mm).</summary>
    public double GovdeAralikMaxMm { get; init; } = 250.0;

    /// <summary>KISA kirişte gövde donatısı, mesnet donatısının bu oranı kadar.</summary>
    public double KisaKirisGovdeOran { get; init; } = 0.30;

    /// <summary>Kısa kiriş sınırı: ln &lt; bu katsayı × h. TBDY 7.4.1.1(c).</summary>
    public double KisaKirisKatsayi { get; init; } = 4.0;

    /// <summary>Derin kiriş sınırı: ln &lt; bu katsayı × ölçü. TS 500 8.5: 5d.</summary>
    public double DerinKirisKatsayi { get; init; } = 5.0;

    /// <summary>
    /// Derin kiriş sınırı YÜKSEKLİĞE göre mi ölçülür? TS 500 faydalı
    /// yüksekliği (d) kullanır, ACI 318 9.9.1.1 toplam yüksekliği (h).
    /// </summary>
    public bool DerinKirisYuksekligeGore { get; init; }

    // ==================================================================
    //  8) SÜNEK ÇERÇEVE KİRİŞİ GEOMETRİ KOŞULLARI
    // ==================================================================
    //  Sıfır bırakılan koşul KAPALIDIR.

    /// <summary>
    /// Temiz açıklık en az bu katsayı × d olmalı. ACI 318 18.6.2.1(a): 4.
    /// Sağlanmazsa kiriş özel moment çerçevesi kirişi SAYILMAZ.
    /// </summary>
    public double AsgariAciklikDCarpani { get; init; }

    /// <summary>Gövde genişliği en az bu oran × h olmalı. ACI 318 18.6.2.1(b): 0.3.</summary>
    public double AsgariGenislikHOran { get; init; }

    /// <summary>Gövde genişliği en az bu değer (mm). ACI 318 18.6.2.1(b): 250.</summary>
    public double AsgariGenislikMm { get; init; }

    // ==================================================================
    //  türetilmiş dayanımlar
    // ==================================================================

    /// <summary>Beton tasarım basınç dayanımı (MPa).</summary>
    public double Fcd(double fck)
        => Format == GuvenlikFormati.MalzemeKatsayisi ? fck / GammaC : fck;

    /// <summary>Çelik tasarım akma dayanımı (MPa).</summary>
    public double Fyd(double fyk)
        => Format == GuvenlikFormati.MalzemeKatsayisi ? fyk / GammaS : fyk;

    /// <summary>
    /// Beton tasarım çekme dayanımı (MPa). TS 500: fctd = 0.35√fck / γc.
    /// ACI'de böyle bir büyüklük yok; kesme bağıntısı doğrudan √f'c
    /// kullanır, o yüzden ACI profilinde √f'c döner.
    /// </summary>
    public double Fctd(double fck)
        => Format == GuvenlikFormati.MalzemeKatsayisi
            ? 0.35 * Math.Sqrt(fck) / GammaC
            : Math.Sqrt(fck);

    /// <summary>Bu malzemede geçerli ρmin.</summary>
    public double RoMinEtkin(double fck, double fyk) => RoMinHesapli?.Invoke(fck, fyk) ?? RoMin;

    /// <summary>Bu kiriş kesiti için asgari donatı alanı (mm²).</summary>
    public double AsgariDonatiAlani(double bw, double d, double fck, double fyk)
        => RoMinEtkin(fck, fyk) * bw * d;

    /// <summary>Bu kesitte geçerli ρmax.</summary>
    public double RoMaxEtkin(double fyk) => RoMaxHesapli?.Invoke(fyk) ?? RoMax;

    /// <summary>Bir çap için kenetlenme boyu (mm), asgari sınır uygulanmış.</summary>
    public double KenetlenmeBoyu(double capMm, double fck, double fyk, bool ustDonati = false)
        => Math.Max((KenetlenmeHesapli?.Invoke(fck, fyk, capMm, ustDonati) ?? KenetlenmeCap) * capMm,
                    KenetlenmeAsgariMm);

    /// <summary>Bir çap için bindirme boyu (mm), asgari sınır uygulanmış.</summary>
    public double BindirmeBoyu(double capMm, double fck, double fyk, bool ustDonati = false)
        => Math.Max((BindirmeHesapli?.Invoke(fck, fyk, capMm, ustDonati) ?? BindirmeCap) * capMm,
                    BindirmeAsgariMm);

    /// <summary>
    /// Sarılma bölgesindeki etriye aralığı üst sınırı (mm). Kural tanımlı
    /// değilse (bütün alanlar 0) sonsuz döner - yani sınır yok.
    /// </summary>
    public double SarilmaAralikSiniri(double dMm, double enKucukBoyunaCapMm, double hMm = 0)
    {
        double sinir = double.PositiveInfinity;
        double olcu = SarilmaAralikYuksekligeGore && hMm > 0 ? hMm : dMm;
        if (SarilmaAralikDBolen > 0) sinir = Math.Min(sinir, olcu / SarilmaAralikDBolen);
        if (SarilmaAralikCapCarpani > 0 && enKucukBoyunaCapMm > 0)
            sinir = Math.Min(sinir, SarilmaAralikCapCarpani * enKucukBoyunaCapMm);
        if (SarilmaAralikUstMm > 0) sinir = Math.Min(sinir, SarilmaAralikUstMm);
        return sinir;
    }

    // ==================================================================
    //  profiller
    // ==================================================================

    /// <summary>
    /// TS 500-2000 (R2018) + TBDY 2018. Programın bugüne kadarki tek
    /// yönetmeliği; bütün değerler daha önce koda gömülü olanların AYNISI.
    /// </summary>
    public static readonly Yonetmelik TS500 = new()
    {
        Ad = "TS 500 / TBDY",
        Surum = "TS 500-2000 (R2018) + TBDY 2018",

        // TBDY 7.4.2.1 Denk.(7.8)
        RoMinHesapli = (fck, fyk) => 0.8 * (0.35 * Math.Sqrt(fck) / 1.5) / (fyk / 1.15),

        // Depremli kesme (2026-12-27): 7.4.5.2 ikinci üst sınır, 7.4.5.3 sarılma bölgesinde Vc = 0.
        // İkisi de süneklik düzeyi YÜKSEK kiriş içindir; sınırlıda 7.4.5.2 aynen geçerli (7.8.5.2),
        // Vc = 0 kuralı yoktur (7.8.5.3). Program düzeyi sormaz, yüksek kabul eder.
        VmaxKokKatsayi = 0.85,
        DepremdeVcSifir = true,
        VcSifirDepremPayi = 0.5,

        // TBDY 7.4.4 sarılma bölgesi etriye aralığı: min(h/4, 8db, 150 mm).
        // Bu kural programa 2026-09-11'de eklendi; önce yalnızca TS 500
        // 8.1.6'nın d/2 - d/4 sınırı bakılıyordu. Sayılar arayüzde görünür
        // durumda, mühendis teyit edebilsin diye.
        SarilmaAralikDBolen = 4.0,
        SarilmaAralikYuksekligeGore = true,
        SarilmaAralikCapCarpani = 8.0,
        SarilmaAralikUstMm = 150.0,
        Madde = new MaddeAdlari
        {
            Etiket = "TBDY 2018 / TS500",
            RoMin = "TBDY 7.4.2.1",
            RoMax = "TBDY 7.4.2.4",
            OranGrubu = "TBDY 7.4.2",
            SurekliUst = "TBDY 7.4.3.1(a)",
            MesnetAlt = "TBDY 7.4.2.3",
            KisaKiris = "TBDY 7.4.1.1c",
            DerinKiris = "TS500 8.5",
            Sarilma = "TBDY 7.4.4",
            KapasiteKesmesi = "TBDY 7.4.5",
            KesmeUstSinir = "TS500 8.7",
            KesmeUstSinirKok = "TBDY 7.4.5.2",
            VcSifir = "TBDY 7.4.5.3",
            AzamiAralik = "TS500 8.1.6",
            PlastikMoment = "Mp = 1.4 x Mr",
        },
    };

    /// <summary>
    /// ACI 318-19 + Bölüm 18 (özel moment çerçevesi, SMF).
    ///
    /// TS 500 ile ACI arasındaki fark yalnızca sayı değil KURGU: ACI nominal
    /// kapasiteyi hesaplayıp φ ile azaltır, TS 500 ise malzeme dayanımını
    /// böler. Bu yüzden <see cref="Fcd"/> ve <see cref="Fyd"/> ACI profilinde
    /// karakteristik değeri aynen döndürür; azaltma kapasite hesabının
    /// SONUNDA φ ile yapılır.
    ///
    /// Sismik hükümler ACI 318 Bölüm 18.6'dan (özel moment çerçevesi kirişi)
    /// alınmıştır; sıradan (ordinary) çerçeve için geçerli DEĞİLDİR.
    /// </summary>
    public static readonly Yonetmelik ACI318 = new()
    {
        Ad = "ACI 318",
        Surum = "ACI 318-19, Bölüm 18.6 (özel moment çerçevesi)",
        Madde = new MaddeAdlari
        {
            Etiket = "ACI 318-19 (SMF)",
            RoMin = "ACI 318 9.6.1.2",
            RoMax = "ACI 318 18.6.3.1",
            OranGrubu = "ACI 318 18.6.3",
            SurekliUst = "ACI 318 18.6.3",
            MesnetAlt = "ACI 318 18.6.3",
            KisaKiris = "ACI 318 18.6.5.1",
            DerinKiris = "ACI 318 9.9.1.1",
            Sarilma = "ACI 318 18.6.4",
            KapasiteKesmesi = "ACI 318 18.6.5",
            KesmeUstSinir = "ACI 318 22.5.1.2",
            VcSifir = "ACI 318 18.6.5.2",
            AzamiAralik = "ACI 318 18.6.4.4 / 9.7.6.2.2",
            PlastikMoment = "Mpr, 1.25 fy ile (phi yok)",
        },

        // 1) güvenlik formatı - 21.2.1
        Format = GuvenlikFormati.DayanimAzaltma,
        PhiEgilme = 0.90,
        PhiKesme = 0.75,

        // 2) boyuna donatı - 18.6.3
        SurekliUstOran = 0.25,        // 18.6.3.2, TBDY ile aynı
        MesnetAltOran = 0.50,         // 18.6.3.2, TBDY ile aynı
        RoMinHesapli = (fc, fy) => Math.Max(0.25 * Math.Sqrt(fc), 1.4) / fy,  // 9.6.1.2
        // 18.6.3.1: S420'de 0.025, daha yuksek celik sinifinda 0.02.
        MesnetAltOranDusuk = 0.50,   // ACI'de DTS'e bagli indirim yok
        RoMax = 0.025,
        RoMaxHesapli = fy => fy <= 420.0 ? 0.025 : 0.02,

        // 3) sarılma - 18.6.4
        SarilmaKatsayi = 2.0,         // 18.6.4.1, TBDY ile aynı
        IlkEtriyeMm = 50.0,           // 18.6.4.4
        SarilmaAralikDBolen = 4.0,    // 18.6.4.4: s <= d/4
        SarilmaAralikYuksekligeGore = false,
        SarilmaAralikCapCarpani = 6.0,// 18.6.4.4: s <= 6 db
        SarilmaAralikUstMm = 150.0,   // 18.6.4.4: s <= 150 mm

        // 4) kesme - 22.5 ve 18.6.5
        KesmeBicimi = KesmeFormu.Aci318,
        Lambda = 1.0,                 // normal beton, 19.2.4
        AciVcKatsayi = 0.17,          // 22.5.5.1
        AciVsUstSinirKatsayi = 0.66,  // 22.5.1.2
        AciAvMinKokKatsayi = 0.062,   // 9.6.3.4
        AciAvMinTabanKatsayi = 0.35,  // 9.6.3.4
        DepremdeVcSifir = true,       // 18.6.5.2

        // 5) kapasite kesmesi - 18.6.5.1
        MpMrOrani = 0.0,              // ACI'de bu yol yok
        MprAkmaCarpani = 1.25,        // Mpr, 1.25 fy ile

        // 6) yerleşim - 25.2, 25.4, 25.5
        AsgariNetAralikMm = 25.0,     // 25.2.1
        SiraArasiMm = 25.0,           // 25.2.2
        // 25.4.2.3 sadeleştirilmiş tablo, "aralık ve pas payı yeterli" satırı:
        //   ld/db = fy·ψt·ψe / (2.1·λ·√f'c)   Ø19 ve altı
        //   ld/db = fy·ψt·ψe / (1.7·λ·√f'c)   Ø19 üstü
        // ψt = 1.3 üst donatıda (25.4.2.5), ψe = 1.0 (kaplamasız), λ = 1.0.
        KenetlenmeHesapli = (fc, fy, cap, ust) =>
            AciLdDb(fc, fy, cap, ust),
        // B sınıfı bindirme = 1.3 ld - 25.5.2.1
        BindirmeHesapli = (fc, fy, cap, ust) =>
            1.3 * AciLdDb(fc, fy, cap, ust),
        KenetlenmeAsgariMm = 300.0,   // 25.4.2.1
        BindirmeAsgariMm = 300.0,     // 25.5.2.1
        KancaKuyrukCap = 12.0,        // 25.3.2, boyuna çubuk 90° kancası

        // 7) gövde (yan yüz / skin) donatısı
        // DİKKAT: ACI 9.7.2.3 yan yüz donatısını h > 900 mm kirişte ister ve
        // ORAN vermez, aralık kuralı verir (24.3.2). Aşağıdaki üç sayı ACI'den
        // DEĞİL, TS 500 profilinden devralındı; ACI karşılığı henüz
        // yazılmadı. Bu bilinen bir eksiktir, sessiz bir kabul değildir.
        GovdeOran = 0.001,
        GovdeAralikMinMm = 150.0,
        GovdeAralikMaxMm = 250.0,
        // Kısa kirişte gövde donatısını %30'a çıkarmak TBDY 7.4.1.1(c)
        // kuralıdır; ACI'de karşılığı YOK. Kapalı bırakıldı.
        KisaKirisGovdeOran = 0.0,
        // 18.6.2.1(a): ln >= 4d olmayan kiriş özel moment çerçevesi kirişi
        // sayılmaz. Bu bir "gövde donatısını artır" kuralı değil, bir
        // KABUL EDİLEMEZLİK koşulu; ayrı alanda tutuluyor.
        KisaKirisKatsayi = 0.0,
        AsgariAciklikDCarpani = 4.0,  // 18.6.2.1(a)
        AsgariGenislikHOran = 0.30,   // 18.6.2.1(b)
        AsgariGenislikMm = 250.0,     // 18.6.2.1(b)
        DerinKirisKatsayi = 4.0,      // 9.9.1.1: ln <= 4h
        DerinKirisYuksekligeGore = true,
    };

    /// <summary>
    /// ACI 318 25.4.2.3, sadeleştirilmiş tablodan ℓd/db.
    ///
    /// Ø20 ve Ø22 ACI çubuk listesinde yok; "No.19 ve küçüğü / No.22 ve
    /// büyüğü" ayrımında bu çaplar BÜYÜK tarafa konuyor, yani uzun kenetlenme
    /// alınıyor. Bu bir seçimdir, yönetmeliğin harfi değil.
    /// </summary>
    private static double AciLdDb(double fck, double fyk, double capMm, bool ustDonati)
    {
        double psiT = ustDonati ? 1.3 : 1.0;     // 25.4.2.5
        double bolen = capMm <= 19.0 ? 2.1 : 1.7;
        return fyk * psiT / (bolen * Math.Sqrt(fck));
    }

    public static readonly IReadOnlyList<Yonetmelik> Hepsi = new[] { TS500, ACI318 };

    public override string ToString() => Ad;
}
