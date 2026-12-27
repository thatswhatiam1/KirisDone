using System.Globalization;
using System.IO.Compression;
using System.Xml;

namespace KirisDone.Core.Io;

/// <summary>
/// .xlsx okuyucu - HICBIR NuGet paketi kullanmadan.
///
/// Bir .xlsx, icinde XML dosyalari olan bir ZIP'tir. Sayfalar
/// <see cref="XmlReader"/> ile AKITILARAK okunur: gercek ETABS export'lari
/// 20 MB'i asiyor (proje-A: 22 MB, 222 bin kuvvet satiri) ve dosyayi tumden
/// bellege almak gereksiz.
///
/// Hucre turu KORUNUR (<see cref="Cell.IsNumber"/>): ETABS kimlik sutunlarini
/// (UniquePtI, UniqueName) METIN olarak yaziyor, yalnizca gercek olculeri
/// (Length, X, Y) sayi olarak. Bu ayrimi kaybetmek "1692" yerine "1692.0"
/// uretir ve nokta eslestirmesini sessizce bozar.
/// </summary>
public sealed class XlsxReader : IDisposable
{
    private readonly ZipArchive _zip;
    private string[] _sharedStrings = Array.Empty<string>();

    /// <summary>Sayfa adlari - dosyadaki sirayla.</summary>
    public IReadOnlyList<string> SheetNames { get; }

    private readonly Dictionary<string, string> _sheetPaths = new(StringComparer.Ordinal);

    public XlsxReader(string path)
    {
        _zip = ZipFile.OpenRead(path);
        _sharedStrings = ReadSharedStrings();

        var relations = ReadWorkbookRelations();
        var names = new List<string>();

        foreach (var (name, relId) in ReadWorkbookSheets())
        {
            if (!relations.TryGetValue(relId, out string? target)) continue;

            // Hedef "worksheets/sheet1.xml" ya da "/xl/worksheets/sheet1.xml"
            // olabilir; ikisini de xl/ kokune normalize ediyoruz.
            string entry = target.StartsWith('/')
                ? target.TrimStart('/')
                : "xl/" + target;

            names.Add(name);
            _sheetPaths[name] = entry;
        }

        SheetNames = names;
    }

    /// <summary>
    /// Tek bir hucre: metin degeri, sayi mi oldugu ve dosyada VAR mi oldugu.
    ///
    /// <see cref="HasValue"/> neden gerekli: openpyxl hic olmayan hucreye
    /// <c>None</c>, bos metin hucresine <c>''</c> doner ve flex_io bu ikisini
    /// AYNI SAYMAZ. <c>_find_table_ws</c> satirdaki ilk METIN hucresine bakar;
    /// o hucre <c>''</c> ise baslik bos sayilip sayfa tumden atlanir,
    /// <c>None</c> ise siradaki hucreye gecilir. Ayrimi kaybetmek tablo
    /// bulmayi sessizce degistirirdi.
    ///
    /// ETABS gercekten bos metin hucresi yaziyor: birim satirinda birimi
    /// olmayan sutunlar <c>''</c> olarak geliyor.
    /// </summary>
    public readonly struct Cell
    {
        public string Text { get; }
        public bool IsNumber { get; }

        /// <summary>Hucre dosyada var mi? (openpyxl'de None olmayan)</summary>
        public bool HasValue { get; }

        public Cell(string text, bool isNumber, bool hasValue = true)
        {
            Text = text;
            IsNumber = isNumber;
            HasValue = hasValue;
        }

        /// <summary>Dosyada hic olmayan hucre - openpyxl karsiligi None.</summary>
        public static readonly Cell Empty = new("", false, false);

        /// <summary>openpyxl'de str olan hucre (bos dize de str'dir).</summary>
        public bool IsText => HasValue && !IsNumber;

        public override string ToString() => Text;
    }

    /// <summary>
    /// Sayfayi satir satir akitir. Bos satirlar da (bos dizi olarak) doner ki
    /// satir numaralari korunsun. Eksik hucreler <see cref="Cell.Empty"/> olur.
    /// </summary>
    public IEnumerable<Cell[]> Rows(string sheetName)
    {
        if (!_sheetPaths.TryGetValue(sheetName, out string? entryPath))
            throw new InvalidOperationException($"'{sheetName}' sayfasi dosyada yok.");

        var entry = _zip.GetEntry(entryPath)
            ?? throw new InvalidOperationException($"'{entryPath}' ZIP icinde bulunamadi.");

        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            IgnoreWhitespace = true,
            IgnoreComments = true,
            DtdProcessing = DtdProcessing.Prohibit,
        });

        int beklenen = 1;   // XML'de atlanan satirlari bos satirla dolduruyoruz

        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || reader.Name != "row") continue;

            int satirNo = beklenen;
            string? r = reader.GetAttribute("r");
            if (r != null && int.TryParse(r, NumberStyles.Integer, CultureInfo.InvariantCulture, out int parsed))
                satirNo = parsed;

            for (; beklenen < satirNo; beklenen++)
                yield return Array.Empty<Cell>();

            var hucreler = ReadRow(reader);
            beklenen = satirNo + 1;
            yield return hucreler;
        }
    }

    private Cell[] ReadRow(XmlReader reader)
    {
        if (reader.IsEmptyElement) return Array.Empty<Cell>();

        var hucreler = new List<Cell>();
        using var satir = reader.ReadSubtree();
        satir.Read();   // <row>

        while (satir.Read())
        {
            if (satir.NodeType != XmlNodeType.Element || satir.Name != "c") continue;

            int sutun = hucreler.Count;
            string? r = satir.GetAttribute("r");
            if (r != null)
            {
                int i = ColumnIndex(r);
                if (i >= 0) sutun = i;
            }

            string tur = satir.GetAttribute("t") ?? "n";
            Cell hucre = ReadCell(satir, tur);

            while (hucreler.Count < sutun) hucreler.Add(Cell.Empty);
            if (hucreler.Count == sutun) hucreler.Add(hucre);
            else hucreler[sutun] = hucre;
        }

        return hucreler.ToArray();
    }

    private Cell ReadCell(XmlReader reader, string tur)
    {
        if (reader.IsEmptyElement) return Cell.Empty;

        string deger = "";
        bool inlineMetin = false;

        using var hucre = reader.ReadSubtree();
        hucre.Read();   // <c>

        while (hucre.Read())
        {
            if (hucre.NodeType != XmlNodeType.Element) continue;

            if (hucre.Name == "v")
            {
                deger = hucre.ReadElementContentAsString();
            }
            else if (hucre.Name == "is")
            {
                // Satir ici dize: <is> altindaki TUM <t>'ler birlestirilir
                // (bicimli metin birden cok <r><t> parcasina bolunebiliyor).
                deger = ReadAllText(hucre);
                inlineMetin = true;
            }
        }

        return tur switch
        {
            "s" => new Cell(SharedString(deger), false),
            "inlineStr" => new Cell(deger, false),
            "str" => new Cell(deger, false),        // formul sonucu metin
            "b" => new Cell(deger == "1" ? "TRUE" : "FALSE", false),
            "e" => new Cell(deger, false),          // hata degeri
            // Varsayilan (t yok = sayisal): <v> hic gelmediyse hucre BOSTUR,
            // openpyxl da None doner. Bos dizeli metin hucresiyle karistirma.
            _ => inlineMetin ? new Cell(deger, false)
               : deger.Length > 0 ? new Cell(deger, true)
               : Cell.Empty,
        };
    }

    private string SharedString(string index)
    {
        if (int.TryParse(index, NumberStyles.Integer, CultureInfo.InvariantCulture, out int i)
            && i >= 0 && i < _sharedStrings.Length)
            return _sharedStrings[i];
        return "";
    }

    private static string ReadAllText(XmlReader reader)
    {
        var sb = new System.Text.StringBuilder();
        using var alt = reader.ReadSubtree();
        alt.Read();
        while (alt.Read())
        {
            if (alt.NodeType == XmlNodeType.Element && alt.Name == "t")
                sb.Append(alt.ReadElementContentAsString());
        }
        return sb.ToString();
    }

    private string[] ReadSharedStrings()
    {
        var entry = _zip.GetEntry("xl/sharedStrings.xml");
        if (entry == null) return Array.Empty<string>();

        var liste = new List<string>();
        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            IgnoreWhitespace = true,
            DtdProcessing = DtdProcessing.Prohibit,
        });

        while (reader.Read())
        {
            if (reader.NodeType == XmlNodeType.Element && reader.Name == "si")
                liste.Add(reader.IsEmptyElement ? "" : ReadAllText(reader));
        }

        return liste.ToArray();
    }

    private IEnumerable<(string Name, string RelId)> ReadWorkbookSheets()
    {
        var entry = _zip.GetEntry("xl/workbook.xml");
        if (entry == null) yield break;

        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            IgnoreWhitespace = true,
            DtdProcessing = DtdProcessing.Prohibit,
        });

        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || reader.Name != "sheet") continue;

            string ad = reader.GetAttribute("name") ?? "";
            string rel = reader.GetAttribute("r:id")
                         ?? reader.GetAttribute("id")
                         ?? "";
            if (ad.Length > 0 && rel.Length > 0) yield return (ad, rel);
        }
    }

    private Dictionary<string, string> ReadWorkbookRelations()
    {
        var sonuc = new Dictionary<string, string>(StringComparer.Ordinal);
        var entry = _zip.GetEntry("xl/_rels/workbook.xml.rels");
        if (entry == null) return sonuc;

        using var stream = entry.Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            IgnoreWhitespace = true,
            DtdProcessing = DtdProcessing.Prohibit,
        });

        while (reader.Read())
        {
            if (reader.NodeType != XmlNodeType.Element || reader.Name != "Relationship") continue;

            string id = reader.GetAttribute("Id") ?? "";
            string hedef = reader.GetAttribute("Target") ?? "";
            if (id.Length > 0 && hedef.Length > 0) sonuc[id] = hedef;
        }

        return sonuc;
    }

    /// <summary>"B3" -> 1, "AB12" -> 27. Cozulemezse -1.</summary>
    internal static int ColumnIndex(string cellRef)
    {
        int n = 0;
        int i = 0;

        while (i < cellRef.Length)
        {
            char c = cellRef[i];
            if (c >= 'A' && c <= 'Z') n = n * 26 + (c - 'A' + 1);
            else if (c >= 'a' && c <= 'z') n = n * 26 + (c - 'a' + 1);
            else break;
            i++;
        }

        return n > 0 ? n - 1 : -1;
    }

    public void Dispose() => _zip.Dispose();
}
