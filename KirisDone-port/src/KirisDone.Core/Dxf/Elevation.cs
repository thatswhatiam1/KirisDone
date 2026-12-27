using KirisDone.Core.Design;
using KirisDone.Core.Model;

namespace KirisDone.Core.Dxf;

/// <summary>
/// Kiris ACILIMI (boy kesit) DXF ciktisi.
///
/// Her SUREKLI KIRIS DIZISI tek bir acilim olarak cizilir - tekil aciklik
/// degil: mesnet ilavesi iki komsu acikligin ortak cubugudur, montaj ve alt
/// donatilar mesnetlerin uzerinden gecerek devam eder.
///
/// Her dizi IKI BLOK halinde cizilir:
///
///   1) ACILIM (ustte) - kesit konturu, mesnetler, etriyeler GERCEK araliginda
///      ve bolge bolge (sarilma-i / orta / sarilma-j) yazili, kolon adlari,
///      kesit isaretleri ve aks olcu zinciri.
///
///   2) CUBUK ACILIM LISTESI (altta) - her cubuk AYRI bir satirda, acilimla
///      ayni x ekseninde: rol adi, adet x cap, duz govde boyu, kanca kuyruk
///      boylari ve toplam boy (L=).
///
/// Cizim GERCEK olceklidir (metre; $INSUNITS = 6). Dusey abartma yapilmaz,
/// yazilar kesitin disina yerlestirilir. Detay olculeri SANTIMETRE tamsayisi
/// olarak yazilir - santiye paftasi boyle okunur.
///
/// Katmanlar ROL BAZLIDIR ve oyle kalmalidir: metraj takibi katman uzerinden
/// yapiliyor.
/// </summary>
public static class Elevation
{
    public const double TextH = 0.13;           // m, temel yazi yuksekligi
    public const double SatirH = 0.25;          // m, bir yazi satirinin dusey adimi
    public const double DiziAralik = 1.10;      // m, iki dizi blogu arasi bosluk
    public const double PaspayiCizim = 0.04;    // m, cubuk ekseninin kesit yuzune uzakligi
    public const double ListeSatirH = 0.46;     // m, cubuk listesinde satir adimi
    public const double MinKanca = 0.10;        // m, cizilen kanca kuyrugunun alt siniri

    /// <summary>
    /// Bir bolgede en cok bu kadar etriye cizilir. Gercek aralikta cizmek
    /// paftayi dogru yapar ama cok uzun bir orta bolgede yuzlerce cizgi
    /// olusabilir; sinir asilirsa bolge TEMSILI olarak seyreltilir (yazilan
    /// adet yine gercek adettir).
    /// </summary>
    public const int EtriyeEnCok = 60;

    // --- dusey yerlesim: kirisin ALT kotuna (taban) gore ---
    // ust blok (kiris ust yuzunun uzerinde)
    private const double RowBolgeBoy = 0.55 * SatirH;    // bolge boyu   (170)
    private const double RowBolgeOlcu = 1.15 * SatirH;   // bolge olcu cizgisi
    private const double RowEtriye = 1.75 * SatirH;      // 18%%c10/10
    private const double RowEtriyeUst = 2.40 * SatirH;   // bolgesine sigmayan etiket
    private const double RowKirisAd = 3.05 * SatirH;     // K101 (25/60)
    private const double RowDiziAd = 4.10 * SatirH;      // dizi basligi
    private const double UstBosluk = 4.70 * SatirH;

    // alt blok (kirisin altinda)
    private const double MesnetTasma = 0.30;             // kolon bandinin kirisi asmasi
    private const double RowKesitDaire = -0.35;          // kesit isareti dairesi
    private const double KesitYaricap = 0.13;
    private const double RowKolonAd = -0.72;
    private const double RowOlcuCizgi = -1.05;
    private const double RowOlcuYazi = -1.24;
    private const double AltBosluk = 1.40;

    // cubuk listesi
    private const double ListeBaslikBosluk = 0.28;
    private const double ListeAltBosluk = 0.22;

    /// <summary>Ayni satiri paylasan iki cubuk arasindaki asgari aciklik (m).</summary>
    private const double ListeAraBosluk = 0.35;

    // --- metraj tablosu (acilimin SAGINDA) ---
    private const double MetrajBosluk = 1.6;      // dizinin sag ucundan uzaklik
    private const double MetrajSatirH = 0.30;
    private static readonly double[] MetrajKolon = { 2.4, 0.9, 1.1, 1.7, 1.8 };

    /// <summary>
    /// Etriye kancasi payi (x cap, IKI kanca birden). 135 derece kancali
    /// kapali etriye kabulu - santiye pratigi. Kesin bir yonetmelik degeri
    /// DEGILDIR, metraj kabulu olarak tabloya da yaziliyor.
    /// </summary>
    private const double EtriyeKancaCap = 20.0;

    private static readonly (string Ad, int Renk)[] Layers =
    {
        ("ACILIM_KIRIS", 7), ("ACILIM_MESNET", 8), ("ACILIM_MONTAJ", 3),
        ("ACILIM_ILAVE", 6), ("ACILIM_ALT", 4), ("ACILIM_GOVDE", 5),
        ("ACILIM_ETRIYE", 30), ("ACILIM_OLCU", 2), ("ACILIM_LISTE", 7),
        ("ACILIM_METRAJ", 7),
    };

    private static string RolKatman(string rol) => rol switch
    {
        "montaj" => "ACILIM_MONTAJ",
        "ilave" => "ACILIM_ILAVE",
        "alt" => "ACILIM_ALT",
        "govde" => "ACILIM_GOVDE",
        _ => throw new ArgumentOutOfRangeException(nameof(rol), rol, "bilinmeyen rol"),
    };

    /// <summary>
    /// Cubuk listesinde gorunen rol adi. Alt donati santiyede "duz" diye
    /// aniliyor (pilye yok, mesnet uzerinden duz gecer).
    /// </summary>
    private static string RolAdi(string rol) => rol switch
    {
        "montaj" => "MONTAJ",
        "ilave" => "ILAVE",
        "alt" => "DUZ",
        "govde" => "GOVDE",
        _ => rol.ToUpperInvariant(),
    };

    /// <summary>
    /// Bir yaziyi verilen genislige sigdiran yazi yuksekligi.
    ///
    /// Etiket her zaman ait oldugu parcanin (bolge / aciklik) uzerinde
    /// duruyor; yaziyi o genisligin ustune tasirmak, komsu parcanin
    /// etiketiyle CAKISMAK demek - kisa acikliklarda bu hemen oluyor.
    /// Standard yazi tipinde karakter genisligi ~0.62 x yukseklik.
    ///
    /// Taban yuksekligin %45'inin altina inilmez: o noktadan sonra yazi
    /// zaten okunmuyor, kucultmeye devam etmek bir sey kazandirmiyor.
    /// </summary>
    private static double Sigdir(string metin, double genislik, double taban)
        => Math.Clamp(SigdirHam(metin, genislik), taban * 0.45, taban);

    /// <summary>
    /// Yazinin genislige TAM sigacagi yukseklik - taban/sinir uygulanmadan.
    /// Bu deger tabanin %45'inin altina duserse etiket bolgesine SIGMIYOR
    /// demektir; kucultmek yerine baska satira alinmasi gerekir.
    /// </summary>
    private static double SigdirHam(string metin, double genislik)
    {
        // "%%c" DXF'te TEK karakter (Ø) olarak cizilir
        int n = metin.Replace("%%c", "0").Length;
        if (n <= 0 || genislik <= 0.0) return double.MaxValue;

        return genislik / (0.62 * n);
    }

    /// <summary>Metre -> santimetre tamsayi metni.</summary>
    private static string Cm(double m) => Py.F(m * 100.0, 0);

    /// <summary>Milimetre -> santimetre tamsayi metni.</summary>
    private static string CmMm(double mm) => Py.F(mm / 10.0, 0);

    /// <summary>Bir dizi icin cizim girdisi - iki blok da ayni veriyi kullanir.</summary>
    private sealed class DiziCizim
    {
        public required Dizi Dizi { get; init; }
        public required List<Cubuk> Cubuklar { get; init; }
        public required List<EtriyeBolgesi> Bolgeler { get; init; }
        public required double HMax { get; init; }

        /// <summary>Cizimde Label mi yazilsin (false = UniqueName).</summary>
        public bool Label { get; init; }

        /// <summary>Dizinin cizimdeki adi: ilk ve son acikligin gorunen adi.</summary>
        public string GorunenAd
        {
            get
            {
                var ac = Dizi.Aciklik;
                if (ac.Count == 0) return Dizi.Ad;
                string a = ac[0].Row.GorunenAd(Label), b = ac[^1].Row.GorunenAd(Label);
                return ac.Count == 1 ? a : $"{a}...{b}";
            }
        }

        private List<(Cubuk C, int Satir, bool LEtiketi)>? _yerlesim;

        /// <summary>
        /// Her cubugun hangi LISTE SATIRINA dusecegi ve sagdaki "L=" etiketinin
        /// yazilip yazilmayacagi - ayni satirda baska bir "L=" ile carpisiyorsa
        /// yazilmaz.
        /// </summary>
        public List<(Cubuk C, int Satir, bool LEtiketi)> Yerlesim
            => _yerlesim ??= ListeyiYerlestir(Cubuklar);

        public int SatirSayisi => Yerlesim.Count == 0 ? 0 : Yerlesim.Max(v => v.Satir) + 1;

        /// <summary>Cubuk listesi blogunun yuksekligi.</summary>
        public double ListeYukseklik => Cubuklar.Count == 0
            ? 0.0
            : ListeBaslikBosluk + ListeSatirH * SatirSayisi + ListeAltBosluk;

        /// <summary>Cubuk listesinin altindaki KESITLER seridi (her acikligin I ve J kesiti).</summary>
        public double KesitSeritH => KesitCizimi.SeritYukseklik(HMax);

        /// <summary>Sagdaki metraj tablosunun kac satir tuttugu.</summary>
        public int MetrajSatirSayisi { get; set; }

        /// <summary>
        /// Blogun toplam dusey yeri. Metraj tablosu acilimin sagindadir ama
        /// kisa bir dizide TABLO daha uzun olabilir; o zaman blogu tablo
        /// belirler, yoksa alttaki dizinin uzerine biner.
        /// </summary>
        public double Yukseklik
        {
            get
            {
                double sol = HMax + UstBosluk + AltBosluk + ListeYukseklik + KesitSeritH;
                double sag = RowDiziAd + MetrajSatirH * (MetrajSatirSayisi + 4.5);
                return Math.Max(sol, sag);
            }
        }
    }

    /// <summary>
    /// Her kat icin ACILIM_&lt;kat&gt;.dxf uretir. Doner: (yollar, dizi sayisi).
    /// </summary>
    /// <param name="derinlikler">
    /// Kiris uclarindaki gomme derinlikleri (<c>Supports.DugumDerinlikleri</c>).
    /// Verilmezse duz kenetlenme VARSAYILIR ve kanca cizilmez.
    /// </param>
    /// <param name="mesnetler">
    /// Dugumlerdeki kolon/perde bilgisi - adlari acilimin altina yazilir.
    /// </param>
    public static (List<string> Paths, int DiziSayisi) WriteStoryElevations(
        List<DoneRow> done, DesignParams p, string outDir,
        Dictionary<(string, string, string), (double Derinlik, string Tip, string Ad)>? derinlikler = null,
        Dictionary<(string Story, string Point), MesnetBilgisi>? mesnetler = null)
    {
        Directory.CreateDirectory(outDir);
        var diziler = BarLayout.KirisDizileri(done);

        // setdefault ile kurulan sozluk: katlar ILK GORULME sirasiyla
        var katSirasi = new List<string>();
        var katDizileri = new Dictionary<string, List<Dizi>>(StringComparer.Ordinal);

        foreach (var d in diziler)
        {
            if (!katDizileri.TryGetValue(d.Story, out var liste))
            {
                katDizileri[d.Story] = liste = new List<Dizi>();
                katSirasi.Add(d.Story);
            }
            liste.Add(d);
        }

        var paths = new List<string>();

        foreach (var story in katSirasi)
        {
            var dz = katDizileri[story];

            var w = new DxfWriter();
            foreach (var (ad, renk) in Layers) w.AddLayer(ad, renk);
            foreach (var (ad, renk) in KesitCizimi.Katmanlar) w.AddLayer(ad, renk);

            double y = 0.0;

            // uzun diziler uste gelsin - pafta daha duzenli okunur
            foreach (var dizi in dz
                         .OrderBy(d => -d.Aciklik.Count)
                         .ThenBy(d => d.Ad, StringComparer.Ordinal))
            {
                if (dizi.Aciklik.Count == 0) continue;

                var cizim = new DiziCizim
                {
                    Dizi = dizi,
                    Cubuklar = BarLayout.Cubuklar(dizi, p, derinlikler),
                    Bolgeler = BarLayout.EtriyeBolgeleri(dizi, p),
                    HMax = dizi.Aciklik.Max(a => a.Row.HMm / 1000.0),
                    Label = p.Ayarlar.CizimdeLabel,
                };

                cizim.MetrajSatirSayisi = Metraj(cizim, p).Count;

                y -= cizim.Yukseklik + DiziAralik;
                CizDizi(w, cizim, p, mesnetler, y + cizim.KesitSeritH + cizim.ListeYukseklik + AltBosluk);
                CizKesitler(w, cizim, p, y);
            }

            Basliklar(w, story, dz, y);

            string path = Path.Combine(outDir, $"ACILIM_{DxfOut.SafeFilename(story)}.dxf");
            w.Save(path);
            paths.Add(path);
        }

        return (paths, diziler.Count);
    }

    // ==================================================================
    //  bir dizi
    // ==================================================================

    /// <summary>Metraj tablosunun bir satiri.</summary>
    private readonly record struct MetrajSatiri(
        string Poz, int Cap, int Adet, double ToplamM, double Kg);

    /// <summary>
    /// Bu acilimda CIZILEN donatinin metraji.
    ///
    /// Kaynak bilerek cizimin kendisi: boyuna cubuklar <see cref="Cubuk"/>
    /// listesinden (kanca kuyruklari dahil TOPLAM boyla), etriye ve cirozlar
    /// <see cref="EtriyeBolgesi"/> adetlerinden. Boylece paftada gorunen ile
    /// tabloda yazan AYNI seydir - metraj ayri bir hesaptan gelmez.
    ///
    /// Agirlik <see cref="Fire.KgPerM"/> ile; programin tonaj raporuyla ayni
    /// taban kullanilir.
    /// </summary>
    private static List<MetrajSatiri> Metraj(DiziCizim cizim, DesignParams p)
    {
        var toplam = new Dictionary<(string Poz, int Cap), (int Adet, double M)>();
        var sira = new List<(string, int)>();

        void Ekle(string poz, int cap, int adet, double boyM)
        {
            if (cap <= 0 || adet <= 0 || boyM <= 0) return;

            var k = (poz, cap);
            if (!toplam.ContainsKey(k)) sira.Add(k);

            toplam.TryGetValue(k, out var v);
            toplam[k] = (v.Adet + adet, v.M + adet * boyM);
        }

        // --- boyuna cubuklar: cizilen parcalarin TOPLAM boyu ---
        foreach (var c in cizim.Cubuklar)
            Ekle(RolAdi(c.Rol), c.Cap, c.Adet, c.ToplamMm / 1000.0);

        // --- etriye ve ciroz ---
        var ac = cizim.Dizi.Aciklik;

        foreach (var b in cizim.Bolgeler)
        {
            var a = ac.FirstOrDefault(x => x.Row.Beam == b.AciklikAd) ?? ac[0];
            double bw = a.Row.BwMm, h = a.Row.HMm;
            if (double.IsNaN(bw) || double.IsNaN(h) || b.Adet <= 0) continue;

            double c2 = 2.0 * p.PaspayiMm;
            double kanca = EtriyeKancaCap * b.Cap;

            // kapali etriye cevresi + kanca payi
            double etriyeMm = 2.0 * (bw - c2) + 2.0 * (h - c2) + kanca;
            Ekle("ETRIYE", b.Cap, b.Adet, etriyeMm / 1000.0);

            if (b.Duzenli)
            {
                // ENINE DUZEN (2026-11-06): ic kapali etriye (kendi cevresi), DUSEY ciroz
                // (yukseklik boyunca) ve kolon gibi kiriste YATAY ciroz (genislik boyunca).
                foreach (double en in b.IcEtriyeEnMm)
                    Ekle("IC ETRIYE", b.Cap, b.Adet, (2.0 * en + 2.0 * (h - c2) + kanca) / 1000.0);
                if (b.DikeyCiroz > 0)
                    Ekle("CIROZ", b.Cap, b.Adet * b.DikeyCiroz, ((h - c2) + kanca) / 1000.0);
                if (b.YatayCiroz > 0)
                    Ekle("YATAY CIROZ", b.Cap, b.Adet * b.YatayCiroz, ((bw - c2) + kanca) / 1000.0);
            }
            else if (b.Ciroz > 0)
            {
                // eski hesap: ciroz kesiti bir kez gecer, iki ucunda kanca
                Ekle("CIROZ", b.Cap, b.Adet * b.Ciroz, ((bw - c2) + kanca) / 1000.0);
            }
        }

        return sira
            .Select(k =>
            {
                var v = toplam[k];
                return new MetrajSatiri(k.Item1, k.Item2, v.Adet,
                                        v.M, v.M * Fire.KgPerM(k.Item2));
            })
            .OrderBy(m => MetrajSirasi(m.Poz)).ThenBy(m => m.Cap)
            .ToList();
    }

    private static int MetrajSirasi(string poz) => poz switch
    {
        "MONTAJ" => 0, "ILAVE" => 1, "DUZ" => 2, "GOVDE" => 3,
        "ETRIYE" => 4, "IC ETRIYE" => 5, "CIROZ" => 6, "YATAY CIROZ" => 7, _ => 8,
    };

    /// <summary>
    /// Metraj tablosunu acilimin SAGINA cizer. Sol ust kosesi dizinin
    /// en sag ucundan <see cref="MetrajBosluk"/> kadar oteden baslar.
    /// </summary>
    private static void CizMetraj(DxfWriter w, DiziCizim cizim, DesignParams p,
                                  double taban, double solX)
    {
        var satirlar = Metraj(cizim, p);
        if (satirlar.Count == 0) return;

        double genislik = MetrajKolon.Sum();
        double ust = taban + cizim.HMax + RowDiziAd;

        // --- baslik ---
        w.AddText($"METRAJ - {cizim.GorunenAd}", solX, ust, TextH * 1.1, 0.0,
                  "ACILIM_METRAJ", TextAlign.MiddleLeft);

        double y = ust - MetrajSatirH;

        void Satir(double yy, string[] hucre, double h, bool kalin)
        {
            double x = solX;
            for (int i = 0; i < hucre.Length && i < MetrajKolon.Length; i++)
            {
                // ilk sutun sola, digerleri saga dayali (sayilar hizalansin)
                if (i == 0)
                    w.AddText(hucre[i], x + 0.06, yy, h, 0.0, "ACILIM_METRAJ", TextAlign.MiddleLeft);
                else
                    w.AddText(hucre[i], x + MetrajKolon[i] - 0.06, yy, h, 0.0,
                              "ACILIM_METRAJ", TextAlign.MiddleRight);

                x += MetrajKolon[i];
            }

            if (kalin)
                w.AddLine(solX, yy - MetrajSatirH * 0.5, solX + genislik,
                          yy - MetrajSatirH * 0.5, "ACILIM_METRAJ");
        }

        Satir(y, new[] { "POZ", "%%c", "ADET", "BOY (m)", "AGIRLIK (kg)" }, TextH * 0.85, true);
        y -= MetrajSatirH;

        double kgToplam = 0.0;

        foreach (var m in satirlar)
        {
            Satir(y, new[]
            {
                m.Poz, $"%%c{m.Cap}", m.Adet.ToString(),
                Py.F(m.ToplamM, 1), Py.F(m.Kg, 1),
            }, TextH, false);

            kgToplam += m.Kg;
            y -= MetrajSatirH;
        }

        // --- toplam ---
        w.AddLine(solX, y + MetrajSatirH * 0.5, solX + genislik,
                  y + MetrajSatirH * 0.5, "ACILIM_METRAJ");
        Satir(y, new[] { "TOPLAM", "", "", "", Py.F(kgToplam, 1) }, TextH, false);
        y -= MetrajSatirH * 1.3;

        w.AddText($"Etriye kanca payi 2x{Py.G(EtriyeKancaCap / 2.0)}%%c kabul edildi.",
                  solX, y, TextH * 0.8, 0.0, "ACILIM_METRAJ", TextAlign.MiddleLeft);
        y -= MetrajSatirH * 0.85;
        w.AddText("Boyuna cubuk boylari kanca kuyruklari DAHIL toplam boydur.",
                  solX, y, TextH * 0.8, 0.0, "ACILIM_METRAJ", TextAlign.MiddleLeft);
    }

    private static void CizDizi(DxfWriter w, DiziCizim cizim, DesignParams p,
        Dictionary<(string Story, string Point), MesnetBilgisi>? mesnetler, double taban)
    {
        var dizi = cizim.Dizi;
        var ac = dizi.Aciklik;
        double hMax = cizim.HMax;

        CizKesit(w, ac, taban, hMax);
        CizMesnetler(w, dizi, taban, hMax);
        CizEtriyeler(w, cizim, taban, hMax);
        CizBoyunaCubuklar(w, cizim, taban);
        CizOlculer(w, cizim, mesnetler, taban, hMax);
        CizCubukListesi(w, cizim, taban);
        CizMetraj(w, cizim, p, taban, MetrajSolX(cizim));
    }

    /// <summary>
    /// Metraj tablosunun sol kenari: dizinin EN SAG ucundan sonra.
    /// Cubuklar kenetlenme yuzunden aks disina tasabiliyor, "L=" etiketleri
    /// de cubugun sagina yaziliyor - ikisi de hesaba katilir.
    /// </summary>
    private static double MetrajSolX(DiziCizim cizim)
    {
        double sag = cizim.Dizi.Boy;

        foreach (var (c, _, lEtiketi) in cizim.Yerlesim)
            sag = Math.Max(sag, lEtiketi ? YerKaplama(c) : c.XSon);

        return sag + MetrajBosluk;
    }

    /// <summary>Kesit konturu - aciklik basina, kendi yuksekligiyle.</summary>
    private static void CizKesit(DxfWriter w, List<Aciklik> ac, double taban, double hMax)
    {
        foreach (var a in ac)
        {
            double h = a.Row.HMm / 1000.0;
            if (double.IsNaN(h)) h = hMax;

            w.AddLwPolyline(new[]
            {
                (a.X0, taban), (a.X1, taban), (a.X1, taban + h), (a.X0, taban + h),
            }, true, "ACILIM_KIRIS");
        }
    }

    /// <summary>Mesnet (kolon) bandi.</summary>
    private static void CizMesnetler(DxfWriter w, Dizi dizi, double taban, double hMax)
    {
        var ac = dizi.Aciklik;

        for (int i = 0; i < dizi.Dugumler.Count; i++)
        {
            double x = dizi.Dugumler[i];
            double yari = MesnetYarim(ac, i);

            // konsolun SERBEST ucunda mesnet yok - kolon bandi cizilmez (2026-11-09)
            if (i == 0 && BarLayout.SerbestUcMu(ac[0], "bas")) continue;
            if (i == dizi.Dugumler.Count - 1 && BarLayout.SerbestUcMu(ac[^1], "son")) continue;

            w.AddLwPolyline(new[]
            {
                (x - yari, taban - MesnetTasma), (x + yari, taban - MesnetTasma),
                (x + yari, taban + hMax + MesnetTasma), (x - yari, taban + hMax + MesnetTasma),
            }, true, "ACILIM_MESNET");
        }
    }

    /// <summary>Dugumdeki mesnedin yarim genisligi (m).</summary>
    private static double MesnetYarim(List<Aciklik> ac, int dugum)
    {
        var a = dugum == 0 ? ac[0] : (dugum >= ac.Count ? ac[^1] : ac[dugum - 1]);
        return Math.Max((a.La - a.Ln) / 2.0, 0.10);
    }

    // ==================================================================
    //  etriyeler
    // ==================================================================

    /// <summary>
    /// Etriyeleri GERCEK araliginda cizer ve her bolgeyi ayri ayri yazar:
    /// bolge uzerinde <c>18%%c10/10</c>, altinda bolge boyu (cm). Sarilma
    /// bolgelerinde mesnet yuzunden ilk etriyeye kadarki mesafe de olculur.
    /// </summary>
    private static void CizEtriyeler(DxfWriter w, DiziCizim cizim, double taban, double hMax)
    {
        var ac = cizim.Dizi.Aciklik;
        double ust = taban + hMax;

        foreach (var b in cizim.Bolgeler)
        {
            var a = ac.FirstOrDefault(x => x.Row.Beam == b.AciklikAd) ?? ac[0];
            double h = double.IsNaN(a.Row.HMm) ? hMax : a.Row.HMm / 1000.0;

            // --- etriye cizgileri, gercek aralikta ---
            var yerler = EtriyeYerleri(b);
            foreach (double xx in yerler)
                w.AddLine(xx, taban + PaspayiCizim, xx, taban + h - PaspayiCizim, "ACILIM_ETRIYE");

            // --- bolge olcu cizgisi + uc cizgileri ---
            double yOlcu = ust + RowBolgeOlcu;
            w.AddLine(b.XBas, yOlcu, b.XSon, yOlcu, "ACILIM_OLCU");
            foreach (double xx in new[] { b.XBas, b.XSon })
                w.AddLine(xx, yOlcu - 0.05, xx, yOlcu + 0.05, "ACILIM_OLCU");

            // --- bolge yazisi: adet, cap, aralik (+ ciroz) ---
            string ciroz = b.Duzenli
                ? Ek(b.IcEtriyeEnMm.Count, "IE") + Ek(b.DikeyCiroz + b.YatayCiroz, "C")
                : b.Ciroz > 0 ? $" ({b.Ciroz}C)" : "";
            static string Ek(int n, string k) => n > 0 ? $" +{n}{k}" : "";
            string etiket = $"{b.Adet}%%c{b.Cap}/{CmMm(b.AralikMm)}{ciroz}";
            double orta = (b.XBas + b.XSon) / 2.0;

            // Cok dar bir bolgenin (tipik olarak kisa kirisin orta bolgesi)
            // etiketi kucultulse bile komsu bolgenin etiketine tasar. Boyle
            // etiket kucultulmez, BIR UST SATIRA alinir.
            bool sigmadi = SigdirHam(etiket, b.Boy) < TextH * 0.45;

            w.AddText(etiket, orta, ust + (sigmadi ? RowEtriyeUst : RowEtriye),
                      sigmadi ? TextH * 0.85 : Sigdir(etiket, b.Boy, TextH), 0.0,
                      "ACILIM_ETRIYE", TextAlign.MiddleCenter);

            string boy = Cm(b.Boy);
            w.AddText(boy, orta, ust + RowBolgeBoy,
                      Sigdir(boy, b.Boy, TextH * 0.85), 0.0,
                      "ACILIM_OLCU", TextAlign.MiddleCenter);

            // --- mesnet yuzunden ilk etriyeye mesafe (5) ---
            if (b.Sarilma && b.IlkMm > 0 && yerler.Count > 0)
            {
                double yuz = b.Bolge == "sarilma-j" ? b.XSon : b.XBas;
                double ilk = b.Bolge == "sarilma-j" ? yerler[^1] : yerler[0];

                w.AddLine(yuz, yOlcu, ilk, yOlcu, "ACILIM_OLCU");
                w.AddLine(ilk, yOlcu - 0.05, ilk, yOlcu + 0.05, "ACILIM_OLCU");

                string ilkYazi = CmMm(b.IlkMm);
                w.AddText(ilkYazi, (yuz + ilk) / 2.0, ust + RowBolgeBoy,
                          Sigdir(ilkYazi, Math.Abs(ilk - yuz), TextH * 0.7), 0.0,
                          "ACILIM_OLCU", TextAlign.MiddleCenter);
            }
        }
    }

    /// <summary>
    /// Bolgedeki etriye x konumlari. Sarilma-j bolgesinde sayim SAG mesnet
    /// yuzunden baslar - ilk etriye mesafesi oraya gore olculur.
    /// </summary>
    private static List<double> EtriyeYerleri(EtriyeBolgesi b)
    {
        var yerler = new List<double>();
        if (b.Adet <= 0 || b.AralikMm <= 0) return yerler;

        double ilk = (b.IlkMm > 0 ? b.IlkMm : b.AralikMm) / 1000.0;
        double s = b.AralikMm / 1000.0;
        bool sagdan = b.Bolge == "sarilma-j";

        // cok uzun bolgede cizgi sayisini sinirla - yazilan adet gercek kalir
        int n = Math.Min(b.Adet, EtriyeEnCok);
        double olcek = n < b.Adet ? (double)b.Adet / n : 1.0;

        for (int k = 0; k < n; k++)
        {
            double d = ilk + k * s * olcek;
            double x = sagdan ? b.XSon - d : b.XBas + d;

            if (x < b.XBas - 1e-9 || x > b.XSon + 1e-9) break;
            yerler.Add(x);
        }

        if (sagdan) yerler.Reverse();
        return yerler;
    }

    // ==================================================================
    //  boyuna cubuklar (acilim uzerinde)
    // ==================================================================

    /// <summary>
    /// Cubuklari kesitin ICINDE, bulunduklari kotta cizer. Etiket yazilmaz -
    /// her cubugun dokumu asagidaki listede, ayni x ekseninde duruyor.
    /// </summary>
    private static void CizBoyunaCubuklar(DxfWriter w, DiziCizim cizim, double taban)
    {
        var ac = cizim.Dizi.Aciklik;

        foreach (var c in cizim.Cubuklar)
        {
            double h = CubukYuksekligi(ac, c, cizim.HMax);
            double yy = CubukKotu(c.Rol, taban, h);
            string katman = RolKatman(c.Rol);

            w.AddLine(c.XBas, yy, c.XSon, yy, katman);
            CizKancalar(w, c, yy, katman);
        }
    }

    private static double CubukKotu(string rol, double taban, double h) => rol switch
    {
        "montaj" => taban + h - PaspayiCizim,
        "ilave" => taban + h - PaspayiCizim * 2.0,
        "alt" => taban + PaspayiCizim,
        "govde" => taban + h / 2.0,
        _ => taban,
    };

    /// <summary>
    /// Cubugun uclarindaki 90 derece kanca kuyruklari. Ust donatinin kuyrugu
    /// ASAGI, alt donatininki YUKARI doner. Kuyruk boyu bilinmiyorsa (mesnet
    /// boyutu okunamamissa) duz kenetlenme varsayilir ve kanca cizilmez.
    /// </summary>
    private static void CizKancalar(DxfWriter w, Cubuk c, double yy, string katman)
    {
        double yon = c.Rol is "montaj" or "ilave" ? -1.0 : 1.0;

        foreach (var (uc, kuyrukMm) in new[] { (c.XBas, c.KancaBasMm), (c.XSon, c.KancaSonMm) })
        {
            if (kuyrukMm <= 0.0) continue;
            double boy = Math.Max(kuyrukMm / 1000.0, MinKanca);
            w.AddLine(uc, yy, uc, yy + yon * boy, katman);
        }
    }

    /// <summary>
    /// Cubugun bulundugu acikligin kesit yuksekligi (m). Diziye yayilan bir
    /// cubuk birden fazla acikliktan gecebilir; orta noktasinin dustugu
    /// acikligin yuksekligi kullanilir.
    /// </summary>
    private static double CubukYuksekligi(List<Aciklik> ac, Cubuk c, double hMax)
    {
        double orta = (c.XBas + c.XSon) / 2.0;

        foreach (var a in ac)
            if (a.X0 - 1e-6 <= orta && orta <= a.X1 + 1e-6)
                return double.IsNaN(a.Row.HMm) ? hMax : a.Row.HMm / 1000.0;

        return hMax;
    }

    // ==================================================================
    //  kiris adlari, kesit isaretleri, kolon adlari, olcu zinciri
    // ==================================================================

    private static void CizOlculer(DxfWriter w, DiziCizim cizim,
        Dictionary<(string Story, string Point), MesnetBilgisi>? mesnetler,
        double taban, double hMax)
    {
        var dizi = cizim.Dizi;
        var ac = dizi.Aciklik;
        double ust = taban + hMax;

        for (int k = 0; k < ac.Count; k++)
        {
            var a = ac[k];
            var r = a.Row;
            double orta = (a.X0 + a.X1) / 2.0;

            // --- kiris adi ve kesiti ---
            int bw = (int)Py.Round(r.BwMm / 10.0, 0);
            int hh = (int)Py.Round(r.HMm / 10.0, 0);
            double la = a.X1 - a.X0;

            string ad = $"{r.GorunenAd(cizim.Label)} ({bw}/{hh})";
            w.AddText(ad, orta, ust + RowKirisAd, Sigdir(ad, la, TextH), 0.0,
                      "ACILIM_OLCU", TextAlign.MiddleCenter);

            // --- kesit isaretleri: her acikligin iki ucunda (I ve J kesiti), A / B / C ... ---
            double ic = Math.Min(0.60, la / 4.0);
            CizKesitIsareti(w, a.X0 + ic, taban, hMax, KesitHarfi(2 * k));
            CizKesitIsareti(w, a.X1 - ic, taban, hMax, KesitHarfi(2 * k + 1));

            // --- aks olcu zinciri ---
            double oy = taban + RowOlcuCizgi;
            w.AddLine(a.X0, oy, a.X1, oy, "ACILIM_OLCU");
            foreach (double xx in new[] { a.X0, a.X1 })
                w.AddLine(xx, oy - 0.06, xx, oy + 0.06, "ACILIM_OLCU");

            string olcu = Cm(a.La);
            w.AddText(olcu, orta, taban + RowOlcuYazi, Sigdir(olcu, la, TextH), 0.0,
                      "ACILIM_OLCU", TextAlign.MiddleCenter);
        }

        CizKolonAdlari(w, dizi, mesnetler, taban);

        // --- dizi basligi ---
        w.AddText($"{cizim.GorunenAd}   ({ac.Count} aciklik, {Cm(dizi.Boy)} cm)",
                  0.0, ust + RowDiziAd, TextH * 1.4, 0.0,
                  "ACILIM_OLCU", TextAlign.MiddleLeft);
    }

    /// <summary>
    /// KESITLER seridi (2026-11-06): her acikligin sol ve sag ucundaki kesit, acilimla ayni
    /// harflerle. Kesitler yan yana dizilir; dar acikliklarda bir sonrakine kayar.
    /// </summary>
    private static void CizKesitler(DxfWriter w, DiziCizim cizim, DesignParams p, double yAlt)
    {
        var ac = cizim.Dizi.Aciklik;
        double y0 = yAlt + 0.25;
        double imlec = double.NegativeInfinity;

        w.AddText("KESITLER (olcek: acilimin " + Py.G(KesitCizimi.Olcek) + " kati)",
                  ac[0].X0, yAlt + cizim.KesitSeritH - 0.05, TextH, 0.0, "KESIT_YAZI", TextAlign.MiddleLeft);

        for (int k = 0; k < ac.Count; k++)
        {
            var a = ac[k];
            string ad = a.Row.GorunenAd(cizim.Label);
            // dizi yonu kirisin I->J yonunun tersiyse soldaki kesit J ucudur
            var uclar = a.Ters ? new[] { "J", "I" } : new[] { "I", "J" };
            for (int t = 0; t < 2; t++)
            {
                double x = Math.Max(a.X0, imlec);
                KesitCizimi.Ciz(w, a.Row, uclar[t], KesitHarfi(2 * k + t), ad, x, y0, p);
                imlec = x + KesitCizimi.En(a.Row) + 0.25;
            }
        }
    }

    /// <summary>Kesit isareti: kesiti kesen dusey cizgi + harfli daire.</summary>
    private static void CizKesitIsareti(DxfWriter w, double x, double taban,
                                        double hMax, string harf)
    {
        w.AddLine(x, taban + RowKesitDaire + KesitYaricap, x, taban + hMax + 0.06, "ACILIM_OLCU");
        w.AddCircle(x, taban + RowKesitDaire, KesitYaricap, "ACILIM_OLCU");
        w.AddText(harf, x, taban + RowKesitDaire, TextH * 0.9, 0.0,
                  "ACILIM_OLCU", TextAlign.MiddleCenter);
    }

    /// <summary>0 -&gt; A, 25 -&gt; Z, 26 -&gt; AA ...</summary>
    private static string KesitHarfi(int i)
    {
        string s = "";
        int n = i;

        do
        {
            s = (char)('A' + n % 26) + s;
            n = n / 26 - 1;
        }
        while (n >= 0);

        return s;
    }

    /// <summary>
    /// Dugumlerdeki kolon/perde adlari. Mesnet tablolari okunamamissa
    /// (proje-A export'unda yok) hicbir sey yazilmaz.
    /// </summary>
    private static void CizKolonAdlari(DxfWriter w, Dizi dizi,
        Dictionary<(string Story, string Point), MesnetBilgisi>? mesnetler, double taban)
    {
        if (mesnetler == null || mesnetler.Count == 0) return;

        var ac = dizi.Aciklik;

        for (int d = 0; d < dizi.Dugumler.Count; d++)
        {
            string pt = DugumNoktasi(ac, d);
            if (pt.Length == 0) continue;
            if (!mesnetler.TryGetValue((dizi.Story, pt), out var m)) continue;
            if (m.Ad.Length == 0) continue;

            // komsu dugume kadar olan yer bu etiketin - yarisi bu, yarisi onun
            double x = dizi.Dugumler[d];
            double yer = double.MaxValue;
            if (d > 0) yer = Math.Min(yer, x - dizi.Dugumler[d - 1]);
            if (d + 1 < dizi.Dugumler.Count) yer = Math.Min(yer, dizi.Dugumler[d + 1] - x);
            if (yer == double.MaxValue) yer = 0.0;

            w.AddText(m.Ad, x, taban + RowKolonAd, Sigdir(m.Ad, yer, TextH),
                      0.0, "ACILIM_OLCU", TextAlign.MiddleCenter);
        }
    }

    /// <summary>
    /// Dizideki d numarali dugumun ETABS nokta kimligi. Kiris dizi yonunun
    /// tersineyse I/J takas edilir - aksi halde kolon adi yanlis uca yazilir.
    /// </summary>
    private static string DugumNoktasi(List<Aciklik> ac, int d)
    {
        if (d >= ac.Count)
        {
            var son = ac[^1];
            return son.Ters ? son.Row.UniquePtI : son.Row.UniquePtJ;
        }

        var a = ac[d];
        return a.Ters ? a.Row.UniquePtJ : a.Row.UniquePtI;
    }

    // ==================================================================
    //  cubuk acilim listesi
    // ==================================================================

    /// <summary>
    /// Her cubuk AYRI bir satirda, acilimla ayni x ekseninde cizilir:
    /// solda rol + adet x cap, cizginin altinda duz govde boyu, uclarda
    /// kanca kuyruk boyu, sagda toplam boy.
    ///
    /// Ayni x ekseninde durmasi bilerek: bir cubugun hangi acikliklara
    /// yayildigi, nerede eklendigi ve nerede kenetlendigi yukaridaki
    /// acilimla dogrudan karsilastirilabiliyor.
    /// </summary>
    /// <summary>
    /// Cubuklari liste SATIRLARINA yerlestirir.
    ///
    /// Iki kural:
    ///
    /// 1) AYNI CUBUGUN PARCALARI AYNI SATIRDA. 12 m stok yuzunden 10 parcaya
    ///    bolunmus bir montaj cubugu tek bir cubuktur; parcalarini alt alta
    ///    yazmak paftada merdiven deseni uretiyordu. Parcalar bindirme
    ///    yerlerinde zaten ust uste biner - o bindirmenin ta kendisidir.
    ///
    /// 2) CAKISMAYAN CUBUKLAR SATIR PAYLASIR. Farkli dugumlerdeki mesnet
    ///    ilaveleri kiris boyunca yan yana durur, hepsi tek satira siger.
    ///
    /// Roller ayri ayri yerlestirilir; katmanlar rol bazli oldugu icin
    /// paftada da rol rol okunuyor.
    /// </summary>
    private static List<(Cubuk C, int Satir, bool LEtiketi)> ListeyiYerlestir(List<Cubuk> cubuklar)
    {
        var sonuc = new List<(Cubuk, int, bool)>();
        if (cubuklar.Count == 0) return sonuc;

        // --- 1) mantiksal cubuk: parcalari birlikte tutulur ---
        var mantiksal = new List<(string Rol, List<Cubuk> Parcalar, double X0, double X1)>();

        foreach (var g in cubuklar
                     .Select((c, i) => (c, i))
                     .GroupBy(v => (v.c.Rol, v.c.Grup, v.c.Adet, v.c.Cap, v.c.AciklikAd, v.c.ParcaSayisi))
                     .OrderBy(g => g.Min(v => v.i)))
        {
            var liste = g.Select(v => v.c).OrderBy(c => c.Parca).ToList();
            mantiksal.Add((g.Key.Rol, liste,
                           liste.Min(c => c.XBas),
                           liste.Max(c => YerKaplama(c))));
        }

        // --- 2) rol rol satirlara paketle ---
        int satir = 0;

        foreach (var rolGrubu in mantiksal
                     .GroupBy(m => m.Rol)
                     .OrderBy(g => RolSirasi(g.Key)))
        {
            var doluluk = new List<double>();   // satir -> o satirda dolu son x

            foreach (var m in rolGrubu.OrderBy(m => m.X0))
            {
                int hedef = -1;
                for (int i = 0; i < doluluk.Count; i++)
                {
                    if (doluluk[i] + ListeAraBosluk <= m.X0) { hedef = i; break; }
                }

                if (hedef < 0) { doluluk.Add(m.X1); hedef = doluluk.Count - 1; }
                else doluluk[hedef] = m.X1;

                foreach (var c in m.Parcalar) sonuc.Add((c, satir + hedef, true));
            }

            satir += doluluk.Count;
        }

        // Sagdaki "L=" etiketleri ayni satirda birbirine carpabiliyor: 12 m'lik
        // bir parca ile onu takip eden KISA parca neredeyse ayni yerde bitiyor.
        // Satir satir bakilip carpisan etiket yazilmiyor - parcanin duz boyu
        // zaten cizginin ALTINDA yaziyor, bilgi kaybolmuyor.
        foreach (var satirGrubu in sonuc.Select((v, i) => (v, i)).GroupBy(t => t.v.Item2))
        {
            var dolu = new List<(double A, double B)>();

            foreach (var (v, i) in satirGrubu.OrderBy(t => t.v.Item1.XSon))
            {
                var (a, b) = LEtiketAraligi(v.Item1);

                if (dolu.Any(d => a < d.B - 1e-9 && d.A < b - 1e-9))
                    sonuc[i] = (v.Item1, v.Item2, false);
                else
                    dolu.Add((a, b));
            }
        }

        return sonuc;
    }

    /// <summary>Sagdaki "L=..." etiketinin x araligi.</summary>
    private static (double A, double B) LEtiketAraligi(Cubuk c)
    {
        string sag = $"L={CmMm(c.ToplamMm)}";
        double a = c.XSon + 0.14;
        return (a, a + 0.62 * TextH * sag.Length);
    }

    /// <summary>Cubugun ETIKETIYLE birlikte x ekseninde kapladigi son nokta.</summary>
    private static double YerKaplama(Cubuk c) => LEtiketAraligi(c).B;

    /// <summary>
    /// Liste satirlarinin sirasi: kesitteki FIZIKSEL konum, ustten alta.
    /// Montaj ve ilave ust donatidir (ilave montajin hemen yaninda olmali),
    /// govde ortada, duz (alt) en altta. Eskiden alt ile govde yer
    /// degistirmisti ve pafta kesitle ortusmuyordu.
    /// </summary>
    private static int RolSirasi(string rol) => rol switch
    {
        "montaj" => 0, "ilave" => 1, "govde" => 2, "alt" => 3, _ => 4,
    };

    private static void CizCubukListesi(DxfWriter w, DiziCizim cizim, double taban)
    {
        if (cizim.Cubuklar.Count == 0) return;

        double baslik = taban - AltBosluk;

        w.AddText($"CUBUK ACILIM LISTESI - {cizim.GorunenAd}", 0.0, baslik,
                  TextH * 1.1, 0.0, "ACILIM_LISTE", TextAlign.MiddleLeft);

        double ust = baslik - ListeBaslikBosluk;

        foreach (var (c, satir, lEtiketi) in cizim.Yerlesim)
            CizListeSatiri(w, c, ust - ListeSatirH * (satir + 1), lEtiketi);
    }

    private static void CizListeSatiri(DxfWriter w, Cubuk c, double y, bool lEtiketi)
    {
        string katman = RolKatman(c.Rol);

        w.AddLine(c.XBas, y, c.XSon, y, katman);
        CizKancalar(w, c, y, katman);

        // --- sol: rol, adet x cap, (parca) ---
        string parca = c.ParcaSayisi > 1 ? $" {c.Parca}/{c.ParcaSayisi}{c.Grup}" : "";
        w.AddText($"{RolAdi(c.Rol)} {c.Adet}%%c{c.Cap}{parca}", c.XBas, y + 0.15,
                  TextH, 0.0, katman, TextAlign.MiddleLeft);

        // --- altta: duz govde boyu ---
        string govdeBoyu = Cm(c.Boy);
        w.AddText(govdeBoyu, (c.XBas + c.XSon) / 2.0, y - 0.15,
                  Sigdir(govdeBoyu, c.Boy, TextH * 0.85), 0.0,
                  "ACILIM_OLCU", TextAlign.MiddleCenter);

        // --- uclarda: kanca kuyruk boylari ---
        double yon = c.Rol is "montaj" or "ilave" ? -1.0 : 1.0;

        foreach (var (uc, kuyrukMm, sag) in new[]
                 {
                     (c.XBas, c.KancaBasMm, false), (c.XSon, c.KancaSonMm, true),
                 })
        {
            if (kuyrukMm <= 0.0) continue;

            double boy = Math.Max(kuyrukMm / 1000.0, MinKanca);
            w.AddText(CmMm(kuyrukMm), uc + (sag ? 0.07 : -0.07), y + yon * boy / 2.0,
                      TextH * 0.7, 0.0, katman,
                      sag ? TextAlign.MiddleLeft : TextAlign.MiddleCenter);
        }

        // --- sag: toplam boy ---
        // Ayni satirdaki bir sonraki cubuga carpacaksa yazilmaz; parcanin
        // duz boyu zaten cizginin ALTINDA duruyor, bilgi kaybolmuyor.
        if (lEtiketi)
            w.AddText($"L={CmMm(c.ToplamMm)}", c.XSon + 0.14, y,
                      TextH, 0.0, katman, TextAlign.MiddleLeft);
    }

    // ==================================================================
    //  pafta basligi ve notlar
    // ==================================================================

    private static void Basliklar(DxfWriter w, string story, List<Dizi> diziler, double enAlt)
    {
        w.AddText($"KIRIS ACILIMLARI - {story}", 0.0, 1.2, TextH * 2.4, 0.0,
                  "ACILIM_OLCU", TextAlign.MiddleLeft);

        var notlar = new[]
        {
            $"{diziler.Count} surekli kiris dizisi. Her dizi, mesnet paylasan ve",
            "es dogrultulu acikliklarin TAMAMINI birlikte gosterir.",
            "Caplar mm, butun olculer CM'dir. L = cubugun toplam boyu (govde + kancalar).",
            "Etriye bolgeleri: mesnet yuzunden 2h sarilma (TBDY 7.4.4), arasi orta bolge.",
            "Bolge yazisi ADET%%cCAP/ARALIK'tir; (nC) = bolgedeki ciroz adedi.",
            "Sarilma bolgesinde ilk etriye mesnet yuzunden 5 cm sonra baslar.",
            "Mesnet ilavesi mesnet yuzunden her iki yana ln/4 uzatilmistir.",
            "Kenetlenme 40%%c, bindirme 50%%c kabul edilmistir.",
            "Alt donati (DUZ) surekli gecer - pilye yok, mesnet uzerinde bindirilir.",
            "Kanca kuyrugu ancak mesnet boyutu MODELDEN okunabildiginde cizilir.",
        };

        double y = enAlt - 1.2;
        foreach (var n in notlar)
        {
            w.AddText(n, 0.0, y, TextH, 0.0, "ACILIM_OLCU", TextAlign.MiddleLeft);
            y -= TextH * 1.9;
        }
    }
}
