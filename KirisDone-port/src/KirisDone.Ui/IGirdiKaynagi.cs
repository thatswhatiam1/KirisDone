using KirisDone.Core.Io;

namespace KirisDone.Ui;

/// <summary>
/// Arayuzun 1. bolumu - IKI KABUK ARASINDAKI TEK FARK.
///
/// Bagimsiz exe'de bu bir dosya seciciydir; ETABS plugin'inde acik modelin
/// kunyesi + "acik modelden / dosyadan" secenegidir. Arayuzun geri kalani
/// (cap secimleri, parametreler, cikti klasoru, gunluk, diyaloglar) ikisinde
/// de AYNI koddur.
/// </summary>
public interface IGirdiKaynagi
{
    /// <summary>Bolumun basligi (LabelFrame metni).</summary>
    string Baslik { get; }

    /// <summary>Bolumun icini dolduran denetim. Arayuz bunu 1. panele koyar.</summary>
    Control PanelOlustur();

    /// <summary>
    /// Secili girdiyi okur. Kullanici bir sey secmediyse aciklayici bir
    /// mesajla <see cref="GirdiYokException"/> firlatir.
    /// </summary>
    EtabsTables Yukle(Action<string> log);

    /// <summary>
    /// YALNIZ kesit genisliklerini okur (cm). Ayarlar sayfasindaki
    /// "Projedeki genislikleri tara" bunu cagirir; tasarim tablolari
    /// (Element Forces, baglanti, offset, nokta) OKUNMAZ.
    /// </summary>
    List<double> GenislikleriTara(Action<string> log);

    /// <summary>
    /// Cikti klasoru onerisi (girdi secildiginde). Yoksa null.
    /// Dosya girdisinde dosyanin yanindaki "done-cikti"; canli modelde
    /// model dosyasinin yanindaki ayni klasor.
    /// </summary>
    string? VarsayilanCiktiKlasoru();

    /// <summary>
    /// Modeldeki yuk kombinasyonu ADLARI - tablo okumadan, hizli. Canli modelde ETABS'tan,
    /// dosya girdisinde bos (kombinasyonlar ancak kuvvet tablosu okununca belli olur).
    /// </summary>
    IReadOnlyList<string> KombinasyonAdlari() => Array.Empty<string>();

    /// <summary>
    /// Kuvvet tablosu (Element Forces - Beams) YALNIZ bu kombinasyonlarla okunsun (canli model).
    /// Bos liste = sinir yok. Buyuk modelde butun kombinasyonlarla okumak dakikalar suruyor ve
    /// ETABS'i o sure boyunca donduruyordu (2026-11-04).
    /// </summary>
    void KuvvetleriSinirla(IReadOnlyList<string> adlar) { }
}

/// <summary>Kullanici girdi secmedi / secilen girdi kullanilamaz.</summary>
public sealed class GirdiYokException : Exception
{
    public GirdiYokException(string mesaj) : base(mesaj) { }
}
