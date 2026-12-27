using KirisDone.Core;
using KirisDone.Core.Io;
using KirisDone.Ui;

namespace KirisDone.App;

internal static class Program
{
    /// <summary>
    /// Arayuzsuz kosum: pencereyi kurar (gostermez), ONUN ayarlariyla boru
    /// hattini calistirir ve ciktilari yazar.
    ///
    /// Amaci dogrulama: arayuzun varsayilanlari ve parametre ayristirmasi da
    /// sinanmis olur. Ayri bir "toplu" kopya yazilsaydi arayuzle ayrisabilirdi.
    ///
    ///   KirisDone.exe --toplu &lt;girdi.xlsx&gt; &lt;cikti-klasoru&gt; [kombinasyon]
    /// </summary>
    private static int TopluKosum(string[] args)
    {
        string girdiYolu = args[1];
        string ciktiDizin = args[2];
        string komb = args.Length > 3 ? args[3] : "";

        // 4. arguman verilmezse D'li kombinasyon = dusey kombinasyon
        string dKomb = args.Length > 4 ? args[4] : komb;

        var girdi = new DosyaGirdisi { Yol = girdiYolu };
        using var pencere = new AnaPencere(girdi);
        if (komb.Length > 0) pencere.KombinasyonAyarla(komb, dKomb);

        var (p, acilim, csv) = pencere.AyarlariOku();

        // 5. arguman: surekli ust donati orani (TBDY tabani 0.25). Olcum ve
        // toplu kosum icin; arayuzde kendi kutusu var.
        if (args.Length > 5 &&
            double.TryParse(args[5], System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out double oran))
            p.SurekliUstOran = oran;

        // 6. arguman: cubuklar arasi en az net aralik (mm).
        if (args.Length > 6 &&
            double.TryParse(args[6], System.Globalization.NumberStyles.Float,
                            System.Globalization.CultureInfo.InvariantCulture, out double aralik))
            p.AsgariCubukAraligiMm =
                Math.Max(KirisDone.Core.Design.Bars.MinClearSpacingMm, aralik);

        // 7. arguman: yonetmelik profili ("ts500" ya da "aci"). Verilmezse
        // arayuzun varsayilani (TS 500) gecerli.
        if (args.Length > 7 && args[7].Trim().Length > 0)
        {
            string ad = args[7].Trim().ToLowerInvariant();
            var secilen = KirisDone.Core.Design.Yonetmelik.Hepsi.FirstOrDefault(
                y => y.Ad.ToLowerInvariant().Replace(" ", "").Contains(ad.Replace(" ", "")));
            if (secilen is null)
            {
                Console.Error.WriteLine(
                    $"Yonetmelik '{args[7]}' taninmadi. Secenekler: " +
                    string.Join(", ", KirisDone.Core.Design.Yonetmelik.Hepsi.Select(y => y.Ad)));
                return 2;
            }
            p.Yonetmelik = secilen;
        }

        void Log(string m) => Console.Error.WriteLine(m);

        Log($"Yonetmelik: {p.Yonetmelik.Surum}");

        EtabsTables tablolar = girdi.Yukle(Log);

        // Okuma katmaninin uyarilari arayuzde gosteriliyordu ama toplu
        // kosumda hic yazilmiyordu. Burulma tablosunun varligi/yoklugu
        // buradan bildiriliyor - sessiz gecilmemeli.
        foreach (var u in tablolar.Warnings) Log("UYARI: " + u);

        // "Done duzenle" sekmesinde verilen elle secimler cikti klasorunde
        // durur; bassiz kosum da onlari uygular, yoksa arayuzle toplu kosum
        // ayrisir.
        string ovYolu = Path.Combine(ciktiDizin, KirisDone.Core.Model.DoneOverrideSeti.DosyaAdi);
        p.Override = KirisDone.Core.Model.DoneOverrideSeti.Yukle(ovYolu);
        if (p.Override.Sayi > 0) Log($"{p.Override.Sayi} kiriste elle secim uygulanacak.");

        var sonuc = Pipeline.Calistir(tablolar, p, new HepsiniKabulEt(Log));

        Directory.CreateDirectory(ciktiDizin);
        pencere.CiktilariYazToplu(sonuc, tablolar, ciktiDizin, acilim, csv);

        Console.Error.WriteLine("toplu kosum bitti.");
        return 0;
    }

    /// <summary>
    /// Bagimsiz program girisi.
    ///
    /// Komut satirinda bir dosya verilirse girdi kutusu ve varsayilan cikti
    /// klasoru dolu acilir (Python surumunde de boyleydi). Verilmezse program
    /// eskisi gibi acilir ve dosyayi elle secmeyi bekler.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        ApplicationConfiguration.Initialize();

        if (args.Length >= 3 && args[0] == "--toplu") return TopluKosum(args);

        // Secenek taramasini arayuzsuz kostur - tabloyu konsola yazar.
        //   KirisDone.exe --oyna <girdi.xlsx> [dusey] [D'li]
        if (args.Length >= 2 && args[0] == "--oyna")
        {
            var g = new DosyaGirdisi { Yol = args[1] };
            using var pen = new AnaPencere(g);
            pen.KombinasyonAyarla(args.Length > 2 ? args[2] : "",
                                  args.Length > 3 ? args[3] : null);

            var (pp, _, _) = pen.AyarlariOku();
            var tablolar = g.Yukle(m => { });

            Console.Error.WriteLine("taraniyor...");
            var sec = KirisDone.Core.SecenekTarayici.Tara(tablolar, pp);

            // WinExe stdout'a yazamaz - stderr kullaniliyor.
            Console.Error.WriteLine($"{"Secenek",-30} {"Celik",8} {"Fire",7} {"TOPLAM",8} " +
                                    $"{"Fark",7} {"Uyar",6} {"KesYet",7} {"Fazla",7}");
            foreach (var s in sec)
            {
                if (s.Hata.Length > 0)
                {
                    Console.Error.WriteLine($"{s.Ad,-30} HATA {s.Hata}");
                    continue;
                }
                Console.Error.WriteLine($"{s.Ad,-30} {s.CelikKg / 1000,8:F1} {s.FireKg / 1000,7:F1} " +
                                        $"{s.ToplamKg / 1000,8:F1} {s.FarkKg / 1000,7:F1} " +
                                        $"{s.UyariliKiris,6} {s.KesmeYetersiz,7} {s.FazlalikOrt,7:F3}");
            }
            return 0;
        }

        var girdi = new DosyaGirdisi();

        if (args.Length > 0)
        {
            string yol = args[0].Trim();
            // Var olmayan yol sessizce yok sayilir: arayuz yine de acilsin.
            if (yol.Length > 0 && File.Exists(yol)) girdi.Yol = yol;
        }

        Application.Run(new AnaPencere(girdi));
        return 0;
    }
}
