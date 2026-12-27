namespace KirisDone.Core.Model;

// Python tarafinda bunlarin hepsi DataFrame sutunuydu. Burada satir nesnesi
// oluyorlar: kullanim zaten satir satir (19 itertuples, 8 merge, 8 groupby),
// vektorel numara yok.
//
// Sinif (record degil) cunku sonraki adimlar (design, kesme, kapasite) bu
// satirlara sutun EKLIYOR - Python'da done_df'e yeni kolon yazmanin karsiligi.

/// <summary>Concrete Beam Flexure Envelope - donati talebi.</summary>
public sealed class FlexRow
{
    public string Story = "";
    public string Beam = "";           // ETABS'te "Label"
    public string Section = "";
    public string Location = "";       // End-I | Middle | End-J
    public double AsTop = double.NaN;  // cm2
    public double AsBot = double.NaN;  // cm2
}

/// <summary>
/// "Concrete Beam Design Summary" tablosunun BIR ISTASYONU.
///
/// Egilme zarfindan (Flexure Envelope) farki: burulma da var. TOPLAM
/// sutunlari (AsTopTotal / AsBotTotal / AtTrnTotal) egilme+burulma ve
/// kesme+burulma toplamlarini tasir; ETABS boyuna burulma donatisini
/// ust ve alta kendisi dagitir, bu yuzden dagitim karari bize kalmaz.
///
/// Bu tablo istasyon bazlidir (Location degil Station); zarf tablosunun
/// End-I / Middle / End-J yapisi burada YOKTUR.
/// </summary>
public sealed class TasarimOzetRow
{
    public string Story = "";
    public string Beam = "";            // ETABS'te "Label"
    public string UniqueName = "";
    public string Section = "";         // "DesignSect"
    public double StationM = double.NaN;

    public double AsTop = double.NaN;       // cm2, yalniz egilme
    public double AsBot = double.NaN;       // cm2, yalniz egilme
    public double AsTopTotal = double.NaN;  // cm2, egilme + burulma
    public double AsBotTotal = double.NaN;  // cm2, egilme + burulma

    public double VRebar = double.NaN;      // cm2/m, yalniz kesme
    public double TLngRebar = double.NaN;   // cm2,   burulma boyuna
    public double TTrnRebar = double.NaN;   // cm2/m, burulma enine
    public double AtTrnTotal = double.NaN;  // cm2/m, kesme + burulma

    /// <summary>Bu istasyonda burulma donatisi isteniyor mu?</summary>
    public bool BurulmaVar =>
        (TLngRebar > 0 && !double.IsNaN(TLngRebar)) ||
        (TTrnRebar > 0 && !double.IsNaN(TTrnRebar));
}

/// <summary>Frame Assignments - Section Properties.</summary>
public sealed class SectionRow
{
    public string Story = "";
    public string Beam = "";
    public string SectionProperty = "";
}

/// <summary>Beam Object Connectivity - sureklilik ve uzunluk.</summary>
public sealed class BeamRow
{
    public string UniqueName = "";
    public string Story = "";
    public string Beam = "";
    public string UniquePtI = "";
    public string UniquePtJ = "";
    public double Length = double.NaN;   // METRE
}

/// <summary>Point Object Connectivity - dugum koordinatlari.</summary>
public sealed class PointRow
{
    public string Point = "";
    public string Story = "";
    public double X = double.NaN;   // METRE
    public double Y = double.NaN;   // METRE

    /// <summary>Kot (METRE). Kat kotu buradan cikar - kirdet "Ust Kot" sutunu.</summary>
    public double Z = double.NaN;
}

/// <summary>Frame Assignments - End Length Offsets (rijit uc boylari).</summary>
public sealed class OffsetRow
{
    public string Story = "";
    public string Beam = "";
    public double OffsetI;   // METRE
    public double OffsetJ;   // METRE
}

/// <summary>Element Forces - Beams.</summary>
public sealed class ForceRow
{
    public string Story = "";
    public string Beam = "";
    public string OutputCase = "";
    public double Station = double.NaN;   // METRE
    public double P = double.NaN;         // kN
    public double V2 = double.NaN;        // kN
    public double V3 = double.NaN;        // kN
    public double M3 = double.NaN;        // kN.m (P-M3 kontrolu, 2026-11-06)
}

/// <summary>Column Object Connectivity - mesnet geometrisi (opsiyonel).</summary>
public sealed class ColumnRow
{
    public string Story = "";
    public string Label = "";
    public string UniqueName = "";
    public string UniquePtI = "";
    public string UniquePtJ = "";
}

/// <summary>Frame Assignments - Local Axes (opsiyonel).</summary>
public sealed class AxisRow
{
    public string Story = "";
    public string Label = "";
    public double Angle;
}

/// <summary>Area Object Connectivity - perde mesnetleri (opsiyonel).</summary>
public sealed class AreaRow
{
    public string Story = "";
    public string Label = "";
    public string UniqueName = "";
    public string UniquePt1 = "";
    public string UniquePt2 = "";
    public string UniquePt3 = "";
    public string UniquePt4 = "";
}
