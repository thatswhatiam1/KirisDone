namespace KirisDone.Etabs;

/// <summary>Bir sutunun ETABS tarafi ile KirisDone tarafi arasindaki koprusu.</summary>
public sealed class SutunSpec
{
    /// <summary>KirisDone'un (FlexLoader) bekledigi ad - AYNEN yazilir.</summary>
    public required string Ad { get; init; }

    /// <summary>ETABS alan adi adaylari. Bosluk/alt cizgi/tire farklari yok sayilir.</summary>
    public required string[] Adaylar { get; init; }

    /// <summary>
    /// Birim satirina yazilacak metin. API birim satiri DONDURMEZ; degerler
    /// modelin o anki biriminde gelir. UnitScope kN-mm-C'ye kilitledigi icin
    /// burada yazilan birim GERCEKTEN o birimdir.
    /// </summary>
    public string Birim { get; init; } = "";

    /// <summary>Sutun tabloda yoksa hata degil, bos birakilir.</summary>
    public bool Opsiyonel { get; init; }

    public static SutunSpec Metin(string ad, params string[] adaylar) => new()
    {
        Ad = ad, Adaylar = adaylar.Length > 0 ? adaylar : new[] { ad },
    };

    public static SutunSpec Birimli(string ad, string birim, params string[] adaylar) => new()
    {
        Ad = ad, Adaylar = adaylar.Length > 0 ? adaylar : new[] { ad }, Birim = birim,
    };

    public SutunSpec Opsiyonelle() => new()
    {
        Ad = Ad, Adaylar = Adaylar, Birim = Birim, Opsiyonel = true,
    };
}

/// <summary>Bir tablonun ETABS karsiligi.</summary>
public sealed class TabloSpec
{
    /// <summary>FlexLoader'in aradigi baslik - anahtar budur.</summary>
    public required string Baslik { get; init; }

    /// <summary>
    /// ETABS tablo anahtari adaylari. Sabit yazilmaz, modelde ARANIR:
    /// surumler arasi kayma oluyor (egilme tablosunun gercek adi
    /// "Concrete Beam Flexure Envelope - TS 500-2000(R2018)" cikti).
    /// </summary>
    public required string[] Adaylar { get; init; }

    /// <summary>
    /// Yalnizca TAM eslesme kabul edilsin. "Frame Assignments" icin sart:
    /// alt-dizi aramasi "Frame Assignments - Section Properties"i yakalardi.
    /// </summary>
    public bool TamEslesme { get; init; }

    /// <summary>Sutun eslemesi yapilmadan tablo OLDUGU GIBI verilsin.</summary>
    public bool HamGec { get; init; }

    public IReadOnlyList<SutunSpec> Sutunlar { get; init; } = Array.Empty<SutunSpec>();

    // ==================================================================
    //  Tablo listesi
    //
    //  Sutun ADLARI FlexLoader'in bekledikleridir; DEGISTIRME.
    //  Birimler UnitScope kN-mm-C ile tutarlidir.
    // ==================================================================

    public static readonly TabloSpec[] Hepsi =
    {
        new()
        {
            Baslik = "Concrete Beam Flexure Envelope",
            Adaylar = new[]
            {
                "Concrete Beam Flexure Envelope",
                "Concrete Design 1 - Beam Flexure Envelope",
                "Beam Flexure Envelope",
            },
            Sutunlar = new[]
            {
                SutunSpec.Metin("Story"),
                SutunSpec.Metin("Label", "Label", "Beam Label", "BeamBay"),
                SutunSpec.Metin("Section",
                    "Section", "SectProp", "Section Property", "DesignSect", "AnalysisSect"),
                SutunSpec.Metin("Location", "Location", "Station Loc", "Loc", "StationLoc"),
                // kN-mm-C'de donati alani mm2 gelir; FlexLoader "mm" gorunce
                // 100'e bolup cm2 yapar. Birim metnini DEGISTIRME.
                SutunSpec.Birimli("As Top", "mm2", "As Top", "AsTop", "As Top Comb"),
                SutunSpec.Birimli("As Bot", "mm2", "As Bot", "AsBot", "As Bot Comb"),
            },
        },
        new()
        {
            // BURULMA burada. Envelope tablosunda yok; toplam sutunlari
            // (AsTopTotal / AsBotTotal / AtTrnTotal) egilme+burulma ve
            // kesme+burulma toplamlarini tasir.
            //
            // Bu tablo OPSIYONELDIR: beton kiris tasarimi kosturulmamissa
            // modelde bulunmaz, program o zaman yalnizca egilme zarfiyla
            // calisir ve burulmayi hesaba katmaz (gunlukte soyler).
            Baslik = "Concrete Beam Design Summary",
            Adaylar = new[]
            {
                "Concrete Beam Design Summary",
                "Concrete Design 1 - Beam Summary",
                "Beam Design Summary",
            },
            Sutunlar = new[]
            {
                SutunSpec.Metin("Story"),
                SutunSpec.Metin("Label", "Label", "Beam Label", "BeamBay"),
                SutunSpec.Metin("UniqueName", "UniqueName", "Unique Name").Opsiyonelle(),
                SutunSpec.Metin("DesignSect",
                    "DesignSect", "Design Sect", "Section", "SectProp").Opsiyonelle(),

                // UnitScope kN-mm-C: uzunluk mm, alan mm2, alan/uzunluk mm2/mm.
                // Birim metinlerini DEGISTIRME - FlexLoader bunlara gore cevirir.
                SutunSpec.Birimli("Station", "mm", "Station", "Loc", "StationLoc").Opsiyonelle(),

                SutunSpec.Birimli("AsTop", "mm2", "AsTop", "As Top").Opsiyonelle(),
                SutunSpec.Birimli("AsBot", "mm2", "AsBot", "As Bot").Opsiyonelle(),
                // TOPLAM sutunlarinin adi ETABS SURUMUNE GORE DEGISIYOR:
                //   23.x  -> AsTopTotal  / AsBotTotal  / AtTrnTotal
                //   22.5.1-> totTopRebar / totBotRebar / totTrnRebar
                // Ikisi de aday; ad tutmazsa burulma sessizce kaybolurdu.
                SutunSpec.Birimli("AsTopTotal", "mm2",
                    "AsTopTotal", "totTopRebar", "As Top Total", "Tot Top Rebar"),
                SutunSpec.Birimli("AsBotTotal", "mm2",
                    "AsBotTotal", "totBotRebar", "As Bot Total", "Tot Bot Rebar"),

                SutunSpec.Birimli("VRebar", "mm2/mm", "VRebar", "V Rebar").Opsiyonelle(),
                SutunSpec.Birimli("TLngRebar", "mm2", "TLngRebar", "T Lng Rebar").Opsiyonelle(),
                SutunSpec.Birimli("TTrnRebar", "mm2/mm", "TTrnRebar", "T Trn Rebar").Opsiyonelle(),
                SutunSpec.Birimli("AtTrnTotal", "mm2/mm",
                    "AtTrnTotal", "totTrnRebar", "At Trn Total", "Tot Trn Rebar").Opsiyonelle(),
            },
        },
        new()
        {
            Baslik = "Frame Assignments - Section Properties",
            Adaylar = new[] { "Frame Assignments - Section Properties" },
            Sutunlar = new[]
            {
                SutunSpec.Metin("Story"),
                SutunSpec.Metin("Label"),
                // API KISA alan anahtarlari donduruyor: dosya export'unda
                // "Section Property" gorunen sutun canli modelde "SectProp".
                // Gercek modelde yakalandi.
                SutunSpec.Metin("Section Property",
                    "Section Property", "SectProp", "Section", "Analysis Section",
                    "AnalysisSect", "DesignSect"),
            },
        },
        new()
        {
            Baslik = "Beam Object Connectivity",
            Adaylar = new[] { "Beam Object Connectivity" },
            Sutunlar = new[]
            {
                SutunSpec.Metin("Unique Name", "Unique Name", "UniqueName"),
                SutunSpec.Metin("Story"),
                SutunSpec.Metin("BeamBay", "BeamBay", "Beam Bay", "Label", "Beam"),
                // Kimlik sutunlari METIN kalir. Sayiya cevrilirse "12" yerine
                // "12.0" olur ve nokta eslestirmesi sessizce bozulur.
                SutunSpec.Metin("UniquePtI", "UniquePtI", "Unique Pt I", "PointI"),
                SutunSpec.Metin("UniquePtJ", "UniquePtJ", "Unique Pt J", "PointJ"),
                SutunSpec.Birimli("Length", "mm", "Length"),
            },
        },
        new()
        {
            Baslik = "Point Object Connectivity",
            Adaylar = new[] { "Point Object Connectivity" },
            Sutunlar = new[]
            {
                SutunSpec.Metin("UniqueName", "UniqueName", "Unique Name"),
                SutunSpec.Metin("Story"),
                SutunSpec.Birimli("X", "mm", "X"),
                SutunSpec.Birimli("Y", "mm", "Y"),
                // Kat kotu (kirdet "Ust Kot") buradan; eski surumde yoksa NaN.
                SutunSpec.Birimli("Z", "mm", "Z").Opsiyonelle(),
            },
        },
        new()
        {
            Baslik = "Frame Assignments - End Length Offsets",
            Adaylar = new[] { "Frame Assignments - End Length Offsets" },
            Sutunlar = new[]
            {
                SutunSpec.Metin("Story"),
                SutunSpec.Metin("Label"),
                SutunSpec.Birimli("Offset I", "mm", "Offset I", "OffsetI", "Length I"),
                SutunSpec.Birimli("Offset J", "mm", "Offset J", "OffsetJ", "Length J"),
            },
        },
        new()
        {
            Baslik = "Element Forces - Beams",
            Adaylar = new[] { "Element Forces - Beams" },
            Sutunlar = new[]
            {
                SutunSpec.Metin("Story"),
                SutunSpec.Metin("Beam", "Beam", "Label", "BeamBay"),
                SutunSpec.Metin("Output Case", "Output Case", "OutputCase", "Case"),
                SutunSpec.Birimli("Station", "mm", "Station", "Loc", "ElemStation"),
                SutunSpec.Birimli("P", "kN", "P").Opsiyonelle(),
                SutunSpec.Birimli("V2", "kN", "V2"),
                SutunSpec.Birimli("V3", "kN", "V3").Opsiyonelle(),
                SutunSpec.Birimli("M3", "kN-mm", "M3").Opsiyonelle(),
            },
        },
        new()
        {
            Baslik = "Column Object Connectivity",
            Adaylar = new[] { "Column Object Connectivity" },
            Sutunlar = new[]
            {
                SutunSpec.Metin("Story"),
                // Canli modelde sutun adi "ColumnBay" (kirislerdeki "BeamBay"
                // gibi); dosya export'unda "Label" gorunuyor. Gercek modelde
                // yakalandi.
                SutunSpec.Metin("Label", "Label", "ColumnBay", "Column Bay", "Column"),
                SutunSpec.Metin("UniqueName", "UniqueName", "Unique Name"),
                SutunSpec.Metin("UniquePtI", "UniquePtI", "Unique Pt I", "PointI"),
                SutunSpec.Metin("UniquePtJ", "UniquePtJ", "Unique Pt J", "PointJ"),
            },
        },
        new()
        {
            Baslik = "Frame Assignments - Local Axes",
            Adaylar = new[] { "Frame Assignments - Local Axes" },
            Sutunlar = new[]
            {
                SutunSpec.Metin("Story"),
                SutunSpec.Metin("Label"),
                SutunSpec.Birimli("Angle", "", "Angle", "Ang"),
            },
        },
        new()
        {
            Baslik = "Area Object Connectivity",
            // DUZELTME (2026-10-10, ETABS 23 / D1-V52): bu surumde "Area Object Connectivity" YOK; duvarlar
            // "Wall Object Connectivity"de (WallBay). Tablo bulunamayinca perdeler hic islenmiyor, perdeye
            // saplanan kirislerin yarisi TALI sayiliyordu. Once duvar tablosu (yalniz duvar - doseme karismaz).
            Adaylar = new[] { "Wall Object Connectivity", "Area Object Connectivity" },
            Sutunlar = new[]
            {
                SutunSpec.Metin("Story"),
                // canli modelde "AreaBay" (kirisin "BeamBay"i gibi)
                SutunSpec.Metin("Label", "Label", "AreaBay", "Area Bay", "WallBay", "Wall Bay"),
                SutunSpec.Metin("UniqueName", "UniqueName", "Unique Name"),
                SutunSpec.Metin("UniquePt1", "UniquePt1", "Unique Pt 1").Opsiyonelle(),
                SutunSpec.Metin("UniquePt2", "UniquePt2", "Unique Pt 2").Opsiyonelle(),
                SutunSpec.Metin("UniquePt3", "UniquePt3", "Unique Pt 3").Opsiyonelle(),
                SutunSpec.Metin("UniquePt4", "UniquePt4", "Unique Pt 4").Opsiyonelle(),
            },
        },
        new()
        {
            Baslik = "Area Section Property Definitions",
            Adaylar = new[]
            {
                "Area Section Property Definitions",
                "Shell Section Property Definitions",
                "Area Section Properties",
                "Wall Section Property Definitions",
                "Slab Property Definitions",
                "Wall Property Definitions",
            },
            Sutunlar = new[]
            {
                SutunSpec.Metin("Name", "Name", "Section Name", "Property"),
                SutunSpec.Birimli("Thickness", "mm", "Thickness", "Slab Thickness",
                                  "Wall Thickness", "Depth"),
            },
        },
        new()
        {
            Baslik = "Frame Assignments",
            Adaylar = new[] { "Frame Assignments" },
            TamEslesme = true,
            HamGec = true,
        },
    };

    /// <summary>
    /// Kesit TANIM tablolari. FlexLoader bu basliklarin HEPSINI tek tek
    /// sorar ve bulduklarini birlestirir: dikdortgen, tee ve L kesitler
    /// ETABS'ta ayri tablolarda durur.
    ///
    /// Olculer buradan okundugu icin kesit ADININ 'B40X60' kalibinda olmasi
    /// artik SART DEGIL.
    /// </summary>
    private static readonly string[] KesitTanimBasliklari =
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

    private static TabloSpec KesitTanimi(string baslik) => new()
    {
        Baslik = baslik,
        Adaylar = new[] { baslik },
        Sutunlar = new[]
        {
            SutunSpec.Metin("Name", "Name", "Section Name", "Property"),
            SutunSpec.Birimli("t3", "mm", "t3", "Depth", "Height", "h"),
            SutunSpec.Birimli("t2", "mm", "t2", "Width", "b"),
            SutunSpec.Birimli("tw", "mm", "tw", "Web Thickness", "Tw").Opsiyonelle(),
        },
    };

    private static readonly TabloSpec[] KesitTanimlari =
        KesitTanimBasliklari.Select(KesitTanimi).ToArray();

    /// <summary>FlexLoader'in verdigi baslikla spec bulur.</summary>
    public static TabloSpec? Bul(string baslik)
        => Hepsi.FirstOrDefault(s => string.Equals(s.Baslik, baslik, StringComparison.Ordinal))
           ?? KesitTanimlari.FirstOrDefault(
                  s => string.Equals(s.Baslik, baslik, StringComparison.Ordinal));
}
