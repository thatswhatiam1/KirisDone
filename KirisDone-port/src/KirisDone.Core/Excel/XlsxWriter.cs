using System.Globalization;
using System.IO.Compression;
using System.Text;

namespace KirisDone.Core.Excel;

/// <summary>
/// Cok sayfali .xlsx yazici - HICBIR NuGet paketi kullanmadan.
/// (Python tarafi openpyxl kullaniyor; bir .xlsx aslinda ZIP icinde XML'dir.)
///
/// Uretilen dosyada openpyxl'in yazdiklarindan gorunume etki eden ne varsa
/// karsiligi var:
///   - baslik satiri: koyu mavi dolgu, beyaz kalin yazi, ortali, satir kaydirmali
///   - sutun genislikleri (max(10, min(30, len(baslik)+2)))
///   - A2'den dondurulmus bolme + otomatik suzgec
///   - durum sutunlarinda KOSULLU BICIMLENDIRME (OK!/NOT OK!/GEVREK/...)
///
/// Kosullu bicimlendirmede Excel dolgunun bgColor'ini esas alir; yalnizca
/// fgColor yazilirsa dosya acilir ama HICBIR RENK GORUNMEZ. Python tarafinda
/// da ayni tuzak yorumla isaretli - burada ikisi de yaziliyor.
/// </summary>
public static class XlsxWriter
{
    private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

    /// <summary>Bu metinleri iceren hucreler renklendirilir (excel_out.DURUM_RENK).</summary>
    private static readonly (string Metin, int Dxf)[] DurumRenk =
    {
        ("OK!", 0),           // yesil
        ("NOT OK!", 1),       // kirmizi
        ("GEVREK", 1),
        ("SUNEK", 0),
        ("HESAPLANAMADI", 2), // sari
    };

    private static readonly string[] DxfRenkler = { "FFC6E0B4", "FFF8CBAD", "FFFFE699" };

    public static void Write(string path, IReadOnlyList<Sheet> sheets)
    {
        if (sheets.Count == 0) throw new ArgumentException("Yazilacak sayfa yok.", nameof(sheets));

        var adlar = UniqueSheetNames(sheets);

        using var fs = new FileStream(path, FileMode.Create, FileAccess.Write);
        using var zip = new ZipArchive(fs, ZipArchiveMode.Create);

        AddEntry(zip, "[Content_Types].xml", ContentTypes(sheets.Count));
        AddEntry(zip, "_rels/.rels", RootRels());
        AddEntry(zip, "xl/workbook.xml", Workbook(adlar));
        AddEntry(zip, "xl/_rels/workbook.xml.rels", WorkbookRels(sheets.Count));
        AddEntry(zip, "xl/styles.xml", Styles());

        for (int i = 0; i < sheets.Count; i++)
            AddEntry(zip, $"xl/worksheets/sheet{i + 1}.xml", SheetXml(sheets[i]));
    }

    // ==================================================================

    private static void AddEntry(ZipArchive zip, string name, string content)
    {
        var entry = zip.CreateEntry(name, CompressionLevel.Optimal);
        using var stream = entry.Open();
        using var writer = new StreamWriter(stream, new UTF8Encoding(false));
        writer.Write(content);
    }

    // Stil indeksleri (cellXfs)
    private const int StilNormal = 0;
    private const int StilBaslik = 1;

    private static string Styles() =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        "<styleSheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">" +
        "<fonts count=\"2\">" +
        // Varsayilan yazi tipinde TEMA rengi var. openpyxl'in yazdigi
        // varsayilan font boyle; renk ogesi hic konmazsa hucrenin
        // font.color'i None olur ve karsilastirmada her veri hucresi
        // "farkli" gorunur (gorunum ayni olsa da).
        "<font><sz val=\"11\"/><color theme=\"1\"/><name val=\"Calibri\"/>" +
        "<family val=\"2\"/><scheme val=\"minor\"/></font>" +
        // Alfa 00 - tuhaf ama openpyxl boyle yaziyor: Python tarafinda
        // Font(color="FFFFFF") 6 haneli veriliyor ve openpyxl basina 00
        // ekliyor. FF yazilirsa dosya ayni gorunur ama karsilastirmada fark
        // cikar.
        "<font><b/><sz val=\"11\"/><color rgb=\"00FFFFFF\"/><name val=\"Calibri\"/></font>" +
        "</fonts>" +
        "<fills count=\"3\">" +
        "<fill><patternFill patternType=\"none\"/></fill>" +
        "<fill><patternFill patternType=\"gray125\"/></fill>" +
        "<fill><patternFill patternType=\"solid\"><fgColor rgb=\"FF1F4E78\"/>" +
        "<bgColor indexed=\"64\"/></patternFill></fill>" +
        "</fills>" +
        "<borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders>" +
        "<cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs>" +
        "<cellXfs count=\"2\">" +
        "<xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/>" +
        "<xf numFmtId=\"0\" fontId=\"1\" fillId=\"2\" borderId=\"0\" xfId=\"0\" " +
        "applyFont=\"1\" applyFill=\"1\" applyAlignment=\"1\">" +
        "<alignment horizontal=\"center\" vertical=\"center\" wrapText=\"1\"/></xf>" +
        "</cellXfs>" +
        "<cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles>" +
        // Kosullu bicimlendirme dolgulari: bgColor ESAS, fgColor da yaziliyor.
        "<dxfs count=\"3\">" +
        Dxf(DxfRenkler[0]) + Dxf(DxfRenkler[1]) + Dxf(DxfRenkler[2]) +
        "</dxfs>" +
        "</styleSheet>";

    private static string Dxf(string argb) =>
        "<dxf><fill><patternFill patternType=\"solid\">" +
        $"<fgColor rgb=\"{argb}\"/><bgColor rgb=\"{argb}\"/>" +
        "</patternFill></fill></dxf>";

    private static string SheetXml(Sheet sheet)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        sb.Append("<worksheet xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\">");

        int satirSayisi = sheet.Satirlar.Count + 1;
        int sutunSayisi = sheet.Basliklar.Count;

        sb.Append($"<dimension ref=\"A1:{ColumnName(sutunSayisi - 1)}{satirSayisi}\"/>");

        sb.Append("<sheetViews><sheetView workbookViewId=\"0\">");
        if (!sheet.Sade)
            sb.Append("<pane ySplit=\"1\" topLeftCell=\"A2\" " +
                      "activePane=\"bottomLeft\" state=\"frozen\"/>");
        sb.Append("</sheetView></sheetViews>");

        sb.Append("<sheetFormatPr defaultRowHeight=\"15\"/>");

        // --- sutun genislikleri ---
        sb.Append("<cols>");
        for (int c = 0; c < sutunSayisi; c++)
        {
            double genislik;
            if (sheet.GenisIlkSutun && c == 0) genislik = 42;
            else if (sheet.GenisIlkSutun && c == 1) genislik = 46;
            else genislik = Math.Max(10, Math.Min(30, sheet.Basliklar[c].Length + 2));

            sb.Append($"<col min=\"{c + 1}\" max=\"{c + 1}\" width=\"{genislik.ToString(Ci)}\" customWidth=\"1\"/>");
        }
        sb.Append("</cols>");

        sb.Append("<sheetData>");

        // --- baslik satiri ---
        sb.Append("<row r=\"1\">");
        for (int c = 0; c < sutunSayisi; c++)
            MetinHucre(sb, Ref(c, 1), sheet.Basliklar[c], sheet.Sade ? 0 : StilBaslik);
        sb.Append("</row>");

        // --- veri ---
        int r = 2;
        foreach (var satir in sheet.Satirlar)
        {
            sb.Append($"<row r=\"{r}\">");
            for (int c = 0; c < satir.Length; c++)
            {
                var h = satir[c];
                if (h.IsEmpty) continue;          // bos hucre YAZILMAZ

                if (h.Formul is { } f)
                {
                    // Deger yazilmaz; Excel acilista hesaplar.
                    sb.Append($"<c r=\"{Ref(c, r)}\"><f>").Append(Esc(f)).Append("</f></c>");
                }
                else if (h.Number is { } v)
                {
                    sb.Append($"<c r=\"{Ref(c, r)}\"><v>");
                    sb.Append(v.ToString("R", Ci));
                    sb.Append("</v></c>");
                }
                else if (h.Boolean is { } b)
                {
                    sb.Append($"<c r=\"{Ref(c, r)}\" t=\"b\"><v>");
                    sb.Append(b ? '1' : '0');
                    sb.Append("</v></c>");
                }
                else
                {
                    MetinHucre(sb, Ref(c, r), h.Text!, StilNormal);
                }
            }
            sb.Append("</row>");
            r++;
        }

        sb.Append("</sheetData>");

        // --- otomatik suzgec (yalnizca veri varsa; sade sayfada hic) ---
        if (!sheet.Sade && sheet.Satirlar.Count > 0)
            sb.Append($"<autoFilter ref=\"A1:{ColumnName(sutunSayisi - 1)}{satirSayisi}\"/>");

        // --- kosullu bicimlendirme ---
        if (sheet.Renklendir && sheet.Satirlar.Count > 0)
            KosulluBicim(sb, sheet, satirSayisi);

        sb.Append("</worksheet>");
        return sb.ToString();
    }

    /// <summary>
    /// Durum sutunlarini deger bazinda boyar.
    ///
    /// Sutunun "metin sutunu" olup olmadigi, Python tarafindaki gibi, SAYISAL
    /// OLMAMASINA gore belirlenir; sonra o sutunda gecen durum metinleri
    /// aranir. autoFilter'dan SONRA yazilmali - XML sirasi onemli.
    /// </summary>
    private static void KosulluBicim(StringBuilder sb, Sheet sheet, int satirSayisi)
    {
        for (int c = 0; c < sheet.Basliklar.Count; c++)
        {
            bool sayisal = false;
            var degerler = new HashSet<string>(StringComparer.Ordinal);

            foreach (var satir in sheet.Satirlar)
            {
                if (c >= satir.Length) continue;
                var h = satir[c];
                // Sayisal ve mantiksal sutunlar renklendirilmez (Python'da da
                // is_numeric_dtype / is_bool_dtype ile eleniyor).
                if (h.Number.HasValue || h.Boolean.HasValue) { sayisal = true; break; }
                if (h.Text != null) degerler.Add(h.Text);
            }

            if (sayisal || degerler.Count == 0) continue;

            string harf = ColumnName(c);
            string aralik = $"{harf}2:{harf}{satirSayisi}";

            foreach (var (metin, dxf) in DurumRenk)
            {
                if (!degerler.Contains(metin)) continue;

                sb.Append($"<conditionalFormatting sqref=\"{aralik}\">");
                sb.Append($"<cfRule type=\"cellIs\" dxfId=\"{dxf}\" priority=\"1\" operator=\"equal\">");
                sb.Append($"<formula>\"{Esc(metin)}\"</formula>");
                sb.Append("</cfRule></conditionalFormatting>");
            }
        }
    }

    private static void MetinHucre(StringBuilder sb, string reference, string text, int stil)
    {
        sb.Append($"<c r=\"{reference}\" t=\"inlineStr\"");
        if (stil != StilNormal) sb.Append($" s=\"{stil}\"");
        sb.Append("><is><t xml:space=\"preserve\">");
        sb.Append(Esc(text));
        sb.Append("</t></is></c>");
    }

    // ==================================================================

    private static string ContentTypes(int sheetCount)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        sb.Append("<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">");
        sb.Append("<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>");
        sb.Append("<Default Extension=\"xml\" ContentType=\"application/xml\"/>");
        sb.Append("<Override PartName=\"/xl/workbook.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml\"/>");
        sb.Append("<Override PartName=\"/xl/styles.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml\"/>");
        for (int i = 1; i <= sheetCount; i++)
            sb.Append($"<Override PartName=\"/xl/worksheets/sheet{i}.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml\"/>");
        sb.Append("</Types>");
        return sb.ToString();
    }

    private static string RootRels() =>
        "<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" +
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
        "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"xl/workbook.xml\"/>" +
        "</Relationships>";

    private static string Workbook(IReadOnlyList<string> adlar)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        sb.Append("<workbook xmlns=\"http://schemas.openxmlformats.org/spreadsheetml/2006/main\" ");
        sb.Append("xmlns:r=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships\"><sheets>");
        for (int i = 0; i < adlar.Count; i++)
            sb.Append($"<sheet name=\"{Esc(adlar[i])}\" sheetId=\"{i + 1}\" r:id=\"rId{i + 1}\"/>");
        sb.Append("</sheets></workbook>");
        return sb.ToString();
    }

    private static string WorkbookRels(int sheetCount)
    {
        var sb = new StringBuilder();
        sb.Append("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>");
        sb.Append("<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">");
        for (int i = 1; i <= sheetCount; i++)
            sb.Append($"<Relationship Id=\"rId{i}\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet\" Target=\"worksheets/sheet{i}.xml\"/>");
        sb.Append("<Relationship Id=\"rId1000\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles\" Target=\"styles.xml\"/>");
        sb.Append("</Relationships>");
        return sb.ToString();
    }

    internal static string Ref(int column, int row) => ColumnName(column) + row.ToString(Ci);

    internal static string ColumnName(int index)
    {
        var sb = new StringBuilder();
        int n = index;
        do
        {
            sb.Insert(0, (char)('A' + n % 26));
            n = n / 26 - 1;
        } while (n >= 0);
        return sb.ToString();
    }

    private static List<string> UniqueSheetNames(IReadOnlyList<Sheet> sheets)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var sonuc = new List<string>(sheets.Count);

        foreach (var s in sheets)
        {
            var sb = new StringBuilder();
            foreach (char ch in s.Ad)
            {
                bool yasak = ch is '[' or ']' or ':' or '*' or '?' or '/' or '\\';
                sb.Append(yasak ? ' ' : ch);
            }

            string ad = sb.ToString().Trim();
            if (ad.Length == 0) ad = "Sayfa";
            if (ad.Length > 31) ad = ad[..31].Trim();

            string aday = ad;
            int ek = 2;
            while (used.Contains(aday))
            {
                string kuyruk = $" ({ek})";
                aday = ad[..Math.Min(ad.Length, 31 - kuyruk.Length)].Trim() + kuyruk;
                ek++;
            }

            used.Add(aday);
            sonuc.Add(aday);
        }

        return sonuc;
    }

    internal static string Esc(string s)
    {
        var sb = new StringBuilder(s.Length);
        foreach (char ch in s)
        {
            switch (ch)
            {
                case '&': sb.Append("&amp;"); break;
                case '<': sb.Append("&lt;"); break;
                case '>': sb.Append("&gt;"); break;
                case '"': sb.Append("&quot;"); break;
                case '\'': sb.Append("&apos;"); break;
                default:
                    if (ch < 0x20 && ch != '\t' && ch != '\n' && ch != '\r') break;
                    sb.Append(ch);
                    break;
            }
        }
        return sb.ToString();
    }
}
