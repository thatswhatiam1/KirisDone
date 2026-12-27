namespace KirisDone.Core.Model;

/// <summary>
/// done_df'in bir satiri. Python'da bu bir dict/DataFrame satiriydi ve
/// sonraki adimlar (kesme, kapasite, cikti) ona SUTUN EKLIYORDU; burada da
/// alanlar sonradan doldurulabiliyor.
///
/// NaN = "deger yok". Sifir DEGILDIR ve oyle davranilmamali - Python tarafinda
/// da np.nan ile sifir bilerek ayri tutuluyor.
/// </summary>
public sealed class DoneRow
{
    public string Story = "";
    public string Beam = "";
    public string UniqueName = "";

    /// <summary>
    /// Cizimlerde (acilim + DONE paftasi) yazilan kiris adi. Varsayilan ETABS UniqueName; kullanici
    /// "Label kullan" derse Label. UniqueName okunamamissa Label'a dusulur. (2026-10-13: acilim Label,
    /// done UniqueName yaziyordu, ikisi birlikte takip edilemiyordu.)
    /// </summary>
    public string GorunenAd(bool label) => label || UniqueName.Length == 0 ? Beam : UniqueName;
    public string Section = "";

    public double BwMm = double.NaN;
    public double HMm = double.NaN;
    public double LnM = double.NaN;

    public double CirozAdedi = double.NaN;
    public double NMin = double.NaN;

    public double MontajAdet = double.NaN;
    public double MontajCap = double.NaN;
    public double MontajSira = double.NaN;

    public double AltAdet = double.NaN;
    public double AltCap = double.NaN;
    public double AltSira = double.NaN;

    public double GovdeAdet = double.NaN;
    public double GovdeCap = double.NaN;

    public double AsTopICm2 = double.NaN;
    public double AsTopMCm2 = double.NaN;
    public double AsTopJCm2 = double.NaN;
    public double AsBotMaxCm2 = double.NaN;

    public double MontajGerekCm2 = double.NaN;

    /// <summary>
    /// Gerekli montaj alaninin NEREDEN geldigi - okunabilir dokum.
    ///
    /// Kullanici (2026-09-12) "program bu gerekli alani yanlis okuyor
    /// olabilir" dedi. Sayinin kendisi dogruydu ama bilesenleri hicbir
    /// yerde gorunmuyordu. Artik 2. sayfada ipucu olarak yaziliyor.
    /// </summary>
    public string MontajGerekAciklama = "";
    public double AltGerekCm2 = double.NaN;
    public double GovdeGerekCm2 = double.NaN;

    public double NeedIMm2 = double.NaN;
    public double NeedJMm2 = double.NaN;

    public string UniquePtI = "";
    public string UniquePtJ = "";

    public double Xi = double.NaN;
    public double Yi = double.NaN;
    public double Xj = double.NaN;
    public double Yj = double.NaN;

    /// <summary>
    /// TALI (ikincil) kiris: iki ucu da dogrudan kolona/perdeye oturmuyor.
    /// Mesnet ilavesi konmaz. Mesnet tablolari okunamazsa HER ZAMAN false.
    /// </summary>
    public bool TaliKiris;

    public bool KisaKiris;
    public bool DerinKiris;

    /// <summary>Uc sinifi: "kolon" | "perde" | "kiris" | "serbest" | "" (mesnet tablolari yok). KonsolTespit doldurur.</summary>
    public string UcTipiI = "", UcTipiJ = "";

    /// <summary>Konsol: serbest uc "I" / "J"; "IKI UC SERBEST" = model hatasi adayi; "" = konsol degil.</summary>
    public string Konsol = "";

    public string Flags = "";

    // --- BURULMA (tasarim ozeti tablosu varsa) ---
    /// <summary>Burulmanin UST boyuna donatiya eklenen payi (cm2).</summary>
    public double BurulmaUstCm2 = double.NaN;

    /// <summary>Burulmanin ALT boyuna donatiya eklenen payi (cm2).</summary>
    public double BurulmaAltCm2 = double.NaN;

    /// <summary>Burulmanin enine donati ihtiyaci (cm2/m) - ETABS TTrnRebar.</summary>
    public double BurulmaEnineCm2M = double.NaN;

    /// <summary>ETABS'in istedigi TOPLAM enine donati (cm2/m) - AtTrnTotal.</summary>
    public double EnineToplamCm2M = double.NaN;

    public bool BurulmaVar =>
        (BurulmaUstCm2 > 0.005) || (BurulmaAltCm2 > 0.005) || (BurulmaEnineCm2M > 0.005);

    // --- _final_checks tarafindan eklenenler ---
    public string IlaveI = "";
    public string IlaveJ = "";
    public double IlaveAdetI = double.NaN;
    public double IlaveCapI = double.NaN;
    public double IlaveAdetJ = double.NaN;
    public double IlaveCapJ = double.NaN;
    public double IlaveSiraI = double.NaN;
    public double IlaveSiraJ = double.NaN;
    public double MesnetUstSira = double.NaN;
    public double FazlalikOrani = double.NaN;

    // --- ENINE DUZEN ve KOLON GIBI KIRIS (2026-11-06, Design/EnineDuzen.cs) ---
    /// <summary>Secilen eksenel kombinasyonlardaki en buyuk BASINC / CEKME (kN, pozitif).</summary>
    public double NBasKN = double.NaN, NCekKN = double.NaN;

    /// <summary>max(Nbas, Ncek) / (Ac fck).</summary>
    public double NOrani = double.NaN;

    /// <summary>NOrani &gt; 0.10: kolon gibi donatilir (TBDY 7.4.1.2).</summary>
    public bool KolonGibi;

    /// <summary>Etriye araliklari ve sarilma bolgesi boyu; NaN = genel ayar.</summary>
    public double SSarilmaMm = double.NaN, SOrtaMm = double.NaN, SarilmaBoyM = double.NaN;

    /// <summary>Dusey kollarin x konumlari (mm, sol yuzden), dis etriye kollari dahil.</summary>
    public List<double> DikeyKolX = new();

    /// <summary>Ic kapali etriyeler: iki kolunun x konumu (mm).</summary>
    public List<(double X0, double X1)> IcEtriyeler = new();

    /// <summary>Tek kollu dusey cirozlar (mm).</summary>
    public List<double> DikeyCirozX = new();

    /// <summary>Kolon gibi kiris: yan yuz cubuk siralarinin y konumlari (mm, ustten).</summary>
    public List<double> YanSiraY = new();

    /// <summary>Kolon gibi kiris: yatay cirozlarin y konumlari (mm, ustten) - yan siralarin alt kumesi.</summary>
    public List<double> YatayCirozY = new();

    /// <summary>Kolon gibi kiris: P-M3 kontrolunde en kritik kullanim orani (&lt;= 1 yeterli).</summary>
    public double PMOran = double.NaN;

    /// <summary>Toplam boyuna donati orani (aciklikta, ilavesiz).</summary>
    public double RhoToplam = double.NaN;

    public (string Story, string Beam) Key => (Story, Beam);
}
