using KirisDone.Core.Model;

namespace KirisDone.Core.Io;

/// <summary>
/// load_flex_export'un dondurdugu sozlugun karsiligi.
///
/// Opsiyonel tablolar YOKSA null'dir - bos liste DEGIL. Ayrim onemli:
/// "tablo yoktu" ile "tablo vardi ama bostu" farkli seyler ve program
/// birincisinde ne kaybedildigini soyleyen bir uyari uretiyor.
/// </summary>
public sealed class EtabsTables
{
    public required IReadOnlyList<FlexRow> Flex { get; init; }
    public required IReadOnlyList<SectionRow> Sections { get; init; }
    public required IReadOnlyList<BeamRow> Beams { get; init; }
    public required IReadOnlyList<PointRow> Points { get; init; }

    public IReadOnlyList<OffsetRow>? Offsets { get; init; }
    public IReadOnlyList<ForceRow>? Forces { get; init; }
    public IReadOnlyList<ColumnRow>? Columns { get; init; }
    public IReadOnlyList<AxisRow>? LocalAxes { get; init; }
    public IReadOnlyList<AreaRow>? Areas { get; init; }

    /// <summary>
    /// "Concrete Beam Design Summary" - BURULMA burada. Opsiyonel: eski
    /// export'larda (orn. proje-A) bu tablo yok, o zaman program bugunku
    /// gibi yalnizca egilme zarfiyla calisir.
    /// </summary>
    public IReadOnlyList<TasarimOzetRow>? TasarimOzeti { get; init; }

    /// <summary>Kesit adi -> kalinlik (mm). Bulunamazsa BOS sozluk.</summary>
    public required IReadOnlyDictionary<string, double> AreaSections { get; init; }

    /// <summary>
    /// Kesit adi -> GERCEK olculer, ETABS'in kesit TANIM tablosundan
    /// (t2 / t3 / tw). Kiris ve kolon genisligi ONCE buradan okunur; ad
    /// ayristirmasi yalnizca burada bulunamayan kesitler icin yedektir.
    ///
    /// Tanim tablosu export'a konmamissa BOS gelir ve yukleyici bunu uyari
    /// olarak yazar - program sessizce isme dusmez.
    /// </summary>
    public required IReadOnlyDictionary<string, KesitOlcu> FrameSections { get; init; }

    /// <summary>Ham "Frame Assignments" tablosu - ana Excel'e oldugu gibi yazilir.</summary>
    public ParsedTable? FrameAssignments { get; init; }

    public required IReadOnlyList<string> Warnings { get; init; }
}
