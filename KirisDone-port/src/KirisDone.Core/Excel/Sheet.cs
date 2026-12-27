using System.Globalization;

namespace KirisDone.Core.Excel;

/// <summary>
/// Bir hucre: ya metin ya sayi. Ikisi de yoksa hucre BOS kalir (sifir DEGIL).
/// </summary>
public readonly struct Cell
{
    public string? Text { get; }
    public double? Number { get; }

    /// <summary>
    /// Mantiksal hucre. Metin DEGIL: openpyxl Python bool'unu gercek bir
    /// mantiksal hucre (t="b") olarak yaziyor ve geri okundugunda True/False
    /// donuyor. "TRUE" metni yazilsaydi karsilastirmada fark cikardi.
    /// </summary>
    public bool? Boolean { get; }

    private Cell(string? text, double? number, bool? boolean)
    {
        Text = text;
        Number = number;
        Boolean = boolean;
    }

    public static readonly Cell Empty = new(null, null, null);

    public static Cell Txt(string? s)
        => string.IsNullOrEmpty(s) ? Empty : new Cell(s, null, null);

    /// <summary>NaN bos hucre olur - Python'da NaN'in Excel'e bos gitmesi gibi.</summary>
    public static Cell Num(double v)
        => double.IsNaN(v) || double.IsInfinity(v) ? Empty : new Cell(null, v, null);

    public static Cell Bool(bool v) => new(null, null, v);

    /// <summary>
    /// Excel FORMULU. Deger degil formul yazilir; muhendis hucreye tiklayinca
    /// hesabi gorur ve girdiyi degistirdiginde tablo yeniden hesaplar.
    /// TS500 kesme hesabinin takip edilebilir olmasi icin.
    /// </summary>
    public string? Formul { get; private init; }

    public static Cell F(string formul) => new(null, null, null) { Formul = formul };

    public bool IsEmpty => Text == null && Number == null && Boolean == null && Formul == null;

    public string Goster() => Number.HasValue
        ? Number.Value.ToString("R", CultureInfo.InvariantCulture)
        : Boolean.HasValue ? (Boolean.Value ? "True" : "False")
        : Text ?? "";
}

/// <summary>Excel'e yazilacak tek sayfa.</summary>
public sealed class Sheet
{
    public string Ad { get; }
    public List<string> Basliklar { get; } = new();
    public List<Cell[]> Satirlar { get; } = new();

    /// <summary>Durum sutunlari renklendirilsin mi?</summary>
    public bool Renklendir { get; set; } = true;

    /// <summary>Parametreler sayfasi icin: A=42, B=46 genisligi.</summary>
    public bool GenisIlkSutun { get; set; }

    /// <summary>
    /// SADE sayfa: baslikta renk yok, otomatik suzgec yok, dondurulmus bolme
    /// yok. Baska bir programa (Revit) okutulan dosyalar icin - suzgec oklari
    /// ve renkli baslik oralarda gurultu oluyor.
    /// </summary>
    public bool Sade { get; set; }

    public Sheet(string ad) => Ad = ad;

    public void Ekle(params Cell[] hucreler) => Satirlar.Add(hucreler);
}
