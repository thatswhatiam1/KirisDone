// SINAMA KOSUCUSU: modeli oku, done uret, BUTUN ciktilari yaz (cokme arar),
// her kirisin sonucunu (boyuna cubuklar, etriye bolgeleri, kesme, enine duzen) JSON'a dok.
//
// Kullanim: Sinama <model.xlsx> <cikti.json>
//   AYAR  = "Alan=deger;..."   Ayarlar sinifi alanlari
//   PARAM = "Alan=deger;..."   DesignParams ozellikleri (Fck, SurekliUstOran, AsgariCubukAraligiMm ...)
//   CIKTI = klasor             Excel / DXF / acilim / CSV / kirdet yazilir
using System.Globalization;
using System.Text.Json;
using KirisDone.Core;
using KirisDone.Core.Design;
using KirisDone.Core.Dxf;
using KirisDone.Core.Excel;
using KirisDone.Core.Io;
using KirisDone.Core.Model;

CultureInfo.DefaultThreadCurrentCulture = CultureInfo.InvariantCulture;
CultureInfo.CurrentCulture = CultureInfo.InvariantCulture;
string girdi = args[0], cikti = args[1];

var p = new DesignParams
{
    PaspayiMm = 25, EtriyeCapMm = 10, AsgariCubukAraligiMm = 50, AzamiCubukAraligiMm = 200,
    IlaveCaplar = new() { 14, 16, 20, 22, 25, 28, 32 }, MontajCaplar = new() { 14, 16, 20, 22, 25, 28, 32 },
    AltCaplar = new() { 14, 16, 20, 22, 25, 28, 32 }, GovdeCaplar = new() { 12, 14, 16, 20 },
    SurekliUstOran = 0.45, DuseyKombinasyon = "UDConS1", KesmeKombinasyonu = "UDConS2;UDConS3",
    EksenelKombinasyonu = "UDConS1;UDConS2;UDConS3",
};

void Ata(object hedef, string metin)
{
    foreach (var kv in metin.Split(';', StringSplitOptions.RemoveEmptyEntries))
    {
        var x = kv.Split('=', 2);
        var tip = hedef.GetType();
        var f = tip.GetField(x[0]); var pr = tip.GetProperty(x[0]);
        if (f == null && pr == null) throw new Exception($"bilinmeyen alan: {x[0]}");
        var t = f?.FieldType ?? pr!.PropertyType;
        object v = t == typeof(bool) ? x[1] == "1"
                 : t.IsEnum ? Enum.Parse(t, x[1])
                 : t == typeof(List<int>) ? x[1].Split(',').Select(int.Parse).ToList()
                 : Convert.ChangeType(x[1], t, CultureInfo.InvariantCulture);
        if (f != null) f.SetValue(hedef, v); else pr!.SetValue(hedef, v);
    }
}
if (Environment.GetEnvironmentVariable("PARAM") is { Length: > 0 } pm) Ata(p, pm);
if (Environment.GetEnvironmentVariable("AYAR") is { Length: > 0 } ay) Ata(p.Ayarlar, ay);

var sonucJson = new Dictionary<string, object?>();
var log = new List<string>();
try
{
    var t = FlexLoader.Load(girdi);
    var sw = System.Diagnostics.Stopwatch.StartNew();
    var s = Pipeline.Calistir(t, p, new HepsiniKabulEt(log.Add));
    sonucJson["sure_s"] = sw.Elapsed.TotalSeconds;

    // --- ciktilar: cokme ara ---
    var ciktiHata = new List<string>();
    if (Environment.GetEnvironmentVariable("CIKTI") is { Length: > 0 } dir)
    {
        Directory.CreateDirectory(dir);
        void Dene(string ad, Action a) { try { a(); } catch (Exception ex) { ciktiHata.Add($"{ad}: {ex.GetType().Name}: {ex.Message} @ {ex.StackTrace?.Split('\n').FirstOrDefault()?.Trim()}"); } }
        Dene("dxf", () => DxfOut.WriteStoryDxfs(s.Done, s.Supports, dir, s.Params));
        Dene("acilim", () => Elevation.WriteStoryElevations(s.Done, s.Params, dir, s.Derinlikler, s.Mesnetler));
        Dene("csv", () => CsvOut.Yaz(Path.Combine(dir, "csv"), s.Done, s.Params, s.Derinlikler));
        Dene("kesmeDetay", () => { if (s.KesmeDetay != null) CsvOut.YazKesmeDetay(Path.Combine(dir, "kesme.csv"), s.KesmeDetay); });
        Dene("kirdet", () =>
        {
            var katlar = s.Done.Select(r => r.Story).Distinct().ToList();
            KirdetOut.Yaz(Path.Combine(dir, "kirdet"), s.Done, s.Params, KirdetAyarlari.Varsayilan(t, katlar), s.Derinlikler, s.Mesnetler, _ => { });
        });
        Dene("excel", () => ExcelOut.Yaz(Path.Combine(dir, "done-listesi.xlsx"), s.Done, s.Kapasite, s.KesmeOzet, s.KesmeProps,
            ExcelOut.ParametreSayfasi(s.Params, t.Forces != null), t.FrameAssignments, s.Params));
        Dene("excel2", () => ExcelOut.YazCiktilar(Path.Combine(dir, "ciktilar.xlsx"), s.Done, s.Params));
    }
    sonucJson["cikti_hata"] = ciktiHata;

    // --- kiris basina sonuc ---
    var kesme = (s.KesmeOzet ?? new()).GroupBy(k => (k.Story, k.Beam)).ToDictionary(g => g.Key, g => g.ToList());
    var kap = (s.Kapasite ?? new()).ToDictionary(k => (k.Story, k.Beam), k => k);
    var etriye = new Dictionary<(string, string), List<object>>();
    var diziNo = new Dictionary<(string, string), int>();
    var diziler = new List<object>();
    int di = 0;
    foreach (var d in BarLayout.KirisDizileri(s.Done))
    {
        di++;
        foreach (var a in d.Aciklik) diziNo[a.Row.Key] = di;
        var ad = d.Aciklik.ToDictionary(a => a.Row.Beam, a => a.Row.Key);
        var cl = new List<object>();
        try
        {
            foreach (var c in BarLayout.Cubuklar(d, s.Params, s.Derinlikler))
                cl.Add(new { c.Rol, c.Adet, c.Cap, c.XBas, c.XSon, c.Sira, c.Grup, c.KancaBas, c.KancaSon, c.AciklikAd, c.Parca, c.ParcaSayisi });
            foreach (var e in BarLayout.EtriyeBolgeleri(d, s.Params))
            {
                var anahtar = ad.TryGetValue(e.AciklikAd, out var k) ? k : (d.Story, "?" + e.AciklikAd);
                if (!etriye.ContainsKey(anahtar)) etriye[anahtar] = new();
                etriye[anahtar].Add(new { e.Bolge, e.XBas, e.XSon, e.Cap, e.AralikMm, e.Ciroz, e.Adet, e.DikeyCiroz, e.YatayCiroz, IcEtriye = e.IcEtriyeEnMm.Count, e.Duzenli });
            }
        }
        catch (Exception ex) { ciktiHata.Add($"dizi {d.Ad}: {ex.GetType().Name}: {ex.Message}"); }
        diziler.Add(new
        {
            No = di, d.Story, d.Ad,
            Aciklik = d.Aciklik.Select(a => new { a.Row.Beam, a.Ters, a.La, a.Ln, a.X0, a.X1 }).ToList(),
            Cubuk = cl,
        });
    }
    sonucJson["dizi"] = diziler;

    double N(double x) => double.IsNaN(x) || double.IsInfinity(x) ? -999999 : Math.Round(x, 4);
    var kirisler = new List<object>();
    foreach (var r in s.Done)
    {
        kesme.TryGetValue(r.Key, out var ks);
        kap.TryGetValue(r.Key, out var kp);
        kirisler.Add(new
        {
            r.Story, r.Beam, r.UniqueName, r.Section, bw = N(r.BwMm), h = N(r.HMm), ln = N(r.LnM),
            ciroz = N(r.CirozAdedi), nmin = N(r.NMin),
            ma = N(r.MontajAdet), mc = N(r.MontajCap), ms = N(r.MontajSira),
            aa = N(r.AltAdet), ac = N(r.AltCap), asr = N(r.AltSira),
            ga = N(r.GovdeAdet), gc = N(r.GovdeCap), gGerek = N(r.GovdeGerekCm2),
            iai = N(r.IlaveAdetI), ici = N(r.IlaveCapI), isi = N(r.IlaveSiraI),
            iaj = N(r.IlaveAdetJ), icj = N(r.IlaveCapJ), isj = N(r.IlaveSiraJ),
            msira = N(r.MesnetUstSira),
            asTopI = N(r.AsTopICm2), asTopM = N(r.AsTopMCm2), asTopJ = N(r.AsTopJCm2), asBot = N(r.AsBotMaxCm2),
            burUst = N(r.BurulmaUstCm2), burAlt = N(r.BurulmaAltCm2),
            montajGerek = N(r.MontajGerekCm2), altGerek = N(r.AltGerekCm2),
            r.TaliKiris, r.KisaKiris, r.DerinKiris, r.UcTipiI, r.UcTipiJ, r.Konsol,
            nBas = N(r.NBasKN), nCek = N(r.NCekKN), nOran = N(r.NOrani), r.KolonGibi,
            sSar = N(r.SSarilmaMm), sOrta = N(r.SOrtaMm), sarBoy = N(r.SarilmaBoyM),
            kolX = r.DikeyKolX, ic = r.IcEtriyeler.Select(e => new[] { e.X0, e.X1 }).ToList(), dCiroz = r.DikeyCirozX,
            yanY = r.YanSiraY, yatayY = r.YatayCirozY, pm = N(r.PMOran), rho = N(r.RhoToplam),
            r.Flags,
            dizi = diziNo.TryGetValue(r.Key, out var dn) ? dn : 0,
            etriye = etriye.TryGetValue(r.Key, out var el) ? el : new(),
            kesme = ks?.Select(k => new { k.Zone, k.PhiMm, k.SMm, k.EtriyeKolSayisi, Kol = k.V2KolEfektif, Ve = k.V2VeKN, Vr = k.V2VrKN, Vmax = k.V2VmaxKN, Vc = k.V2VcKN, Vw = k.V2VwKN, k.V2Durum, k.Durum, k.V2SLimitMm, AwS = k.V2AwS, AwSMin = k.V2AwSMin, k.GovdeOk, k.GevrekFlag }).ToList(),
            kap = kp == null ? null : new { Ve = N(kp.VeTasarimKN), Vr = N(kp.VrSaglananKN), kp.KesmeYeterli, kp.KapasiteFlag, Mp = N(kp.MpToplamKNm), Vdy = N(kp.VdyKN) },
        });
    }
    sonucJson["kiris"] = kirisler;
    sonucJson["hata"] = null;
}
catch (Exception ex)
{
    sonucJson["hata"] = $"{ex.GetType().Name}: {ex.Message}\n{ex.StackTrace}";
}
sonucJson["log"] = log;
File.WriteAllText(cikti, JsonSerializer.Serialize(sonucJson, new JsonSerializerOptions { IncludeFields = true }));
Console.WriteLine(sonucJson["hata"] == null ? $"ok {((List<object>)sonucJson["kiris"]!).Count} kiris" : "HATA " + sonucJson["hata"]);
