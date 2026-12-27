using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text;

namespace KirisDone.Mcp;

/// <summary>
/// KirisDone MCP sunucusu - giris.
///
///   KirisDoneMcp.exe            stdio uzerinden MCP (istemci baslatir)
///   KirisDoneMcp.exe --dene     tek satirlik kendi kendine sinama: initialize + tools/list yazar
///
/// STDOUT YALNIZ PROTOKOLE aittir. Core'un ya da arayuzun Console.Write'lari stdout'u bozmasin
/// diye Console.Out stderr'e yonlendirilir; protokol yazari asil stdout akisini tutar.
///
/// CSiAPIv1 ETABS'in kendi klasorunden yuklenir (ciktiya kopyalanmaz - eklentiyle ayni kural).
/// Klasor KIRISDONE_ETABS_KLASORU ortam degiskeniyle degistirilebilir.
/// </summary>
internal static class Program
{
    internal static string EtabsKlasoru =
        Environment.GetEnvironmentVariable("KIRISDONE_ETABS_KLASORU") is { Length: > 0 } k
            ? k
            : @"C:\Program Files\Computers and Structures\ETABS 23";

    [STAThread]
    private static int Main(string[] args)
    {
        var utf8 = new UTF8Encoding(false);
        var protokolCikisi = new StreamWriter(Console.OpenStandardOutput(), utf8) { AutoFlush = true, NewLine = "\n" };
        var hataCikisi = new StreamWriter(Console.OpenStandardError(), utf8) { AutoFlush = true };
        Console.SetError(hataCikisi);
        Console.SetOut(hataCikisi);
        var girdi = new StreamReader(Console.OpenStandardInput(), utf8);

        AppDomain.CurrentDomain.AssemblyResolve += (_, e) =>
        {
            string ad = new AssemblyName(e.Name).Name ?? "";
            string yol = Path.Combine(EtabsKlasoru, ad + ".dll");
            return File.Exists(yol) ? Assembly.LoadFrom(yol) : null;
        };

        ApplicationConfiguration.Initialize();

        try
        {
            if (args.Contains("--dene"))
                girdi = new StreamReader(new MemoryStream(utf8.GetBytes(
                    "{\"jsonrpc\":\"2.0\",\"id\":1,\"method\":\"initialize\",\"params\":{\"protocolVersion\":\"2025-06-18\"}}\n" +
                    "{\"jsonrpc\":\"2.0\",\"id\":2,\"method\":\"tools/list\"}\n")), utf8);
            return Kos(girdi, protokolCikisi);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("KirisDoneMcp HATA: " + ex);
            return 1;
        }
    }

    // CSiAPIv1 tiplerine dokunan kod ayri metotta: AssemblyResolve kurulmadan JIT edilmesin.
    [MethodImpl(MethodImplOptions.NoInlining)]
    private static int Kos(TextReader girdi, TextWriter cikis)
    {
        var sunucu = new McpSunucu(girdi, cikis, new Araclar());
        sunucu.Calis();
        return 0;
    }
}
