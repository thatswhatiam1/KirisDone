namespace KirisDone.Core.Model;

/// <summary>
/// Arayuzden gelen tasarim parametreleri (gui_done._run icindeki params sozlugu).
/// Ad ve birimler Python tarafiyla birebir.
/// </summary>
public sealed class DesignParams
{
    /// <summary>
    /// Hangi yonetmelige gore tasarlaniyor. Butun yonetmelik sayilari
    /// buradan okunur; koda gomulu sabit birakilmadi.
    /// </summary>
    public Design.Yonetmelik Yonetmelik { get; set; } = Design.Yonetmelik.TS500;

    /// <summary>
    /// Kullanici tercihleri (arayuzdeki "Ayarlar" sekmesi). Hepsinin
    /// varsayilani, ayar sekmesi eklenmeden onceki davranisin aynisidir.
    /// </summary>
    public Ayarlar Ayarlar { get; set; } = new();

    public double PaspayiMm { get; set; } = 30;

    /// <summary>
    /// Bir siradaki iki cubuk arasindaki net araligin UST siniri (mm).
    ///
    /// Genis bir kesite az sayida cubuk koymak araligi acar; catlak dagilimi
    /// ve donatinin kesite yayilmasi bozulur. Bu sinir, genis kirislerde
    /// cubuk ADEDINI zorunlu olarak artirir - yani genislik capi asagi ceker.
    /// 0 verilirse kural kapalidir.
    ///
    /// <see cref="AsgariCubukAraligiMm"/> ile birlikte bir BANT kurar:
    /// aralik ne 50 mm'den dar ne 200 mm'den genis olabilir.
    /// </summary>
    public double AzamiCubukAraligiMm { get; set; } = 200.0;

    /// <summary>
    /// Iki boyuna cubuk arasindaki NET araligin alt siniri (mm).
    ///
    /// Yerlesim her zaman max(cubuk capi, bu deger) kadar bosluk birakir.
    /// Bir siraya sigmayan donati ikinci siraya gecer, o yuzden bu sayi
    /// dogrudan "ne zaman iki sira olur" sorusunun cevabidir.
    ///
    /// TS500 tabani 25 mm; buro uygulamasi daha genis isteyebilir. Ornek
    /// olarak bir sirada kac cubuk sigdigi (bw 400, pas 30, etriye 10):
    ///   O16 -> 25 mm ile 8 cubuk, 50 mm ile 5 cubuk
    ///   O20 -> 25 mm ile 7 cubuk, 50 mm ile 5 cubuk
    /// </summary>
    /// <remarks>
    /// Varsayilan 50 mm - kullanici karari ("iki donati arasi en yakin 50 mm
    /// olmali, altina duserse alt siraya gecmeli"). Olculdu: 25 mm'ye gore
    /// boyuna celik DEGISMIYOR, yalnizca 3416 donati sirasinin 42'si iki
    /// siraya geciyor ve en dar aralik 34 mm'den 52 mm'ye cikiyor.
    /// Bars.MinClearSpacingMm (25 mm) mutlak tabandir, altina inilemez.
    /// </remarks>
    public double AsgariCubukAraligiMm { get; set; } = 50.0;
    public double EtriyeCapMm { get; set; } = 10;
    public int DefaultCiroz { get; set; } = 1;

    public List<int> IlaveCaplar { get; set; } = new();
    public List<int> MontajCaplar { get; set; } = new();
    public List<int> AltCaplar { get; set; } = new();
    public List<int> GovdeCaplar { get; set; } = new();

    public double Fck { get; set; } = 30;
    public double Fyk { get; set; } = 420;
    /// <summary>
    /// Etriye araliginin UYGULAMA alt siniri (mm). Bunun altina inilmez:
    /// daha sik etriye betonun yerlesmesini engeller ve santiyede
    /// uygulanamaz. Kullanici karari: 100 mm.
    /// </summary>
    public const double EtriyeAsgariAralikMm = 100.0;

    /// <summary>Orta bolge etriye araligi (mm).</summary>
    public double SMm { get; set; } = 150;

    /// <summary>
    /// SARILMA bolgesi etriye araligi (mm). Bolge mesnet YUZUNDEN 2h
    /// (TBDY 7.4.4). Kullanici karari: 100 mm.
    ///
    /// Bunun kesme disinda bir etkisi daha var: sik etriye Vw'yi buyutur,
    /// ayni Ve icin daha az kol gerekir, ciroz adedi duser ve
    /// n_min = max(4, 2+ciroz) uzerinden BOYUNA CUBUK ADEDI de duser.
    /// </summary>
    public double SarilmaSMm { get; set; } = 100;

    /// <summary>
    /// Acikligi bastan basa gecen UST (montaj) donatisinin, mesnet ustu
    /// donatisina asgari orani.
    ///
    /// Yonetmelik bunun en az 1/4 olmasini sart kosar; 0.25 TABANDIR ve
    /// altina inilemez. Ama taban degerde montaj en kucuk secilebileni olur
    /// ve mesnet ilavesi kocaman kalir.
    ///
    /// Bu orani buyutmek montaji buyutur ve ilaveyi kucultur. Iliski dogrudan:
    ///   ilave / montaj  &lt;=  (1 - oran) / oran
    ///   0.25 -> 3.0    0.33 -> 2.0    0.40 -> 1.5    0.50 -> 1.0
    /// yani 0.50'de ilave montaji hicbir zaman gecemez.
    /// </summary>
    /// <remarks>
    /// Varsayilan 0.50: ilave montaji hicbir zaman gecemez. Test modelinde
    /// olculdu - toplam boyuna celik DEGISMEDI, cubuk sayisi azaldi, kesme
    /// sonuclari birebir ayni kaldi. Sebep: montaj ile alt donati ADEDI
    /// ortak oldugu icin daha kalin montaj daha az cubukla cikiyor ve alt
    /// da o adede iniyor.
    /// </remarks>
    public double SurekliUstOran { get; set; } = 0.50;

    /// <summary>
    /// Deprem Tasarim Sinifi. TBDY 7.4.2.3'te mesnet ALT donatisinin ust
    /// donatiya orani DTS 1/1a/2/2a icin %50, diger durumlarda %30'a
    /// indirilebiliyor. Program bugune kadar hep %50 uyguluyordu; secim
    /// kullaniciya acildi (2026-09-12) ve VARSAYILAN yine %50.
    /// </summary>
    public DepremTasarimSinifi Dts { get; set; } = DepremTasarimSinifi.BirVeyaIki;

    /// <summary>Secili DTS'e gore mesnet alt donati orani.</summary>
    public double MesnetAltOranEtkin()
        => Dts == DepremTasarimSinifi.BirVeyaIki
            ? Yonetmelik.MesnetAltOran
            : Yonetmelik.MesnetAltOranDusuk;

    /// <summary>
    /// ILAVE CAPI MONTAJDAN EN COK BIR KADEME BUYUK OLABILIR (2026-11-04; once "gecemez"di).
    /// Kademe ilave cap listesinden: bkz. <see cref="Design.Bars.IlaveCapTavani"/>.
    ///
    /// Kullanici kurali: "O18 montaj koyup O25 ilave koymak mantiksiz."
    /// Acik oldugunda mesnet ilavesi, o mesnette bulusan kirislerin EN KUCUK
    /// montaj capina kadar olan caplardan secilir. Gereken alan daha ince ve
    /// daha COK cubukla karsilanir; sigmazsa kural gevsetilir ve done
    /// listesinde bayrak birakilir.
    ///
    /// Ilave mesnette ORTAK secildigi icin baglayici olan en kucuk montaj
    /// capidir - yoksa bir kirise uyan ilave otekine uymaz.
    /// </summary>
    public bool IlaveCapiMontajiGecmesin { get; set; } = true;

    /// <summary>
    /// "Done duzenle" sekmesinden gelen elle secimler. null ise program
    /// tamamen kendi secer. Bassiz kosumda cikti klasorundeki
    /// <see cref="DoneOverrideSeti.DosyaAdi"/> dosyasindan okunur.
    /// </summary>
    public DoneOverrideSeti? Override { get; set; }

    /// <summary>Yonetmelik tabani - bunun altina INILEMEZ.</summary>
    public static double TbdySurekliUstTaban => Design.Yonetmelik.TS500.SurekliUstOran;

    /// <summary>Sarilma bolgesi boyu = bu katsayi x h (TBDY 7.4.4: 2h).</summary>
    public double SarilmaKatsayi { get; set; } = Design.Yonetmelik.TS500.SarilmaKatsayi;

    /// <summary>
    /// Bu yuksekligin ALTINDAKI kirislere govde donatisi konmaz (mm).
    /// 0 verilirse esik yok, her kirise konur.
    /// Kisa kiris (TBDY 7.4.1.1c) bu esikten BAGIMSIZ olarak zorunludur.
    /// </summary>
    public double GovdeHEsigiMm { get; set; } = 600;

    /// <summary>Govde donatisi tamamen kapatilsin mi?</summary>
    public bool GovdeKapali { get; set; }
    public double EtriyeKolSayisi { get; set; } = 2;
    public double DisEtriyeAdedi { get; set; } = 0;

    /// <summary>Vdy icin dusey yuk kombinasyonu (Mp hesabinda kullanilir).</summary>
    public string DuseyKombinasyon { get; set; } = "";

    /// <summary>
    /// TASARIM kesmesinin alindigi kombinasyon: deprem etkisinin D
    /// (dayanim fazlaligi katsayisi) ile buyutuldugu birlesim.
    ///
    /// TBDY 7.4.5 kapasite kesmesi, D'li birlesimden cikan degerden buyuk
    /// alinmak zorunda degildir. Kullanici karari: tasarim dogrudan bu
    /// kombinasyondan yurusun; Mp'den gelen Ve Excel'de BILGI olarak kalsin.
    ///
    /// Bos birakilirsa Mp'den gelen Ve(kapasite) tasarima esas alinir
    /// (eski davranis).
    /// </summary>
    public string KesmeKombinasyonu { get; set; } = "";

    /// <summary>
    /// EKSENEL kuvvetin alindigi kombinasyon(lar) - egilme kombinasyonlari, ';' ile (2026-11-06).
    /// Basinc ya da cekme Ac fck'nin %10'unu asarsa kiris KOLON GIBI donatilir (TBDY 7.4.1.2).
    /// Bos = eksenel kontrol yapilmaz.
    /// </summary>
    public string EksenelKombinasyonu { get; set; } = "";
    public double MpMr { get; set; } = 1.4;

    public double KenetlenmeCap { get; set; } = Design.Yonetmelik.TS500.KenetlenmeCap;

    /// <summary>
    /// Bu cap icin GECERLI kenetlenme katsayisi. Yonetmelik boyu formulden
    /// veriyorsa (ACI 25.4.2.3) formul kazanir ve arayuzdeki sayi kullanilmaz;
    /// vermiyorsa (TS 500) arayuzdeki sayi gecerlidir.
    /// </summary>
    public double KenetlenmeCapEtkin(double capMm, bool ustDonati = false)
        => Yonetmelik.KenetlenmeBoyu(capMm, Fck, Fyk, ustDonati) / capMm;

    /// <summary>Bu cap icin gecerli bindirme katsayisi. Bkz. yukarisi.</summary>
    public double BindirmeCapEtkin(double capMm, bool ustDonati = false)
        => Yonetmelik.BindirmeBoyu(capMm, Fck, Fyk, ustDonati) / capMm;
    public double BindirmeCap { get; set; } = Design.Yonetmelik.TS500.BindirmeCap;

    /// <summary>Mesnet ilavesi orani - arayuzde "4" girilir, 1/4 olarak tutulur.</summary>
    public double IlaveOrani { get; set; } = 0.25;

    /// <summary>Rol adindan cap listesine (kucuk_cap_adaylari ve tercihler icin).</summary>
    public List<int> CaplarFor(string rol) => rol switch
    {
        "montaj" => MontajCaplar,
        "alt" => AltCaplar,
        "ilave" => IlaveCaplar,
        "govde" => GovdeCaplar,
        _ => throw new ArgumentOutOfRangeException(nameof(rol), rol, "bilinmeyen rol"),
    };

    /// <summary>Yerlesim kurallarini tek nesnede toplar.</summary>
    public Design.YerlesimKurali YerlesimKurali()
        => new(AsgariCubukAraligiMm, AzamiCubukAraligiMm)
        {
            TekSira = Ayarlar.IkinciSiraYasak,
            CiftAdet = Ayarlar.AdetCiftOlsun,
            Puan = Ayarlar.PuanAgirliklariEtkin(),
        };

    /// <summary>
    /// Mesnet ILAVESI icin yerlesim kurali - az adet / yuksek cap tercihi
    /// yalniz burada acik. Montaj ve alt donatida bu tercih YOK; orada
    /// adet zaten ciroz tabanindan geliyor.
    /// </summary>
    public Design.YerlesimKurali IlaveYerlesimKurali()
        => new(AsgariCubukAraligiMm, AzamiCubukAraligiMm)
        {
            TekSira = Ayarlar.IkinciSiraYasak,
            CiftAdet = Ayarlar.AdetCiftOlsun,
            AzAdetToleransi = Ayarlar.IlaveAzAdetTercihi ? Ayarlar.IlaveAzAdetToleransi : 0.0,
            Puan = Ayarlar.PuanAgirliklariEtkin(),
            IlaveGrubu = true,
        };

    public DesignParams Clone()
    {
        var k = (DesignParams)MemberwiseClone();
        k.IlaveCaplar = new List<int>(IlaveCaplar);
        k.MontajCaplar = new List<int>(MontajCaplar);
        k.AltCaplar = new List<int>(AltCaplar);
        k.GovdeCaplar = new List<int>(GovdeCaplar);
        return k;
    }
}
