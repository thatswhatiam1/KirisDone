using KirisDone.Core.Design;
using KirisDone.Core.Model;

namespace KirisDone.Core.Io;

/// <summary>
/// flex_io.load_flex_export'un portu.
///
/// Tum uzunluklar (Length, End Length Offset, nokta koordinatlari, Station)
/// birim satirina gore METREYE, kuvvetler kN'a, donati alani cm2'ye cevrilir.
/// Birim okunamazsa varsayilan kullanilir ve SESSIZ GECILMEZ - uyari eklenir.
///
/// Uyarilarin SIRASI Python'daki ile aynidir; cikti karsilastirmasinda fark
/// olusturmamasi icin degistirilmemeli.
/// </summary>
public static class FlexLoader
{
    /// <summary>ETABS export .xlsx dosyasindan okur.</summary>
    public static EtabsTables Load(string path)
    {
        using var kaynak = new XlsxTabloKaynagi(path);
        return Load(kaynak);
    }

    /// <summary>
    /// YALNIZ kiris kesit genisliklerini okur (cm, kucukten buyuge).
    ///
    /// Ayarlar sayfasindaki "Projedeki genislikleri tara" bunu cagirir.
    /// Element Forces, baglanti, offset ve nokta tablolari OKUNMAZ; koca
    /// bir export'u bastan cozmenin anlami yok (kullanici, 2026-09-12).
    ///
    /// Uc tablo okunur:
    ///   1. kesit TANIM tablolari  - gercek olculer
    ///   2. egilme zarfi           - hangi kesitler KIRIS (yalniz ad sutunu)
    ///   3. atanmis kesit ozelligi - zarfta adi bos kalan kirisler icin
    ///
    /// Ikincisi olmadan kolon kesitleri de listeye girerdi.
    /// </summary>
    public static List<double> GenislikleriTara(ITabloKaynagi wb)
    {
        var tanim = CerceveOlculeri(wb);
        var adlar = new HashSet<string>(StringComparer.Ordinal);

        // Kesit adi ZARFTA BOS kalan kirisler. Atanmis kesit tablosu
        // yalnizca bunlar icin yedektir - tasarimdaki sira da budur
        // (bkz. Prepare). Kolon ve perde satirlari boylece listeye girmez;
        // ayrica bir kolonun etiketi bir kirisinkiyle ayni olsa bile
        // karismaz.
        var eksikKiris = new HashSet<(string, string)>();

        ParsedTable? zarf = null;
        try
        {
            zarf = wb.Bul("Concrete Beam Flexure Envelope", "Label",
                new[] { "Story", "Label", "Section" });
        }
        catch (EtabsFileException) { }

        if (zarf != null)
        {
            int iSt = zarf.IndexOf("Story"), iLa = zarf.IndexOf("Label");
            int iSe = zarf.IndexOf("Section");

            for (int r = 0; r < zarf.Rows.Count; r++)
            {
                string ad = zarf.Text(r, iSe).Trim();

                if (ad.Length > 0) adlar.Add(ad);
                else eksikKiris.Add((zarf.Text(r, iSt).Trim(), zarf.Text(r, iLa).Trim()));
            }
        }

        // Atanmis kesit ozelligi YALNIZ kiris satirlarindan alinir; zarfta
        // kesit adi bos kalmis kirisler icin yedektir.
        ParsedTable? atama = null;
        try
        {
            atama = wb.Bul("Frame Assignments - Section Properties", "Label",
                new[] { "Story", "Label", "Section Property" });
        }
        catch (EtabsFileException) { }

        if (atama != null)
        {
            int iSt = atama.IndexOf("Story"), iLa = atama.IndexOf("Label");
            int iPr = atama.IndexOf("Section Property");

            for (int r = 0; r < atama.Rows.Count; r++)
            {
                var anahtar = (atama.Text(r, iSt).Trim(), atama.Text(r, iLa).Trim());

                // Zarf hic yoksa eleme yapamayiz - hepsi alinir.
                if (zarf != null && !eksikKiris.Contains(anahtar)) continue;

                string ad = atama.Text(r, iPr).Trim();
                if (ad.Length > 0) adlar.Add(ad);
            }
        }

        var genislik = new SortedSet<double>();

        foreach (string ad in adlar)
        {
            double bw = KesitOlcusu.Genislik(ad, tanim);
            if (double.IsNaN(bw) || bw <= 0) continue;

            genislik.Add(Py.Round(bw / 10.0, 1));
        }

        return genislik.ToList();
    }

    /// <summary>
    /// Verilen kaynaktan okur - dosya ya da ACIK ETABS modeli.
    /// Temizleme ve uyari uretimi kaynaktan BAGIMSIZDIR.
    /// </summary>
    public static EtabsTables Load(ITabloKaynagi wb)
    {
        var uyarilar = new List<string>();

        wb.ProgramKontrolu();

        // ---------------------------------------------------------- zorunlu --
        var flexTable = wb.Bul("Concrete Beam Flexure Envelope", "Label",
                new[] { "Story", "Label", "Section", "Location", "As Top", "As Bot" })
            ?? throw new EtabsFileException(
                "Dosyada 'Concrete Beam Flexure Envelope' (kiris egilme zarfi) tablosu " +
                "bulunamadi. ETABS'ta beton kiris tasarimini calistirip bu tabloyu da " +
                "iceren bir export alin - yanlis dosya secmis olabilirsiniz.");

        var flex = CleanFlex(flexTable, uyarilar);

        var sectTable = wb.Bul("Frame Assignments - Section Properties", "Label",
                new[] { "Story", "Label", "Section Property" })
            ?? throw new EtabsFileException(
                "Dosyada 'Frame Assignments - Section Properties' tablosu bulunamadi. " +
                "Ayni export'ta bu tablo da olmali.");

        var sections = CleanSections(sectTable);

        var beamTable = wb.Bul("Beam Object Connectivity", "BeamBay",
                new[] { "Story", "BeamBay", "UniquePtI", "UniquePtJ", "Length" })
            ?? throw new EtabsFileException(
                "Dosyada 'Beam Object Connectivity' tablosu bulunamadi. Kiris " +
                "sureklilikleri ve uzunluklari icin bu tablo gerekli - ayni export'a " +
                "dahil edin.");

        var beams = CleanBeams(beamTable, uyarilar);

        var pointTable = wb.Bul("Point Object Connectivity", "UniqueName",
                new[] { "UniqueName", "Story", "X", "Y" })
            ?? throw new EtabsFileException(
                "Dosyada 'Point Object Connectivity' tablosu bulunamadi. DXF plan " +
                "yerlesimi icin dugum koordinatlari gerekli - ayni export'a dahil edin.");

        var points = CleanPoints(pointTable, uyarilar);

        // -------------------------------------------------------- opsiyonel --
        IReadOnlyList<OffsetRow>? offsets = null;
        try
        {
            var offTable = wb.Bul("Frame Assignments - End Length Offsets", "Label",
                new[] { "Story", "Label", "Offset I", "Offset J" });
            if (offTable != null) offsets = CleanOffsets(offTable, uyarilar);
        }
        catch (EtabsFileException) { offsets = null; }

        // Kolon adi sutunu "Label" ya da "ColumnBay" olabiliyor; zorunlu
        // sutun listesinde ad ARANMAZ, satir okunurken iki aday da denenir.
        var columns = Optional(wb, "Column Object Connectivity", "UniquePtI",
            new[] { "Story", "UniquePtI", "UniquePtJ" },
            t => new ColumnRow
            {
                Story = Str(t.Item1, t.Item2, "Story"),
                Label = StrAd(t.Item1, t.Item2, "Label", "ColumnBay", "Column Bay"),
                UniqueName = Str(t.Item1, t.Item2, "UniqueName"),
                UniquePtI = Str(t.Item1, t.Item2, "UniquePtI"),
                UniquePtJ = Str(t.Item1, t.Item2, "UniquePtJ"),
            });

        var axes = Optional(wb,
            new[]
            {
                "Frame Assignments - Local Axes",
                "Frame Local Axes",
                "Frame Assignments - Local Axis",
                "Local Axes - Frames",
            },
            "Label", new[] { "Story", "Label", "Angle" },
            t => new AxisRow
            {
                Story = Str(t.Item1, t.Item2, "Story"),
                Label = Str(t.Item1, t.Item2, "Label"),
                // sayisal=["Angle"] -> to_numeric(...).fillna(0.0)
                Angle = Num0(t.Item1, t.Item2, "Angle"),
            });

        AreaRow Alan((ParsedTable, int) t) => new AreaRow
        {
            Story = Str(t.Item1, t.Item2, "Story"),
            Label = StrAd(t.Item1, t.Item2, "Label", "AreaBay", "Area Bay", "WallBay", "Wall Bay"),
            UniqueName = Str(t.Item1, t.Item2, "UniqueName"),
            UniquePt1 = Str(t.Item1, t.Item2, "UniquePt1"),
            UniquePt2 = Str(t.Item1, t.Item2, "UniquePt2"),
            UniquePt3 = Str(t.Item1, t.Item2, "UniquePt3"),
            UniquePt4 = Str(t.Item1, t.Item2, "UniquePt4"),
        };
        var areas = Optional(wb, "Area Object Connectivity", "UniqueName", new[] { "Story", "UniqueName" }, Alan);
        // ETABS 23 dosya export'unda da perde tablosu "Wall Object Connectivity" adiyla gelir (2026-10-10)
        if (areas == null)
            areas = Optional(wb, "Wall Object Connectivity", "UniqueName", new[] { "Story", "UniqueName" }, Alan);

        // Burulmayi TASIYAN tablo - opsiyonel. Yoksa program bugunku gibi
        // yalnizca egilme zarfiyla calisir ve burulma hesaba girmez.
        List<TasarimOzetRow>? tasarimOzeti = null;
        try
        {
            var ozetTablo = wb.Bul("Concrete Beam Design Summary", "Label",
                new[] { "Story", "Label" });
            if (ozetTablo != null) tasarimOzeti = CleanTasarimOzeti(ozetTablo);
        }
        catch (EtabsFileException) { tasarimOzeti = null; }
        catch (Exception ex)
        {
            // Opsiyonel bir tablo yuzunden kosum DUSMEZ. (Canli modelde
            // tablo tanimi eksikse InvalidOperationException geliyordu ve
            // eklenti komple hata veriyordu.)
            tasarimOzeti = null;
            uyarilar.Add("'Concrete Beam Design Summary' okunamadi, burulma " +
                         $"hesaba katilmiyor: {ex.Message}");
        }

        if (tasarimOzeti is { Count: > 0 })
        {
            int burulmali = tasarimOzeti.Count(x => x.BurulmaVar);
            uyarilar.Add(burulmali > 0
                ? $"'Concrete Beam Design Summary' okundu ({tasarimOzeti.Count} istasyon); " +
                  $"{burulmali} istasyonda BURULMA donatisi isteniyor."
                : $"'Concrete Beam Design Summary' okundu ({tasarimOzeti.Count} istasyon); " +
                  "hicbir istasyonda burulma donatisi istenmiyor.");
        }
        else
        {
            uyarilar.Add(
                "'Concrete Beam Design Summary' tablosu yok - BURULMA hesaba " +
                "KATILMIYOR. Egilme zarfi yalnizca +/-M'den gelen As'i verir. " +
                "Burulmanin da dahil olmasi icin ETABS export'una bu tabloyu ekleyin.");
        }

        var areaSections = AlanKalinliklari(wb);
        var frameSections = CerceveOlculeri(wb);

        ParsedTable? frameAssignments = null;
        try { frameAssignments = wb.BulTam("Frame Assignments"); }
        catch (EtabsFileException) { frameAssignments = null; }

        IReadOnlyList<ForceRow>? forces = null;
        try
        {
            var forceTable = wb.Bul("Element Forces - Beams", "Beam",
                new[] { "Story", "Beam", "Output Case", "Station", "V2" });
            if (forceTable != null) forces = CleanForces(forceTable, uyarilar);
        }
        catch (EtabsFileException exc)
        {
            forces = null;
            uyarilar.Add(
                $"DIKKAT: 'Element Forces - Beams' tablosu okunamadi ({exc.Message}). " +
                "Ciroz adedi kesme kapasitesine gore belirlenemeyecek.");
        }

        // ------------------------------------------------- kapanis uyarilari --
        if (offsets == null)
            uyarilar.Add(
                "'End Length Offsets' tablosu yok: net aciklik yerine AKS uzunlugu " +
                "kullanilacak. Kisa kiris (TBDY 7.4.1.1c) tespiti bu durumda " +
                "guvenilir DEGILDIR - kirisler oldugundan uzun gorunur.");

        if (forces == null)
            uyarilar.Add(
                "DIKKAT: 'Element Forces - Beams' tablosu yok. Ciroz adedi yalnizca " +
                "GENISLIK kuralindan belirlenecek; kesme kapasitesinin gerektirdigi " +
                "ilave cirozlar HESABA KATILAMAZ. Boyuna donati adedi (>= 2+ciroz) " +
                "bu yuzden oldugundan az cikabilir ve kesme tahkiki sayfalari " +
                "uretilemez. ETABS'ta bu tabloyu da ayni export'a dahil edin.");

        SanityCheckLengths(beams, uyarilar);
        DonatiAlaniMakulMu(flex, uyarilar);
        KesitAdiKontrolu(flex, sections, frameSections, uyarilar);

        return new EtabsTables
        {
            Flex = flex,
            Sections = sections,
            Beams = beams,
            Points = points,
            Offsets = offsets,
            Forces = forces,
            Columns = columns,
            LocalAxes = axes,
            Areas = areas,
            TasarimOzeti = tasarimOzeti,
            AreaSections = areaSections,
            FrameSections = frameSections,
            FrameAssignments = frameAssignments,
            Warnings = uyarilar,
        };
    }

    // ==================================================================
    //  temizleyiciler
    // ==================================================================

    /// <summary>
    /// "Concrete Beam Design Summary" temizleyicisi.
    ///
    /// Tablo adi yonetmeligi de tasir ("... - TS 500-2000(R2018)"), bu
    /// yuzden onekle aranir. Burulma sutunlari her yonetmelikte olmayabilir;
    /// bulunamayan sutun NaN kalir, tablo yine de okunur.
    /// </summary>
    private static List<TasarimOzetRow> CleanTasarimOzeti(ParsedTable t)
    {
        int iStory = t.IndexOf("Story"), iLabel = t.IndexOf("Label");
        int iUniq = t.IndexOf("UniqueName"), iSect = t.IndexOf("DesignSect");
        int iSta = t.IndexOf("Station");

        int iTop = t.IndexOf("AsTop"), iBot = t.IndexOf("AsBot");
        int iTopT = t.IndexOf("AsTopTotal"), iBotT = t.IndexOf("AsBotTotal");
        int iV = t.IndexOf("VRebar"), iTL = t.IndexOf("TLngRebar");
        int iTT = t.IndexOf("TTrnRebar"), iAt = t.IndexOf("AtTrnTotal");

        // Alan birimi cm2 bekleniyor; mm2 gelirse cevrilir (zarf tablosunda
        // proje-A'de mm2 geliyordu - ayni tuzak burada da var).
        string aUnit = t.Unit("AsTopTotal", "AsTop", "AsBotTotal") ?? "cm2";
        double aCarpan = Units.Area(aUnit).Factor;

        // Istasyon: dosyada cm, canli modelde (kN-mm-C) mm geliyor.
        var (sf, _) = Units.Length(t.Unit("Station"));

        // Alan/uzunluk sutunlari (VRebar, TTrnRebar, AtTrnTotal): dosyada
        // cm2/m, canli modelde mm2/mm. 1 mm2/mm = 10 cm2/m.
        string pUnit = t.Unit("AtTrnTotal", "TTrnRebar", "VRebar") ?? "cm2/m";
        double pCarpan = Units.AreaPerLength(pUnit).Factor;

        double Say(int r, int i, double carp = 1.0)
            => i < 0 ? double.NaN : Units.Number(t.Text(r, i)) * carp;

        var sonuc = new List<TasarimOzetRow>(t.Rows.Count);

        for (int r = 0; r < t.Rows.Count; r++)
        {
            string beam = t.Text(r, iLabel).Trim();
            if (beam.Length == 0) continue;

            sonuc.Add(new TasarimOzetRow
            {
                Story = t.Text(r, iStory).Trim(),
                Beam = beam,
                UniqueName = iUniq >= 0 ? t.Text(r, iUniq).Trim() : "",
                Section = iSect >= 0 ? t.Text(r, iSect).Trim() : "",
                StationM = Say(r, iSta) * sf,

                AsTop = Say(r, iTop, aCarpan),
                AsBot = Say(r, iBot, aCarpan),
                AsTopTotal = Say(r, iTopT, aCarpan),
                AsBotTotal = Say(r, iBotT, aCarpan),

                VRebar = Say(r, iV) * pCarpan,
                TLngRebar = Say(r, iTL, aCarpan),
                TTrnRebar = Say(r, iTT) * pCarpan,
                AtTrnTotal = Say(r, iAt) * pCarpan,
            });
        }

        return sonuc;
    }

    private static List<FlexRow> CleanFlex(ParsedTable t, List<string> uyarilar)
    {
        int iStory = t.IndexOf("Story"), iLabel = t.IndexOf("Label");
        int iSect = t.IndexOf("Section"), iLoc = t.IndexOf("Location");
        int iTop = t.IndexOf("As Top"), iBot = t.IndexOf("As Bot");

        // Birim satirindan GERCEK cevrim. Once yalnizca "mm" araniyordu ve
        // "m²" yazan bir export'ta butun talepler 10000 kat kucuk okunuyordu.
        string unit = t.Unit("As Top", "As Bot") ?? "cm2";
        var (carpan, bilindi) = Units.Area(unit);

        if (!bilindi)
            uyarilar.Add($"DIKKAT: egilme zarfinda donati alani birimi '{unit}' " +
                         "taninmadi, cm2 kabul edildi. Yanlissa BUTUN kirisler " +
                         "yanlis donatilanir.");

        var sonuc = new List<FlexRow>(t.Rows.Count);

        for (int r = 0; r < t.Rows.Count; r++)
        {
            string loc = t.Text(r, iLoc).Trim();
            // df = df[df["Location"].isin(["End-I", "Middle", "End-J"])]
            if (loc != "End-I" && loc != "Middle" && loc != "End-J") continue;

            sonuc.Add(new FlexRow
            {
                Story = t.Text(r, iStory).Trim(),
                Beam = t.Text(r, iLabel).Trim(),
                Section = t.Text(r, iSect).Trim(),
                Location = loc,
                AsTop = Units.Number(t.Text(r, iTop)) * carpan,
                AsBot = Units.Number(t.Text(r, iBot)) * carpan,
            });
        }

        return sonuc;
    }

    private static List<SectionRow> CleanSections(ParsedTable t)
    {
        int iStory = t.IndexOf("Story"), iLabel = t.IndexOf("Label");
        int iProp = t.IndexOf("Section Property");

        var gorulen = new HashSet<(string, string)>();
        var sonuc = new List<SectionRow>();

        for (int r = 0; r < t.Rows.Count; r++)
        {
            string story = t.Text(r, iStory).Trim();
            string beam = t.Text(r, iLabel).Trim();

            // drop_duplicates(subset=["Story","Beam"]) - ILK kayit kalir
            if (!gorulen.Add((story, beam))) continue;

            sonuc.Add(new SectionRow
            {
                Story = story,
                Beam = beam,
                SectionProperty = t.Text(r, iProp).Trim(),
            });
        }

        return sonuc;
    }

    private static List<BeamRow> CleanBeams(ParsedTable t, List<string> uyarilar)
    {
        int iUniq = t.IndexOf("Unique Name"), iStory = t.IndexOf("Story");
        int iBay = t.IndexOf("BeamBay"), iPtI = t.IndexOf("UniquePtI");
        int iPtJ = t.IndexOf("UniquePtJ"), iLen = t.IndexOf("Length");

        var (f, known) = Units.Length(t.Unit("Length"));
        if (!known)
            uyarilar.Add(
                "Kiris uzunlugu ('Length') icin birim satiri okunamadi - METRE " +
                "varsayildi. ETABS export'unu 'kN, m, C' birimleriyle alirsaniz " +
                "bu belirsizlik ortadan kalkar.");

        var gorulen = new HashSet<(string, string)>();
        var sonuc = new List<BeamRow>();

        for (int r = 0; r < t.Rows.Count; r++)
        {
            string story = t.Text(r, iStory).Trim();
            string beam = t.Text(r, iBay).Trim();
            if (!gorulen.Add((story, beam))) continue;

            sonuc.Add(new BeamRow
            {
                UniqueName = t.Text(r, iUniq),
                Story = story,
                Beam = beam,
                UniquePtI = t.Text(r, iPtI).Trim(),
                UniquePtJ = t.Text(r, iPtJ).Trim(),
                Length = Units.Number(t.Text(r, iLen)) * f,
            });
        }

        return sonuc;
    }

    private static List<PointRow> CleanPoints(ParsedTable t, List<string> uyarilar)
    {
        int iName = t.IndexOf("UniqueName"), iStory = t.IndexOf("Story");
        int iX = t.IndexOf("X"), iY = t.IndexOf("Y"), iZ = t.IndexOf("Z");

        var (f, known) = Units.Length(t.Unit("X", "Y"));
        if (!known)
            uyarilar.Add(
                "Nokta koordinatlari ('X'/'Y') icin birim satiri okunamadi - METRE " +
                "varsayildi. DXF olcegi bundan etkilenir.");

        var gorulen = new HashSet<string>(StringComparer.Ordinal);
        var sonuc = new List<PointRow>();

        for (int r = 0; r < t.Rows.Count; r++)
        {
            string point = t.Text(r, iName).Trim();
            if (!gorulen.Add(point)) continue;

            sonuc.Add(new PointRow
            {
                Point = point,
                Story = t.Text(r, iStory).Trim(),
                X = Units.Number(t.Text(r, iX)) * f,
                Y = Units.Number(t.Text(r, iY)) * f,
                // Z opsiyonel: kat kotunu (kirdet "Ust Kot") buradan aliyoruz.
                Z = iZ >= 0 ? Units.Number(t.Text(r, iZ)) * f : double.NaN,
            });
        }

        return sonuc;
    }

    private static List<OffsetRow> CleanOffsets(ParsedTable t, List<string> uyarilar)
    {
        int iStory = t.IndexOf("Story"), iLabel = t.IndexOf("Label");
        int iI = t.IndexOf("Offset I"), iJ = t.IndexOf("Offset J");

        var (f, known) = Units.Length(t.Unit("Offset I", "Offset J"));
        if (!known)
            uyarilar.Add(
                "Uc offset ('Offset I'/'Offset J') icin birim satiri okunamadi - " +
                "METRE varsayildi. Net aciklik ve kisa kiris tespiti bundan etkilenir.");

        var gorulen = new HashSet<(string, string)>();
        var sonuc = new List<OffsetRow>();

        for (int r = 0; r < t.Rows.Count; r++)
        {
            string story = t.Text(r, iStory).Trim();
            string beam = t.Text(r, iLabel).Trim();
            if (!gorulen.Add((story, beam))) continue;

            sonuc.Add(new OffsetRow
            {
                Story = story,
                Beam = beam,
                // fillna(0.0) CARPMADAN once - sirasi onemli
                OffsetI = Nan0(Units.Number(t.Text(r, iI))) * f,
                OffsetJ = Nan0(Units.Number(t.Text(r, iJ))) * f,
            });
        }

        return sonuc;
    }

    private static List<ForceRow> CleanForces(ParsedTable t, List<string> uyarilar)
    {
        int iStory = t.IndexOf("Story"), iBeam = t.IndexOf("Beam");
        int iCase = t.IndexOf("Output Case"), iSta = t.IndexOf("Station");
        int iP = t.IndexOf("P"), iV2 = t.IndexOf("V2"), iV3 = t.IndexOf("V3");
        int iM3 = t.IndexOf("M3");
        var (mf, _) = Units.Moment(t.Unit("M3"));

        var (ff, fKnown) = Units.Force(t.Unit("V2", "V3", "P"));
        if (!fKnown)
            uyarilar.Add(
                "DIKKAT: kesme kuvveti ('V2') icin birim satiri okunamadi - kN " +
                "varsayildi. Birim farkliysa kesme tahkiki ve buna bagli ciroz " +
                "adedi tamamen yanlis cikar.");

        var (lf, lKnown) = Units.Length(t.Unit("Station"));
        if (!lKnown)
            uyarilar.Add(
                "'Station' icin birim satiri okunamadi - METRE varsayildi " +
                "(kesme bolgesi i/orta/j ayrimini etkiler).");

        var sonuc = new List<ForceRow>(t.Rows.Count);

        for (int r = 0; r < t.Rows.Count; r++)
        {
            string beam = t.Text(r, iBeam).Trim();
            double station = Units.Number(t.Text(r, iSta)) * lf;
            double v2 = Units.Number(t.Text(r, iV2)) * ff;

            // df[(df["Beam"] != "") & df["Station"].notna() & df["V2"].notna()]
            if (beam.Length == 0 || double.IsNaN(station) || double.IsNaN(v2)) continue;

            sonuc.Add(new ForceRow
            {
                Story = t.Text(r, iStory).Trim(),
                Beam = beam,
                OutputCase = t.Text(r, iCase).Trim(),
                Station = station,
                P = Units.Number(t.Text(r, iP)) * ff,
                V2 = v2,
                V3 = Units.Number(t.Text(r, iV3)) * ff,
                M3 = iM3 >= 0 ? Units.Number(t.Text(r, iM3)) * mf : double.NaN,
            });
        }

        return sonuc;
    }

    // ==================================================================
    //  opsiyonel tablolar
    // ==================================================================

    /// <summary>
    /// flex_io._opsiyonel portu: tablo yoksa VEYA ayristirilamazsa null doner.
    /// Mesnet geometrisi tablolari her export'ta bulunmayabilir - eksikligi
    /// hata degildir, ama sessiz de gecilmez.
    /// </summary>
    private static List<T>? Optional<T>(
        ITabloKaynagi wb, string title, string keyCol, string[] required,
        Func<(ParsedTable, int), T> kur)
        => Optional(wb, new[] { title }, keyCol, required, kur);

    /// <summary>
    /// Opsiyonel tablo - BIRDEN COK ad denenir. ETABS surumleri arasinda
    /// tablo adi kayiyor; kullanici tabloyu bulamadigini soyledi
    /// (2026-09-12), o yuzden yakin adlar da araniyor.
    /// </summary>
    private static List<T>? Optional<T>(
        ITabloKaynagi wb, string[] titles, string keyCol, string[] required,
        Func<(ParsedTable, int), T> kur)
    {
        ParsedTable? t = null;

        foreach (string title in titles)
        {
            try { t = wb.Bul(title, keyCol, required); }
            catch (EtabsFileException) { continue; }
            catch (InvalidOperationException) { continue; }   // canli modelde tanim yok

            if (t != null) break;
        }

        if (t == null) return null;

        var sonuc = new List<T>(t.Rows.Count);
        for (int r = 0; r < t.Rows.Count; r++) sonuc.Add(kur((t, r)));
        return sonuc;
    }

    private static string Str(ParsedTable t, int row, string header)
    {
        int i = t.IndexOf(header);
        return i < 0 ? "" : t.Text(row, i).Trim();
    }

    /// <summary>
    /// Adaylardan ILK bulunan sutunu okur.
    ///
    /// ETABS ayni bilgiye tabloya gore baska ad veriyor: kirisin adi
    /// "Label" ya da "BeamBay", kolonunki "ColumnBay", alaninki "AreaBay".
    /// Canli model okuyucusunda takma adlar vardi, DOSYA yolunda yoktu -
    /// kolon tablosu bu yuzden sessizce atlaniyordu.
    /// </summary>
    private static string StrAd(ParsedTable t, int row, params string[] adaylar)
    {
        foreach (var a in adaylar)
        {
            int i = t.IndexOf(a);
            if (i >= 0) return t.Text(row, i).Trim();
        }
        return "";
    }

    /// <summary>Adaylardan herhangi biri tabloda var mi?</summary>
    private static bool VarMi(ParsedTable t, params string[] adaylar)
        => adaylar.Any(a => t.IndexOf(a) >= 0);

    private static double Num0(ParsedTable t, int row, string header)
    {
        int i = t.IndexOf(header);
        return i < 0 ? 0.0 : Nan0(Units.Number(t.Text(row, i)));
    }

    private static double Nan0(double v) => double.IsNaN(v) ? 0.0 : v;

    /// <summary>
    /// flex_io._alan_kalinliklari portu: perde/doseme kesit tanimlarindan
    /// {kesit_adi: kalinlik_mm}. ETABS surumune gore tablo adi degistiginden
    /// bilinen adaylar sirayla denenir.
    /// </summary>
    /// <summary>
    /// Kesit adi -> (bw, h) mm, ETABS'in KESIT TANIM tablolarindan.
    ///
    /// Birden cok tablo taranir ve HEPSI birlestirilir: dikdortgen, tee ve
    /// L kesitler ayri sayfalarda gelir. Tee/L kesitte kirisin govde
    /// genisligi t2 (baslik genisligi) DEGIL tw'dir; tasarimda kullanilan
    /// genislik govdedir, o yuzden tw varsa o alinir.
    /// </summary>
    private static Dictionary<string, KesitOlcu> CerceveOlculeri(ITabloKaynagi wb)
    {
        string[] adaylar =
        {
            "Frame Section Property Definitions - Concrete Rectangular",
            "Frame Section Property Definitions - Concrete Tee",
            "Frame Section Property Definitions - Concrete L",
            "Frame Section Property Definitions - Rectangular",
            "Frame Section Property Definitions - General",
            "Frame Section Property Definitions - Summary",
            "Frame Section Properties - Concrete Rectangular",
            "Frame Section Properties 01 - General",
        };

        var cikti = new Dictionary<string, KesitOlcu>(StringComparer.Ordinal);

        foreach (string baslik in adaylar)
        {
            ParsedTable? t;
            try { t = wb.Bul(baslik, "Name", new[] { "Name" }); }
            catch (EtabsFileException) { continue; }

            if (t == null) continue;

            int iName = t.IndexOf("Name");
            int iH = IlkSutun(t, "t3", "Depth", "Height", "h");
            int iB = IlkSutun(t, "t2", "Width", "b");
            int iTw = IlkSutun(t, "tw", "Web Thickness", "Tw");

            if (iName < 0 || iH < 0 || iB < 0) continue;

            double fH = Units.Length(t.Unit("t3", "Depth", "Height", "h")).Factor * 1000.0;
            double fB = Units.Length(t.Unit("t2", "Width", "b")).Factor * 1000.0;
            double fW = Units.Length(t.Unit("tw", "Web Thickness", "Tw")).Factor * 1000.0;

            for (int r = 0; r < t.Rows.Count; r++)
            {
                string ad = t.Text(r, iName).Trim();
                if (ad.Length == 0) continue;

                double h = Units.Number(t.Text(r, iH)) * fH;
                double bw = Units.Number(t.Text(r, iB)) * fB;

                if (iTw >= 0)
                {
                    double tw = Units.Number(t.Text(r, iTw)) * fW;
                    if (!double.IsNaN(tw) && tw > 0) bw = tw;
                }

                if (!Makul(bw) || !Makul(h)) continue;

                // Ayni ad iki tabloda gecerse ILKI kalir - dikdortgen
                // tablosu aday listesinde once geliyor.
                cikti.TryAdd(ad, new KesitOlcu(bw, h, true));
            }
        }

        return cikti;
    }

    /// <summary>Ad yanlis okunmussa anlasilsin diye makullük araligi.</summary>
    private static bool Makul(double mm)
        => !double.IsNaN(mm) && mm >= SectionName.MinOlcuMm && mm <= SectionName.MaxOlcuMm;

    private static int IlkSutun(ParsedTable t, params string[] adlar)
    {
        foreach (string a in adlar)
        {
            int i = t.IndexOf(a);
            if (i >= 0) return i;
        }

        return -1;
    }

    private static Dictionary<string, double> AlanKalinliklari(ITabloKaynagi wb)
    {
        string[] adaylar =
        {
            "Area Section Property Definitions",
            "Shell Section Property Definitions",
            "Area Section Properties",
            "Wall Section Property Definitions",
        };

        foreach (var baslik in adaylar)
        {
            ParsedTable? t;
            try { t = wb.Bul(baslik, "Name", new[] { "Name", "Thickness" }); }
            catch (EtabsFileException) { continue; }

            if (t == null) continue;

            var (f, _) = Units.Length(t.Unit("Thickness"));
            // Kalinlik genelde mm verilir; metreye cevirip mm'ye dondurmek
            // yerine dogrudan mm'ye normalize ediliyor.
            double carpan = f * 1000.0;

            int iName = t.IndexOf("Name"), iTh = t.IndexOf("Thickness");
            var cikti = new Dictionary<string, double>(StringComparer.Ordinal);

            for (int r = 0; r < t.Rows.Count; r++)
            {
                double th = Units.Number(t.Text(r, iTh));
                if (double.IsNaN(th) || th <= 0) continue;
                cikti[t.Text(r, iName).Trim()] = th * carpan;
            }

            if (cikti.Count > 0) return cikti;
        }

        return new Dictionary<string, double>(StringComparer.Ordinal);
    }

    // ==================================================================
    //  kapanis kontrolleri
    // ==================================================================

    /// <summary>
    /// Donati alanlari makul mu? Degilse BIRIM yanlis okunmustur.
    ///
    /// 2026-09-12: "m²" birimli bir export'ta butun talepler 10000 kat
    /// kucuk okundu ve program sessizce her kirise asgari donati verdi.
    /// Bu kontrol o hatanin bir daha SESSIZ kalmamasi icin.
    /// </summary>
    private static void DonatiAlaniMakulMu(IReadOnlyList<FlexRow> flex, List<string> uyarilar)
    {
        var v = flex.SelectMany(f => new[] { f.AsTop, f.AsBot })
            .Where(x => !double.IsNaN(x) && x > 0)
            .OrderBy(x => x)
            .ToList();

        if (v.Count == 0) return;

        double ortanca = Median(v);

        // Bir kiriste 0.5 cm2'nin altinda ya da 500 cm2'nin ustunde ORTANCA
        // donati alani gercek bir binada gorulmez.
        if (ortanca >= 0.5 && ortanca <= 500.0) return;

        uyarilar.Add(
            $"DIKKAT: egilme zarfindaki ortanca donati alani {Format3g(ortanca)} cm2 " +
            "cikti. Bu bir kiris icin makul degil - tablonun BIRIM satiri yanlis " +
            "okunmus olabilir (m2 / cm2 / mm2). Butun kirisler yanlis " +
            "donatilanacagi icin bu kosumu KULLANMAYIN.");
    }

    /// <summary>
    /// Normalizasyon sonrasi kiris boylari makul mu? Degilse birim satiri
    /// yanlis okunmus olabilir - sessizce devam etmek yerine uyarilir.
    /// </summary>
    private static void SanityCheckLengths(IReadOnlyList<BeamRow> beams, List<string> uyarilar)
    {
        var L = beams.Select(b => b.Length).Where(v => !double.IsNaN(v)).OrderBy(v => v).ToList();
        if (L.Count == 0) return;

        double med = Median(L);
        if (med > 30.0 || med < 0.5)
            uyarilar.Add(
                $"DIKKAT: normalizasyon sonrasi ortanca kiris boyu {Format3g(med)} m cikti. " +
                "Bu bir bina icin makul degil - export'un uzunluk birimi yanlis " +
                "okunmus olabilir. Kisa/derin kiris tespiti ve DXF olcegi hatali olur.");
    }

    /// <summary>pandas Series.median() - cift sayida elemanda ORTALAMA.</summary>
    private static double Median(List<double> sorted)
    {
        int n = sorted.Count;
        return n % 2 == 1 ? sorted[n / 2] : (sorted[n / 2 - 1] + sorted[n / 2]) / 2.0;
    }

    /// <summary>Python'daki "%.3g" bicimi.</summary>
    private static string Format3g(double v)
    {
        string s = v.ToString("G3", System.Globalization.CultureInfo.InvariantCulture);
        return s.Replace("E+", "e+").Replace("E-", "e-");
    }

    /// <summary>
    /// Kesit adlari cozulebiliyor mu? Cozulemezse kiris donatisiz kalir.
    ///
    /// Sessiz kalmasi en tehlikeli hatalardan biri: her satir tek tek bayrak
    /// alir ama kullanici yalnizca BOS bir Excel ve BOS bir DXF gorur.
    /// </summary>
    private static void KesitAdiKontrolu(
        IReadOnlyList<FlexRow> flex, IReadOnlyList<SectionRow> sections,
        IReadOnlyDictionary<string, KesitOlcu> tanimlar, List<string> uyarilar)
    {
        var adlar = new HashSet<string>(StringComparer.Ordinal);
        foreach (var f in flex) if (f.Section.Length > 0) adlar.Add(f.Section);
        foreach (var s in sections) if (s.SectionProperty.Length > 0) adlar.Add(s.SectionProperty);

        adlar.RemoveWhere(a => a.Length == 0 || a.ToLowerInvariant() == "none");
        if (adlar.Count == 0) return;

        // ONCE kesit tanim tablosu, SONRA ad ayristirmasi.
        int tablodan = adlar.Count(a => tanimlar.ContainsKey(a));

        if (tanimlar.Count == 0)
            uyarilar.Add(
                "Kesit TANIM tablosu ('Frame Section Property Definitions - Concrete " +
                "Rectangular') export'ta yok. Kesit olculeri ADDAN ayristiriliyor; " +
                "'B40X60' gibi bir kalip gerekiyor ve addaki sayilar SANTIM kabul " +
                "ediliyor. Kesitlerinizin adi bu kalipta degilse o kirisler donatisiz " +
                "kalir. ETABS'ta bu tabloyu da ayni export'a dahil edin.");
        else if (tablodan < adlar.Count)
            uyarilar.Add(
                $"{adlar.Count - tablodan}/{adlar.Count} kesit, tanim tablosunda " +
                "bulunamadi; o kesitlerin olculeri ADDAN ayristirilacak.");

        var cozulemeyen = adlar
            .Where(a => !KesitOlcusu.Coz(a, tanimlar).Cozuldu)
            .OrderBy(a => a, StringComparer.Ordinal)
            .ToList();

        if (cozulemeyen.Count == 0) return;

        double oran = (double)cozulemeyen.Count / adlar.Count;
        string ornek = string.Join(", ", cozulemeyen.Take(5).Select(PyRepr));

        string mesaj =
            $"{cozulemeyen.Count}/{adlar.Count} kesitin olcusu COZULEMEDI " +
            $"(ornek: {ornek}). Ne kesit tanim tablosunda var, ne de adindan " +
            "ayristirilabiliyor; adda 'genislik<ayrac>yukseklik' kalibi aranir " +
            "(ayraclar: X x * / ×). Bu kesitlerdeki kirisler DONATISIZ kalir ve " +
            "DXF'e cizilmez.";

        uyarilar.Add((oran > 0.25 ? "DIKKAT: " : "") + mesaj);
    }

    /// <summary>Python repr() - tek tirnak.</summary>
    private static string PyRepr(string s) => "'" + s.Replace("'", "\\'") + "'";
}
