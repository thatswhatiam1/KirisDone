using KirisDone.Core.Design;
using KirisDone.Core.Io;
using KirisDone.Core.Model;
using KirisDone.Core.Shear;

namespace KirisDone.Core.Excel;

/// <summary>
/// Done Excel'inin yazilmasi (excel_out.py + ciktilar_out.py portu).
///
/// Sayfalar:
///   Done             boyuna donati donesi; EN SAGDA kapasite kesme kontrolu
///   Uyarilar         yalnizca bayrakli satirlar
///   Kapasite-Kesme   TBDY 7.4.5 plastik moment ve Ve karsilastirmasi
///   Kesme-Ozet       TS500 kesme tahkiki (kiris-bolge basina en kritik satir)
///   Kesme-Donatisi   kiris basina uygulanacak enine donati
///   Parametreler     ciktinin uretildigi tum girdiler ve kabuller
///   Frame Assignments / Kiris Isimleri
/// </summary>
public static class ExcelOut
{
    /// <summary>Program surumu - asil kaynak <see cref="ProgramSurumu"/>.</summary>
    public const string AppVersion = ProgramSurumu.No;
    public const string PaketTarihi = ProgramSurumu.Tarih;

    /// <summary>Done sayfasindan CIKARILAN sutunlar (plan koordinatlari).</summary>
    private static readonly string[] Cikarilan = { "xi", "yi", "xj", "yj" };

    // ==================================================================
    //  ana Excel
    // ==================================================================

    public static string Yaz(string path, List<DoneRow> done,
        List<KapasiteSonucu>? kap = null,
        List<ShearRow>? kesmeOzet = null,
        List<BeamProps>? kesmeProps = null,
        Sheet? parametreler = null,
        ParsedTable? frameAssignments = null,
        DesignParams? p = null)
    {
        var doneSayfa = DoneSayfasi(done, kap);
        var sayfalar = new List<Sheet> { doneSayfa };

        // Uyarilar: SADECE kapasite bayragi tasiyan satirlar disarida kalir.
        // Aksi halde sayfa Done'nin birebir kopyasi olur ve filtre islevini
        // yitirir (kapasite kesmesi cogu kiriste elastik Ve'yi asiyor).
        int flagsIdx = doneSayfa.Basliklar.IndexOf("flags");
        if (flagsIdx >= 0)
        {
            var uyarili = new Sheet("Uyarilar");
            uyarili.Basliklar.AddRange(doneSayfa.Basliklar);

            foreach (var satir in doneSayfa.Satirlar)
            {
                string flag = flagsIdx < satir.Length ? satir[flagsIdx].Text ?? "" : "";
                if (!Capacity.SadeceKapasiteBayragi(flag)) uyarili.Satirlar.Add(satir);
            }

            if (uyarili.Satirlar.Count > 0) sayfalar.Add(uyarili);
        }

        if (kap is { Count: > 0 }) sayfalar.Add(KapasiteSayfasi(kap));
        if (kesmeOzet is { Count: > 0 })
        {
            sayfalar.Add(OzetSayfasi(kesmeOzet, p?.Yonetmelik ?? Yonetmelik.TS500));
            if (p != null) sayfalar.Add(KesmeHesapSayfasi(kesmeOzet, p));
        }
        if (kesmeProps is { Count: > 0 }) sayfalar.Add(PropsSayfasi(kesmeProps));
        if (parametreler is { Satirlar.Count: > 0 }) sayfalar.Add(parametreler);

        // Kullanici ayarlari AYRI sayfada. Parametrelerin icine karistirmak
        // ikisini ayirt edilemez yapardi: parametreler "ne verdim", ayarlar
        // "programa hangi kararlari devrettim".
        if (p != null) sayfalar.Add(AyarSayfasi(p.Ayarlar));
        if (frameAssignments is { Rows.Count: > 0 }) sayfalar.Add(FrameSayfasi(frameAssignments));

        sayfalar.Add(KirisIsimleriSayfasi(done));

        XlsxWriter.Write(path, sayfalar);
        return path;
    }

    /// <summary>Done tablosu + EN SAGDA kapasite kesme ozeti.</summary>
    private static Sheet DoneSayfasi(List<DoneRow> done, List<KapasiteSonucu>? kap)
    {
        var s = new Sheet("Done");

        // Sutun sirasi Python'daki dict/DataFrame sirasidir - degistirme.
        s.Basliklar.AddRange(new[]
        {
            "Story", "Beam", "UniqueName", "Section",
            "bw_mm", "h_mm", "ln_m", "ciroz_adedi", "n_min",
            "montaj_adet", "montaj_cap", "montaj_sira",
            "alt_adet", "alt_cap", "alt_sira",
            "govde_adet", "govde_cap",
            "AsTop_I_cm2", "AsTop_M_cm2", "AsTop_J_cm2", "AsBot_max_cm2",
            "montaj_gerek_cm2", "alt_gerek_cm2", "govde_gerek_cm2",
            "burulma_ust_cm2", "burulma_alt_cm2",
            "burulma_enine_cm2m", "enine_toplam_cm2m",
            "need_I_mm2", "need_J_mm2",
            "UniquePtI", "UniquePtJ",
            // xi/yi/xj/yj BILEREK yok (CIKARILAN)
            "kisa_kiris", "derin_kiris", "flags",
            "ilave_I", "ilave_adet_I", "ilave_cap_I",
            "ilave_J", "ilave_adet_J", "ilave_cap_J",
            "ilave_sira_I", "ilave_sira_J", "mesnet_ust_sira", "fazlalik_orani",
        });

        Dictionary<(string, string), KapasiteSonucu>? kapByKey = null;
        if (kap is { Count: > 0 })
        {
            kapByKey = new Dictionary<(string, string), KapasiteSonucu>();
            foreach (var k in kap) kapByKey[(k.Story, k.Beam)] = k;

            s.Basliklar.AddRange(new[]
            {
                // TASARIMA ESAS olan bu ikisi - en basta.
                "Ve TASARIM kN",
                "Ve kaynagi",
                "Vr SAGLANAN kN",
                "KESME YETERLI MI? (Ve tasarim <= Vr)",
                // Asagidakiler BILGI - Mp'den gelen kapasite kesmesi.
                "Ve KAPASITE (Mp) kN",
                "Ve LINEER ELASTIK (cozum) kN",
                "Ve kapasite / Ve elastik",
            });
        }

        // Konsol bilgisi EN SONDA - sutun sirasina bakan eski okuyucular bozulmasin.
        s.Basliklar.AddRange(new[] { "uc_tipi_I", "uc_tipi_J", "konsol" });

        // Enine duzen ve kolon gibi kiris (2026-11-06) - en sonda, eski okuyucular bozulmasin.
        s.Basliklar.AddRange(new[]
        {
            "N_basinc_kN", "N_cekme_kN", "N_oran", "kolon_gibi",
            "dusey_kol", "ic_etriye", "dusey_ciroz", "yatay_ciroz",
            "s_sarilma_mm", "s_orta_mm", "sarilma_boyu_m", "rho_toplam", "pm3_oran",
        });

        foreach (var r in done)
        {
            var hucreler = new List<Cell>
            {
                Cell.Txt(r.Story), Cell.Txt(r.Beam), Cell.Txt(r.UniqueName), Cell.Txt(r.Section),
                Cell.Num(r.BwMm), Cell.Num(r.HMm), Cell.Num(r.LnM),
                Cell.Num(r.CirozAdedi), Cell.Num(r.NMin),
                Cell.Num(r.MontajAdet), Cell.Num(r.MontajCap), Cell.Num(r.MontajSira),
                Cell.Num(r.AltAdet), Cell.Num(r.AltCap), Cell.Num(r.AltSira),
                Cell.Num(r.GovdeAdet), Cell.Num(r.GovdeCap),
                Cell.Num(r.AsTopICm2), Cell.Num(r.AsTopMCm2), Cell.Num(r.AsTopJCm2),
                Cell.Num(r.AsBotMaxCm2),
                Cell.Num(r.MontajGerekCm2), Cell.Num(r.AltGerekCm2), Cell.Num(r.GovdeGerekCm2),
                Cell.Num(r.BurulmaUstCm2), Cell.Num(r.BurulmaAltCm2),
                Cell.Num(r.BurulmaEnineCm2M), Cell.Num(r.EnineToplamCm2M),
                Cell.Num(r.NeedIMm2), Cell.Num(r.NeedJMm2),
                Cell.Txt(r.UniquePtI), Cell.Txt(r.UniquePtJ),
                Cell.Bool(r.KisaKiris), Cell.Bool(r.DerinKiris), Cell.Txt(r.Flags),
                Cell.Txt(r.IlaveI), Cell.Num(r.IlaveAdetI), Cell.Num(r.IlaveCapI),
                Cell.Txt(r.IlaveJ), Cell.Num(r.IlaveAdetJ), Cell.Num(r.IlaveCapJ),
                Cell.Num(r.IlaveSiraI), Cell.Num(r.IlaveSiraJ),
                Cell.Num(r.MesnetUstSira), Cell.Num(r.FazlalikOrani),
            };

            if (kapByKey != null)
            {
                if (kapByKey.TryGetValue((r.Story, r.Beam), out var k))
                {
                    hucreler.Add(Cell.Num(k.VeTasarimKN));
                    hucreler.Add(Cell.Txt(k.VeKaynagi));
                    hucreler.Add(Cell.Num(k.VrSaglananKN));
                    hucreler.Add(Cell.Txt(k.KesmeYeterli));
                    hucreler.Add(Cell.Num(k.VeKapasiteKN));
                    hucreler.Add(Cell.Num(k.VeElastikKN));
                    hucreler.Add(Cell.Num(k.VeOrani));
                }
                else
                {
                    for (int i = 0; i < 7; i++) hucreler.Add(Cell.Empty);
                }
            }

            hucreler.Add(Cell.Txt(r.UcTipiI));
            hucreler.Add(Cell.Txt(r.UcTipiJ));
            hucreler.Add(Cell.Txt(r.Konsol));

            hucreler.Add(Cell.Num(r.NBasKN));
            hucreler.Add(Cell.Num(r.NCekKN));
            hucreler.Add(Cell.Num(r.NOrani));
            hucreler.Add(Cell.Bool(r.KolonGibi));
            hucreler.Add(Cell.Num(r.DikeyKolX.Count > 0 ? r.DikeyKolX.Count : double.NaN));
            hucreler.Add(Cell.Num(r.IcEtriyeler.Count));
            hucreler.Add(Cell.Num(r.DikeyCirozX.Count));
            hucreler.Add(Cell.Num(r.YatayCirozY.Count));
            hucreler.Add(Cell.Num(r.SSarilmaMm));
            hucreler.Add(Cell.Num(r.SOrtaMm));
            hucreler.Add(Cell.Num(r.SarilmaBoyM));
            hucreler.Add(Cell.Num(r.RhoToplam));
            hucreler.Add(Cell.Num(r.PMOran));
            s.Satirlar.Add(hucreler.ToArray());
        }

        return s;
    }

    private static Sheet KapasiteSayfasi(List<KapasiteSonucu> kap)
    {
        var s = new Sheet("Kapasite-Kesme");
        s.Basliklar.AddRange(new[]
        {
            "Kat", "Kiris", "Kesit", "ln (m)",
            "Ve TASARIM kN", "Ve kaynagi", "Vr SAGLANAN kN",
            "KESME YETERLI MI? (Ve tasarim <= Vr)",
            "Mp I (-) kNm", "Mp I (+) kNm", "Mp J (-) kNm", "Mp J (+) kNm",
            "Mp toplam (kritik yon) kNm", "Vdy (dusey yuk) kN",
            "Ve KAPASITE (Mp) kN", "Ve LINEER ELASTIK (cozum) kN",
            "Ve kapasite / Ve elastik", "Ve kapasite <= Ve elastik?",
        });

        foreach (var k in kap)
            s.Ekle(Cell.Txt(k.Story), Cell.Txt(k.Beam), Cell.Txt(k.Section), Cell.Num(k.LnM),
                   Cell.Num(k.VeTasarimKN), Cell.Txt(k.VeKaynagi),
                   Cell.Num(k.VrSaglananKN), Cell.Txt(k.KesmeYeterli),
                   Cell.Num(k.MpINeg), Cell.Num(k.MpIPos), Cell.Num(k.MpJNeg), Cell.Num(k.MpJPos),
                   Cell.Num(k.MpToplamKNm), Cell.Num(k.VdyKN),
                   Cell.Num(k.VeKapasiteKN), Cell.Num(k.VeElastikKN), Cell.Num(k.VeOrani),
                   Cell.Txt(k.KapasiteKontrol));

        return s;
    }

    /// <summary>shear_design.ozet_sayfasi portu - mantiksallar OK!/NOT OK! metnine cevrilir.</summary>
    private static Sheet OzetSayfasi(List<ShearRow> ozet, Yonetmelik yn)
    {
        var s = new Sheet("Kesme-Ozet");
        s.Basliklar.AddRange(new[]
        {
            "Kat", "Kiris", "Bolge", "Station (m)", "Kombinasyon", "Kesit Adi",
            "bw (mm)", "h (mm)", "Phi (mm)", "s (mm)",
            "Etriye Kol Sayisi", "Dis Etriye Adedi", "Ciroz Adedi",
            "V2 Efektif Kol (etriye+2xDisEt+Ciroz)", "V2 (kN)",
            "Vc (kN)", "Vw (kN)", "Vr (kN)", "Vmax (kN)",
            "Kapasite OK", "Ust Sinir OK", "Asgari Donati OK",
            "Azami Aralik Siniri (mm)", "Aralik Sinir OK",
            "Onerilen Toplam Kol Sayisi", "Ciroz Asgari (Genislik Kurali)",
            "Govde Cap (mm)", "Govde Adet",
            "Govde Gerekli (mm2)", "Govde Verilen (mm2)", "Govde OK",
            "Genel Durum", "Kritiklik Orani (Ve/Vr)",
            $"Vc = 0 ({yn.Madde.VcSifir})", "Vmax maddesi",
        });

        static Cell Ok(bool v) => Cell.Txt(v ? "OK!" : "NOT OK!");

        foreach (var r in ozet)
            s.Ekle(Cell.Txt(r.Story), Cell.Txt(r.Beam), Cell.Txt(r.Zone), Cell.Num(r.Station),
                   Cell.Txt(r.OutputCase), Cell.Txt(r.SectionProperty),
                   Cell.Num(r.BwMm), Cell.Num(r.HMm), Cell.Num(r.PhiMm), Cell.Num(r.SMm),
                   Cell.Num(r.EtriyeKolSayisi), Cell.Num(r.DisEtriyeAdedi), Cell.Num(r.CirozAdedi),
                   Cell.Num(r.V2KolEfektif), Cell.Num(r.V2),
                   Cell.Num(r.V2VcKN), Cell.Num(r.V2VwKN), Cell.Num(r.V2VrKN), Cell.Num(r.V2VmaxKN),
                   Ok(r.V2KapasiteOk), Ok(r.V2UstSinirOk), Ok(r.V2AsgariDonatiOk),
                   Cell.Num(r.V2SLimitMm), Ok(r.V2AralikUstSinirOk),
                   Cell.Num(r.OnerilenKolSayisi), Cell.Num(r.CirozMinGerekli),
                   Cell.Num(r.GovdeCapMm), Cell.Num(r.GovdeAdet),
                   Cell.Num(r.GovdeGerekliMm2), Cell.Num(r.GovdeVerilenMm2), Ok(r.GovdeOk),
                   Cell.Txt(r.Durum), Cell.Num(r.KritiklikOrani),
                   Cell.Txt(r.VcSifir ? "EVET" : "HAYIR"), Cell.Txt(r.VmaxMadde));

        return s;
    }

    /// <summary>
    /// TS500 kesme hesabinin ADIM ADIM, formullu dokumu.
    ///
    /// Sayilar deger olarak degil EXCEL FORMULU olarak yazilir: hucreye
    /// tiklayinca hesap gorunur, girdi degistirilirse tablo yeniden hesaplar.
    /// Sonuc sayilarina bakip "bu nereden cikti" diye sormak zorunda kalinmasin
    /// diye - ozellikle 0.22 ust siniri ve azami aralik kurali icin.
    ///
    /// Sutun harfleri asagidaki sirayla sabittir; formuller ona gore yazildi.
    /// Sira degistirilirse FORMULLER DE degismeli.
    /// </summary>
    private static Sheet KesmeHesapSayfasi(List<ShearRow> ozet, DesignParams p)
    {
        var s = new Sheet("Kesme-Hesap TS500") { Renklendir = false };

        // TBDY'nin iki kurali (7.4.5.2, 7.4.5.3) yalniz TS 500 / TBDY profilinde yazilir.
        bool tbdy = p.Yonetmelik.KesmeBicimi == KesmeFormu.Ts500 && p.Yonetmelik.VmaxKokKatsayi > 0;

        //     A     B      C      D       E     F     G      H     I     J
        s.Basliklar.AddRange(new[]
        {
            "Kat", "Kiris", "Bolge", "fck", "fyk", "bw", "h", "Phi", "s", "kol",
            // K            L            M         N              O
            "fctd", "fcd", "fywd", "d = h-pas-2Phi", "Aw = kol*pi/4*Phi^2",
            // P                Q            R                    S
            "Vcr = 0.65*fctd*bw*d", tbdy ? "Vc = 0.8*Vcr (AC EVET ise 0)" : "Vc = 0.8*Vcr", "Vw = Aw*fywd*d/s", "Vr = Vc+Vw",
            // T                        U         V              W
            tbdy ? "Vmax = min(0.22*fcd, 0.85*kok(fck))*bw*d" : "Vmax = 0.22*fcd*bw*d", "Ve", "Ve <= Vmax?", "Vr >= Ve?",
            // X              Y                Z
            "Aw/s", "Aw/s min = 0.3*fctd/fywd*bw", "Asgari donati?",
            // AA                          AB
            "s siniri (8.1.6)", "s <= sinir?",
        });
        // AC
        if (tbdy) s.Basliklar.Add($"Vc = 0? ({p.Yonetmelik.Madde.VcSifir})");

        double pas = p.PaspayiMm;

        for (int i = 0; i < ozet.Count; i++)
        {
            var r = ozet[i];
            int satir = i + 2;   // 1. satir baslik

            var hucreler = new List<Cell>
            {
                Cell.Txt(r.Story), Cell.Txt(r.Beam), Cell.Txt(r.Zone),
                Cell.Num(p.Fck), Cell.Num(p.Fyk),
                Cell.Num(r.BwMm), Cell.Num(r.HMm), Cell.Num(r.PhiMm),
                Cell.Num(r.SMm), Cell.Num(r.V2KolEfektif),

                // TS500 malzeme dayanimlari
                Cell.F($"0.35*SQRT(D{satir})/1.5"),          // K fctd
                Cell.F($"D{satir}/1.5"),                      // L fcd
                Cell.F($"E{satir}/1.15"),                     // M fywd
                Cell.F($"G{satir}-{Py.G(pas)}-2*H{satir}"),   // N d
                Cell.F($"J{satir}*PI()/4*H{satir}^2"),        // O Aw

                Cell.F($"0.65*K{satir}*F{satir}*N{satir}/1000"),   // P Vcr (kN)
                Cell.F(tbdy ? $"IF(AC{satir}=\"EVET\",0,0.8*P{satir})" : $"0.8*P{satir}"),   // Q Vc
                Cell.F($"O{satir}*M{satir}*N{satir}/I{satir}/1000"), // R Vw
                Cell.F($"Q{satir}+R{satir}"),                      // S Vr
                Cell.F(tbdy                                        // T Vmax
                    ? $"MIN(0.22*L{satir},0.85*SQRT(D{satir}))*F{satir}*N{satir}/1000"
                    : $"0.22*L{satir}*F{satir}*N{satir}/1000"),

                Cell.Num(Math.Abs(r.V2)),                          // U Ve
                Cell.F($"IF(U{satir}<=T{satir},\"OK!\",\"NOT OK!\")"),   // V
                Cell.F($"IF(S{satir}>=U{satir},\"OK!\",\"NOT OK!\")"),   // W

                Cell.F($"O{satir}/I{satir}"),                      // X Aw/s
                Cell.F($"0.3*K{satir}/M{satir}*F{satir}"),         // Y Aw/s min
                Cell.F($"IF(X{satir}>=Y{satir},\"OK!\",\"NOT OK!\")"),   // Z

                // 8.1.6: Ve > 3*Vcr ise d/4, degilse d/2
                Cell.F($"IF(U{satir}>3*P{satir},N{satir}/4,N{satir}/2)"), // AA
                Cell.F($"IF(I{satir}<=AA{satir},\"OK!\",\"NOT OK!\")"),  // AB
            };
            if (tbdy) hucreler.Add(Cell.Txt(r.VcSifir ? "EVET" : "HAYIR"));   // AC
            s.Ekle(hucreler.ToArray());
        }

        return s;
    }

    private static Sheet PropsSayfasi(List<BeamProps> props)
    {
        var s = new Sheet("Kesme-Donatisi");
        s.Basliklar.AddRange(new[]
        {
            "Story", "Beam", "phi_mm", "etriye_kol_sayisi", "dis_etriye_adedi",
            "ciroz_adedi", "s_mm", "govde_cap_mm", "govde_adet",
        });

        foreach (var p in props)
            s.Ekle(Cell.Txt(p.Story), Cell.Txt(p.Beam), Cell.Num(p.PhiMm),
                   Cell.Num(p.EtriyeKolSayisi), Cell.Num(p.DisEtriyeAdedi),
                   Cell.Num(p.CirozAdedi), Cell.Num(p.SMm),
                   Cell.Num(p.GovdeCapMm), Cell.Num(p.GovdeAdet));

        return s;
    }

    private static Sheet FrameSayfasi(ParsedTable t)
    {
        var s = new Sheet("Frame Assignments") { Renklendir = false };
        s.Basliklar.AddRange(t.Headers);

        for (int r = 0; r < t.Rows.Count; r++)
        {
            var satir = new Cell[t.Headers.Count];
            for (int c = 0; c < t.Headers.Count; c++) satir[c] = Cell.Txt(t.Text(r, c));
            s.Satirlar.Add(satir);
        }

        return s;
    }

    /// <summary>
    /// Story/Label/Unique Name + kullanicinin elle dolduracagi BOS K Number.
    /// K Number programda hesaplanmiyor.
    /// </summary>
    private static Sheet KirisIsimleriSayfasi(List<DoneRow> done)
    {
        var s = new Sheet("Kiris Isimleri") { Renklendir = false };
        s.Basliklar.AddRange(new[] { "Story", "Label", "Unique Name", "K Number" });

        foreach (var r in done)
            s.Ekle(Cell.Txt(r.Story), Cell.Txt(r.Beam), Cell.Txt(r.UniqueName), Cell.Empty);

        return s;
    }

    // ==================================================================
    //  parametreler sayfasi (gui_done._parametre_sayfasi portu)
    // ==================================================================

    /// <summary>
    /// "Ayarlar" sayfasi - kullanicinin programa devrettigi kararlar.
    ///
    /// Icerik <see cref="Model.Ayarlar.Ozet"/>'ten geliyor; sayfayi elle
    /// yazmak, bir ayar eklendiginde sayfanin sessizce eksik kalmasina yol
    /// acardi.
    /// </summary>
    public static Sheet AyarSayfasi(Ayarlar ayarlar)
    {
        var s = new Sheet("Ayarlar") { GenisIlkSutun = true };
        s.Basliklar.AddRange(new[] { "Ayar", "Secim", "Ne yapiyor" });

        foreach (var (ad, deger, aciklama) in ayarlar.Ozet())
            s.Ekle(Cell.Txt(ad), Cell.Txt(deger), Cell.Txt(aciklama));

        s.Ekle(Cell.Txt(""), Cell.Txt(""), Cell.Txt(""));
        s.Ekle(Cell.Txt("KURAL"), Cell.Txt(""),
               Cell.Txt("Hicbir ayar yonetmelik sinirini gevsetmez. Ayarlar ya tasarimi " +
                        "daha muhafazakar yapar, ya da yonetmelik acisindan esdeger " +
                        "secenekler arasinda tercih ettirir."));

        return s;
    }

    public static Sheet ParametreSayfasi(DesignParams p, bool kesmeVar)
    {
        var s = new Sheet("Parametreler") { GenisIlkSutun = true };
        s.Basliklar.AddRange(new[] { "Parametre", "Deger" });

        void Sat(string ad, Cell deger) => s.Ekle(Cell.Txt(ad), deger);
        void Metin(string ad, string deger) => Sat(ad, Cell.Txt(deger));
        void Sayi(string ad, double deger) => Sat(ad, Cell.Num(deger));

        static string Caplar(List<int> liste)
            => string.Join(", ", liste.OrderBy(x => x).Select(d => $"Ø{d}"));

        Metin("Program surumu", AppVersion);
        Metin("Paket tarihi", PaketTarihi);
        Metin("Yonetmelik", p.Yonetmelik.Surum);
        Sayi("Paspayi (mm)", p.PaspayiMm);
        Sayi("Etriye/ciroz capi (mm)", p.EtriyeCapMm);
        Sayi("Asgari ciroz adedi (kullanici)", p.DefaultCiroz);
        Metin("Montaj/alt donati adet tabani", $"{Bars.MinMontajAltAdet} (25 cm ve daha dar kiriste 3)");
        Metin("Ilave caplari", Caplar(p.IlaveCaplar));
        Metin("Montaj caplari", Caplar(p.MontajCaplar));
        Metin("Alt caplari", Caplar(p.AltCaplar));
        Metin("Govde caplari", Caplar(p.GovdeCaplar));
        Metin("Kesme tahkiki", kesmeVar
            ? "Element Forces tablosundan hesaplandi"
            : "YAPILMADI - ciroz yalnizca genislik kuralindan");
        Sayi("fck (MPa)", p.Fck);
        Sayi("fyk (MPa)", p.Fyk);
        Sayi("Etriye araligi s - orta bolge (mm)", p.SMm);
        Sayi("Etriye araligi s - SARILMA (mm)", p.SarilmaSMm);
        Metin("Sarilma bolgesi boyu",
            $"{Py.G(p.SarilmaKatsayi)} x h (mesnet yuzunden, {p.Yonetmelik.Madde.Sarilma})");
        if (p.Yonetmelik.DepremdeVcSifir)
            Metin($"Sarilma bolgesinde Vc ({p.Yonetmelik.Madde.VcSifir})",
                p.Yonetmelik.VcSifirDepremPayi <= 0 ? "Vc = 0 (hep)"
                : p.DuseyKombinasyon.Length == 0 ? "Vc = 0 (hep - dusey yuk kombinasyonu secilmedi, guvenli taraf)"
                : "Deprem kesmesi toplam kesmenin yarisini asiyorsa Vc = 0");
        if (p.Yonetmelik.VmaxKokKatsayi > 0)
        {
            Metin("Kesme ust siniri",
                $"min(0.22 fcd, {Py.G(p.Yonetmelik.VmaxKokKatsayi)} kok(fck)) x bw x d " +
                $"({p.Yonetmelik.Madde.KesmeUstSinir}, {p.Yonetmelik.Madde.KesmeUstSinirKok})");
            Metin("Suneklik duzeyi kabulu",
                "YUKSEK (program sormaz) - sinirli duzeyde Vc = 0 kurali yoktur (TBDY 7.8.5.3)");
        }
        Metin("Govde donatisi h esigi",
            p.GovdeKapali ? "KAPALI - govde donatisi konmadi"
            : p.GovdeHEsigiMm <= 0 ? "esik yok - her kirise konuldu"
            : $"h < {Py.G(p.GovdeHEsigiMm)} mm ise konmadi (kisa kiris haric)");
        Metin("TASARIM kesmesi kombinasyonu (D ile artirilmis)",
            p.KesmeKombinasyonu.Length > 0
                ? p.KesmeKombinasyonu
                : $"SECILMEDI - tasarim Mp'den ({p.Yonetmelik.Madde.KapasiteKesmesi}) yuruldu");
        Sayi("Etriye kol sayisi", p.EtriyeKolSayisi);
        Sayi("Dis etriye adedi", p.DisEtriyeAdedi);
        Metin("Dusey kollar arasi en cok (konstruktif)",
            p.Ayarlar.DikeyKolAralikEnCokMm > 0 ? $"{Py.G(p.Ayarlar.DikeyKolAralikEnCokMm)} mm (kesme daha cok isterse o)"
                                                : "kural yok");
        Metin("Kolon gibi kiris - yan yuz cubuk araligi",
            $"{Py.G(p.Ayarlar.KolonYanAralikMm)} mm hedef (ust/alt ETABS egilme donatisi aynen)");
        Metin("Eksenel kuvvet kombinasyonu (kolon gibi kiris)",
            p.EksenelKombinasyonu.Length > 0
                ? $"{p.EksenelKombinasyonu} - |N| > {Py.G(KolonKurallari.KirisEksenelSiniri)} Ac fck ise kolon gibi (TBDY 7.4.1.2)"
                : "SECILMEDI - kolon gibi kiris kontrolu yapilmadi");
        Metin($"--- Kapasite kesmesi ({p.Yonetmelik.Madde.KapasiteKesmesi}) ---", "");
        Metin("Dusey yuk kombinasyonu (Vdy)",
            p.DuseyKombinasyon.Length > 0 ? p.DuseyKombinasyon : "SECILMEDI - Vdy = 0 alindi");
        if (p.Yonetmelik.MprAkmaCarpani > 0)
        {
            Sayi("Mpr akma carpani (1.25 fy)", p.Yonetmelik.MprAkmaCarpani);
            Metin("Mpr kabulu", "Dikdortgen, TEK DONATILI kesit; NOMINAL kapasite, " +
                                "phi UYGULANMAZ");
        }
        else
        {
            Sayi("Mp / Mr orani", p.MpMr);
            Metin("Mr kabulu", "Dikdortgen, TEK DONATILI kesit; tasarim dayanimlari " +
                               "(fcd=fck/1.5, fyd=fyk/1.15)");
        }
        Metin("Ihmal edilenler", "Basinc donatisi ve tabliye (T-kesit) katkisi - " +
                                 "Ve bu yuzden hafif DUSUK cikar");
        Metin("Karsilastirma 1 (tasarim temeli)",
            "Ve(kapasite) <= Ve(lineer elastik cozum) ise OK!");
        Metin("Karsilastirma 2 (ASIL guvenlik)",
            "Ve(kapasite) <= Vr(saglanan enine donati) ise OK!");
        Metin($"--- Donati orani sinirlari ({p.Yonetmelik.Madde.OranGrubu}) ---", "");
        Sayi("Asgari oran (talep tabani olarak uygulandi)",
            p.Yonetmelik.RoMinEtkin(p.Fck, p.Fyk));
        Sayi("Azami oran (asilirsa bayraklanir)", p.Yonetmelik.RoMaxEtkin(p.Fyk));

        return s;
    }

    // ==================================================================
    //  "kiris done ciktilari.xlsx" (ciktilar_out.py portu)
    // ==================================================================

    /// <summary>
    /// Kiris basina tek satir, kisa donati ozeti ("adet x cap").
    ///
    /// Sol/Sag Ilave, done satirlarindaki ilave_I/ilave_J degerlerinden gelir -
    /// bunlar ReconcileIlave'den GECIRILMIS olmali, aksi halde acilim DWG'si
    /// ile Excel tekrar ayrisir.
    /// </summary>
    public static string YazCiktilar(string path, List<DoneRow> done, DesignParams p)
    {
        // Bicim, Revit tarafinin okudugu ornek dosyadan BIREBIR alindi:
        // yedi sutun, Turkce basliklar, renk yok, suzgec yok.
        var s = new Sheet("Sayfa1") { Renklendir = false, Sade = true };
        s.Basliklar.AddRange(new[]
        {
            "Knumber", "Sol İlave", "Sağ İlave", "Montaj",
            "Alt Donatı", "Gövde", "Düşey Çiroz",
        });

        static string Fmt(double adet, double cap)
        {
            if (double.IsNaN(adet) || double.IsNaN(cap) || (int)adet == 0) return "";
            return $"{(int)adet}x{(int)cap}";
        }

        // "3x10/20/10" = 3 kol, O10 etriye, govde bolgesinde 20 cm,
        // sarilma bolgesinde 10 cm arayla.
        //
        // Iki aralik ESITSE tek yazilir ("3x10/7.5"); ayni sayiyi iki kere
        // yazmak okuyani bosuna mesgul ediyor. Ornek Revit dosyasindaki
        // "4x10/20" de bu durumdur.
        string DuseyCiroz(DoneRow r)
        {
            double ciroz = double.IsNaN(r.CirozAdedi) ? 0 : r.CirozAdedi;
            double efektifKol = p.EtriyeKolSayisi + 2 * p.DisEtriyeAdedi + ciroz;
            if (efektifKol == 0) return "";

            double govdeCm = p.SMm / 10.0;
            double sarilmaCm = p.SarilmaSMm / 10.0;

            string bas = $"{(int)Py.Round(efektifKol, 0)}x{(int)p.EtriyeCapMm}";

            return Math.Abs(govdeCm - sarilmaCm) < 1e-9
                ? $"{bas}/{Py.G(govdeCm)}"
                : $"{bas}/{Py.G(govdeCm)}/{Py.G(sarilmaCm)}";
        }

        foreach (var r in done)
            s.Ekle(Cell.Txt(r.UniqueName),
                   Cell.Txt(Fmt(r.IlaveAdetI, r.IlaveCapI)),
                   Cell.Txt(Fmt(r.IlaveAdetJ, r.IlaveCapJ)),
                   Cell.Txt(Fmt(r.MontajAdet, r.MontajCap)),
                   Cell.Txt(Fmt(r.AltAdet, r.AltCap)),
                   Cell.Txt(Fmt(r.GovdeAdet, r.GovdeCap)),
                   Cell.Txt(DuseyCiroz(r)));

        XlsxWriter.Write(path, new[] { s });
        return path;
    }
}
