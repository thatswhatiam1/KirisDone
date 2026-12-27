using CSiAPIv1;
using KirisDone.Ui;

// ============================================================================
//  DIKKAT - NAMESPACE, ASSEMBLY ADIYLA BIREBIR AYNI OLMAK ZORUNDA.
//
//  ETABS plugin sinifini "<AssemblyAdi>.cPlugin" tam adiyla arar ve buldugunu
//  Activator.CreateInstance'a verir. Tip bulunamazsa null gecer ve ETABS su
//  hatayi gosterir:
//
//      Cannot create plugin. ...
//      Value cannot be null. (Parameter 'type')
//
//  Bu yuzden ucu de ayni: AssemblyName = RootNamespace = namespace =
//  KirisDonePlugin. Ad icinde NOKTA YOK - ad ayristirma belirsizligini
//  onlemek icin.
//
//  (Bu iskelet myTBDYplugin'de calistigi dogrulanmis halinden alindi.)
// ============================================================================

namespace KirisDonePlugin;

/// <summary>
/// ETABS plugin giris noktasi. IS MANTIGI ICERMEZ - arayuzu acar, o kadar.
/// Donati mantigi KirisDone.Core'da, ETABS okumasi KirisDone.Etabs'ta.
/// </summary>
public class cPlugin : cPluginContract
{
    /// <summary>
    /// Pencereye statik referans: aksi halde Main() dondukten sonra form
    /// cop toplayici tarafindan toplanabilir.
    /// </summary>
    private static AnaPencere? _pencere;

    private static cPluginCallback? _geriCagirim;

    /// <summary>
    /// ETABS'in plugin listesinde gosterdigi aciklama. Sifir dondurmek basari.
    /// </summary>
    public int Info(ref string Text)
    {
        Text = "Kiris Donati DONE - acik modelden kiris donatisi secer, " +
               "kat planlari ve acilim DXF'leri ile done Excel'ini uretir " +
               "(TBDY 2018 / TS 500)";
        return 0;
    }

    /// <summary>
    /// Kullanici Tools menusunden plugin'i calistirdiginda ETABS burayi cagirir.
    ///
    /// KRITIK: pluginCallback.Finish() mutlaka cagrilmali, aksi halde ETABS
    /// donar. Modeless (kilitlemeyen) pencerede bu cagri Main() icinde DEGIL,
    /// pencerenin KAPANMA olayinda yapilir - Main'de cagrilirsa ETABS pencere
    /// hala acikken plugin'i bitmis sayar.
    /// </summary>
    public void Main(ref cSapModel sapModel, ref cPluginCallback pluginCallback)
    {
        _geriCagirim = pluginCallback;

        try
        {
            if (sapModel == null)
                throw new InvalidOperationException("ETABS gecerli bir model nesnesi gondermedi.");

            _pencere = new AnaPencere(new ModelGirdisi(sapModel));
            _pencere.FormClosed += (_, _) =>
            {
                _pencere = null;
                Bitir(0);
            };

            _pencere.Show();
        }
        catch (Exception ex)
        {
            MessageBox.Show(
                "Plugin baslatilamadi:\r\n\r\n" + ex.Message,
                "Kiris Donati DONE",
                MessageBoxButtons.OK, MessageBoxIcon.Error);

            // Sifirdan farkli kod ETABS tarafindan kullaniciya gosterilir.
            Bitir(1);
        }
    }

    /// <summary>Finish() yalnizca BIR KEZ cagrilmali.</summary>
    private static void Bitir(int kod)
    {
        var cb = _geriCagirim;
        _geriCagirim = null;

        try { cb?.Finish(kod); }
        catch { /* ETABS zaten kapaniyorsa yut */ }
    }
}
