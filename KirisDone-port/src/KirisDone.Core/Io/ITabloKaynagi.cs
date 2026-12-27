namespace KirisDone.Core.Io;

/// <summary>
/// Tablo kaynagi - .xlsx dosyasi ya da ACIK ETABS modeli.
///
/// <see cref="FlexLoader"/> bunun arkasindan calisir; temizleme, birim
/// normalizasyonu ve uyari uretimi TEK yerde kalir. Iki kaynak da ayni
/// <see cref="EtabsTables"/> nesnesini uretir, dolayisiyla bundan sonraki
/// her sey (tasarim, kesme, cizim, Excel) girdinin nereden geldigini
/// BILMEZ ve bilmemelidir.
/// </summary>
public interface ITabloKaynagi : IDisposable
{
    /// <summary>
    /// Kaynak gercekten ETABS mi? Degilse <see cref="EtabsFileException"/>.
    /// (Dosyada Program Control tablosuna bakilir; canli modelde gereksizdir.)
    /// </summary>
    void ProgramKontrolu();

    /// <summary>
    /// Tabloyu bulup ayristirir. Tablo YOKSA null doner (bu bir hata degildir,
    /// opsiyonel tablolar icin normaldir); tablo var ama beklenen sutunlar
    /// eksikse <see cref="EtabsFileException"/> firlatir.
    /// </summary>
    ParsedTable? Bul(string baslik, string keyCol, IReadOnlyList<string> required);

    /// <summary>
    /// TAM adiyla eslesen tabloyu filtresiz/birimsiz okur ("Frame Assignments").
    /// Alt-dizi eslesmesi YAPILMAZ - "Frame Assignments - Section Properties"
    /// ile karismamasi icin.
    /// </summary>
    ParsedTable? BulTam(string baslik);
}
