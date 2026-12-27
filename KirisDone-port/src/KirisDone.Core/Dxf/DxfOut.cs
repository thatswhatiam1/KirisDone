using System.Text.RegularExpressions;
using KirisDone.Core.Design;
using KirisDone.Core.Model;

namespace KirisDone.Core.Dxf;

/// <summary>
/// Kat bazli DXF done ciktisi (dxf_out.py portu).
///
/// Kirisler gercek plan koordinatlarinda (metre) dikdortgen olarak cizilir;
/// done metinleri kiris dogrultusuna hizalanir. Cap isareti icin CAD standardi
/// %%c kullanilir (AutoCAD'de O-cizgili sembole donusur).
///
/// Kesme tahkikinin AYRINTILI sonuclari bilerek cizime tasinmaz - pafta
/// kalabaliklasmasin diye Excel'de kalir. Cizimde yalnizca fiilen uygulanacak
/// enine donati yazilir.
/// </summary>
public static class DxfOut
{
    public const double TextH = 0.20;          // m
    public const double LabelOffset = 0.15;    // m, kiris kenarindan metne bosluk

    private static readonly (string Ad, int Renk)[] Layers =
    {
        ("KIRIS", 7), ("DONE_ETIKET", 2), ("DONE_MONTAJ", 3), ("DONE_ETRIYE", 30),
        ("DONE_ALT", 4), ("DONE_ILAVE", 6), ("DONE_GOVDE", 5), ("UYARI", 1),
    };

    private static readonly Regex YasakKarakter = new("[\\\\/:*?\"<>|]+", RegexOptions.Compiled);

    internal static string SafeFilename(string name)
    {
        string s = YasakKarakter.Replace(name, "_").Trim();
        return s.Length > 0 ? s : "KAT";
    }

    /// <summary>Her kat icin DONE_&lt;kat&gt;.dxf uretir. Doner: yazilan dosya yollari.</summary>
    public static List<string> WriteStoryDxfs(
        List<DoneRow> done,
        Dictionary<(string Story, string Point, int Cluster), SupportLabel> supports,
        string outDir, DesignParams? p = null)
    {
        Directory.CreateDirectory(outDir);
        var paths = new List<string>();

        // groupby("Story") - anahtarlar SIRALI gezilir
        var byStory = new Dictionary<string, List<DoneRow>>(StringComparer.Ordinal);
        foreach (var r in done)
        {
            if (!byStory.TryGetValue(r.Story, out var liste))
                byStory[r.Story] = liste = new List<DoneRow>();
            liste.Add(r);
        }

        foreach (var story in byStory.Keys.OrderBy(k => k, StringComparer.Ordinal))
        {
            var grp = byStory[story];

            var w = new DxfWriter();
            foreach (var (ad, renk) in Layers) w.AddLayer(ad, renk);

            var bosluklar = KomsuBosluklari(grp);

            // Mesnet ilavesi etiketleri kiris EKSENI uzerine yaziliyor; kimlik
            // etiketi de ayni eksende ve ayni dugumden basliyor. Kimligin
            // nereden baslayacagini bilmek icin once ilave uzanimlari cikarilir.
            var ilaveler = new List<(double X0, double Y0, double X1, double Y1, double H)>();

            foreach (var kv in supports)
                if (kv.Key.Story == story)
                    ilaveler.Add(IlaveKutusu(kv.Value));

            foreach (var r in grp)
            {
                if (double.IsNaN(r.Xi) || double.IsNaN(r.Xj)) continue;
                bosluklar.TryGetValue(r.Beam, out double? bosluk);
                DrawBeam(w, r, p, bosluk, ilaveler);
            }

            foreach (var kv in supports)
            {
                if (kv.Key.Story != story) continue;
                DrawSupport(w, kv.Value);
            }

            DrawLegend(w, grp, story);

            string path = Path.Combine(outDir, $"DONE_{SafeFilename(story)}.dxf");
            w.Save(path);
            paths.Add(path);
        }

        return paths;
    }

    // ==================================================================
    //  lejant
    // ==================================================================

    private static readonly (string Ornek, string Katman, string Aciklama)[] LegendRows =
    {
        ("<id> (30/70)", "DONE_ETIKET", "Kirisin ETABS UniqueName'i ve kesiti"),
        ("", "DONE_ETIKET", "     (genislik/yukseklik, cm). UniqueName modelde"),
        ("", "DONE_ETIKET", "     \"Select by Unique Name\" ile aranabilir."),
        ("MONTAJ 4%%c16", "DONE_MONTAJ", "Ust montaj donatisi - kiris boyunca surekli"),
        ("%%c10/150 (2C)", "DONE_ETRIYE", "Etriye capi/araligi ve ciroz adedi:"),
        ("", "DONE_ETRIYE", "     %%c10 etriye, 150 mm arayla, 2 adet CIROZ ile."),
        ("", "DONE_ETRIYE", "     Ciroz adedi kesme tahkikinden gelir ve boyuna"),
        ("", "DONE_ETRIYE", "     donati adedini belirler (adet >= 2 + ciroz)"),
        ("ILAVE 4%%c20", "DONE_ILAVE", "Mesnet ustu ilave donati - mesnetten kirise dogru"),
        ("", "DONE_ILAVE", "     yazilir, bitisik iki kiris icin ORTAKTIR"),
        ("ILAVE 8%%c20 (2S)", "DONE_ILAVE", "(2S) = ilave tek siraya sigmadi, IKI SIRA"),
        ("ILAVE 8%%c20 (2S)*", "UYARI", "*  = montaj + ilave ayni ust siraya sigmiyor;"),
        ("", "UYARI", "     kesit genisligini veya cap listesini gozden gecirin"),
        ("ALT 4%%c26", "DONE_ALT", "Alt donati - kiris boyunca tek tip"),
        ("ALT 8%%c20 (2 SIRA)", "DONE_ALT", "Tek siraya sigmadi, iki sira duzenlenecek"),
        ("GOVDE 4%%c12", "DONE_GOVDE", "Govde (yan yuzey) donatisi - TOPLAM adet,"),
        ("", "DONE_GOVDE", "     iki yuze esit paylastirilir"),
        ("KISA!", "UYARI", "KISA KIRIS: ln < 4h - TBDY 7.4.1.1(c) govde donatisi arttirildi"),
        ("DERIN?", "UYARI", "DERIN KIRIS OLABILIR: ln < 5d - TS500 Md.8.5 SADECE mesnetlenip"),
        ("", "UYARI", "     karsi yuzunden yuklenen kirislere uygulanir; bu kiris"),
        ("", "UYARI", "     normal yuklu ise done gecerlidir (bkz. done listesi)"),
    };

    private static readonly string[] LegendNotes =
    {
        "Not 1: Caplar mm, kesit boyutlari cm'dir.",
        "Not 2: MONTAJ ve ALT donati ADEDI daima esittir (orn. ust 4%%c16 - alt 4%%c26);",
        "        etriye ve ciroz kancalari ust/altta ayni dusey hizada donati bulur.",
        "Not 3: Adet en az (2 + ciroz adedi) ve HER HALUKARDA en az 4'tur;",
        "        3 adet montaj/alt donatisi kullanilmaz.",
        "Not 4: Ciroz adedi, genislik kurali ile KESME KAPASITESI ihtiyacinin",
        "        (V2 zarfi, TS500 kesme kurallari) buyugudur.",
        "Not 5: Kesme tahkikinin ayrintisi ve kesitin yetersiz kaldigi kirisler",
        "        Excel'in 'Kesme-Ozet' ve 'Uyarilar' sayfalarindadir - PAFTAYI",
        "        UYGULAMADAN ONCE O SAYFALAR KONTROL EDILMELIDIR.",
    };

    private static void DrawLegend(DxfWriter w, List<DoneRow> grp, string story)
    {
        var xs = new List<double>();
        var ys = new List<double>();

        foreach (var r in grp)
        {
            if (!double.IsNaN(r.Xi)) xs.Add(r.Xi);
            if (!double.IsNaN(r.Yi)) ys.Add(r.Yi);
        }
        foreach (var r in grp)
        {
            if (!double.IsNaN(r.Xj)) xs.Add(r.Xj);
            if (!double.IsNaN(r.Yj)) ys.Add(r.Yj);
        }

        if (xs.Count == 0 || ys.Count == 0) return;

        double x0 = xs.Min();
        double y0 = ys.Min() - 4.0;      // planin altina

        double h = TextH * 1.2;
        double dy = h * 2.2;
        const double width = 24.0;
        double height = dy * (1.0 + 1.5 + LegendRows.Length + LegendNotes.Length + 1.0);

        w.AddLwPolyline(new[]
        {
            (x0, y0), (x0 + width, y0), (x0 + width, y0 - height), (x0, y0 - height),
        }, true, "DONE_ETIKET");

        void Txt(string text, string layer, double x, double y, double yukseklik)
            => w.AddText(text, x, y, yukseklik, 0.0, layer, TextAlign.MiddleLeft);

        double yy = y0 - dy;
        Txt($"KIRIS DONATI DONESI - {story}  (KirisDone {KirisDone.Core.Excel.ExcelOut.AppVersion}, {KirisDone.Core.Excel.ExcelOut.PaketTarihi})", "DONE_ETIKET", x0 + 0.3, yy, h * 1.5);
        yy -= dy * 1.5;

        foreach (var (ornek, katman, aciklama) in LegendRows)
        {
            if (ornek.Length > 0) Txt(ornek, katman, x0 + 0.3, yy, h);
            Txt(ornek.Length > 0 ? $": {aciklama}" : aciklama, "DONE_ETIKET", x0 + 5.2, yy, h);
            yy -= dy;
        }

        foreach (var note in LegendNotes)
        {
            Txt(note, "DONE_ETIKET", x0 + 0.3, yy, h);
            yy -= dy;
        }
    }

    // ==================================================================
    //  kiris
    // ==================================================================

    /// <summary>
    /// "%%c10/150 (3C)" - kirisin enine donatisi.
    /// Ciroz adedi cizimde gorunmezse "MONTAJ 6%%c14" neden 6 diye sorulur ve
    /// santiyede ciroz sayisi tahmine kalir.
    /// </summary>
    private static string? EtriyeMetni(DoneRow r, DesignParams? p)
    {
        if (p == null || double.IsNaN(r.CirozAdedi)) return null;

        string txt = $"%%c{(int)p.EtriyeCapMm}/{(int)p.SMm}";
        int ciroz = (int)r.CirozAdedi;
        if (ciroz != 0) txt += $" ({ciroz}C)";
        return txt;
    }

    private static void DrawBeam(DxfWriter w, DoneRow r, DesignParams? p, double? bosluk,
        IReadOnlyList<(double X0, double Y0, double X1, double Y1, double H)>? ilaveler = null)
    {
        double xi = r.Xi, yi = r.Yi, xj = r.Xj, yj = r.Yj;
        double dx = xj - xi, dy = yj - yi;
        double L = Py.Hypot(dx, dy);
        if (L < 1e-6) return;

        double ux = dx / L, uy = dy / L;
        double px = -uy, py = ux;                       // sol dik birim vektor
        double half = !double.IsNaN(r.BwMm) ? (r.BwMm / 1000.0) / 2.0 : 0.15;

        w.AddLwPolyline(new[]
        {
            (xi + px * half, yi + py * half),
            (xj + px * half, yj + py * half),
            (xj - px * half, yj - py * half),
            (xi - px * half, yi - py * half),
        }, true, "KIRIS");

        double angle = Math.Atan2(dy, dx) * 180.0 / Math.PI;
        double side;

        if (angle > 90.0 || angle <= -90.0)
        {
            angle -= angle > 0 ? 180.0 : -180.0;
            side = -1.0;
        }
        else
        {
            side = 1.0;
        }

        double mx = (xi + xj) / 2.0, my = (yi + yj) / 2.0;

        int bwCm = !double.IsNaN(r.BwMm) ? (int)Py.Round(r.BwMm / 10.0, 0) : 0;
        int hCm = !double.IsNaN(r.HMm) ? (int)Py.Round(r.HMm / 10.0, 0) : 0;

        // Kiris kimligi ETABS UniqueName'idir: modelde "Select by Unique
        // Name" ile dogrudan aranabiliyor, boylece paftadan modele
        // donulebiliyor. Label (B103) kat icinde tekrar edebildigi icin
        // tek basina adres degil. UniqueName okunamamissa Label'a dusulur.
        string kimlik = r.GorunenAd(p?.Ayarlar.CizimdeLabel ?? false);

        // Kimlik artik yigina girmiyor: kirisin BASLANGIC ucunda, kirisin
        // uzerinde duruyor. Montaj ve etriye bir satir asagi kaydi.
        string kimlikMetni = $"{kimlik} ({bwCm}/{hCm})";

        // Once tum etiketler toplanir; olcek buna gore belirlenir.
        var etiketler = new List<(string Metin, string Katman, int Satir)>();

        if (!double.IsNaN(r.MontajAdet))
            etiketler.Add(($"MONTAJ {(int)r.MontajAdet}%%c{(int)r.MontajCap}", "DONE_MONTAJ", 1));

        string? etriye = EtriyeMetni(r, p);
        if (etriye != null) etiketler.Add((etriye, "DONE_ETRIYE", 2));

        if (!double.IsNaN(r.AltAdet))
        {
            string sira = !double.IsNaN(r.AltSira) && r.AltSira >= 2 ? " (2S)" : "";
            etiketler.Add(($"ALT {(int)r.AltAdet}%%c{(int)r.AltCap}{sira}", "DONE_ALT", -1));
        }
        else
        {
            etiketler.Add(("ALT DONATI SIGMIYOR!", "UYARI", -1));
        }

        if (r.GovdeAdet > 0 && r.GovdeCap > 0)          // "GOVDE 0%%c0" yazilmasin
            etiketler.Add(($"GOVDE {(int)r.GovdeAdet}%%c{(int)r.GovdeCap}", "DONE_GOVDE", -2));

        var uyari = new List<string>();
        if (r.KisaKiris) uyari.Add("KISA!");
        if (r.DerinKiris) uyari.Add("DERIN?");
        if (uyari.Count > 0) etiketler.Add((string.Join(" ", uyari), "UYARI", 3));

        double olcek = Olcek(L, etiketler.Select(e => e.Metin).Append(kimlikMetni), bosluk, half);
        double yukseklik = TextH * olcek;

        // --- kimlik: kirisin BASLANGIC ucunda, kirisin UZERINDE ---
        //
        // "Baslangic" OKUMA yonune goredir. Aci (-90, 90] araligina
        // normallendigi icin metin her zaman soldan saga ya da asagidan
        // yukari okunur; dolayisiyla baslangic, yatay kirislerde SOL,
        // dusey kirislerde ALT uctur.
        //
        // Eksenin tam uzerine konmuyor, bir tik ASAGI kaydiriliyor:
        // mesnet ilavesi ("ILAVE 6%%c26") eksen uzerine yaziliyor ve ayni
        // dugumden basliyor. Kacis kiris genisligiyle sinirli - yazi
        // kirisin disina tasmasin.
        double kbx = side > 0 ? xi : xj;
        double kby = side > 0 ? yi : yj;
        double tux = ux * side, tuy = uy * side;
        double kacis = Math.Min(yukseklik * KimlikKacisi, half * 0.6);
        double kgen = MetinBoyu(kimlikMetni, yukseklik);

        // Mesnet ilavesi etiketleri de kiris EKSENI uzerinde ve ayni
        // dugumlerden basliyor. Kimlik, uzerine binmeyecegi ilk yere kadar
        // kiris boyunca ITILIR; kirise sigmiyorsa baslangica geri doner
        // (kisa kiriste binme kacinilmaz, hicbir yere sigmaz).
        double taban = EtiketBaslangic * olcek;
        double iceri = taban;

        if (ilaveler is { Count: > 0 })
        {
            bool Carpiyor(double ic, double kc)
            {
                double ax = kbx + tux * ic - side * px * kc;
                double ay = kby + tuy * ic - side * py * kc;
                var kutu = (ax, ay, ax + tux * kgen, ay + tuy * kgen, yukseklik);

                foreach (var ilave in ilaveler)
                    if (Kesisiyor(kutu, ilave)) return true;

                return false;
            }

            double sinir = Math.Max(taban, L - kgen);

            while (iceri <= sinir && Carpiyor(iceri, kacis)) iceri += yukseklik * 0.5;

            // Kiris boyunca itmek yetmedi (kisa kiris): bu sefer ASAGI inilir.
            // Ilave yazisi eksende ortali ve TextH yuksekliginde; kimligin
            // onun bandindan tamamen cikmasi icin gereken kacis bu. Dar
            // kiriste yazi kiris kenarina tasar - binmesinden iyidir.
            if (iceri > sinir)
            {
                iceri = taban;
                double genisKacis = (TextH + yukseklik) / 2.0 + IlaveAcikligi;
                if (Carpiyor(iceri, kacis)) kacis = Math.Max(kacis, genisKacis);
            }
        }

        w.AddText(kimlikMetni,
                  kbx + tux * iceri - side * px * kacis,
                  kby + tuy * iceri - side * py * kacis,
                  yukseklik, angle, "DONE_ETIKET", TextAlign.MiddleLeft);

        foreach (var (metin, katman, satir) in etiketler)
        {
            // satir >0: kirisin ustu (sol dik), <0: alti
            double off = side * (half + LabelOffset * olcek
                                 + Math.Abs(satir) * (yukseklik * 1.6));
            if (satir < 0) off = -off;

            double tx = mx + px * off, ty = my + py * off;
            w.AddText(metin, tx, ty, yukseklik, angle, katman, TextAlign.MiddleCenter);
        }
    }

    // ==================================================================
    //  olcek ve komsu boslugu
    // ==================================================================

    /// <summary>
    /// Etiketin dugumden baslama mesafesi. Dik dogrultudaki kumenin etiketi
    /// kendi ekseninde ilerledigi icin, iki etiketin dugum kosesinde birbirine
    /// degmemesi ancak metin BASLANGICI bu kadar uzaktaysa garanti edilir.
    /// </summary>
    private const double EtiketBaslangic = 0.20;

    /// <summary>
    /// Kimlik etiketinin kiris ekseninden ASAGI kacis miktari (x yazi
    /// yuksekligi). Mesnet ilavesi eksen uzerine yaziliyor; kimlik de
    /// eksende olsaydi ayni dugumde ust uste binerlerdi.
    /// </summary>
    private const double KimlikKacisi = 1.0;

    /// <summary>Kimlik etiketi ile mesnet ilavesi etiketi arasindaki asgari aciklik (m).</summary>
    private const double IlaveAcikligi = 0.15;

    /// <summary>Standart DXF yazi tipinde karakter/yukseklik orani.</summary>
    private const double KarakterGenislik = 0.62;

    /// <summary>
    /// Yazi 1:50 paftada TEXT_H*olcek*1000/50 mm basilir; 0.45 carpani
    /// 1.8 mm'ye denk gelir ve hala okunur. Bunun altina inilmez.
    /// </summary>
    private const double EnKucukOlcek = 0.45;

    /// <summary>Eksenin bir tarafinda en fazla kac etiket satiri var.</summary>
    private const int MaxSatir = 4;

    /// <summary>Metnin yaklasik cizim boyu (m). "%%c" tek karakter sayilir.</summary>
    private static double MetinBoyu(string text, double yukseklik = TextH)
        => KarakterGenislik * yukseklik * text.Replace("%%c", "O").Length;

    /// <summary>
    /// Yazi yuksekligi kucultme carpani - IKI kisittan kucugu:
    /// 1) BOY: etiket kirisin kendisinden uzun olmamali.
    /// 2) BOSLUK: etiket YIGINI en yakin komsu kirise kadarki mesafeye sigmali.
    /// </summary>
    private static double Olcek(double aciklik, IEnumerable<string> metinler,
                                double? bosluk, double half)
    {
        var olcekler = new List<double> { 1.0 };

        double enUzun = 0.0;
        foreach (var t in metinler)
            if (t.Length > 0) enUzun = Math.Max(enUzun, MetinBoyu(t));

        if (enUzun > 0 && aciklik > 0) olcekler.Add(aciklik * 0.92 / enUzun);

        if (bosluk is { } b && b > 0)
        {
            double pay = 0.9 * b - half;
            const double payda = LabelOffset + MaxSatir * TextH * 1.6;
            olcekler.Add(pay / payda);
        }

        return Math.Max(EnKucukOlcek, olcekler.Min());
    }

    /// <summary>
    /// Her kiris icin orta noktasindan en yakin BASKA kirise olan uzaklik.
    /// Etiketler orta nokta etrafinda yiginlandigi icin oradaki bosluk,
    /// etiket yiginin sigabilecegi yeri belirler.
    /// </summary>
    private static Dictionary<string, double?> KomsuBosluklari(List<DoneRow> grp)
    {
        var eksenler = new List<(string Ad, double Xi, double Yi, double Xj, double Yj)>();

        foreach (var r in grp)
        {
            if (double.IsNaN(r.Xi) || double.IsNaN(r.Xj)) continue;
            eksenler.Add((r.Beam, r.Xi, r.Yi, r.Xj, r.Yj));
        }

        static double NoktaDogruParcasi(double px, double py,
                                        double ax, double ay, double bx, double by)
        {
            double vx = bx - ax, vy = by - ay;
            double uzun2 = vx * vx + vy * vy;
            double t = uzun2 == 0 ? 0.0
                : Math.Max(0.0, Math.Min(1.0, ((px - ax) * vx + (py - ay) * vy) / uzun2));
            return Py.Hypot(px - (ax + t * vx), py - (ay + t * vy));
        }

        // Ayni ada sahip iki kiris varsa Python'da SONUNCU kazanir (dict).
        var orta = new Dictionary<string, (double X, double Y)>(StringComparer.Ordinal);
        foreach (var e in eksenler)
            orta[e.Ad] = ((e.Xi + e.Xj) / 2.0, (e.Yi + e.Yj) / 2.0);

        var outp = new Dictionary<string, double?>(StringComparer.Ordinal);

        foreach (var e in eksenler)
        {
            var (mx, my) = orta[e.Ad];
            double enYakin = double.PositiveInfinity;

            foreach (var o in eksenler)
            {
                if (o.Ad == e.Ad) continue;

                // (a) komsu kirisin GOVDESINE olan uzaklik
                enYakin = Math.Min(enYakin, NoktaDogruParcasi(mx, my, o.Xi, o.Yi, o.Xj, o.Yj));

                // (b) komsu kirisin ORTA NOKTASINA olan uzakligin yarisi:
                //     iki kirisin etiket YIGINI orada bulusuyorsa bosluk paylasilir.
                var (ox, oy) = orta[o.Ad];
                enYakin = Math.Min(enYakin, Py.Hypot(mx - ox, my - oy) / 2.0);
            }

            outp[e.Ad] = double.IsInfinity(enYakin) ? null : enYakin;
        }

        return outp;
    }

    // ==================================================================
    //  mesnet ilavesi
    // ==================================================================

    /// <summary>
    /// Mesnet ilavesini KIRISIN EKSENI uzerine, dugumden govdeye dogru yazar.
    /// Kirisin kendi etiketleri eksene DIK otelenmistir; eksenin ustu bostur.
    /// </summary>
    /// <summary>Mesnet ilavesi etiketinin metni ve katmani.</summary>
    private static (string Text, string Layer) IlaveMetni(SupportLabel sup)
    {
        if (sup.N == null) return ("ILAVE SIGMIYOR!", "UYARI");

        string text = $"ILAVE {sup.N}%%c{sup.D}";
        string layer = "DONE_ILAVE";

        if ((sup.Rows ?? 1) >= 2) text += " (2S)";
        if ((sup.TopRows ?? 1) >= 2) { text += "*"; layer = "UYARI"; }

        return (text, layer);
    }

    /// <summary>
    /// Mesnet ilavesi etiketinin kapladigi eksene paralel kutu.
    /// <see cref="DrawSupport"/> ile AYNI yerlesim matematigi - ikisi
    /// ayrisirsa kimlik etiketi yanlis yere kacar.
    /// </summary>
    private static (double X0, double Y0, double X1, double Y1, double H) IlaveKutusu(
        SupportLabel sup)
    {
        var (text, _) = IlaveMetni(sup);
        double yon = sup.Yon != 0.0 ? sup.Yon : 1.0;
        double yari = MetinBoyu(text) / 2.0;
        double off = EtiketBaslangic + yari;

        if (sup.Boy > 0) off = Math.Min(off, Math.Max(yari, sup.Boy - yari - EtiketBaslangic));

        double ux = sup.Ux * yon, uy = sup.Uy * yon;
        double cx = sup.X + ux * off, cy = sup.Y + uy * off;

        return (cx - ux * yari, cy - uy * yari, cx + ux * yari, cy + uy * yari, TextH);
    }

    /// <summary>Iki eksen-hizali metin kutusu kesisiyor mu?</summary>
    private static bool Kesisiyor(
        (double X0, double Y0, double X1, double Y1, double H) a,
        (double X0, double Y0, double X1, double Y1, double H) b)
    {
        double ax0 = Math.Min(a.X0, a.X1), ax1 = Math.Max(a.X0, a.X1);
        double ay0 = Math.Min(a.Y0, a.Y1) - a.H / 2.0, ay1 = Math.Max(a.Y0, a.Y1) + a.H / 2.0;
        double bx0 = Math.Min(b.X0, b.X1), bx1 = Math.Max(b.X0, b.X1);
        double by0 = Math.Min(b.Y0, b.Y1) - b.H / 2.0, by1 = Math.Max(b.Y0, b.Y1) + b.H / 2.0;

        return ax0 < bx1 && bx0 < ax1 && ay0 < by1 && by0 < ay1;
    }

    private static void DrawSupport(DxfWriter w, SupportLabel sup)
    {
        double x = sup.X, y = sup.Y;
        double ux = sup.Ux, uy = sup.Uy;
        double yon = sup.Yon != 0.0 ? sup.Yon : 1.0;

        double angle = Math.Atan2(uy, ux) * 180.0 / Math.PI;
        if (angle > 90.0 || angle <= -90.0) angle -= angle > 0 ? 180.0 : -180.0;

        var (text, layer) = IlaveMetni(sup);

        double yari = MetinBoyu(text) / 2.0;
        double off = EtiketBaslangic + yari;

        // Etiket kirisin karsi ucunu gecmesin (kisa acikliklarda)
        double boy = sup.Boy;
        if (boy > 0) off = Math.Min(off, Math.Max(yari, boy - yari - EtiketBaslangic));

        w.AddText(text, x + ux * yon * off, y + uy * yon * off,
                  TextH, angle, layer, TextAlign.MiddleCenter);
        w.AddCircle(x, y, 0.06, layer);
    }
}
