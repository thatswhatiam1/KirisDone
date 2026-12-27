using System.Text.RegularExpressions;

namespace KirisDone.Core.Io;

/// <summary>Secilen dosya beklenen ETABS tablolarini icermiyor / yanlis dosya.</summary>
public sealed class EtabsFileException : Exception
{
    public EtabsFileException(string message) : base(message) { }
}

/// <summary>
/// Ayristirilmis bir tablo: sutun adlari, birim satiri ve veri satirlari.
/// (flex_io._parse_ws_table'in dondurdugu (DataFrame, units) ciftinin karsiligi.)
/// </summary>
public sealed class ParsedTable
{
    public required string SheetName { get; init; }
    public required IReadOnlyList<string> Headers { get; init; }

    /// <summary>Sutun adi -> birim metni. Birimi olmayan sutun burada YOKTUR.</summary>
    public required IReadOnlyDictionary<string, string> Units { get; init; }

    /// <summary>Veri satirlari - Headers ile ayni uzunlukta.</summary>
    public required IReadOnlyList<string[]> Rows { get; init; }

    private Dictionary<string, int>? _index;

    /// <summary>Sutun indeksi; yoksa -1.</summary>
    public int IndexOf(string header)
    {
        _index ??= BuildIndex();
        return _index.TryGetValue(header, out int i) ? i : -1;
    }

    public bool Has(string header) => IndexOf(header) >= 0;

    /// <summary>Hucre metni; sutun yoksa bos dize.</summary>
    public string Text(int row, int col)
        => col >= 0 && col < Rows[row].Length ? Rows[row][col] : "";

    public string? Unit(params string[] headers)
    {
        foreach (var h in headers)
            if (Units.TryGetValue(h, out string? u) && u.Length > 0) return u;
        return null;
    }

    private Dictionary<string, int> BuildIndex()
    {
        // flex_io: idx = {name: i for i, name in enumerate(header) if name}
        // Ayni ad iki kez gecerse SONUNCU kazanir (dict yeniden atar).
        var d = new Dictionary<string, int>(StringComparer.Ordinal);
        for (int i = 0; i < Headers.Count; i++)
            if (Headers[i].Length > 0) d[Headers[i]] = i;
        return d;
    }
}

/// <summary>
/// ETABS export'undaki tablolari bulur ve ayristirir.
///
/// Tablolar sekme adina gore DEGIL, sayfanin ilk satirindaki
/// "TABLE:  &lt;Baslik&gt;" metnine gore bulunur: Excel sekme adi 31 karakterle
/// sinirli oldugundan ETABS adlari kirpiyor ("Conc Bm Flx Env - TS 500-R2018"),
/// gercek ad ise 1. satirda tam duruyor
/// ("Concrete Beam Flexure Envelope - TS 500-2000(R2018)").
///
/// flex_io'nun _find_table_ws / _find_exact_table_ws / _parse_ws_table /
/// _read_raw_table islevlerinin portudur; davranis farklari BILEREK
/// korunmustur (bkz. yorumlar).
/// </summary>
public sealed class EtabsWorkbook : IDisposable
{
    private readonly XlsxReader _reader;

    /// <summary>Sayfa adi -> 1. satirdaki baslik hucresi (yoksa null).</summary>
    private readonly Dictionary<string, string?> _titles = new(StringComparer.Ordinal);

    private static readonly Regex TableOnEki =
        new(@"^table:?\s*", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public EtabsWorkbook(string path)
    {
        _reader = new XlsxReader(path);

        foreach (var sheet in _reader.SheetNames)
        {
            string? baslik = null;

            foreach (var row in _reader.Rows(sheet))
            {
                // Yalnizca ILK satira bakilir.
                // openpyxl: next((c for c in first_row if isinstance(c, str)), None)
                // -> ilk METIN hucresi. Bos dize de metindir ve bulundugunda
                //    arama DURUR (sonraki hucrelere bakilmaz).
                foreach (var cell in row)
                {
                    if (cell.IsText) { baslik = cell.Text; break; }
                }
                break;
            }

            _titles[sheet] = baslik;
        }
    }

    /// <summary>Ilk satirinda verilen metni ICEREN ilk sayfa (flex_io._find_table_ws).</summary>
    public string? FindSheet(string titleSubstring)
    {
        string needle = titleSubstring.ToLowerInvariant();

        foreach (var sheet in _reader.SheetNames)
        {
            string? baslik = _titles[sheet];
            // openpyxl: if title_cell and needle in title_cell.lower()
            // Bos dize FALSY'dir - o sayfa atlanir, siradaki hucreye bakilmaz.
            if (string.IsNullOrEmpty(baslik)) continue;
            if (baslik.ToLowerInvariant().Contains(needle)) return sheet;
        }

        return null;
    }

    /// <summary>
    /// TAM eslesme (flex_io._find_exact_table_ws). "Frame Assignments" ararken
    /// "Frame Assignments - Section Properties" ile KARISMAMASI icin gerekli.
    /// Bastaki "TABLE:" on eki soyulur.
    /// </summary>
    public string? FindSheetExact(string title)
    {
        string needle = title.Trim().ToLowerInvariant();

        foreach (var sheet in _reader.SheetNames)
        {
            string? baslik = _titles[sheet];
            if (string.IsNullOrEmpty(baslik)) continue;

            string temiz = TableOnEki.Replace(baslik.Trim(), "").Trim();
            if (temiz.ToLowerInvariant() == needle) return sheet;
        }

        return null;
    }

    /// <summary>
    /// Sayfayi ayristirir: baslik satiri + opsiyonel birim satiri + veri.
    /// (flex_io._parse_ws_table portu.)
    ///
    /// Baslik satiri, icinde <paramref name="keyCol"/> adinda bir hucre
    /// bulunan ILK satirdir. Ondan sonraki satirda keyCol hucresi BOSSA o
    /// satir birim satiridir; degilse veri satiridir ve geri itilir.
    /// </summary>
    public ParsedTable ParseTable(string sheetName, string keyCol, IEnumerable<string> required)
    {
        string[]? header = null;
        var rows = new List<string[]>();
        var units = new Dictionary<string, string>(StringComparer.Ordinal);

        Dictionary<string, int> idx = new(StringComparer.Ordinal);
        int keyIndex = -1;
        bool birimSatiriBakildi = false;

        foreach (var row in _reader.Rows(sheetName))
        {
            if (header == null)
            {
                // openpyxl: any(isinstance(c, str) and c.strip() == key_col ...)
                bool bulundu = false;
                foreach (var c in row)
                {
                    if (c.IsText && c.Text.Trim() == keyCol) { bulundu = true; break; }
                }
                if (!bulundu) continue;

                // header = [c.strip() if isinstance(c, str) else c for c in row]
                header = row.Select(c => c.IsText ? c.Text.Trim() : c.Text).ToArray();

                for (int i = 0; i < header.Length; i++)
                    if (header[i].Length > 0) idx[header[i]] = i;

                var eksik = required.Where(c => !idx.ContainsKey(c)).ToList();
                if (eksik.Count > 0)
                    throw new EtabsFileException(
                        $"'{sheetName}' sayfasinda beklenen sutunlar eksik: [{string.Join(", ", eksik)}]");

                keyIndex = idx[keyCol];
                continue;
            }

            if (!birimSatiriBakildi)
            {
                birimSatiriBakildi = true;

                // key_val = peek[idx[key_col]] if idx[key_col] < len(peek) else None
                var keyCell = keyIndex < row.Length ? row[keyIndex] : XlsxReader.Cell.Empty;
                bool keyBos = !keyCell.HasValue || keyCell.Text.Length == 0;

                if (keyBos)
                {
                    // Birim satiri: yalnizca DOLU metin hucreleri birim sayilir.
                    foreach (var (ad, i) in idx)
                    {
                        if (i >= row.Length) continue;
                        var c = row[i];
                        if (c.IsText && c.Text.Trim().Length > 0) units[ad] = c.Text.Trim();
                    }
                    continue;   // birim satiri veri DEGILDIR
                }
                // Bos degilse: bu bir veri satiri, asagida islenecek.
            }

            // Veri satiri. key hucresi bossa satir atlanir.
            var key = keyIndex < row.Length ? row[keyIndex] : XlsxReader.Cell.Empty;
            if (!key.HasValue || key.Text.Length == 0) continue;

            var kayit = new string[header.Length];
            for (int i = 0; i < header.Length; i++)
                kayit[i] = i < row.Length ? row[i].Text : "";
            rows.Add(kayit);
        }

        if (header == null)
            throw new EtabsFileException(
                $"'{sheetName}' sayfasinda baslik satiri ('{keyCol}' sutunu iceren) bulunamadi.");

        return new ParsedTable
        {
            SheetName = sheetName,
            Headers = header,
            Units = units,
            Rows = rows,
        };
    }

    /// <summary>
    /// "TABLE" basligi olan sayfayi filtresiz/birimsiz OLDUGU GIBI okur
    /// (flex_io._read_raw_table portu). Baslik satirindan sonraki her DOLU
    /// satir veridir - birim satiri diye bir kavram yoktur.
    /// </summary>
    public ParsedTable ReadRawTable(string sheetName)
    {
        string[]? header = null;
        var rows = new List<string[]>();
        bool tableSatiriGoruldu = false;

        foreach (var row in _reader.Rows(sheetName))
        {
            if (!tableSatiriGoruldu)
            {
                // first = ilk None OLMAYAN hucre; "TABLE" ile basliyor mu?
                XlsxReader.Cell? ilk = null;
                foreach (var c in row)
                {
                    if (c.HasValue) { ilk = c; break; }
                }
                if (ilk is { IsNumber: false } v &&
                    v.Text.Trim().StartsWith("TABLE", StringComparison.OrdinalIgnoreCase))
                    tableSatiriGoruldu = true;
                continue;
            }

            if (header == null)
            {
                // kolonlar = ad varsa kirpilmis ad, yoksa "SutunN"
                header = row.Select((c, i) =>
                    c.IsText && c.Text.Trim().Length > 0 ? c.Text.Trim() : $"Sutun{i + 1}")
                    .ToArray();
                continue;
            }

            // kayitlar = [row for row in rows_iter if row and any(c is not None ...)]
            if (row.Length == 0 || !row.Any(c => c.HasValue)) continue;

            var kayit = new string[header.Length];
            for (int i = 0; i < header.Length; i++)
                kayit[i] = i < row.Length ? row[i].Text : "";
            rows.Add(kayit);
        }

        if (header == null)
            throw new EtabsFileException($"'{sheetName}' sayfasinda TABLE basligi bulunamadi.");

        return new ParsedTable
        {
            SheetName = sheetName,
            Headers = header,
            Units = new Dictionary<string, string>(),
            Rows = rows,
        };
    }

    /// <summary>Program Control sayfasindan ProgramName dogrulamasi.</summary>
    public void CheckProgramName()
    {
        string? sheet = FindSheet("Program Control");
        if (sheet == null) return;

        string[]? header = null;
        int i = -1;
        int satir = 0;

        foreach (var row in _reader.Rows(sheet))
        {
            if (++satir > 8) break;

            if (header == null)
            {
                for (int k = 0; k < row.Length; k++)
                {
                    if (row[k].IsText && row[k].Text.Trim() == "ProgramName") { i = k; break; }
                }
                if (i >= 0) header = row.Select(c => c.Text).ToArray();
                continue;
            }

            if (i >= row.Length) continue;
            var c = row[i];
            if (!c.HasValue || c.Text.Length == 0) continue;

            if (!c.Text.ToLowerInvariant().Contains("etabs"))
                throw new EtabsFileException(
                    $"Dosya ETABS ciktisi gibi gorunmuyor (ProgramName='{c.Text}').");
            break;
        }
    }

    public void Dispose() => _reader.Dispose();
}
