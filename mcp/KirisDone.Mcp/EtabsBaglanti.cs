using System.Diagnostics;
using CSiAPIv1;

namespace KirisDone.Mcp;

/// <summary>
/// ACIK ETABS'a baglanti. Sunucu ETABS'i BASLATMAZ ve KAPATMAZ (kullanici karari 2026-12-27):
/// kullanicinin actigi modelde calisir, isi bitince ETABS acik kalir.
///
/// Once cHelper.GetObject (calisan son ETABS), olmazsa her ETABS surecine GetObjectProcess denenir.
/// Baglanti onbellekte tutulur; her cagrida canli mi diye bakilir, kopmussa yeniden kurulur
/// (kullanici ETABS'i kapatip yeniden acmis olabilir).
/// </summary>
internal sealed class EtabsBaglanti
{
    private const string ProgId = "CSI.ETABS.API.ETABSObject";
    private cOAPI? _etabs;

    public cSapModel Model()
    {
        if (_etabs != null)
        {
            try
            {
                var m = _etabs.SapModel;
                _ = m.GetModelFilename(true);
                return m;
            }
            catch
            {
                _etabs = null;      // ETABS kapanmis ya da yeniden acilmis
            }
        }

        var surecler = Process.GetProcessesByName("ETABS");
        if (surecler.Length == 0)
            throw new AracHatasi("ETABS acik degil. ETABS'i acin, modeli yukleyin (analiz ve betonarme tasarim " +
                                 "yapilmis olmali), sonra tekrar deneyin. Sunucu ETABS'i kendisi baslatmaz.");

        cHelper yardimci = new Helper();
        var denemeler = new List<string>();

        try
        {
            _etabs = yardimci.GetObject(ProgId);
        }
        catch (Exception ex)
        {
            denemeler.Add("GetObject: " + ex.Message);
        }

        if (_etabs == null)
        {
            foreach (var s in surecler)
            {
                try
                {
                    _etabs = yardimci.GetObjectProcess(ProgId, s.Id);
                    if (_etabs != null) break;
                }
                catch (Exception ex)
                {
                    denemeler.Add($"GetObjectProcess({s.Id}): {ex.Message}");
                }
            }
        }

        if (_etabs == null)
            throw new AracHatasi(
                "ETABS acik ama API ile baglanilamadi. ETABS'in API kaydi yapilmamis olabilir: " +
                "ETABS klasorundeki RegisterETABS.exe'yi bir kez yonetici olarak calistirin. " +
                "Ayrinti: " + string.Join(" | ", denemeler));

        return _etabs.SapModel;
    }
}
