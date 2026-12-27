namespace KirisDone.Core.Io;

/// <summary>ETABS export .xlsx dosyasindan tablo kaynagi.</summary>
public sealed class XlsxTabloKaynagi : ITabloKaynagi
{
    private readonly EtabsWorkbook _wb;

    public XlsxTabloKaynagi(string path)
    {
        string uzanti = Path.GetExtension(path).ToLowerInvariant();
        if (uzanti != ".xlsx" && uzanti != ".xlsm")
            throw new EtabsFileException(
                "Tek bir Excel (.xlsx) dosyasi secilmeli. ETABS'ta Display/Export > " +
                "Tables ile asagidaki tablolari ayni export'a dahil edin:\n" +
                "- Concrete Beam Flexure Envelope\n" +
                "- Frame Assignments - Section Properties\n" +
                "- Beam Object Connectivity\n" +
                "- Point Object Connectivity");

        _wb = new EtabsWorkbook(path);
    }

    public void ProgramKontrolu() => _wb.CheckProgramName();

    public ParsedTable? Bul(string baslik, string keyCol, IReadOnlyList<string> required)
    {
        string? sheet = _wb.FindSheet(baslik);
        return sheet == null ? null : _wb.ParseTable(sheet, keyCol, required);
    }

    public ParsedTable? BulTam(string baslik)
    {
        string? sheet = _wb.FindSheetExact(baslik);
        return sheet == null ? null : _wb.ReadRawTable(sheet);
    }

    public void Dispose() => _wb.Dispose();
}
