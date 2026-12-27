using System.Reflection;
using System.Runtime.CompilerServices;
using KirisDone.Core;
using KirisDone.Core.Io;
using KirisDone.Ui;

namespace EtabsToplu;

/// <summary>
/// Bassiz ETABS + KirisDone kosumu.
///
///   EtabsToplu.exe &lt;model.e2k|.edb&gt; &lt;cikti-klasoru&gt; &lt;dusey-komb&gt; &lt;D'li-komb&gt; [--goster] [--analiz-yok]
///
/// Sira (bir insanin yaptigi gibi): ETABS'i baslat -> modeli ac -> (e2k ise) .edb olarak cikti
/// klasorune kaydet -> analiz -> betonarme tasarim -> KirisDone penceresini eklentinin girdisiyle
/// (acik model) kur, kullanicinin SON profilini uygula, ciktilari yaz -> ETABS'i kapat.
/// --goster verilirse ETABS penceresi gorunur.
/// </summary>
internal static class Program
{
    private static string EtabsKlasoru = @"C:\Program Files\Computers and Structures\ETABS 23";

    [STAThread]
    private static int Main(string[] args)
    {
        if (args.Length < 4)
        {
            Console.Error.WriteLine("kullanim: EtabsToplu <model.e2k|.edb> <cikti> <dusey-komb> <D'li-komb> [--goster]");
            return 2;
        }
        // CSiAPIv1 ETABS'in kendi klasorunden yuklenir (ciktiya kopyalanmaz - eklentiyle ayni kural)
        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
        {
            string ad = new AssemblyName(e.Name).Name ?? "";
            string yol = Path.Combine(EtabsKlasoru, ad + ".dll");
            return File.Exists(yol) ? Assembly.LoadFrom(yol) : null;
        };
        ApplicationConfiguration.Initialize();
        try { return Kos(args); }
        catch (Exception ex)
        {
            Console.Error.WriteLine("HATA: " + ex);
            return 1;
        }
    }

    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Kos(string[] args)
    {
        string model = Path.GetFullPath(args[0]);
        string cikti = Path.GetFullPath(args[1]);
        string dusey = args[2], dKomb = args[3];
        bool goster = args.Contains("--goster");
        bool analizYok = args.Contains("--analiz-yok");   // .edb zaten cozulmus/tasarlanmissa yalniz KirisDone
        Directory.CreateDirectory(cikti);
        void Log(string m) => Console.Error.WriteLine(m);

        CSiAPIv1.cHelper helper = new CSiAPIv1.Helper();
        var etabs = helper.CreateObjectProgID("CSI.ETABS.API.ETABSObject");
        int ret = etabs.ApplicationStart();
        if (ret != 0) throw new Exception("ETABS baslatilamadi: " + ret);
        try
        {
            if (!goster) etabs.Hide();
            var m = etabs.SapModel;
            Kontrol(m.InitializeNewModel(), "InitializeNewModel");
            Log("model aciliyor: " + model);
            Kontrol(m.File.OpenFile(model), "OpenFile");
            if (!model.EndsWith(".edb", StringComparison.OrdinalIgnoreCase))
            {
                string edb = Path.Combine(cikti, Path.GetFileNameWithoutExtension(model) + ".edb");
                Kontrol(m.File.Save(edb), "Save " + edb);
                Log("kaydedildi: " + edb);
            }
            if (args.Contains("--duvar"))
            {
                foreach (string tk in new[] { "Wall Object Connectivity", "Floor Object Connectivity" })
                {
                    try
                    {
                        string[] fk = Array.Empty<string>(), inc = Array.Empty<string>(), veri = Array.Empty<string>();
                        int sur = 0, n = 0;
                        int r = m.DatabaseTables.GetTableForDisplayArray(tk, ref fk, "All", ref sur, ref inc, ref n, ref veri);
                        Log($"  [{tk}] ret {r} kayit {n}: {string.Join(", ", inc ?? Array.Empty<string>())}");
                        if (n > 0) Log("     ilk: " + string.Join(" | ", veri.Take(inc!.Length)));
                    }
                    catch (Exception ex) { Log($"  [{tk}] HATA {ex.Message}"); }
                }
                return 0;
            }
            if (args.Contains("--tablolar"))
            {
                int adet = 0; string[] k = Array.Empty<string>(), adlar = Array.Empty<string>(); int[] tur = Array.Empty<int>();
                m.DatabaseTables.GetAvailableTables(ref adet, ref k, ref adlar, ref tur);
                for (int i = 0; i < adet; i++)
                    if (k[i].Contains("Connectivity") || k[i].Contains("Wall") || k[i].Contains("Pier") || k[i].Contains("Area"))
                    {
                        string[] fk = Array.Empty<string>(), inc = Array.Empty<string>(), veri = Array.Empty<string>();
                        int sur = 0, n = 0;
                        int r = m.DatabaseTables.GetTableForDisplayArray(k[i], ref fk, "All", ref sur, ref inc, ref n, ref veri);
                        Log($"  [{k[i]}] kayit {n}: {string.Join(", ", inc ?? Array.Empty<string>())}");
                        if (n > 0 && veri.Length >= inc!.Length) Log("     ilk: " + string.Join(" | ", veri.Take(inc.Length)));
                    }
                return 0;
            }
            if (args.Contains("--deneme"))
            {
                // surecdisi COM'da GetTableForDisplayArray parametre bicimleri
                foreach (var (ad, alan) in new (string, string[]?)[] { ("bos dizi", Array.Empty<string>()), ("tek bos", new[] { "" }), ("null", null) })
                {
                    string[] fk = alan!, inc = Array.Empty<string>(), veri = Array.Empty<string>();
                    int surum = 0, n = 0;
                    try
                    {
                        int r = m.DatabaseTables.GetTableForDisplayArray("Story Definitions", ref fk, "All", ref surum, ref inc, ref n, ref veri);
                        Log($"  {ad}: ret {r}, kayit {n}, alan {inc?.Length}");
                    }
                    catch (Exception ex) { Log($"  {ad}: HATA {ex.GetType().Name} {ex.Message}"); }
                    try
                    {
                        string csvMetin = "";
                        string[] fk2 = alan!;
                        int r2 = m.DatabaseTables.GetTableForDisplayCSVString("Story Definitions", ref fk2, "All", ref surum, ref csvMetin);
                        Log($"  CSV {ad}: ret {r2}, uzunluk {csvMetin?.Length}");
                    }
                    catch (Exception ex) { Log($"  CSV {ad}: HATA {ex.GetType().Name} {ex.Message}"); }
                }
                return 0;
            }
            var t0 = DateTime.Now;
            if (!analizYok)
            {
                Log("analiz...");
                Kontrol(m.Analyze.RunAnalysis(), "RunAnalysis");
                Log($"analiz bitti ({(DateTime.Now - t0).TotalSeconds:0} sn).");
            }
            Log("betonarme tasarim...");
            Kontrol(m.DesignConcrete.StartDesign(), "DesignConcrete.StartDesign");
            Log($"tasarim bitti ({(DateTime.Now - t0).TotalSeconds:0} sn).");

            // Insanin ETABS'ta "Select Load Cases/Combos" ile yaptigi: cikti icin YALNIZ kullanilan iki
            // kombinasyon secilir. Hepsi seciliyken kuvvet tablosu yuzlerce kombinasyonu tasir ve surecdisi
            // COM'da tasinamiyor (RPC_E_INVALID_PARAMETER).
            string[] bosDurum = Array.Empty<string>();
            Kontrol(m.DatabaseTables.SetLoadCasesSelectedForDisplay(ref bosDurum), "SetLoadCasesSelectedForDisplay");
            var secili = new[] { dusey, dKomb }.Distinct().ToArray();
            Kontrol(m.DatabaseTables.SetLoadCombinationsSelectedForDisplay(ref secili), "SetLoadCombinationsSelectedForDisplay");
            Log("cikti icin secilen kombinasyonlar: " + string.Join(", ", secili));

            // eklentinin yaptigi: acik modelden girdi, kullanicinin son profiliyle pencere
            var girdi = new KirisDonePlugin.ModelGirdisi(m);
            using var pencere = new AnaPencere(girdi);
            pencere.KombinasyonAyarla(dusey, dKomb);
            var (p, acilim, csv) = pencere.AyarlariOku();
            // --adet "50:6|50:8": YALNIZ bu kosum icin adet tablosuna satir ekler (profil dosyasina yazilmaz).
            int ai = Array.IndexOf(args, "--adet");
            if (ai >= 0 && ai + 1 < args.Length)
            {
                foreach (string parca in args[ai + 1].Split('|', StringSplitOptions.RemoveEmptyEntries))
                {
                    var ab = parca.Split(':');
                    p.Ayarlar.MontajAdetleri.Add(new KirisDone.Core.Model.MontajAdetKurali
                    {
                        BwCm = double.Parse(ab[0], System.Globalization.CultureInfo.InvariantCulture),
                        Adet = int.Parse(ab[1]),
                    });
                }
                p.Ayarlar.MontajTabaniAcik = true;
                Log("adet tablosu (bu kosum): " + string.Join(" | ",
                    p.Ayarlar.MontajAdetleri.Select(k => $"{k.BwCm}:{k.Adet}")));
            }
            // --puanli: YALNIZ bu kosum icin puanli secim (profile yazilmaz)
            if (args.Contains("--puanli"))
            {
                p.Ayarlar.PuanliSecim = true;
                int pi = Array.IndexOf(args, "--puan-profil");
                if (pi >= 0 && pi + 1 < args.Length) p.Ayarlar.PuanProfili = args[pi + 1];
                Log("puanli secim (bu kosum): " + p.Ayarlar.PuanAgirliklariEtkin());
            }
            Log($"Yonetmelik: {p.Yonetmelik.Surum}; fck={p.Fck} fyk={p.Fyk} paspayi={p.PaspayiMm}");
            EtabsTables tablolar = girdi.Yukle(Log);
            foreach (var u in tablolar.Warnings) Log("UYARI: " + u);
            var sonuc = Pipeline.Calistir(tablolar, p, new HepsiniKabulEt(Log));
            pencere.CiktilariYazToplu(sonuc, tablolar, cikti, acilim, csv);
            Log("KirisDone ciktilari yazildi: " + cikti);
            return 0;
        }
        finally
        {
            etabs.ApplicationExit(false);
        }
    }

    private static void Kontrol(int ret, string cagri)
    {
        if (ret != 0) throw new Exception($"ETABS API: {cagri} -> {ret}");
    }
}
