using System.Globalization;
using System.Text;

namespace KirisDone.Core.Dxf;

/// <summary>Metin yerlesimi - ezdxf TextEntityAlignment karsiligi.</summary>
public enum TextAlign
{
    /// <summary>halign=1, valign=2</summary>
    MiddleCenter,

    /// <summary>halign=0, valign=2</summary>
    MiddleLeft,

    /// <summary>halign=2, valign=2 - metraj tablosunda sayilar hizalansin diye.</summary>
    MiddleRight,
}

/// <summary>
/// DXF R2000 (AC1015) yazici - HICBIR NuGet paketi kullanmadan.
///
/// Python tarafi ezdxf kullaniyor; burada dosya elle yaziliyor. Cizimin
/// TAMAMI dort ilkelden olusuyor (LINE, TEXT, LWPOLYLINE, CIRCLE), bu yuzden
/// kutuphane getirmeye gerek yok.
///
/// Neden R2000 ve R12 degil: LWPOLYLINE R14 ile geldi. R12 yazilsaydi
/// polilinler POLYLINE/VERTEX/SEQEND ucluleri olurdu ve cizim bugunkunden
/// YAPISAL olarak farklilasirdi.
///
/// Uretilen dosya hem AutoCAD hem ezdxf tarafindan okunabilir olmali -
/// karsilastirici (araclar\karsilastir.py) ezdxf ile aciyor.
/// </summary>
public sealed class DxfWriter
{
    private readonly StringBuilder _entities = new();
    private readonly List<(string Ad, int Renk)> _layers = new();

    /// <summary>
    /// Tutamac (handle) sayaci. R2000'de her varlik benzersiz tutamac ister.
    /// 0x100'den basliyor; altindaki degerler tablo/sozluk girdilerine ayrildi.
    /// </summary>
    private int _handle = 0x200;

    private static readonly CultureInfo Ci = CultureInfo.InvariantCulture;

    private string NextHandle() => (_handle++).ToString("X", Ci);

    public void AddLayer(string ad, int renk) => _layers.Add((ad, renk));

    // ==================================================================
    //  varliklar
    // ==================================================================

    public void AddLine(double x1, double y1, double x2, double y2, string layer)
    {
        var e = _entities;
        e.Append("0\nLINE\n5\n").Append(NextHandle()).Append('\n');
        e.Append("100\nAcDbEntity\n8\n").Append(layer).Append('\n');
        e.Append("100\nAcDbLine\n");
        e.Append("10\n").Append(F(x1)).Append("\n20\n").Append(F(y1)).Append("\n30\n0.0\n");
        e.Append("11\n").Append(F(x2)).Append("\n21\n").Append(F(y2)).Append("\n31\n0.0\n");
    }

    public void AddCircle(double x, double y, double radius, string layer)
    {
        var e = _entities;
        e.Append("0\nCIRCLE\n5\n").Append(NextHandle()).Append('\n');
        e.Append("100\nAcDbEntity\n8\n").Append(layer).Append('\n');
        e.Append("100\nAcDbCircle\n");
        e.Append("10\n").Append(F(x)).Append("\n20\n").Append(F(y)).Append("\n30\n0.0\n");
        e.Append("40\n").Append(F(radius)).Append('\n');
    }

    public void AddLwPolyline(IReadOnlyList<(double X, double Y)> points, bool closed, string layer)
    {
        var e = _entities;
        e.Append("0\nLWPOLYLINE\n5\n").Append(NextHandle()).Append('\n');
        e.Append("100\nAcDbEntity\n8\n").Append(layer).Append('\n');
        e.Append("100\nAcDbPolyline\n");
        e.Append("90\n").Append(points.Count.ToString(Ci)).Append('\n');
        e.Append("70\n").Append(closed ? "1" : "0").Append('\n');
        e.Append("43\n0.0\n");

        foreach (var (x, y) in points)
            e.Append("10\n").Append(F(x)).Append("\n20\n").Append(F(y)).Append('\n');
    }

    /// <summary>
    /// Hizalanmis TEXT. ezdxf'in <c>set_placement(..., align=...)</c> cagrisinin
    /// karsiligi: hizalama 0 disi oldugunda konum 11/21 grubundan okunur, ama
    /// ezdxf 10/20'yi de ayni degere yaziyor - burada da oyle yapiliyor.
    /// </summary>
    public void AddText(string text, double x, double y, double height,
                        double rotation, string layer, TextAlign align)
    {
        int halign = align switch
        {
            TextAlign.MiddleCenter => 1,
            TextAlign.MiddleRight => 2,
            _ => 0,
        };
        const int valign = 2;   // middle

        var e = _entities;
        e.Append("0\nTEXT\n5\n").Append(NextHandle()).Append('\n');
        e.Append("100\nAcDbEntity\n8\n").Append(layer).Append('\n');
        e.Append("100\nAcDbText\n");
        e.Append("10\n").Append(F(x)).Append("\n20\n").Append(F(y)).Append("\n30\n0.0\n");
        e.Append("40\n").Append(F(height)).Append('\n');
        e.Append("1\n").Append(Esc(text)).Append('\n');

        if (rotation != 0.0) e.Append("50\n").Append(F(rotation)).Append('\n');

        e.Append("7\nStandard\n");
        e.Append("72\n").Append(halign.ToString(Ci)).Append('\n');
        e.Append("11\n").Append(F(x)).Append("\n21\n").Append(F(y)).Append("\n31\n0.0\n");

        // R2000+ tuhafligi: 73 grubu IKINCI bir AcDbText alt sinif
        // isaretcisinden sonra gelir. Konmazsa ezdxf dusey hizalamayi okumaz.
        e.Append("100\nAcDbText\n");
        e.Append("73\n").Append(valign.ToString(Ci)).Append('\n');
    }

    // ==================================================================
    //  dosya
    // ==================================================================

    public void Save(string path)
    {
        var sb = new StringBuilder(_entities.Length + 8192);

        Header(sb);
        Tables(sb);
        Blocks(sb);

        sb.Append("0\nSECTION\n2\nENTITIES\n");
        sb.Append(_entities);
        sb.Append("0\nENDSEC\n");

        Objects(sb);
        sb.Append("0\nEOF\n");

        // ezdxf varsayilan olarak cp1252 bekler ama DXF'te $DWGCODEPAGE
        // ANSI_1252 yazdigimiz icin tutarli; Turkce karakterler zaten
        // kullanilmiyor (metinler ASCII).
        File.WriteAllText(path, sb.ToString(), new UTF8Encoding(false));
    }

    private void Header(StringBuilder sb)
    {
        sb.Append("0\nSECTION\n2\nHEADER\n");
        sb.Append("9\n$ACADVER\n1\nAC1015\n");
        sb.Append("9\n$DWGCODEPAGE\n3\nANSI_1252\n");
        sb.Append("9\n$INSUNITS\n70\n6\n");           // 6 = metre
        sb.Append("9\n$HANDSEED\n5\n").Append((_handle + 0x1000).ToString("X", Ci)).Append('\n');
        sb.Append("0\nENDSEC\n");
    }

    private void Tables(StringBuilder sb)
    {
        sb.Append("0\nSECTION\n2\nTABLES\n");

        // --- VPORT ---
        sb.Append("0\nTABLE\n2\nVPORT\n5\n8\n100\nAcDbSymbolTable\n70\n1\n");
        sb.Append("0\nVPORT\n5\n30\n100\nAcDbSymbolTableRecord\n100\nAcDbViewportTableRecord\n");
        sb.Append("2\n*Active\n70\n0\n10\n0.0\n20\n0.0\n11\n1.0\n21\n1.0\n");
        sb.Append("12\n0.0\n22\n0.0\n13\n0.0\n23\n0.0\n14\n1.0\n24\n1.0\n");
        sb.Append("15\n0.0\n25\n0.0\n16\n0.0\n26\n0.0\n36\n1.0\n");
        sb.Append("17\n0.0\n27\n0.0\n37\n0.0\n40\n100.0\n41\n1.5\n42\n50.0\n");
        sb.Append("43\n0.0\n44\n0.0\n50\n0.0\n51\n0.0\n71\n0\n72\n100\n73\n1\n");
        sb.Append("74\n3\n75\n0\n76\n0\n77\n0\n78\n0\n");
        sb.Append("0\nENDTAB\n");

        // --- LTYPE ---
        sb.Append("0\nTABLE\n2\nLTYPE\n5\n5\n100\nAcDbSymbolTable\n70\n3\n");
        LType(sb, "31", "ByBlock");
        LType(sb, "32", "ByLayer");
        LType(sb, "33", "Continuous", "Solid line");
        sb.Append("0\nENDTAB\n");

        // --- LAYER ---
        sb.Append("0\nTABLE\n2\nLAYER\n5\n2\n100\nAcDbSymbolTable\n70\n")
          .Append((_layers.Count + 1).ToString(Ci)).Append('\n');

        Layer(sb, "10", "0", 7);
        int h = 0x40;
        foreach (var (ad, renk) in _layers)
            Layer(sb, (h++).ToString("X", Ci), ad, renk);

        sb.Append("0\nENDTAB\n");

        // --- STYLE ---
        sb.Append("0\nTABLE\n2\nSTYLE\n5\n3\n100\nAcDbSymbolTable\n70\n1\n");
        sb.Append("0\nSTYLE\n5\n11\n100\nAcDbSymbolTableRecord\n100\nAcDbTextStyleTableRecord\n");
        sb.Append("2\nStandard\n70\n0\n40\n0.0\n41\n1.0\n50\n0.0\n71\n0\n42\n0.2\n");
        sb.Append("3\ntxt\n4\n\n");
        sb.Append("0\nENDTAB\n");

        // --- VIEW / UCS (bos ama bulunmali) ---
        sb.Append("0\nTABLE\n2\nVIEW\n5\n6\n100\nAcDbSymbolTable\n70\n0\n0\nENDTAB\n");
        sb.Append("0\nTABLE\n2\nUCS\n5\n7\n100\nAcDbSymbolTable\n70\n0\n0\nENDTAB\n");

        // --- APPID ---
        sb.Append("0\nTABLE\n2\nAPPID\n5\n9\n100\nAcDbSymbolTable\n70\n1\n");
        sb.Append("0\nAPPID\n5\n12\n100\nAcDbSymbolTableRecord\n100\nAcDbRegAppTableRecord\n");
        sb.Append("2\nACAD\n70\n0\n");
        sb.Append("0\nENDTAB\n");

        // --- DIMSTYLE ---
        sb.Append("0\nTABLE\n2\nDIMSTYLE\n5\nA\n100\nAcDbSymbolTable\n70\n1\n");
        sb.Append("100\nAcDbDimStyleTable\n71\n0\n");
        sb.Append("0\nDIMSTYLE\n105\n27\n100\nAcDbSymbolTableRecord\n100\nAcDbDimStyleTableRecord\n");
        sb.Append("2\nStandard\n70\n0\n");
        sb.Append("0\nENDTAB\n");

        // --- BLOCK_RECORD ---
        sb.Append("0\nTABLE\n2\nBLOCK_RECORD\n5\n1\n100\nAcDbSymbolTable\n70\n2\n");
        BlockRecord(sb, "1F", "*Model_Space");
        BlockRecord(sb, "1B", "*Paper_Space");
        sb.Append("0\nENDTAB\n");

        sb.Append("0\nENDSEC\n");
    }

    private static void LType(StringBuilder sb, string handle, string ad, string aciklama = "")
    {
        sb.Append("0\nLTYPE\n5\n").Append(handle).Append('\n');
        sb.Append("100\nAcDbSymbolTableRecord\n100\nAcDbLinetypeTableRecord\n");
        sb.Append("2\n").Append(ad).Append("\n70\n0\n3\n").Append(aciklama).Append('\n');
        sb.Append("72\n65\n73\n0\n40\n0.0\n");
    }

    private static void Layer(StringBuilder sb, string handle, string ad, int renk)
    {
        sb.Append("0\nLAYER\n5\n").Append(handle).Append('\n');
        sb.Append("100\nAcDbSymbolTableRecord\n100\nAcDbLayerTableRecord\n");
        sb.Append("2\n").Append(ad).Append("\n70\n0\n");
        sb.Append("62\n").Append(renk.ToString(Ci)).Append('\n');
        sb.Append("6\nContinuous\n370\n-3\n390\nF\n");
    }

    private static void BlockRecord(StringBuilder sb, string handle, string ad)
    {
        sb.Append("0\nBLOCK_RECORD\n5\n").Append(handle).Append('\n');
        sb.Append("100\nAcDbSymbolTableRecord\n100\nAcDbBlockTableRecord\n");
        sb.Append("2\n").Append(ad).Append("\n70\n0\n");
    }

    private static void Blocks(StringBuilder sb)
    {
        sb.Append("0\nSECTION\n2\nBLOCKS\n");
        Block(sb, "20", "21", "*Model_Space", "1F");
        Block(sb, "22", "23", "*Paper_Space", "1B");
        sb.Append("0\nENDSEC\n");
    }

    private static void Block(StringBuilder sb, string hBlock, string hEnd, string ad, string owner)
    {
        sb.Append("0\nBLOCK\n5\n").Append(hBlock).Append("\n330\n").Append(owner).Append('\n');
        sb.Append("100\nAcDbEntity\n8\n0\n100\nAcDbBlockBegin\n");
        sb.Append("2\n").Append(ad).Append("\n70\n0\n");
        sb.Append("10\n0.0\n20\n0.0\n30\n0.0\n3\n").Append(ad).Append("\n1\n\n");
        sb.Append("0\nENDBLK\n5\n").Append(hEnd).Append("\n330\n").Append(owner).Append('\n');
        sb.Append("100\nAcDbEntity\n8\n0\n100\nAcDbBlockEnd\n");
    }

    private static void Objects(StringBuilder sb)
    {
        sb.Append("0\nSECTION\n2\nOBJECTS\n");
        sb.Append("0\nDICTIONARY\n5\nC\n100\nAcDbDictionary\n281\n1\n");
        sb.Append("3\nACAD_GROUP\n350\nD\n");
        sb.Append("0\nDICTIONARY\n5\nD\n330\nC\n100\nAcDbDictionary\n281\n1\n");
        sb.Append("0\nENDSEC\n");
    }

    // ==================================================================

    /// <summary>
    /// DXF sayi bicimi. Kisa gidis-donus gosterimi; us gosteriminde de
    /// gecerli (ezdxf ve AutoCAD ikisini de okur). Tam sayilarda ".0"
    /// eklenir - DXF'te ondalik beklenen alanlar var.
    /// </summary>
    private static string F(double v)
    {
        if (double.IsNaN(v) || double.IsInfinity(v)) return "0.0";

        string s = v.ToString("R", Ci);
        if (s.IndexOf('.') < 0 && s.IndexOf('E') < 0 && s.IndexOf('e') < 0) s += ".0";
        return s;
    }

    /// <summary>DXF metninde satir sonu olamaz.</summary>
    private static string Esc(string s) => s.Replace("\r", "").Replace("\n", " ");
}
