using System.Diagnostics;
using System.Globalization;
using System.Text.Json.Nodes;
using KirisDone.Core;
using KirisDone.Core.Design;
using KirisDone.Core.Io;
using KirisDone.Core.Model;
using KirisDone.Core.Shear;
using KirisDone.Etabs;
using KirisDone.Ui;
using KirisDonePlugin;

namespace KirisDone.Mcp;

/// <summary>
/// MCP araclari. Is mantigi YOK - eklentinin "DONE Uret" akisinin (AnaPencere.CalistirAsync) bassiz
/// hali, App --toplu ve tests/EtabsToplu ile ayni parcalardan kurulur:
///
///   ModelGirdisi (eklenti) -> gizli AnaPencere (son profil, ayar ayristirma) -> KuvvetleriSinirla ->
///   Yukle -> Pipeline.Calistir(HepsiniKabulEt) -> CiktilariYazToplu
///
/// Arayuzdeki iki ONAY penceresi (olagan disi malzeme, DIKKAT uyarilari) burada uretimi DURDURUR ve
/// uyarilari doner; uyarilara_ragmen_devam=true ile gecilir. Sunucu modeli degistirmez.
/// </summary>
internal sealed class Araclar
{
    private readonly EtabsBaglanti _baglanti = new();

    /// <summary>Son basarili kosum - kiris_sorgula / bayraklari_listele bunu okur.</summary>
    private SonKosum? _son;

    private sealed class SonKosum
    {
        public required PipelineSonucu Sonuc;
        public required EtabsTables Tablolar;
        public required string Cikti;
        public required string Model;
        public required DateTime Zaman;
    }

    private delegate JsonNode AracIsi(JsonObject a, Action<string> ilerleme);

    private readonly Dictionary<string, (JsonObject Tanim, AracIsi Is)> _hepsi = new();

    public Araclar()
    {
        Ekle("etabs_durum",
            "Acik ETABS'a baglanir; model dosyasini, analiz/betonarme tasarim durumunu, KirisDone profilindeki " +
            "kombinasyon ve malzeme degerlerini ve onerilen cikti klasorunu bildirir. Uretimden once cagir. " +
            "tablo_tanisi=true butun tablolari okur (buyuk modelde yavas).",
            Sema(("tablo_tanisi", "boolean", "Gereken ETABS tablolarinin her birini okuyup alan eslesmesini raporla (yavas).")),
            EtabsDurum);

        Ekle("kombinasyonlari_listele",
            "Acik modeldeki yuk kombinasyonu adlarini ve profilde secili olanlarin modelde bulunup bulunmadigini verir.",
            Sema(), Kombinasyonlar);

        Ekle("kiris_done_uret",
            "Acik ETABS modelinden kiris donelerini uretir (TBDY 2018 / TS 500 varsayilan): boyuna donati, mesnet " +
            "ilaveleri, ciroz/etriye, kesme ve kapasite kesmesi tahkiki. Ciktilar (done-listesi.xlsx, kiris done " +
            "ciktilari.xlsx, kat DXF'leri, acilim DXF'leri, csv, kirdet) cikti klasorune yazilir; ozet doner. " +
            "Verilmeyen kombinasyon/ayar kullanicinin SON KirisDone profilinden gelir. Ezilen degerler profile yazilmaz.",
            Sema(
                ("dusey_kombinasyon", "string", "Duseyde kullanilan kombinasyon (or. 1.4G+1.6Q). Vc = 0 kararinda deprem payi icin gerekir."),
                ("kesme_kombinasyonu", "string", "D ile artirilmis kesme kombinasyonu/zarfi. Birden cok ad ';' ile."),
                ("eksenel_kombinasyon", "string", "Eksenel kuvvet (kolon gibi kiris, P-M3) kombinasyonu. Bos = kullanilmaz."),
                ("cikti_klasoru", "string", "Ciktilarin yazilacagi klasor. Bos = model dosyasinin yanindaki done-cikti."),
                ("yonetmelik", "string", "ts500 (TS 500 / TBDY) ya da aci (ACI 318-19)."),
                ("fck", "number", "Beton karakteristik basinc dayanimi, MPa (yalniz bu kosum)."),
                ("fyk", "number", "Donati akma dayanimi, MPa (yalniz bu kosum)."),
                ("paspayi_mm", "number", "Paspayi, mm (yalniz bu kosum)."),
                ("puanli_secim", "boolean", "Puanli donati secimi (deneme, varsayilan profildeki)."),
                ("puan_profili", "string", "Puanli secim on ayari: buyuk ya da konut."),
                ("acilim", "boolean", "Kiris acilim DXF'leri uretilsin mi (varsayilan profildeki)."),
                ("csv", "boolean", "Cizim programi CSV'leri uretilsin mi (varsayilan profildeki)."),
                ("elle_secimleri_uygula", "boolean", "Cikti klasorundeki done-elle.csv (Done Duzenle secimleri) uygulansin mi. Varsayilan true."),
                ("uyarilara_ragmen_devam", "boolean", "DIKKAT uyarilari / olagan disi malzeme olsa da uret. Yalniz kullanici onaylarsa true.")),
            DoneUret);

        Ekle("kiris_sorgula",
            "Son kiris_done_uret kosumundan tek bir kirisin done satirini (donatilar, ilaveler, ciroz, gerekli alanlar), " +
            "bayraklarini, kapasite kesmesi ve kesme ozetini verir.",
            Sema(new[] { "kiris" },
                ("kiris", "string", "Kiris etiketi (Label, or. B12) ya da UniqueName."),
                ("kat", "string", "Kat adi (or. Story3). Ayni etiket birden cok katta varsa gerekli.")),
            KirisSorgula);

        Ekle("bayraklari_listele",
            "Son kosumda uyarisi olan kirisleri onem sirasina gore listeler ve uyari turlerini sayar.",
            Sema(
                ("seviye", "string", "kritik (varsayilan), degisiklik, bilgi ya da hepsi. Secilen ve daha onemli olanlar gelir."),
                ("kat", "string", "Yalniz bu kat."),
                ("ara", "string", "Uyari metninde gecen ifade (buyuk/kucuk harf duyarsiz)."),
                ("limit", "integer", "En cok kac kiris (varsayilan 200).")),
            BayraklariListele);
    }

    // =====================================================================================
    //  MCP yuzu
    // =====================================================================================

    public bool Var(string ad) => _hepsi.ContainsKey(ad);

    public JsonArray Tanimlar() => new(_hepsi.Values.Select(v => (JsonNode)v.Tanim.DeepClone()).ToArray());

    public JsonNode Cagir(string ad, JsonObject argumanlar, Action<string> ilerleme)
        => _hepsi[ad].Is(argumanlar, ilerleme);

    private void Ekle(string ad, string aciklama, JsonObject sema, AracIsi isi)
    {
        var tanim = new JsonObject
        {
            ["name"] = ad,
            ["description"] = aciklama,
            ["inputSchema"] = sema,
        };
        if (ad != "kiris_done_uret")
            tanim["annotations"] = new JsonObject { ["readOnlyHint"] = true };
        _hepsi[ad] = (tanim, isi);
    }

    private static JsonObject Sema(params (string Ad, string Tur, string Aciklama)[] alanlar)
        => Sema(Array.Empty<string>(), alanlar);

    private static JsonObject Sema(string[] zorunlu, params (string Ad, string Tur, string Aciklama)[] alanlar)
    {
        var ozellikler = new JsonObject();
        foreach (var a in alanlar)
            ozellikler[a.Ad] = new JsonObject { ["type"] = a.Tur, ["description"] = a.Aciklama };

        var sema = new JsonObject { ["type"] = "object", ["properties"] = ozellikler };
        if (zorunlu.Length > 0) sema["required"] = new JsonArray(zorunlu.Select(z => (JsonNode)z).ToArray());
        return sema;
    }

    // =====================================================================================
    //  etabs_durum
    // =====================================================================================

    private JsonNode EtabsDurum(JsonObject a, Action<string> ilerleme)
    {
        var model = _baglanti.Model();
        var o = new JsonObject();

        string surum = ""; double s = 0;
        try { model.GetVersion(ref surum, ref s); } catch { }
        o["etabs_surumu"] = surum;

        string dosya = ModelDosyasi(model);
        o["model_dosyasi"] = dosya.Length > 0 ? dosya : null;
        if (dosya.Length == 0)
            o["not"] = "Modelde dosya yok (bos ya da kaydedilmemis model).";

        try { o["model_kilitli"] = model.GetModelIsLocked(); } catch { }

        try
        {
            int n = 0; string[] adlar = Array.Empty<string>();
            model.FrameObj.GetNameList(ref n, ref adlar);
            o["cubuk_eleman_sayisi"] = n;
        }
        catch { }

        o["analiz"] = AnalizDurumu(model);

        // Betonarme tasarim yapilmis mi: egilme zarfi tablosu modelde var mi (veri okunmaz, hizli).
        try
        {
            using var kaynak = new CanliTabloKaynagi(model);
            var tablolar = kaynak.MevcutTablolar();
            var egilme = tablolar.Where(t => t.Key.StartsWith("Concrete Beam Flexure Envelope", StringComparison.OrdinalIgnoreCase))
                                 .Select(t => (JsonNode)t.Key).ToArray();
            o["betonarme_tasarim_tablosu"] = egilme.Length > 0 ? new JsonArray(egilme) : null;
            o["betonarme_tasarim_yapilmis"] = egilme.Length > 0;
            o["eleman_kuvvet_tablosu_var"] = tablolar.Any(t => t.Key.StartsWith("Element Forces - Beams", StringComparison.OrdinalIgnoreCase));

            if (a["tablo_tanisi"]?.GetValue<bool>() == true)
            {
                ilerleme("tablolar okunuyor (tani)...");
                o["tablo_tanisi"] = new JsonArray(kaynak.Tani().Select(t => (JsonNode)new JsonObject
                {
                    ["tablo"] = t.Baslik,
                    ["modeldeki_ad"] = t.Anahtar,
                    ["satir"] = t.Satir,
                    ["eslesmeyen_sutunlar"] = new JsonArray(t.EslesmeyenSutunlar.Select(x => (JsonNode)x).ToArray()),
                    ["hata"] = t.Hata.Length > 0 ? t.Hata : null,
                }).ToArray());
            }
        }
        catch (Exception ex)
        {
            o["tablo_listesi_hatasi"] = ex.Message;
        }

        // Profil (gizli pencere kurulur - ayarlari eklentideki gibi okur, modele dokunmaz)
        var girdi = new ModelGirdisi(model);
        using (var pencere = new AnaPencere(girdi))
        {
            var (p, acilim, csv) = pencere.AyarlariOku();
            o["profil"] = ProfilOzeti(p, acilim, csv);
            var komb = girdi.KombinasyonAdlari();
            o["profil_kombinasyonlari_modelde"] = KombinasyonDenetimi(p, komb);
            string? cikti = girdi.VarsayilanCiktiKlasoru();
            o["onerilen_cikti_klasoru"] = cikti;
            if (cikti != null)
            {
                string elle = Path.Combine(cikti, DoneOverrideSeti.DosyaAdi);
                o["elle_secim_dosyasi"] = File.Exists(elle) ? elle : null;
            }
        }

        o["son_kosum"] = _son == null ? null : new JsonObject
        {
            ["zaman"] = _son.Zaman.ToString("yyyy-MM-dd HH:mm:ss"),
            ["model"] = _son.Model,
            ["cikti_klasoru"] = _son.Cikti,
            ["kiris_sayisi"] = _son.Sonuc.Done.Count,
        };

        return o;
    }

    private static JsonObject AnalizDurumu(CSiAPIv1.cSapModel model)
    {
        var o = new JsonObject();
        try
        {
            int n = 0; string[] adlar = Array.Empty<string>(); int[] durum = Array.Empty<int>();
            model.Analyze.GetCaseStatus(ref n, ref adlar, ref durum);
            int bitmis = durum.Take(n).Count(d => d == 4);
            o["yuk_durumu"] = n;
            o["cozulmus"] = bitmis;
            o["yapilmis"] = bitmis > 0;
            var cozulmemis = adlar.Take(n).Where((_, i) => durum[i] != 4).Take(20).Select(x => (JsonNode)x).ToArray();
            if (cozulmemis.Length > 0) o["cozulmemis_ornek"] = new JsonArray(cozulmemis);
        }
        catch (Exception ex)
        {
            o["hata"] = ex.Message;
        }
        return o;
    }

    // =====================================================================================
    //  kombinasyonlari_listele
    // =====================================================================================

    private JsonNode Kombinasyonlar(JsonObject a, Action<string> ilerleme)
    {
        var model = _baglanti.Model();
        var girdi = new ModelGirdisi(model);
        var adlar = girdi.KombinasyonAdlari();

        using var pencere = new AnaPencere(girdi);
        var (p, _, _) = pencere.AyarlariOku();

        return new JsonObject
        {
            ["kombinasyonlar"] = new JsonArray(adlar.Select(x => (JsonNode)x).ToArray()),
            ["profilde"] = KombinasyonDenetimi(p, adlar),
        };
    }

    private static JsonObject KombinasyonDenetimi(DesignParams p, IReadOnlyList<string> modelde)
    {
        JsonObject Bir(string metin)
        {
            var kume = Capacity.KombinasyonKumesi(metin);
            return new JsonObject
            {
                ["deger"] = metin,
                ["modelde_yok"] = new JsonArray(kume.Where(k => !modelde.Contains(k, StringComparer.OrdinalIgnoreCase))
                                                    .Select(k => (JsonNode)k).ToArray()),
            };
        }

        return new JsonObject
        {
            ["dusey"] = Bir(p.DuseyKombinasyon),
            ["kesme"] = Bir(p.KesmeKombinasyonu),
            ["eksenel"] = Bir(p.EksenelKombinasyonu),
        };
    }

    // =====================================================================================
    //  kiris_done_uret
    // =====================================================================================

    private JsonNode DoneUret(JsonObject a, Action<string> ilerleme)
    {
        var saat = Stopwatch.StartNew();
        var gunluk = new List<string>();
        void Log(string m)
        {
            string satir = $"{saat.Elapsed.TotalSeconds,6:0.0} sn  {m}";
            gunluk.Add(satir);
            Console.Error.WriteLine(satir);
            ilerleme(m);
        }

        var model = _baglanti.Model();
        string modelDosyasi = ModelDosyasi(model);
        var girdi = new ModelGirdisi(model);
        using var pencere = new AnaPencere(girdi);

        DesignParams p;
        bool acilim, csv;
        try
        {
            (p, acilim, csv) = pencere.AyarlariOku();
        }
        catch (GirdiYokException ex)
        {
            throw new AracHatasi("KirisDone profilindeki ayarlar gecersiz: " + ex.Message);
        }

        Log($"Profil: {Bos(Profil.SonSecilen, "(adsiz - varsayilan ayarlar)")}");

        // --- ezmeler (yalniz bu kosum) ---
        if (Metin(a, "dusey_kombinasyon") is { } dusey) p.DuseyKombinasyon = dusey;
        if (Metin(a, "kesme_kombinasyonu") is { } kesme) p.KesmeKombinasyonu = kesme;
        if (Metin(a, "eksenel_kombinasyon") is { } eksenel) p.EksenelKombinasyonu = eksenel;
        if (Sayi(a, "fck") is { } fck) p.Fck = fck;
        if (Sayi(a, "fyk") is { } fyk) p.Fyk = fyk;
        if (Sayi(a, "paspayi_mm") is { } pas) p.PaspayiMm = pas;
        if (Mantik(a, "acilim") is { } ac) acilim = ac;
        if (Mantik(a, "csv") is { } cs) csv = cs;
        if (Mantik(a, "puanli_secim") is { } ps) p.Ayarlar.PuanliSecim = ps;
        if (Metin(a, "puan_profili") is { } pp) p.Ayarlar.PuanProfili = pp;

        if (Metin(a, "yonetmelik") is { } yAd)
        {
            string ara = yAd.ToLowerInvariant().Replace(" ", "");
            p.Yonetmelik = Yonetmelik.Hepsi.FirstOrDefault(y => y.Ad.ToLowerInvariant().Replace(" ", "").Contains(ara))
                ?? throw new AracHatasi($"Yonetmelik '{yAd}' taninmadi. Secenekler: " +
                                        string.Join(", ", Yonetmelik.Hepsi.Select(y => y.Ad)));
        }

        bool devam = Mantik(a, "uyarilara_ragmen_devam") == true;

        // --- arayuzdeki malzeme onayi ---
        var supheli = new List<string>();
        if (p.Fyk < 220 || p.Fyk > 600) supheli.Add($"fyk = {Py.G(p.Fyk)} MPa (beklenen 220-600, ornek B420C 420, B500C 500)");
        if (p.Fck < 16 || p.Fck > 90) supheli.Add($"fck = {Py.G(p.Fck)} MPa (beklenen 16-90)");
        if (supheli.Count > 0 && !devam)
            throw new AracHatasi("Malzeme degerleri olagan disi; uretim yapilmadi. Kullaniciya sorun; onaylarsa " +
                                 "uyarilara_ragmen_devam=true ile tekrar cagirin.",
                                 new JsonArray(supheli.Select(x => (JsonNode)x).ToArray()));

        // --- kombinasyonlar modelde mi ---
        var kombAdlari = girdi.KombinasyonAdlari();
        var gerekenKomb = Capacity.KombinasyonKumesi(p.KesmeKombinasyonu)
            .Concat(Capacity.KombinasyonKumesi(p.DuseyKombinasyon))
            .Concat(Capacity.KombinasyonKumesi(p.EksenelKombinasyonu))
            .Distinct(StringComparer.OrdinalIgnoreCase).ToList();

        if (Capacity.KombinasyonKumesi(p.KesmeKombinasyonu).Count == 0)
            throw new AracHatasi("Kesme (D ile artirilmis) kombinasyonu secilmedi; profilde de yok. " +
                                 "kesme_kombinasyonu verin.", new JsonObject { ["modeldeki_kombinasyonlar"] = AdDizisi(kombAdlari) });

        if (kombAdlari.Count > 0)
        {
            var yok = gerekenKomb.Where(k => !kombAdlari.Contains(k, StringComparer.OrdinalIgnoreCase)).ToList();
            if (yok.Count > 0)
                throw new AracHatasi("Su kombinasyonlar modelde yok: " + string.Join(", ", yok),
                                     new JsonObject { ["modeldeki_kombinasyonlar"] = AdDizisi(kombAdlari) });
            girdi.KuvvetleriSinirla(gerekenKomb);
        }

        if (Capacity.KombinasyonKumesi(p.DuseyKombinasyon).Count == 0)
            Log("UYARI: dusey yuk kombinasyonu secilmedi - sarilma bolgelerinin hepsinde Vc = 0 alinir (TBDY 7.4.5.3).");

        // --- cikti klasoru ---
        string cikti = Metin(a, "cikti_klasoru") ?? girdi.VarsayilanCiktiKlasoru()
            ?? throw new AracHatasi("Cikti klasoru belirlenemedi; cikti_klasoru verin.");
        cikti = Path.GetFullPath(cikti);

        Log($"Yonetmelik: {p.Yonetmelik.Surum}; fck={Py.G(p.Fck)} fyk={Py.G(p.Fyk)} paspayi={Py.G(p.PaspayiMm)} mm");
        Log($"Kombinasyonlar: dusey '{p.DuseyKombinasyon}', kesme '{p.KesmeKombinasyonu}', eksenel '{p.EksenelKombinasyonu}'");

        // --- okuma ---
        EtabsTables tablolar;
        try
        {
            tablolar = girdi.Yukle(Log);
        }
        catch (EtabsFileException ex)
        {
            throw new AracHatasi("ETABS tablolari okunamadi: " + ex.Message +
                                 " (betonarme tasarim yapildi mi? etabs_durum tablo_tanisi=true ile bakin)");
        }

        foreach (var u in tablolar.Warnings) Log("UYARI: " + u);

        var kritik = tablolar.Warnings.Where(u => u.StartsWith("DIKKAT")).ToList();
        if (kritik.Count > 0 && !devam)
            throw new AracHatasi("Okumada DIKKAT uyarisi var; uretim yapilmadi, hicbir dosya yazilmadi. Kullaniciya " +
                                 "gosterin; onaylarsa uyarilara_ragmen_devam=true ile tekrar cagirin.",
                                 new JsonArray(kritik.Select(x => (JsonNode)x).ToArray()));

        // --- elle secimler (Done Duzenle) ---
        int elleSayi = 0;
        if (Mantik(a, "elle_secimleri_uygula") != false)
        {
            string ovYolu = Path.Combine(cikti, DoneOverrideSeti.DosyaAdi);
            p.Override = DoneOverrideSeti.Yukle(ovYolu);
            elleSayi = p.Override.Sayi;
            if (elleSayi > 0) Log($"{elleSayi} kiriste elle secim uygulanacak ({ovYolu}).");
        }

        // --- hesap ---
        Log("Hesap basliyor...");
        PipelineSonucu sonuc;
        try
        {
            sonuc = Pipeline.Calistir(tablolar, p, new HepsiniKabulEt(Log));
        }
        catch (InvalidOperationException ex)
        {
            throw new AracHatasi(ex.Message, new JsonObject { ["modeldeki_kombinasyonlar"] = AdDizisi(kombAdlari) });
        }

        // --- ciktilar ---
        Directory.CreateDirectory(cikti);
        Log("Ciktilar yaziliyor: " + cikti);
        pencere.CiktilariYazToplu(sonuc, tablolar, cikti, acilim, csv);

        int isaretli = sonuc.Done.Count(r => (r.Flags ?? "").Contains("ELLE SECILDI"));
        if (elleSayi > 0 && isaretli != elleSayi)
            Log($"DIKKAT: {elleSayi} kiriste secim vardi ama done'ye {isaretli} kiris islendi. Kiris adlari eslesmemis olabilir.");

        Log("TAMAMLANDI.");

        string gunlukYolu = Path.Combine(cikti, "kirisdone-mcp-gunluk.txt");
        try { File.WriteAllLines(gunlukYolu, gunluk); } catch { }

        _son = new SonKosum
        {
            Sonuc = sonuc, Tablolar = tablolar, Cikti = cikti,
            Model = modelDosyasi, Zaman = DateTime.Now,
        };

        var ozet = Ozet(sonuc);
        ozet["model"] = modelDosyasi;
        ozet["profil"] = ProfilOzeti(p, acilim, csv);
        ozet["elle_secim"] = new JsonObject { ["dosyada"] = elleSayi, ["islenen"] = isaretli };
        ozet["okuma_uyarilari"] = AdDizisi(tablolar.Warnings);
        ozet["cikti_klasoru"] = cikti;
        ozet["dosyalar"] = DosyaListesi(cikti);
        ozet["gunluk_dosyasi"] = gunlukYolu;
        ozet["sure_sn"] = Math.Round(saat.Elapsed.TotalSeconds, 1);
        ozet["sorumluluk"] = Sorumluluk;
        return ozet;
    }

    private static JsonObject Ozet(PipelineSonucu s)
    {
        var done = s.Done;
        var o = new JsonObject
        {
            ["kiris_sayisi"] = done.Count,
            ["kat_sayisi"] = done.Select(r => r.Story).Distinct().Count(),
            ["celik_t"] = Math.Round(DesignRunner.CelikMetrajKg(done) / 1000.0, 2),
        };

        o["katlar"] = new JsonArray(done.GroupBy(r => r.Story).Select(g => (JsonNode)new JsonObject
        {
            ["kat"] = g.Key,
            ["kiris"] = g.Count(),
            ["celik_kg"] = Math.Round(DesignRunner.CelikMetrajKg(g.ToList()), 0),
            ["kritik_bayrakli"] = g.Count(r => BayrakOzeti.Ozetle(r.Flags).Any(m => m.Seviye == BayrakSeviye.Kritik)),
        }).ToArray());

        // "bilgi" duzeyi (puanli secim dokumu, kapasite bilgisi ...) sayilmaz - acikken her kiriste vardir.
        o["kritik_ya_da_degisiklik_bayrakli_kiris"] = done.Count(r => BayrakOzeti.Ozetle(r.Flags).Any(m => m.Seviye != BayrakSeviye.Bilgi));
        o["kritik_bayrakli_kiris"] = done.Count(r => BayrakOzeti.Ozetle(r.Flags).Any(m => m.Seviye == BayrakSeviye.Kritik));
        o["kesme_yetersiz"] = s.Kapasite?.Count(k => k.KesmeYeterli == "NOT OK!") ?? 0;
        o["vc_sifir_kiris"] = s.KesmeOzet?.Where(k => k.VcSifir).Select(k => (k.Story, k.Beam)).Distinct().Count();
        o["mesnet_ustu_iki_sira_ve_fazla"] = done.Count(r => r.MesnetUstSira >= 2);
        o["kolon_gibi_kiris"] = done.Count(r => r.KolonGibi);

        o["sik_uyarilar"] = new JsonArray(done
            .SelectMany(r => BayrakOzeti.Ozetle(r.Flags))
            .GroupBy(m => (m.Seviye, m.Kisa))
            .OrderBy(g => g.Key.Seviye).ThenByDescending(g => g.Count())
            .Take(15)
            .Select(g => (JsonNode)new JsonObject
            {
                ["seviye"] = SeviyeAdi(g.Key.Seviye),
                ["uyari"] = g.Key.Kisa,
                ["kiris"] = g.Count(),
            }).ToArray());

        return o;
    }

    // =====================================================================================
    //  kiris_sorgula
    // =====================================================================================

    private JsonNode KirisSorgula(JsonObject a, Action<string> ilerleme)
    {
        var son = _son ?? throw new AracHatasi("Bu oturumda henuz kiris_done_uret calistirilmadi.");
        string kiris = Metin(a, "kiris") ?? throw new AracHatasi("kiris verin (or. B12).");
        string? kat = Metin(a, "kat");

        var adaylar = son.Sonuc.Done.Where(r =>
                (string.Equals(r.Beam, kiris, StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(r.UniqueName, kiris, StringComparison.OrdinalIgnoreCase)) &&
                (kat == null || string.Equals(r.Story, kat, StringComparison.OrdinalIgnoreCase)))
            .ToList();

        if (adaylar.Count == 0)
            throw new AracHatasi($"'{kiris}'" + (kat != null ? $" ({kat})" : "") + " son kosumun done listesinde yok.");

        if (adaylar.Count > 1)
            return new JsonObject
            {
                ["not"] = "Bu ad birden cok katta var; kat verin.",
                ["eslesenler"] = new JsonArray(adaylar.Select(r => (JsonNode)new JsonObject
                {
                    ["kat"] = r.Story, ["kiris"] = r.Beam, ["unique"] = r.UniqueName, ["kesit"] = r.Section,
                }).ToArray()),
            };

        var r = adaylar[0];
        var o = new JsonObject
        {
            ["kosum"] = son.Zaman.ToString("yyyy-MM-dd HH:mm:ss"),
            ["kat"] = r.Story,
            ["kiris"] = r.Beam,
            ["unique"] = r.UniqueName,
            ["kesit"] = r.Section,
            ["ozet"] = $"montaj {Cubuk(r.MontajAdet, r.MontajCap)}, alt {Cubuk(r.AltAdet, r.AltCap)}, " +
                       $"gövde {Cubuk(r.GovdeAdet, r.GovdeCap)}, ilave I {Bos(r.IlaveI, "-")}, ilave J {Bos(r.IlaveJ, "-")}, " +
                       $"çiroz {JsonYaz.Sayi(r.CirozAdedi)?.ToString() ?? "-"}",
            ["bayraklar"] = new JsonArray(BayrakOzeti.Ozetle(r.Flags).Select(m => (JsonNode)new JsonObject
            {
                ["seviye"] = SeviyeAdi(m.Seviye), ["kisa"] = m.Kisa, ["tam"] = m.Tam,
            }).ToArray()),
            ["done_satiri"] = JsonYaz.Nesne(r),
        };

        var kap = son.Sonuc.Kapasite?.FirstOrDefault(k => k.Story == r.Story && k.Beam == r.Beam);
        o["kapasite_kesmesi"] = kap == null ? null : JsonYaz.Nesne(kap);

        var kesme = son.Sonuc.KesmeOzet?.Where(k => k.Story == r.Story && k.Beam == r.Beam).ToList();
        o["kesme_ozet"] = kesme == null ? null : new JsonArray(kesme.Select(k => (JsonNode)JsonYaz.Nesne(k)).ToArray());
        o["sorumluluk"] = Sorumluluk;

        return o;
    }

    // =====================================================================================
    //  bayraklari_listele
    // =====================================================================================

    private JsonNode BayraklariListele(JsonObject a, Action<string> ilerleme)
    {
        var son = _son ?? throw new AracHatasi("Bu oturumda henuz kiris_done_uret calistirilmadi.");

        BayrakSeviye esik = (Metin(a, "seviye") ?? "kritik").ToLowerInvariant() switch
        {
            "kritik" => BayrakSeviye.Kritik,
            "degisiklik" or "değişiklik" => BayrakSeviye.Degisiklik,
            "bilgi" or "hepsi" => BayrakSeviye.Bilgi,
            var x => throw new AracHatasi($"seviye '{x}' taninmadi: kritik, degisiklik, bilgi, hepsi."),
        };
        string? kat = Metin(a, "kat");
        string? ara = Metin(a, "ara");
        int limit = (int)(Sayi(a, "limit") ?? 200);

        var satirlar = new List<(DoneRow R, List<BayrakMaddesi> M)>();
        foreach (var r in son.Sonuc.Done)
        {
            if (kat != null && !string.Equals(r.Story, kat, StringComparison.OrdinalIgnoreCase)) continue;
            var m = BayrakOzeti.Ozetle(r.Flags).Where(x => x.Seviye <= esik)
                .Where(x => ara == null || x.Tam.Contains(ara, StringComparison.OrdinalIgnoreCase)
                                        || x.Kisa.Contains(ara, StringComparison.OrdinalIgnoreCase))
                .ToList();
            if (m.Count > 0) satirlar.Add((r, m));
        }

        var sirali = satirlar.OrderBy(x => x.M.Min(m => m.Seviye)).ThenBy(x => x.R.Story).ThenBy(x => x.R.Beam).ToList();

        return new JsonObject
        {
            ["kosum"] = son.Zaman.ToString("yyyy-MM-dd HH:mm:ss"),
            ["eslesen_kiris"] = sirali.Count,
            ["gosterilen"] = Math.Min(limit, sirali.Count),
            ["uyari_turleri"] = new JsonArray(sirali.SelectMany(x => x.M)
                .GroupBy(m => (m.Seviye, m.Kisa))
                .OrderBy(g => g.Key.Seviye).ThenByDescending(g => g.Count())
                .Select(g => (JsonNode)new JsonObject
                {
                    ["seviye"] = SeviyeAdi(g.Key.Seviye), ["uyari"] = g.Key.Kisa, ["kiris"] = g.Count(),
                }).ToArray()),
            ["kirisler"] = new JsonArray(sirali.Take(limit).Select(x => (JsonNode)new JsonObject
            {
                ["kat"] = x.R.Story,
                ["kiris"] = x.R.Beam,
                ["unique"] = x.R.UniqueName,
                ["kesit"] = x.R.Section,
                ["uyarilar"] = new JsonArray(x.M.Select(m => (JsonNode)$"[{SeviyeAdi(m.Seviye)}] {m.Kisa}").ToArray()),
            }).ToArray()),
        };
    }

    // =====================================================================================
    //  yardimcilar
    // =====================================================================================

    /// <summary>Her uretim ve sorgu yanitina eklenir - istemci sonucu aktarirken gorsun.</summary>
    internal const string Sorumluluk =
        "KirisDone yalnizca bir bilgisayar programidir; muhendislik hizmeti degildir. Ciktilar oneridir ve hata " +
        "icerebilir. Kontrol etme, tasarim ve imza sorumlulugu tamamen projeyi tasarlayan muhendise aittir; " +
        "yazar hicbir sorumluluk kabul etmez.";

    private static JsonObject ProfilOzeti(DesignParams p, bool acilim, bool csv) => new()
    {
        ["profil_adi"] = Bos(Profil.SonSecilen, null),
        ["yonetmelik"] = p.Yonetmelik.Surum,
        ["fck"] = p.Fck,
        ["fyk"] = p.Fyk,
        ["paspayi_mm"] = p.PaspayiMm,
        ["dts"] = p.Dts.ToString(),
        ["dusey_kombinasyon"] = p.DuseyKombinasyon,
        ["kesme_kombinasyonu"] = p.KesmeKombinasyonu,
        ["eksenel_kombinasyon"] = p.EksenelKombinasyonu,
        ["puanli_secim"] = p.Ayarlar.PuanliSecim,
        ["acilim"] = acilim,
        ["csv"] = csv,
    };

    private static JsonArray DosyaListesi(string klasor)
    {
        var dizi = new JsonArray();
        if (!Directory.Exists(klasor)) return dizi;
        foreach (var f in Directory.GetFiles(klasor).OrderBy(x => x))
            dizi.Add((JsonNode)Path.GetFileName(f));
        foreach (var d in Directory.GetDirectories(klasor).OrderBy(x => x))
            dizi.Add((JsonNode)$"{Path.GetFileName(d)}\\ ({Directory.GetFiles(d, "*", SearchOption.AllDirectories).Length} dosya)");
        return dizi;
    }

    private static string ModelDosyasi(CSiAPIv1.cSapModel model)
    {
        try { return model.GetModelFilename(true) ?? ""; }
        catch { return ""; }
    }

    private static string SeviyeAdi(BayrakSeviye s) => s switch
    {
        BayrakSeviye.Kritik => "kritik",
        BayrakSeviye.Degisiklik => "degisiklik",
        _ => "bilgi",
    };

    private static string Cubuk(double adet, double cap) =>
        double.IsNaN(adet) || adet <= 0 || double.IsNaN(cap) ? "-" : $"{adet:0}Ø{cap:0}";

    private static JsonArray AdDizisi(IEnumerable<string> adlar) => new(adlar.Select(x => (JsonNode)x).ToArray());

    private static string? Bos(string? s, string? yerine) => string.IsNullOrWhiteSpace(s) ? yerine : s;

    private static string? Metin(JsonObject a, string ad)
    {
        var d = a[ad];
        if (d == null) return null;
        string s = d.GetValueKind() == System.Text.Json.JsonValueKind.String ? d.GetValue<string>() : d.ToJsonString();
        return s.Trim().Length == 0 ? null : s.Trim();
    }

    private static double? Sayi(JsonObject a, string ad)
    {
        var d = a[ad];
        if (d == null) return null;
        if (d.GetValueKind() == System.Text.Json.JsonValueKind.Number) return d.GetValue<double>();
        if (double.TryParse(d.ToString().Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out double v)) return v;
        throw new AracHatasi($"{ad} sayi olmali: {d}");
    }

    private static bool? Mantik(JsonObject a, string ad)
    {
        var d = a[ad];
        if (d == null) return null;
        return d.GetValueKind() switch
        {
            System.Text.Json.JsonValueKind.True => true,
            System.Text.Json.JsonValueKind.False => false,
            _ => d.ToString().Trim().ToLowerInvariant() is "true" or "evet" or "1",
        };
    }
}
