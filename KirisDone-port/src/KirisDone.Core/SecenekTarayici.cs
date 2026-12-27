using KirisDone.Core.Design;
using KirisDone.Core.Io;
using KirisDone.Core.Model;

namespace KirisDone.Core;

/// <summary>Bir parametre seceneginin olculmus sonucu.</summary>
public sealed class Secenek
{
    public required string Ad { get; init; }
    public required DesignParams Params { get; init; }

    public double CelikKg;
    public double FireKg;
    public double ToplamKg => CelikKg + FireKg;

    public int UyariliKiris;
    public int KesmeYetersiz;
    public double FazlalikOrt;
    public double CapCesidiKatBasi;
    public string Hata = "";

    /// <summary>Taban secenege gore fark (kg). Taban icin 0.</summary>
    public double FarkKg;
}

/// <summary>
/// "Doneler ile oyna" - metraji etkileyen SERBEST parametreleri tarar,
/// sonuclari metraja gore siralar.
///
/// KURALLAR ESNETILMEZ: montaj/alt adet esitligi, n_min >= 4, ilave
/// ortaklastirma, sira sinirlari algoritmanin icinde ve hicbir secenek
/// bunlara dokunmaz. Yalnizca kullanicinin zaten arayuzden verdigi
/// degerler (cap listeleri, etriye araliklari, govde esigi) degistirilir.
///
/// Tek degisken yontemi: her secenek TABANDAN yalnizca BIR seyi degistirir.
/// Boylece "hangi kaldirac ne kadar kazandiriyor" dogrudan okunur; 128
/// kombinasyonu koru korune denemekten hem daha hizli hem daha ogretici.
/// </summary>
public static class SecenekTarayici
{
    /// <summary>Ince cap diyalogunu KAPATAN karar verici - tarama kendisi zaten cap deniyor.</summary>
    private sealed class TaramaKararlari : IKararlar
    {
        public bool MontajOnerileriniKabulEt(IReadOnlyList<(int Cap, int Adet, string Neden)> o,
            IReadOnlyList<int> m) => true;

        // Tarama her secenegi OLDUGU GIBI olcmeli; ince cap adimi devreye
        // girerse butun secenekler ayni yere yakinsar ve tablo anlamsizlasir.
        public bool InceCaplariKabulEt(double a, double b, double c,
            IReadOnlyDictionary<string, List<int>> d, int e, int f, int g) => false;

        public string? KombinasyonSec(IReadOnlyList<string> adaylar, string girilen, string amac)
            => null;

        public void Log(string mesaj) { }
    }

    /// <summary>
    /// Tabandan turetilmis secenekleri uretir. Her biri TEK bir sey degistirir.
    /// </summary>
    public static List<(string Ad, DesignParams P)> Secenekler(DesignParams taban)
    {
        var liste = new List<(string, DesignParams)> { ("TABAN (su anki secim)", taban.Clone()) };

        void Ekle(string ad, Action<DesignParams> degistir)
        {
            var p = taban.Clone();
            degistir(p);
            liste.Add((ad, p));
        }

        // --- cap listeleri: en buyuk kaldirac ---
        // Montaj/alt icin Ø12 ONERILMEZ (kullanici karari) - bu yuzden
        // taramada da Ø12'li secenek uretilmiyor. Bkz.
        // Bars.AsgariOnerilenMontajAltCap.
        if (!taban.MontajCaplar.Contains(14))
            Ekle("Montaj'a Ø14 eklendi", p => p.MontajCaplar = Birlestir(p.MontajCaplar, 14));

        if (!taban.AltCaplar.Contains(14))
            Ekle("Alt'a Ø14 eklendi", p => p.AltCaplar = Birlestir(p.AltCaplar, 14));

        if (!taban.AltCaplar.Contains(16))
            Ekle("Alt'a Ø16 eklendi", p => p.AltCaplar = Birlestir(p.AltCaplar, 16));

        if (!taban.IlaveCaplar.Contains(14))
            Ekle("Ilave'ye Ø14 eklendi", p => p.IlaveCaplar = Birlestir(p.IlaveCaplar, 14));

        if (!taban.GovdeCaplar.Contains(14))
            Ekle("Govde'ye Ø14 eklendi", p => p.GovdeCaplar = Birlestir(p.GovdeCaplar, 14));

        Ekle("Montaj+Alt'a Ø14 eklendi", p =>
        {
            p.MontajCaplar = Birlestir(p.MontajCaplar, 14);
            p.AltCaplar = Birlestir(p.AltCaplar, 14);
        });

        // --- etriye araliklari ---
        // 100 mm UYGULAMA ALT SINIRI - altina inen secenek uretilmez
        // (betonun yerlesmesi engellenir, santiyede uygulanamaz).
        Ekle("Sarilma s = 120 mm", p => p.SarilmaSMm = 120);
        Ekle("Orta s = 200 mm", p => p.SMm = 200);
        Ekle("Orta s = 120 mm", p => p.SMm = 120);

        // --- govde esigi ---
        if (taban.GovdeHEsigiMm < 700)
            Ekle("Govde esigi 700 mm", p => p.GovdeHEsigiMm = 700);

        Ekle("Govde donatisi kapali", p => p.GovdeKapali = true);

        // --- standartlastirma ---
        Ekle("Asgari ciroz 0", p => p.DefaultCiroz = 0);

        return liste;
    }

    private static List<int> Birlestir(List<int> mevcut, int yeni)
        => mevcut.Concat(new[] { yeni }).Distinct().OrderBy(x => x).ToList();

    /// <summary>
    /// Butun secenekleri kosturur ve olcer. Paralel calisir; her secenek
    /// kendi params kopyasiyla islendigi icin birbirini etkilemez.
    /// </summary>
    public static List<Secenek> Tara(EtabsTables tables, DesignParams taban,
                                     Action<string>? ilerleme = null)
    {
        var adaylar = Secenekler(taban);
        var sonuc = new Secenek[adaylar.Count];
        int bitti = 0;

        Parallel.For(0, adaylar.Count, i =>
        {
            var (ad, p) = adaylar[i];
            var s = new Secenek { Ad = ad, Params = p };

            try
            {
                var res = Pipeline.Calistir(tables, p, new TaramaKararlari());

                s.CelikKg = DesignRunner.CelikMetrajKg(res.Done);
                s.FireKg = Fire.ToplamKg(Fire.Hesapla(res.Done, p));
                // SADECE kapasite bilgisinden ibaret bayraklar sayilmaz -
                // "Ve kapasite > Ve elastik" hemen her kiriste dogru oldugu
                // icin sayilsaydi sutun 1708'de sabitlenir ve seceneklerin
                // BEDELINI gostermezdi. (Uyarilar sayfasi da ayni suzgeci
                // kullaniyor.)
                s.UyariliKiris = res.Done.Count(
                    r => !Shear.Capacity.SadeceKapasiteBayragi(r.Flags));
                s.KesmeYetersiz = res.Kapasite?.Count(k => k.KesmeYeterli == "NOT OK!") ?? 0;

                var f = res.Done.Where(r => !double.IsNaN(r.FazlalikOrani))
                                .Select(r => r.FazlalikOrani).ToList();
                s.FazlalikOrt = f.Count > 0 ? f.Average() : double.NaN;

                s.CapCesidiKatBasi = res.Done
                    .GroupBy(r => r.Story, StringComparer.Ordinal)
                    .Select(g => g.SelectMany(r => new[] { r.MontajCap, r.AltCap, r.GovdeCap })
                                  .Where(c => !double.IsNaN(c)).Distinct().Count())
                    .DefaultIfEmpty(0).Average();
            }
            catch (Exception ex)
            {
                s.Hata = ex.Message;
            }

            sonuc[i] = s;
            ilerleme?.Invoke($"{Interlocked.Increment(ref bitti)}/{adaylar.Count}");
        });

        // Taban her zaman ilk secenek
        double tabanKg = sonuc[0].Hata.Length == 0 ? sonuc[0].ToplamKg : 0;
        foreach (var s in sonuc) s.FarkKg = s.ToplamKg - tabanKg;

        return sonuc.Where(s => s.Hata.Length == 0)
                    .OrderBy(s => s.ToplamKg)
                    .Concat(sonuc.Where(s => s.Hata.Length > 0))
                    .ToList();
    }
}
