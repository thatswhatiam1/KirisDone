using KirisDone.Core.Model;

namespace KirisDone.Core.Design;

/// <summary>
/// KOLON GIBI KIRIS kurallari - TBDY 2018.
///
/// DIKKAT (2026-11-06): bu sayilari Claude yazdi; kullanici madde madde DOGRULAYACAK.
/// Hepsi tek yerde, madde numarasiyla duruyor ki dogrulamasi ve degistirmesi kolay olsun.
/// </summary>
public static class KolonKurallari
{
    /// <summary>7.4.1.2 - Nd &gt; bu oran x Ac x fck ise eleman kolon gibi donatilir.</summary>
    public const double KirisEksenelSiniri = 0.10;

    /// <summary>7.3.1.2 - kolonda Ndm &lt;= 0.40 Ac fck.</summary>
    public const double KolonEksenelSiniri = 0.40;

    /// <summary>7.3.4.1 - toplam boyuna donati orani alt / ust siniri.</summary>
    public const double RhoEnAz = 0.01, RhoEnCok = 0.04;

    /// <summary>7.3.4.1 - kolon boyuna donatisinin en kucuk capi (yan yuz cubuklari icin).</summary>
    public const int BoyunaEnKucukCap = 14;

    /// <summary>7.3.4.2 - sarilma bolgesinde s &lt;= min(b_min/3, 150, 6 Ø_boyuna), s &gt;= 50.</summary>
    public const double SarilmaSBolen = 3.0, SarilmaSEnCok = 150.0, SarilmaSBoyunaKat = 6.0, SarilmaSEnAz = 50.0;

    /// <summary>7.3.4.2 - orta bolgede s &lt;= min(b_min/2, 200).</summary>
    public const double OrtaSBolen = 2.0, OrtaSEnCok = 200.0;

    /// <summary>7.3.4.2 - sarilma bolgesi boyu &gt;= max(1.5 x en buyuk kesit boyutu, ln/6, 500 mm).</summary>
    public const double SarilmaBoyKesitKat = 1.5, SarilmaBoyLnBolen = 6.0, SarilmaBoyEnAzMm = 500.0;

    /// <summary>7.3.4.2 - etriye kollari / cirozlar arasi yatay uzaklik a &lt;= 25 Ø_enine.</summary>
    public const double KolAraligiEtriyeKat = 25.0;

    /// <summary>
    /// 7.3.4.2 Denk.(7.1): Ash &gt;= 0.30 s bk (Ac/Ack - 1) fck/fywk ve Ash &gt;= 0.075 s bk fck/fywk.
    /// Nd &lt;= 0.20 Ac fck ise bu degerlerin 2/3'u.
    /// </summary>
    public const double Ash1 = 0.30, Ash2 = 0.075, AshEksenelEsik = 0.20, AshAzaltma = 2.0 / 3.0;
}

/// <summary>
/// KIRIS ENINE DUZENI (2026-11-06): dusey kollar (dis etriye + ic etriye + ciroz), kolon gibi
/// kiriste yatay cirozlar ve yan yuz donatisi. Kesit cizimi bu duzeni olduğu gibi cizer.
///
/// Kullanici kararlari:
/// - Eksenel kuvvet AYRI bir kombinasyon listesinden (egilme kombinasyonlari) okunur; basinc
///   da cekme de dikkate alinir.
/// - P-M etkilesimi YOK: ETABS'in verdigi donati okunur, kiris KOLON GIBI DETAYLANDIRILIR.
/// - Kolon gibi kiriste sarilma bolgesi boyu kolon kuraliyla.
/// - Dusey kollar arasi azami aralik KONSTRUKTIF bir kural; kesme daha cok kol isterse o kazanir.
/// </summary>
public static class EnineDuzen
{
    /// <summary>Her kiris icin en buyuk basinc ve cekme (kN, pozitif). ETABS'ta P &lt; 0 basinc.</summary>
    public static Dictionary<(string, string), (double Bas, double Cek)> EksenelOzet(
        IReadOnlyList<ForceRow>? forces, string kombinasyonlar)
    {
        var sonuc = new Dictionary<(string, string), (double Bas, double Cek)>();
        var kume = Shear.Capacity.KombinasyonKumesi(kombinasyonlar);
        if (forces == null || kume.Count == 0) return sonuc;

        foreach (var f in forces)
        {
            if (double.IsNaN(f.P) || !kume.Contains(f.OutputCase.Trim())) continue;
            var k = (f.Story, f.Beam);
            sonuc.TryGetValue(k, out var v);
            sonuc[k] = (Math.Max(v.Bas, -f.P), Math.Max(v.Cek, f.P));
        }
        return sonuc;
    }

    /// <summary>Eksenel oran = max(basinc, cekme) / (Ac fck).</summary>
    public static double Oran(double basKN, double cekKN, double bwMm, double hMm, double fck)
        => Math.Max(basKN, cekKN) * 1000.0 / (bwMm * hMm * fck);

    /// <summary>Kolon gibi kirisin sarilma araligi (mm, 5'e asagi yuvarlanmis).</summary>
    public static double SarilmaAraligi(double bwMm, double hMm, double boyunaCapMm, double kullaniciS)
    {
        double s = Math.Min(Math.Min(bwMm, hMm) / KolonKurallari.SarilmaSBolen, KolonKurallari.SarilmaSEnCok);
        s = Math.Min(s, KolonKurallari.SarilmaSBoyunaKat * boyunaCapMm);
        if (kullaniciS > 0) s = Math.Min(s, kullaniciS);
        return Math.Max(KolonKurallari.SarilmaSEnAz, Math.Floor(s / 5.0) * 5.0);
    }

    /// <summary>
    /// Bir dogrultuda gereken kol sayisi (Denk. 7.1). bk: o kollara DIK cekirdek boyutu (mm).
    /// </summary>
    public static int AshKolSayisi(double sMm, double bkMm, double bwMm, double hMm, double pasMm,
                                   double fck, double fywk, double basOrani, double etriyeCapMm)
    {
        double ac = bwMm * hMm;
        double ack = Math.Max(1.0, (bwMm - 2 * pasMm) * (hMm - 2 * pasMm));
        double k = Math.Max(KolonKurallari.Ash1 * (ac / ack - 1.0), KolonKurallari.Ash2);
        if (basOrani <= KolonKurallari.AshEksenelEsik) k *= KolonKurallari.AshAzaltma;
        double ash = k * sMm * bkMm * fck / fywk;
        return (int)Math.Ceiling(ash / Bars.BarArea(etriyeCapMm) - 1e-9);
    }

    /// <summary>
    /// TASARIMDAN ONCE: kolon gibi kirislerde dusey kol ihtiyacini (Ash + 25Ø) ciroz adedine
    /// isler. Boyuna cubuk adedi (2 + ciroz) buna gore secilsin diye secimden once yapilir.
    /// Ø_boyuna henuz bilinmedigi icin aralik, listedeki en ince capla (guvenli tarafta) alinir.
    /// </summary>
    public static int OnTasarim(
        Dictionary<(string, string), (double? Ciroz, bool KesitYetersiz)> cirozByBeam,
        IEnumerable<Shear.SectionDim> kesitler,
        Dictionary<(string, string), (double Bas, double Cek)> eksenel, DesignParams p)
    {
        int degisen = 0;
        double dl = EnInceBoyuna(p);
        double det = p.EtriyeCapMm;

        foreach (var k in kesitler)
        {
            if (!eksenel.TryGetValue((k.Story, k.Beam), out var n)) continue;
            if (double.IsNaN(k.BwMm) || double.IsNaN(k.HMm)) continue;
            double oran = Oran(n.Bas, n.Cek, k.BwMm, k.HMm, p.Fck);
            if (oran <= KolonKurallari.KirisEksenelSiniri) continue;

            double basOrani = n.Bas * 1000.0 / (k.BwMm * k.HMm * p.Fck);
            double s = SarilmaAraligi(k.BwMm, k.HMm, dl, p.SarilmaSMm);
            int ash = AshKolSayisi(s, k.BwMm - 2 * p.PaspayiMm, k.BwMm, k.HMm, p.PaspayiMm,
                                   p.Fck, p.Fyk, basOrani, det);

            // 25Ø: cubuklar en elverisli yerde olsa bile gereken kol sayisi
            double net = k.BwMm - 2 * (p.PaspayiMm + det);
            int aKural = (int)Math.Ceiling(net / (KolonKurallari.KolAraligiEtriyeKat * det) - 1e-9) + 1;

            int dikey = Math.Max(ash, aKural);
            double ciroz = Math.Max(0, dikey - DisKol(p));

            var key = (k.Story, k.Beam);
            cirozByBeam.TryGetValue(key, out var eski);
            double onceki = eski.Ciroz ?? 0.0;
            if (ciroz > onceki + 1e-9)
            {
                cirozByBeam[key] = (ciroz, eski.KesitYetersiz);
                degisen++;
            }
        }
        return degisen;
    }

    /// <summary>Dis kapali etriye(ler)in dusey kol sayisi.</summary>
    private static double DisKol(DesignParams p) => p.EtriyeKolSayisi + 2.0 * p.DisEtriyeAdedi;

    private static double EnInceBoyuna(DesignParams p)
    {
        var liste = p.MontajCaplar.Concat(p.AltCaplar).Where(d => d > 0).ToList();
        return liste.Count > 0 ? liste.Min() : KolonKurallari.BoyunaEnKucukCap;
    }

    /// <summary>
    /// TASARIMDAN SONRA: her kiris icin enine duzeni kurar, kolon gibi kiriste yan yuz donatisini
    /// ve oranlari ayarlar, bayraklari yazar. Doner: kolon gibi kiris sayisi.
    /// </summary>
    public static int Uygula(List<DoneRow> done,
        Dictionary<(string, string), (double Bas, double Cek)> eksenel, DesignParams p,
        IReadOnlyList<ForceRow>? kuvvetler = null)
    {
        int kolonGibi = 0;

        // P-M3 talepleri: yalniz kolon gibi olabilecek kirisler icin, eksenel kombinasyonlarindan
        var talep = new Dictionary<(string, string), List<(double Sta, double N, double M)>>();
        var kume = Shear.Capacity.KombinasyonKumesi(p.EksenelKombinasyonu);
        if (kuvvetler != null && kume.Count > 0)
            foreach (var f in kuvvetler)
            {
                if (double.IsNaN(f.P) || double.IsNaN(f.M3) || !kume.Contains(f.OutputCase.Trim())) continue;
                if (!eksenel.TryGetValue((f.Story, f.Beam), out var ek)) continue;
                if (!talep.TryGetValue((f.Story, f.Beam), out var l)) talep[(f.Story, f.Beam)] = l = new();
                l.Add((f.Station, -f.P, f.M3));
            }
        foreach (var r in done)
        {
            if (double.IsNaN(r.BwMm) || double.IsNaN(r.HMm) || double.IsNaN(r.MontajAdet)) continue;

            if (eksenel.TryGetValue(r.Key, out var n))
            {
                r.NBasKN = n.Bas;
                r.NCekKN = n.Cek;
                r.NOrani = Oran(n.Bas, n.Cek, r.BwMm, r.HMm, p.Fck);
                r.KolonGibi = r.NOrani > KolonKurallari.KirisEksenelSiniri;
            }

            if (r.KolonGibi)
            {
                kolonGibi++;
                KolonGibiDuzenle(r, p, talep.TryGetValue(r.Key, out var tl) ? tl : null);
            }
            else
            {
                DikeyKollar(r, p, p.Ayarlar.DikeyKolAralikEnCokMm, 0);
            }
        }
        return kolonGibi;
    }

    /// <summary>
    /// Ilk (dis) siradaki cubuk adedi. Iki siraya cikan donati (kesme/etriye kollari ancak dis
    /// siraya oturur) icin sira kapasitesi kadar; gerisi ikinci sirada.
    /// </summary>
    public static int IlkSiraAdet(double bwMm, DesignParams p, int adet, double capMm)
    {
        int kap = Bars.RowCapacity(bwMm, p.PaspayiMm, p.EtriyeCapMm, capMm, p.YerlesimKurali());
        return kap > 0 && adet > kap ? kap : adet;
    }

    /// <summary>Montaj cubuklarinin x konumlari (mm, sol yuzden) - esit dagitim.</summary>
    public static List<double> CubukX(double bwMm, double pasMm, double etrMm, int adet, double capMm)
    {
        var x = new List<double>();
        if (adet <= 0) return x;
        double x0 = pasMm + etrMm + capMm / 2.0, x1 = bwMm - x0;
        if (adet == 1) { x.Add(bwMm / 2.0); return x; }
        for (int i = 0; i < adet; i++) x.Add(x0 + (x1 - x0) * i / (adet - 1));
        return x;
    }

    /// <summary>
    /// Dusey kollari secer: dis etriyenin iki kolu sabit; aradaki kollar montaj cubuklarinin
    /// ustune konur. Kollar arasi aralik aEnCok'u asmaz (0 = kural yok) ve toplam kol sayisi en
    /// az (dis kol + ciroz) ile ekGerek'in buyugudur. Sonra ic kollar ic kapali etriyelere ve
    /// tek cirozlara ayrilir. Gerekirse CirozAdedi arttirilir.
    /// </summary>
    private static void DikeyKollar(DoneRow r, DesignParams p, double aEnCok, int ekGerek)
    {
        double det = p.EtriyeCapMm;
        int n = IlkSiraAdet(r.BwMm, p, (int)r.MontajAdet, r.MontajCap);
        var x = CubukX(r.BwMm, p.PaspayiMm, det, n, r.MontajCap);
        if (x.Count < 2) return;

        double ciroz = double.IsNaN(r.CirozAdedi) ? 0 : r.CirozAdedi;
        int istenen = Math.Max((int)Math.Round(DisKol(p) + ciroz), ekGerek);
        istenen = Math.Max(istenen, 2);
        // Her kiriste en az bir ic kapali etriye (kullanici, 2026-11-06): 4 kol.
        if (p.Ayarlar.EnAzBirIcEtriye && n >= 4) istenen = Math.Max(istenen, 4);

        var sabit = new List<double> { x[0], x[^1] };
        var ic = KolKonumlari(x, sabit, aEnCok, istenen);
        int toplam = 2 + ic.Count;

        if (toplam < istenen)
            r.Flags = Ekle(r.Flags, $"DUSEY KOL YETMIYOR - {istenen} kol gerekiyor, montajda {n} cubuk var; " +
                                    "adet arttirilmali");

        // Konstruktif kuraldan gelen artis BAYRAK DEGIL (beklenen davranis); kolon gibi kiriste yazilir.
        double yeniCiroz = Math.Max(ciroz, toplam - DisKol(p));
        if (yeniCiroz > ciroz + 1e-9)
        {
            if (r.KolonGibi)
                r.Flags = Ekle(r.Flags, $"DUSEY KOL ARTTI - {Py.F(ciroz, 0)} -> {Py.F(yeniCiroz, 0)} ic kol " +
                                        $"(Ash / kollar arasi en cok {Py.F(aEnCok, 0)} mm)");
            r.CirozAdedi = yeniCiroz;
        }

        r.DikeyKolX = sabit.Concat(ic).OrderBy(v => v).ToList();

        // ic kollar -> ic kapali etriye (komsu cift) + tek ciroz (tekse ortadaki)
        var icSirali = ic.OrderBy(v => v).ToList();
        r.IcEtriyeler = new List<(double, double)>();
        r.DikeyCirozX = new List<double>();
        if (icSirali.Count % 2 == 1)
        {
            int orta = icSirali.Count / 2;
            r.DikeyCirozX.Add(icSirali[orta]);
            icSirali.RemoveAt(orta);
        }
        for (int i = 0; i + 1 < icSirali.Count; i += 2)
        {
            // simetri: ortadan disa dogru eslenir
            r.IcEtriyeler.Add((icSirali[i], icSirali[i + 1]));
        }
    }

    /// <summary>
    /// perde_tbdy.ciroz_konumlari portu, SIMETRIK: sabit kollar arasinda hicbir aralik aEnCok'u
    /// asmayacak ve toplam kol en az istenen olacak sekilde en az sayida cubuk secer. Her secim
    /// aynasiyla birlikte yapilir; tek sayi gerekiyorsa ortadaki cubuk kullanilir.
    ///
    /// 2026-11-06 (B29 80/80): eskiden once tek tek secilip SONRA aynalar ekleniyordu; 5 ic kol
    /// isteyen kesitte 10 ic kol (5 ic etriye) cikiyordu.
    /// </summary>
    public static List<double> KolKonumlari(List<double> cubuklar, List<double> sabit, double aEnCok, int istenen)
    {
        var aday = cubuklar.Where(v => sabit.All(q => Math.Abs(v - q) > 1)).ToList();
        var sec = new List<double>();
        double toplamX = sabit.Max() + sabit.Min();
        double orta = toplamX / 2.0;
        double? merkez = aday.Where(v => Math.Abs(v - orta) < 1).Select(v => (double?)v).FirstOrDefault();

        bool Secili(double v) => sec.Any(q => Math.Abs(q - v) < 1);
        void Ekle(double v)
        {
            if (!Secili(v)) sec.Add(v);
            double ayna = toplamX - v;
            var es = aday.FirstOrDefault(q => Math.Abs(q - ayna) < 1);
            if (aday.Any(q => Math.Abs(q - ayna) < 1) && !Secili(es)) sec.Add(es);
        }
        List<double> Tum() => sabit.Concat(sec).OrderBy(v => v).ToList();

        // (1) aralik
        if (aEnCok > 0)
        {
            bool degisti = true;
            while (degisti)
            {
                degisti = false;
                var tum = Tum();
                for (int i = 0; i + 1 < tum.Count; i++)
                {
                    double a = tum[i], b = tum[i + 1];
                    if (b - a <= aEnCok + 1e-6) continue;
                    var ici = aday.Where(v => v > a + 1 && v < b - 1 && !Secili(v)).ToList();
                    if (ici.Count == 0) continue;
                    // orta araligi tek merkez cubugu kapatiyorsa onu sec (cift degil tek kol)
                    if (merkez is { } m && ici.Any(v => Math.Abs(v - m) < 1) &&
                        m - a <= aEnCok + 1e-6 && b - m <= aEnCok + 1e-6)
                    {
                        Ekle(m);
                    }
                    else
                    {
                        var uygun = ici.Where(v => v - a <= aEnCok + 1e-6).ToList();
                        Ekle(uygun.Count > 0 ? uygun.Max() : ici.Min());
                    }
                    degisti = true;
                    break;
                }
            }
        }

        // (2) sayi: tek eksikse merkez; yoksa en buyuk araligin ortasina en yakin cubuk + aynasi
        while (sabit.Count + sec.Count < istenen)
        {
            int eksik = istenen - sabit.Count - sec.Count;
            if (eksik % 2 == 1 && merkez is { } m && !Secili(m)) { Ekle(m); continue; }

            var tum = Tum();
            var bos = aday.Where(v => !Secili(v)).ToList();
            if (bos.Count == 0) break;
            int en = 0;
            for (int i = 1; i + 1 < tum.Count; i++)
                if (tum[i + 1] - tum[i] > tum[en + 1] - tum[en]) en = i;
            double o = (tum[en] + tum[en + 1]) / 2.0;
            Ekle(bos.OrderBy(v => Math.Abs(v - o)).First());   // aynasi da eklenir
        }
        return sec.OrderBy(v => v).ToList();
    }

    /// <summary>
    /// Kolon gibi kiris: aralik/sarilma boyu, iki yonde Ash, 25Ø, yan yuz donatisi, oranlar.
    /// Ust ve alt donati duzeni (montaj, ilave, alt) AYNEN kalir.
    /// </summary>
    private static void KolonGibiDuzenle(DoneRow r, DesignParams p, List<(double Sta, double N, double M)>? talep)
    {
        double b = r.BwMm, h = r.HMm, c = p.PaspayiMm, det = p.EtriyeCapMm;
        double a = KolonKurallari.KolAraligiEtriyeKat * det;
        double basOrani = (double.IsNaN(r.NBasKN) ? 0 : r.NBasKN) * 1000.0 / (b * h * p.Fck);
        var notlar = new List<string>();

        // --- yan yuz cubugu capi: EGILME capindan (montaj/alt'in incesi) kucuk olmaz, en az Ø14
        // (kullanici, 2026-11-06). Boylece "s <= 6 Ø_boyuna" ince yan cubuk yuzunden 8 cm'e dusmez.
        double dMin = Math.Min(r.MontajCap, r.AltCap);
        double yanTaban = Math.Max(KolonKurallari.BoyunaEnKucukCap, dMin);
        var yanCaplar = p.GovdeCaplar.Concat(p.MontajCaplar).Concat(p.AltCaplar)
                         .Where(d => d >= yanTaban - 1e-9).Distinct().OrderBy(d => d).ToList();
        if (yanCaplar.Count == 0) yanCaplar.Add((int)Math.Ceiling(yanTaban));

        double s = SarilmaAraligi(b, h, Math.Min(dMin, yanCaplar[0]), p.SarilmaSMm);
        double sOrta = Math.Max(s, Math.Floor(Math.Min(Math.Min(b, h) / KolonKurallari.OrtaSBolen,
                                                       Math.Min(KolonKurallari.OrtaSEnCok, p.SMm)) / 5.0) * 5.0);
        double lnMm = double.IsNaN(r.LnM) ? 0 : r.LnM * 1000.0;
        double lc = Math.Max(Math.Max(KolonKurallari.SarilmaBoyKesitKat * Math.Max(b, h),
                                      lnMm / KolonKurallari.SarilmaBoyLnBolen), KolonKurallari.SarilmaBoyEnAzMm);
        // Kiris kurali (2h) da saglanir: ikisinin BUYUGU (kullanici karari, 2026-11-09).
        lc = Math.Max(lc, p.SarilmaKatsayi * h);
        if (lnMm > 0) lc = Math.Min(lc, lnMm / 2.0);

        r.SSarilmaMm = s;
        r.SOrtaMm = sOrta;
        r.SarilmaBoyM = lc / 1000.0;

        // --- dusey kollar: kesme / Ash / 25Ø ---
        int ashDikey = AshKolSayisi(s, b - 2 * c, b, h, c, p.Fck, p.Fyk, basOrani, det);
        DikeyKollar(r, p, a, ashDikey);

        // --- yan yuz: siralar ---
        // yan yuz, ust ve alttaki EN ICTEKI siranin arasinda kalir (ikinci sira montaj/alt ya da
        // mesnette ikinci siraya inen ilave ile cakismasin)
        double yUst = c + det + r.MontajCap / 2.0;
        if (IlkSiraAdet(b, p, (int)r.MontajAdet, r.MontajCap) < r.MontajAdet) yUst += r.MontajCap + 25.0;
        double ilaveCap = Math.Max(Nz(r.IlaveCapI), Nz(r.IlaveCapJ));
        if (r.MesnetUstSira >= 2 && ilaveCap > 0) yUst += (r.MontajCap + ilaveCap) / 2.0 + 25.0;
        double yAlt = h - c - det - r.AltCap / 2.0;
        if (IlkSiraAdet(b, p, (int)r.AltAdet, r.AltCap) < r.AltAdet) yAlt -= r.AltCap + 25.0;
        double aciklik = yAlt - yUst;
        // Kullanici karari (2026-11-06): kolonda govde donatisi da is yapar; ETABS'in egilme cm2'si
        // (eksenel etkisiyle) ust ve altta AYNEN kalir, yan yuze KOLON GIBI hedef aralikla
        // (varsayilan 13 cm) cubuk konur. Egilme donatisi hic azaltilmadigi icin egilme guvende.
        // Yan yuz cubuklari arasi EN AZ 13 cm (kullanici: "13 cm'den daha yakin olmamali"): bu
        // aralikla sigan en cok sira konur. Normal kirisin govde kurali burada gecerli degil.
        double aYan = p.Ayarlar.KolonYanAralikMm > 0 ? p.Ayarlar.KolonYanAralikMm : a;
        int sira = Math.Max(0, (int)Math.Floor(aciklik / aYan + 1e-9) - 1);
        int siraA = Math.Max(0, (int)Math.Ceiling(aciklik / a - 1e-9) - 1);     // 25Ø tutulu aralik
        int ashYatay = AshKolSayisi(s, h - 2 * c, b, h, c, p.Fck, p.Fyk, basOrani, det);
        if (siraA > sira)
            notlar.Add($"yan yuz 13 cm kuraliyla {sira} sira; 25Ø icin {siraA} sira gerekir - aralik ayarini kontrol edin");
        if (ashYatay - 2 > sira)
            notlar.Add($"yatay Ash icin {ashYatay} kol gerekir, {2 + sira} var - etriye capini buyutun");

        // --- oran: aciklikta (ilavesiz) toplam >= %1; capi sonra sirayi arttir ---
        double ac = b * h;
        double ustAlt = r.MontajAdet * Bars.BarArea(r.MontajCap) + r.AltAdet * Bars.BarArea(r.AltCap);
        int yanCap = yanCaplar[0];
        bool Sigiyor(int sr, int d) => sr == 0 || aciklik / (sr + 1) - d >= p.AsgariCubukAraligiMm;
        double Toplam(int sr, int d) => ustAlt + 2 * sr * Bars.BarArea(d);

        if (Toplam(sira, yanCap) < KolonKurallari.RhoEnAz * ac)
        {
            // sira sayisi 13 cm kuraliyla sabit; yalniz CAP buyur
            bool bulundu = false;
            foreach (int d in yanCaplar)
            {
                if (!Sigiyor(sira, d)) continue;
                if (Toplam(sira, d) >= KolonKurallari.RhoEnAz * ac) { yanCap = d; bulundu = true; break; }
            }
            if (!bulundu)
                notlar.Add($"ORAN %{Py.F(100 * Toplam(sira, yanCap) / ac, 2)} < %{Py.F(100 * KolonKurallari.RhoEnAz, 0)} " +
                           "- yan yuzle tamamlanamadi, ust/alt arttirilmali");
        }

        r.GovdeAdet = 2 * sira;
        r.GovdeCap = sira > 0 ? yanCap : r.GovdeCap;
        r.RhoToplam = Toplam(sira, yanCap) / ac;

        // yan yuz cubuklari esit aralikta; yatay ciroz EN AZ sayida: tutulu siralar arasi <= 25Ø
        // ve Ash yatay kol sayisi (ust/alt etriye kollari dahil) saglanir - simetrik secim.
        r.YanSiraY = new List<double>();
        for (int i = 1; i <= sira; i++) r.YanSiraY.Add(yUst + aciklik * i / (sira + 1));
        var tumY = new List<double> { yUst };
        tumY.AddRange(r.YanSiraY);
        tumY.Add(yAlt);
        r.YatayCirozY = KolKonumlari(tumY, new List<double> { yUst, yAlt }, a, ashYatay);

        // --- P-M3 KONTROLU (2026-11-06): kurulan gercek kesit, uclar ve aciklik ---
        // Yetmezse yan yuz capi buyutulur (sira sayisi 13 cm kuraliyla sabit); yine yetmezse bayrak.
        if (talep is { Count: > 0 })
        {
            PMSonuc En(int d)
            {
                double L = talep.Max(t => t.Sta);
                var sonucList = new List<PMSonuc>();
                foreach (var (bolge, filtre) in new (string, Func<double, bool>)[]
                {
                    ("I", x => x <= 0.25 * L), ("orta", x => x > 0.25 * L && x < 0.75 * L), ("J", x => x >= 0.75 * L),
                })
                {
                    var noktalar = talep.Where(t => filtre(t.Sta)).Select(t => (t.N, t.M)).ToList();
                    if (noktalar.Count == 0) continue;
                    sonucList.Add(PMEtkilesim.Kontrol(b, h, KesitCubuklari(r, p, bolge, d), p.Fck, p.Fyk, noktalar, bolge));
                }
                return sonucList.Count == 0 ? default : sonucList.MaxBy(x => x.Oran);
            }

            var pm = En(yanCap);
            if (pm.Oran > 1.0 && sira > 0)
                foreach (int d in yanCaplar.Where(d => d > yanCap))
                {
                    if (!Sigiyor(sira, d)) continue;
                    var dene = En(d);
                    if (dene.Oran <= 1.0) { yanCap = d; pm = dene; notlar.Add($"P-M3 icin yan yuz Ø{d}'e buyutuldu"); break; }
                    pm = dene; yanCap = d;
                }
            r.GovdeCap = sira > 0 ? yanCap : r.GovdeCap;
            r.RhoToplam = Toplam(sira, yanCap) / ac;
            r.PMOran = pm.Oran;
            string pmMetin = $"P-M3 orani {Py.F(pm.Oran, 2)} ({pm.Bolge}: N={Py.F(pm.NKN, 0)} kN, M={Py.F(pm.MKNm, 0)} kNm, Mr={Py.F(pm.MrKNm, 0)} kNm)";
            if (pm.Oran > 1.0)
                r.Flags = Ekle(r.Flags, "P-M3 YETERSIZ - " + pmMetin + " - ust/alt arttirilmali ya da kesit buyutulmeli");
            else
                notlar.Add(pmMetin);
        }

        // mesnette ilave dahil ust sinir
        double ilave = Math.Max(Nz(r.IlaveAdetI) * Bars.BarArea(Nz(r.IlaveCapI)),
                                Nz(r.IlaveAdetJ) * Bars.BarArea(Nz(r.IlaveCapJ)));
        double rhoMesnet = (Toplam(sira, yanCap) + ilave) / ac;
        if (rhoMesnet > KolonKurallari.RhoEnCok)
            notlar.Add($"MESNETTE ORAN %{Py.F(100 * rhoMesnet, 1)} > %{Py.F(100 * KolonKurallari.RhoEnCok, 0)}");

        if (basOrani > KolonKurallari.KolonEksenelSiniri)
            r.Flags = Ekle(r.Flags, $"KESIT YETERSIZ (KOLON) - Nd/(Ac fck) = {Py.F(basOrani, 2)} > " +
                                    $"{Py.F(KolonKurallari.KolonEksenelSiniri, 2)} (TBDY 7.3.1.2)");

        string tur = !double.IsNaN(r.NCekKN) && r.NCekKN > (double.IsNaN(r.NBasKN) ? 0 : r.NBasKN) ? "cekme" : "basinc";
        r.Flags = Ekle(r.Flags,
            $"KOLON GIBI - N/(Ac fck) = {Py.F(r.NOrani, 2)} ({tur}) > {Py.F(KolonKurallari.KirisEksenelSiniri, 2)} " +
            $"(TBDY 7.4.1.2): yan yuz {sira}+{sira} Ø{yanCap}, sarilma Ø{Py.F(det, 0)}/{Py.F(s / 10, 1)} cm " +
            $"boy {Py.F(lc / 10, 0)} cm, orta /{Py.F(sOrta / 10, 1)} cm, dusey kol {r.DikeyKolX.Count}, " +
            $"yatay ciroz {r.YatayCirozY.Count}, oran %{Py.F(100 * r.RhoToplam, 2)}" +
            (notlar.Count > 0 ? "; " + string.Join("; ", notlar) : ""));
    }

    private static double Nz(double v) => double.IsNaN(v) ? 0 : v;

    /// <summary>
    /// Bir bolgenin (I / orta / J) kesitindeki butun cubuklar: montaj (gerekirse iki sira), o ucun
    /// ilavesi (tek siraysa montajla ayni sirada, degilse altinda), alt donati, yan yuz siralari.
    /// </summary>
    public static List<KesitCubugu> KesitCubuklari(DoneRow r, DesignParams p, string bolge, int yanCap)
    {
        double c = p.PaspayiMm, det = p.EtriyeCapMm, b = r.BwMm, h = r.HMm;
        var l = new List<KesitCubugu>();

        int nm = (int)r.MontajAdet, nm1 = IlkSiraAdet(b, p, nm, r.MontajCap);
        double dm = r.MontajCap, y = c + det + dm / 2;
        l.Add(new(y, nm1 * Bars.BarArea(dm)));
        double ySon = y;
        if (nm > nm1) { ySon = y + dm + 25; l.Add(new(ySon, (nm - nm1) * Bars.BarArea(dm))); }

        double ni = bolge == "I" ? Nz(r.IlaveAdetI) : bolge == "J" ? Nz(r.IlaveAdetJ) : 0;
        double di = bolge == "I" ? Nz(r.IlaveCapI) : bolge == "J" ? Nz(r.IlaveCapJ) : 0;
        if (ni > 0 && di > 0)
        {
            bool tek = (double.IsNaN(r.MesnetUstSira) || r.MesnetUstSira <= 1) && nm == nm1;
            l.Add(new(tek ? y : ySon + (dm + di) / 2 + 25, ni * Bars.BarArea(di)));
        }

        int na = double.IsNaN(r.AltAdet) ? nm : (int)r.AltAdet;
        double da = double.IsNaN(r.AltCap) ? dm : r.AltCap;
        int na1 = IlkSiraAdet(b, p, na, da);
        double ya = h - c - det - da / 2;
        l.Add(new(ya, na1 * Bars.BarArea(da)));
        if (na > na1) l.Add(new(ya - da - 25, (na - na1) * Bars.BarArea(da)));

        foreach (double yy in r.YanSiraY) l.Add(new(yy, 2 * Bars.BarArea(yanCap)));
        return l;
    }

    private static string Ekle(string flags, string not)
        => flags.Length == 0 ? not : flags + " | " + not;
}
