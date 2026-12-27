using System.Globalization;
using System.Text;
using KirisDone.Core;
using KirisDone.Core.Design;
using KirisDone.Core.Dxf;
using KirisDone.Core.Excel;
using KirisDone.Core.Io;
using KirisDone.Core.Model;
using KirisDone.Core.Shear;

// Kullanim:
//   OkumaSinama oku  <xlsx> [cikti.txt]   -> flex_io portu ciktisi
//   OkumaSinama done <xlsx> [cikti.txt]   -> design portu ciktisi (done satirlari)
//
// Python karsiliklari araclar\flex-karsilastir.py ve araclar\done-karsilastir.py
// tarafindan uretilir ve satir satir diff edilir.

var ci = CultureInfo.InvariantCulture;

string mod = args.Length > 0 ? args[0] : "oku";
string path = args.Length > 1 ? args[1] : @"ornek-girdi.xlsx";
string? ciktiDosyasi = args.Length > 2 ? args[2] : null;

var sb = new StringBuilder();
var saat = System.Diagnostics.Stopwatch.StartNew();

// Bir derlemedeki tipleri listeler - plugin'in ETABS'in aradigi TAM adi
// tasidigini dogrulamak icin. MetadataLoadContext kullanilir: bagimliliklari
// (CSiAPIv1) yuklemeye gerek kalmaz, yalnizca metadata okunur.
if (mod == "tipler")
{
    string klasor = Path.GetDirectoryName(Path.GetFullPath(path))!;

    // CSiAPIv1.dll cikti klasorunde BILEREK yok (ETABS kendi yukler).
    // Yansima icin gecici bir kopyaya konur - urun klasoru kirletilmez.
    string gecici = Path.Combine(Path.GetTempPath(), "kirisdone-yansima");
    if (Directory.Exists(gecici)) Directory.Delete(gecici, true);
    Directory.CreateDirectory(gecici);

    foreach (var f in Directory.GetFiles(klasor, "*.dll"))
        File.Copy(f, Path.Combine(gecici, Path.GetFileName(f)), true);

    string csi = @"C:\Program Files\Computers and Structures\ETABS 23\CSiAPIv1.dll";
    if (File.Exists(csi)) File.Copy(csi, Path.Combine(gecici, "CSiAPIv1.dll"), true);

    var asm = System.Reflection.Assembly.LoadFrom(
        Path.Combine(gecici, Path.GetFileName(path)));

    Console.WriteLine($"derleme: {asm.GetName().Name}");
    foreach (var tip in asm.GetTypes())
    {
        string arayuzler;
        try { arayuzler = string.Join(", ", tip.GetInterfaces().Select(i => i.FullName)); }
        catch { arayuzler = "(cozulemedi)"; }

        Console.WriteLine($"  {tip.FullName}   public={tip.IsPublic}   arayuz=[{arayuzler}]");

        foreach (var m in tip.GetMethods().Where(m => m.Name is "Main" or "Info"))
            Console.WriteLine($"      {m}");
    }
    return;
}

// DXF yazicisinin gecerli dosya urettigini sinar - ETABS girdisi gerekmez.
if (mod == "dxfsina")
{
    var w = new KirisDone.Core.Dxf.DxfWriter();
    w.AddLayer("KIRIS", 7);
    w.AddLayer("DONE_ETIKET", 2);

    w.AddLine(0, 0, 3.5, 1.25, "KIRIS");
    w.AddCircle(1.0, 2.0, 0.06, "KIRIS");
    w.AddLwPolyline(new[] { (0.0, 0.0), (4.0, 0.0), (4.0, 0.4), (0.0, 0.4) }, true, "KIRIS");
    w.AddText("MONTAJ 4%%c16", 2.0, 0.7, 0.2, 19.6538, "DONE_ETIKET",
        KirisDone.Core.Dxf.TextAlign.MiddleCenter);
    w.AddText("KIRIS DONATI DONESI - 1st", 0.3, -4.0, 0.36, 0.0, "DONE_ETIKET",
        KirisDone.Core.Dxf.TextAlign.MiddleLeft);

    w.Save(path);
    Console.Error.WriteLine($"yazildi: {path}");
    return;
}

var tablolar = FlexLoader.Load(path);

if (mod == "oku") Oku(tablolar);
else if (mod == "done") Done(tablolar);
else if (mod == "dizi") Diziler(tablolar);
else if (mod == "kesme") Kesme(tablolar);
else if (mod == "dxf")
{
    // Bu modda ucuncu arguman DOSYA degil KLASOR - metin ciktisi yok,
    // dosyalari dogrudan oraya yaziyoruz.
    DxfUret(tablolar, ciktiDosyasi!);
    Console.Error.WriteLine($"({saat.ElapsedMilliseconds} ms)");
    return;
}
else throw new ArgumentException($"bilinmeyen mod: {mod}");

saat.Stop();

if (ciktiDosyasi != null) File.WriteAllText(ciktiDosyasi, sb.ToString(), new UTF8Encoding(false));
else Console.Out.Write(sb.ToString());

Console.Error.WriteLine($"({saat.ElapsedMilliseconds} ms)");

// ==================================================================

void Oku(EtabsTables t)
{
    W("### SAYILAR");
    W($"flex={t.Flex.Count}");
    W($"sections={t.Sections.Count}");
    W($"beams={t.Beams.Count}");
    W($"points={t.Points.Count}");
    W($"offsets={(t.Offsets == null ? "YOK" : t.Offsets.Count.ToString())}");
    W($"forces={(t.Forces == null ? "YOK" : t.Forces.Count.ToString())}");
    W($"columns={(t.Columns == null ? "YOK" : t.Columns.Count.ToString())}");
    W($"local_axes={(t.LocalAxes == null ? "YOK" : t.LocalAxes.Count.ToString())}");
    W($"areas={(t.Areas == null ? "YOK" : t.Areas.Count.ToString())}");
    W($"area_sections={t.AreaSections.Count}");
    W($"frame_assignments={(t.FrameAssignments == null ? "YOK" : t.FrameAssignments.Rows.Count.ToString())}");
    W("");

    W("### UYARILAR");
    W($"adet={t.Warnings.Count}");
    foreach (var u in t.Warnings) W("W|" + u.Replace("\r", "").Replace("\n", " "));
    W("");

    W("### ORNEK SATIRLAR");
    foreach (var f in t.Flex.Take(5))
        W($"F|{f.Story}|{f.Beam}|{f.Section}|{f.Location}|{R(f.AsTop)}|{R(f.AsBot)}");
    foreach (var b in t.Beams.Take(5))
        W($"B|{b.UniqueName}|{b.Story}|{b.Beam}|{b.UniquePtI}|{b.UniquePtJ}|{R(b.Length)}");
    foreach (var pt in t.Points.Take(5))
        W($"P|{pt.Point}|{pt.Story}|{R(pt.X)}|{R(pt.Y)}");
    foreach (var o in t.Offsets!.Take(5))
        W($"O|{o.Story}|{o.Beam}|{R(o.OffsetI)}|{R(o.OffsetJ)}");
    foreach (var v in t.Forces!.Take(5))
        W($"V|{v.Story}|{v.Beam}|{v.OutputCase}|{R(v.Station)}|{R(v.P)}|{R(v.V2)}|{R(v.V3)}");
    W("");

    W("### TOPLAMLAR");
    W($"flex.AsTop={R(Sum(t.Flex.Select(x => x.AsTop)))}");
    W($"flex.AsBot={R(Sum(t.Flex.Select(x => x.AsBot)))}");
    W($"beams.Length={R(Sum(t.Beams.Select(x => x.Length)))}");
    W($"points.X={R(Sum(t.Points.Select(x => x.X)))}");
    W($"points.Y={R(Sum(t.Points.Select(x => x.Y)))}");
    W($"offsets.I={R(Sum(t.Offsets!.Select(x => x.OffsetI)))}");
    W($"offsets.J={R(Sum(t.Offsets!.Select(x => x.OffsetJ)))}");
    W($"forces.Station={R(Sum(t.Forces!.Select(x => x.Station)))}");
    W($"forces.V2={R(Sum(t.Forces!.Select(x => x.V2)))}");
    W($"forces.V3={R(Sum(t.Forces!.Select(x => x.V3)))}");
    W($"forces.P={R(Sum(t.Forces!.Select(x => x.P)))}");
}

void Done(EtabsTables t)
{
    var p = VarsayilanParams();

    // Kesme girdisi YOK: Element Forces olmayan export'larda program da boyle
    // calisiyor. Kesme portu bitince ayrica bu girdiyle karsilastirilacak.
    var res = DesignRunner.Run(t, p, null);

    W($"### DONE {res.Done.Count}");
    W("### SUTUNLAR Story|Beam|UniqueName|Section|bw|h|ln|ciroz|nmin|m_adet|m_cap|m_sira|" +
      "a_cap|a_sira|g_adet|g_cap|AsTopI|AsTopM|AsTopJ|AsBotMax|m_gerek|a_gerek|g_gerek|" +
      "needI|needJ|ptI|ptJ|xi|yi|xj|yj|kisa|derin|ilaveI|ilaveJ|is_I|is_J|ust_sira|fazlalik|flags");

    foreach (var r in res.Done)
    {
        W(string.Join("|", new[]
        {
            r.Story, r.Beam, r.UniqueName, r.Section,
            R(r.BwMm), R(r.HMm), R(r.LnM), R(r.CirozAdedi), R(r.NMin),
            R(r.MontajAdet), R(r.MontajCap), R(r.MontajSira),
            R(r.AltCap), R(r.AltSira),
            R(r.GovdeAdet), R(r.GovdeCap),
            R(r.AsTopICm2), R(r.AsTopMCm2), R(r.AsTopJCm2), R(r.AsBotMaxCm2),
            R(r.MontajGerekCm2), R(r.AltGerekCm2), R(r.GovdeGerekCm2),
            R(r.NeedIMm2), R(r.NeedJMm2),
            r.UniquePtI, r.UniquePtJ,
            R(r.Xi), R(r.Yi), R(r.Xj), R(r.Yj),
            r.KisaKiris ? "True" : "False", r.DerinKiris ? "True" : "False",
            r.IlaveI, r.IlaveJ, R(r.IlaveSiraI), R(r.IlaveSiraJ),
            R(r.MesnetUstSira), R(r.FazlalikOrani),
            r.Flags,
        }));
    }

    W("");
    W($"### SUPPORTS {res.Supports.Count}");
    foreach (var kv in res.Supports
                 .OrderBy(k => k.Key.Item1, StringComparer.Ordinal)
                 .ThenBy(k => k.Key.Item2, StringComparer.Ordinal)
                 .ThenBy(k => k.Key.Item3))
    {
        var s = kv.Value;
        W($"S|{kv.Key.Item1}|{kv.Key.Item2}|{kv.Key.Item3}|" +
          $"{R(s.X)}|{R(s.Y)}|{I(s.N)}|{I(s.D)}|{I(s.Rows)}|{I(s.TopRows)}|" +
          $"{R(s.Ux)}|{R(s.Uy)}|{R(s.Yon)}|{R(s.Boy)}");
    }

    W("");
    W($"### ONERILER {res.Suggestions.Count}");
    foreach (var (cap, adet, _) in res.Suggestions) W($"G|{cap}|{adet}");

    W("");
    W($"### METRAJ {R(DesignRunner.CelikMetrajKg(res.Done))}");
}

// gui_done.DEFAULT_CHECKED ve App.__init__ varsayilanlari
DesignParams VarsayilanParams()
{
    return new DesignParams
    {
        PaspayiMm = 30,
        EtriyeCapMm = 10,
        DefaultCiroz = 1,
        IlaveCaplar = new List<int> { 16, 20, 25 },
        MontajCaplar = new List<int> { 14, 16 },
        AltCaplar = new List<int> { 16, 20, 25 },
        GovdeCaplar = new List<int> { 12 },
        Fck = 30,
        Fyk = 420,
        SMm = 150,
        EtriyeKolSayisi = 2,
        DisEtriyeAdedi = 0,
        KenetlenmeCap = 40,
        BindirmeCap = 50,
        IlaveOrani = 0.25,
    };
}

void Diziler(EtabsTables t)
{
    var p = VarsayilanParams();
    var res = DesignRunner.Run(t, p, null);

    // gui_done akisi: tasarimdan sonra reconcile_ilave cagriliyor.
    BarLayout.ReconcileIlave(res.Done);

    // reconcile sonrasi ilave sutunlari degismis olabilir - once onu goster
    W("### RECONCILE SONRASI ILAVE");
    foreach (var r in res.Done)
        W($"R|{r.Story}|{r.Beam}|{r.IlaveI}|{r.IlaveJ}|{R(r.IlaveAdetI)}|{R(r.IlaveCapI)}|" +
          $"{R(r.IlaveAdetJ)}|{R(r.IlaveCapJ)}");

    var diziler = BarLayout.KirisDizileri(res.Done);

    W("");
    W($"### DIZILER {diziler.Count}");
    foreach (var d in diziler)
    {
        W($"D|{d.Story}|{d.Ad}|{string.Join(",", d.Kirisler)}|{R(d.Boy)}|" +
          string.Join(",", d.Dugumler.Select(R)));
        foreach (var a in d.Aciklik)
            W($"A|{a.Row.Beam}|{(a.Ters ? "True" : "False")}|{R(a.La)}|{R(a.Ln)}|{R(a.X0)}|{R(a.X1)}");
    }

    W("");
    W("### CUBUKLAR");
    int toplam = 0;
    foreach (var d in diziler)
    {
        var cs = BarLayout.Cubuklar(d, p);
        toplam += cs.Count;
        foreach (var c in cs)
            W($"C|{d.Story}|{d.Ad}|{c.Rol}|{c.Adet}|{c.Cap}|{R(c.XBas)}|{R(c.XSon)}|{R(c.Boy)}|" +
              $"{c.Parca}|{c.ParcaSayisi}|{c.Grup}|{c.KancaBas}|{c.KancaSon}|{c.Sira}|" +
              $"{c.AciklikAd}|{c.Aciklama}");
    }
    W($"### CUBUK TOPLAM {toplam}");

    W("");
    W("### ETRIYE");
    foreach (var d in diziler)
        foreach (var e in BarLayout.EtriyeBolgeleri(d, p))
            W($"E|{d.Story}|{d.Ad}|{e.AciklikAd}|{R(e.XBas)}|{R(e.XSon)}|{e.Cap}|{e.AralikMm}|" +
              $"{e.Ciroz}|{e.Bolge}");

    // --- mesnet geometrisi (supports_io) ---
    // proje-A export'unda Column/Area tablolari YOK; burada sinanan sey
    // "eksik tablo" yolu ve uretilen uyarilar.
    var (mesnetler, uyarilar) = Supports.MesnetleriKur(t);
    var derinlikler = Supports.DugumDerinlikleri(res.Done, mesnetler);

    W("");
    W($"### MESNETLER {mesnetler.Count}");
    W($"### DERINLIKLER {derinlikler.Count}");
    W($"### MESNET UYARI {uyarilar.Count}");
    foreach (var u in uyarilar) W("MU|" + u.Replace("\r", "").Replace("\n", " "));

    foreach (var kv in derinlikler
                 .OrderBy(k => k.Key.Item1, StringComparer.Ordinal)
                 .ThenBy(k => k.Key.Item2, StringComparer.Ordinal)
                 .ThenBy(k => k.Key.Item3, StringComparer.Ordinal)
                 .Take(10))
        W($"DR|{kv.Key.Item1}|{kv.Key.Item2}|{kv.Key.Item3}|{R(kv.Value.Derinlik)}|" +
          $"{kv.Value.Tip}|{kv.Value.Ad}");
}

// gui_done._run_worker'in TAM akisi: kesme -> tasarim -> reconcile ->
// kesme tahkiki -> kapasite. design portu ilk kez KESME GIRDISIYLE sinanmis
// oluyor (onceki karsilastirmalar ciroz_by_beam=None ile yapilmisti).
void Kesme(EtabsTables t)
{
    var p = VarsayilanParams();
    p.DuseyKombinasyon = "UDConS2";   // kullanicinin sectigi kombinasyon

    var merged = Prepare.Run(t);
    var sectionDims = ShearDesign.SectionDimsTable(merged);

    var cirozDf = ShearDesign.DesignCiroz(t.Forces!, sectionDims, p);
    var cirozByBeam = ShearDesign.CirozByBeam(cirozDf);

    W($"### CIROZ {cirozDf.Count}");
    foreach (var c in cirozDf)
        W($"Z|{c.Story}|{c.Beam}|{R(c.V2ZarfKN)}|{R(c.CirozKesme)}|{(c.KesitYetersiz ? "True" : "False")}");

    var res = DesignRunner.Run(t, p, cirozByBeam);
    BarLayout.ReconcileIlave(res.Done);

    var (detail, summary, props) = ShearDesign.CheckShear(t.Forces!, sectionDims, res.Done, p);

    W("");
    W($"### DETAY {detail.Count}");
    // 222 bin satiri tek tek yazmak yerine sutun toplamlari: bir satirda
    // tek deger kaysa toplam tutmaz.
    W($"detay.V2Ve={R(Topla(detail.Select(x => x.V2VeKN)))}");
    W($"detay.V2Vc={R(Topla(detail.Select(x => x.V2VcKN)))}");
    W($"detay.V2Vw={R(Topla(detail.Select(x => x.V2VwKN)))}");
    W($"detay.V2Vr={R(Topla(detail.Select(x => x.V2VrKN)))}");
    W($"detay.V2Vmax={R(Topla(detail.Select(x => x.V2VmaxKN)))}");
    W($"detay.V2SLimit={R(Topla(detail.Select(x => x.V2SLimitMm)))}");
    W($"detay.KolEfektif={R(Topla(detail.Select(x => x.V2KolEfektif)))}");
    W($"detay.Kritiklik={R(Topla(detail.Select(x => x.KritiklikOrani)))}");
    W($"detay.Onerilen={R(Topla(detail.Where(x => !double.IsInfinity(x.OnerilenKolSayisi)).Select(x => x.OnerilenKolSayisi)))}");
    W($"detay.OnerilenInf={detail.Count(x => double.IsInfinity(x.OnerilenKolSayisi))}");
    W($"detay.GEVREK={detail.Count(x => x.Durum == "GEVREK")}");
    W($"detay.AralikOkDegil={detail.Count(x => !x.V2AralikUstSinirOk)}");
    W($"detay.GovdeOkDegil={detail.Count(x => !x.GovdeOk)}");

    W("");
    W($"### OZET {summary.Count}");
    foreach (var r in summary)
        W($"O|{r.Story}|{r.Beam}|{r.Zone}|{R(r.Station)}|{r.OutputCase}|{r.SectionProperty}|" +
          $"{R(r.BwMm)}|{R(r.HMm)}|{R(r.PhiMm)}|{R(r.SMm)}|{R(r.EtriyeKolSayisi)}|" +
          $"{R(r.DisEtriyeAdedi)}|{R(r.CirozAdedi)}|{R(r.V2KolEfektif)}|{R(r.V2)}|" +
          $"{R(r.V2VcKN)}|{R(r.V2VwKN)}|{R(r.V2VrKN)}|{R(r.V2VmaxKN)}|" +
          $"{B(r.V2KapasiteOk)}|{B(r.V2UstSinirOk)}|{B(r.V2AsgariDonatiOk)}|" +
          $"{R(r.V2SLimitMm)}|{B(r.V2AralikUstSinirOk)}|{R(r.OnerilenKolSayisi)}|" +
          $"{R(r.CirozMinGerekli)}|{R(r.GovdeCapMm)}|{R(r.GovdeAdet)}|" +
          $"{R(r.GovdeGerekliMm2)}|{R(r.GovdeVerilenMm2)}|{B(r.GovdeOk)}|" +
          $"{r.Durum}|{R(r.KritiklikOrani)}");

    var vr = Capacity.VrByBeam(summary);
    var uyarilar = ShearDesign.KesmeUyarilari(summary, p.SMm);
    ShearDesign.UyarilariIsle(res.Done, uyarilar);

    W("");
    W($"### KESME UYARI {uyarilar.Count}");
    foreach (var kv in uyarilar
                 .OrderBy(k => k.Key.Item1, StringComparer.Ordinal)
                 .ThenBy(k => k.Key.Item2, StringComparer.Ordinal))
        W($"KU|{kv.Key.Item1}|{kv.Key.Item2}|{string.Join(" ~ ", kv.Value)}");

    var kap = Capacity.KapasiteKontrolu(res.Done, t.Forces, p, p.DuseyKombinasyon, p.MpMr, vr);
    Capacity.FlagleriIsle(res.Done, kap);

    W("");
    W($"### KAPASITE {kap.Count}");
    foreach (var k in kap)
        W($"K|{k.Story}|{k.Beam}|{k.Section}|{R(k.LnM)}|{R(k.MpINeg)}|{R(k.MpIPos)}|" +
          $"{R(k.MpJNeg)}|{R(k.MpJPos)}|{R(k.MpToplamKNm)}|{R(k.VdyKN)}|{R(k.VeKapasiteKN)}|" +
          $"{R(k.VeElastikKN)}|{R(k.VeOrani)}|{k.KapasiteKontrol}|{R(k.VrSaglananKN)}|" +
          $"{k.KesmeYeterli}|{k.KapasiteFlag}");

    W("");
    W("### SON DONE (kesme+kapasite bayraklari islenmis)");
    foreach (var r in res.Done)
        W($"F|{r.Story}|{r.Beam}|{R(r.CirozAdedi)}|{R(r.NMin)}|{R(r.MontajAdet)}|{R(r.MontajCap)}|" +
          $"{R(r.AltCap)}|{R(r.GovdeAdet)}|{R(r.GovdeCap)}|{r.IlaveI}|{r.IlaveJ}|{r.Flags}");

    W("");
    W($"### METRAJ {R(DesignRunner.CelikMetrajKg(res.Done))}");

    static double Topla(IEnumerable<double> xs)
    {
        double s = 0;
        foreach (var x in xs) if (!double.IsNaN(x)) s += x;
        return s;
    }
}

// Tam boru hattini kosup DXF dosyalarini uretir. Ciktilar altin referansla
// araclar\karsilastir.py ile varlik varlik karsilastirilir.
void DxfUret(EtabsTables t, string ciktiKlasoru)
{
    var p0 = VarsayilanParams();
    p0.DuseyKombinasyon = "UDConS2";

    // Altin kosum iki diyalogu da KABUL etmisti (bkz. DURUM.md) - burada da
    // oyle. Ince cap teklifi kabul edilmezse cap listeleri genislemez ve
    // cizim altin referanstan farkli cikar.
    var sonuc = Pipeline.Calistir(t, p0, new HepsiniKabulEt(m => Console.Error.WriteLine(m)));

    // gui_done sirasi: kesme detayi CSV -> plan DXF -> acilim DXF -> CSV'ler
    // -> done-listesi.xlsx -> kiris done ciktilari.xlsx
    if (sonuc.KesmeDetay is { Count: > 0 })
        CsvOut.YazKesmeDetay(Path.Combine(ciktiKlasoru, "kesme-tahkik-detay.csv"),
                             sonuc.KesmeDetay);

    var planlar = DxfOut.WriteStoryDxfs(sonuc.Done, sonuc.Supports, ciktiKlasoru, sonuc.Params);
    var (acilimlar, nDizi) = Elevation.WriteStoryElevations(sonuc.Done, sonuc.Params, ciktiKlasoru);

    CsvOut.Yaz(Path.Combine(ciktiKlasoru, "csv"), sonuc.Done, sonuc.Params);

    ExcelOut.Yaz(Path.Combine(ciktiKlasoru, "done-listesi.xlsx"),
        sonuc.Done, sonuc.Kapasite, sonuc.KesmeOzet, sonuc.KesmeProps,
        ExcelOut.ParametreSayfasi(sonuc.Params, t.Forces != null),
        t.FrameAssignments);

    ExcelOut.YazCiktilar(Path.Combine(ciktiKlasoru, "kiris done ciktilari.xlsx"),
        sonuc.Done, sonuc.Params);

    Console.Error.WriteLine($"{planlar.Count} plan + {acilimlar.Count} acilim DXF, {nDizi} dizi");
}

string B(bool v) => v ? "True" : "False";

void W(string s) => sb.Append(s).Append('\n');

string I(int? v) => v?.ToString(ci) ?? "None";

// Python repr(float) bicimi: tam sayilar ".0" ile biter, us gosteriminde
// kucuk 'e'. Karsilastirmada yanlis alarm cikmasin diye.
string R(double v)
{
    if (double.IsNaN(v)) return "nan";
    if (double.IsPositiveInfinity(v)) return "inf";
    if (double.IsNegativeInfinity(v)) return "-inf";

    string s = v.ToString("R", ci);
    if (s.IndexOf('.') < 0 && s.IndexOf('E') < 0 && s.IndexOf('e') < 0) s += ".0";
    return s.Replace("E+", "e+").Replace("E-", "e-");
}

static double Sum(IEnumerable<double> xs)
{
    double s = 0;
    foreach (var x in xs) if (!double.IsNaN(x)) s += x;
    return s;
}
