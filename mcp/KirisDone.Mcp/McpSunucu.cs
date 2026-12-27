using System.Text.Json;
using System.Text.Json.Nodes;
using KirisDone.Core;

namespace KirisDone.Mcp;

/// <summary>Protokol duzeyinde hata (JSON-RPC error nesnesi olarak doner).</summary>
internal sealed class McpHata : Exception
{
    public int Kod { get; }
    public McpHata(int kod, string mesaj) : base(mesaj) => Kod = kod;
}

/// <summary>
/// Aracin kendi hatasi - kullaniciya/ajana okunur bir mesajla doner (result.isError = true).
/// Protokol hatasi DEGIL: istemci mesaji modele gosterir, model ne yapacagini bilir.
/// </summary>
internal sealed class AracHatasi : Exception
{
    public JsonNode? Ayrinti { get; }
    public AracHatasi(string mesaj, JsonNode? ayrinti = null) : base(mesaj) => Ayrinti = ayrinti;
}

/// <summary>
/// MCP (Model Context Protocol) stdio tasimasi, elle: JSON-RPC 2.0, satir basina bir mesaj.
///
/// Istekler SIRAYLA, bu (STA) is parcaciginda islenir: ETABS COM nesnesi ve gizli WinForms
/// penceresi ayni parcacikta kalmali. Uzun kosum suresince baska istek beklenir; istemci
/// progressToken verdiyse gunluk satirlari notifications/progress olarak akar.
/// </summary>
internal sealed class McpSunucu
{
    private static readonly string[] DesteklenenSurumler = { "2025-06-18", "2025-03-26", "2024-11-05" };

    private readonly TextReader _girdi;
    private readonly TextWriter _cikis;
    private readonly Araclar _araclar;

    public McpSunucu(TextReader girdi, TextWriter cikis, Araclar araclar)
    {
        _girdi = girdi;
        _cikis = cikis;
        _araclar = araclar;
    }

    public void Calis()
    {
        string? satir;
        while ((satir = _girdi.ReadLine()) != null)
        {
            if (string.IsNullOrWhiteSpace(satir)) continue;

            JsonNode? mesaj;
            try { mesaj = JsonNode.Parse(satir); }
            catch (JsonException)
            {
                Yaz(HataYaniti(null, -32700, "Parse error"));
                continue;
            }

            if (mesaj is JsonArray toplu)
            {
                foreach (var m in toplu)
                    if (m is JsonObject o) Isle(o);
            }
            else if (mesaj is JsonObject o)
            {
                Isle(o);
            }
        }
    }

    private void Isle(JsonObject m)
    {
        string? yontem = m["method"]?.GetValue<string>();
        if (yontem == null) return;                 // istemcinin bize cevabi - kullanmiyoruz

        bool bildirim = !m.ContainsKey("id");
        JsonNode? id = m["id"]?.DeepClone();
        var prm = m["params"] as JsonObject;

        try
        {
            JsonNode? sonuc = yontem switch
            {
                "initialize" => Baslat(prm),
                "ping" => new JsonObject(),
                "tools/list" => new JsonObject { ["tools"] = _araclar.Tanimlar() },
                "tools/call" => AracCagir(prm),
                "resources/list" => new JsonObject { ["resources"] = new JsonArray() },
                "prompts/list" => new JsonObject { ["prompts"] = new JsonArray() },
                _ when bildirim => null,            // notifications/initialized, cancelled ...
                _ => throw new McpHata(-32601, "Method not found: " + yontem),
            };

            if (!bildirim)
                Yaz(new JsonObject { ["jsonrpc"] = "2.0", ["id"] = id, ["result"] = sonuc ?? new JsonObject() });
        }
        catch (McpHata h)
        {
            if (!bildirim) Yaz(HataYaniti(id, h.Kod, h.Message));
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine("istek islenemedi: " + ex);
            if (!bildirim) Yaz(HataYaniti(id, -32603, ex.Message));
        }
    }

    private static JsonObject Baslat(JsonObject? prm)
    {
        string istenen = prm?["protocolVersion"]?.GetValue<string>() ?? "";
        string surum = DesteklenenSurumler.Contains(istenen) ? istenen : DesteklenenSurumler[0];

        return new JsonObject
        {
            ["protocolVersion"] = surum,
            ["capabilities"] = new JsonObject { ["tools"] = new JsonObject() },
            ["serverInfo"] = new JsonObject
            {
                ["name"] = "kirisdone",
                ["title"] = "KirisDone - TBDY kiris donatisi (ETABS)",
                ["version"] = $"{ProgramSurumu.No} ({ProgramSurumu.Tarih})",
            },
            ["instructions"] =
                "KirisDone: ACIK ETABS modelinden kiris donelerini (TBDY 2018 / TS 500, istege bagli ACI 318) uretir. " +
                "Sira: etabs_durum (model hazir mi, profildeki kombinasyonlar) -> gerekirse kombinasyonlari_listele -> " +
                "kiris_done_uret -> sonuclari kiris_sorgula / bayraklari_listele ile incele. " +
                "Sunucu modeli DEGISTIRMEZ: analiz ve betonarme tasarim ETABS'ta onceden yapilmis olmali. " +
                "Ayarlar eklentideki SON profilden gelir; araclardaki fck/fyk/paspayi/yonetmelik yalniz o kosum icindir. " +
                "DIKKAT uyarisi ya da olagan disi malzeme varsa uretim durur ve uyarilari doner; kullaniciya sormadan " +
                "uyarilara_ragmen_devam=true verme. " +
                "SORUMLULUK: KirisDone yalniz bir bilgisayar programidir, muhendislik hizmeti degildir. Ciktilar " +
                "oneridir; kontrol etme, tasarim ve imza sorumlulugu tamamen projeyi tasarlayan muhendise aittir, " +
                "yazar sorumluluk kabul etmez. Sonuclari kullaniciya aktarirken bunu belirt.",
        };
    }

    private JsonObject AracCagir(JsonObject? prm)
    {
        string ad = prm?["name"]?.GetValue<string>() ?? throw new McpHata(-32602, "name eksik");
        var argumanlar = prm?["arguments"] as JsonObject ?? new JsonObject();
        JsonNode? jeton = prm?["_meta"]?["progressToken"]?.DeepClone();

        if (!_araclar.Var(ad)) throw new McpHata(-32602, "Bilinmeyen arac: " + ad);

        int adim = 0;
        Action<string> ilerleme = jeton == null
            ? _ => { }
            : mesaj => Yaz(new JsonObject
            {
                ["jsonrpc"] = "2.0",
                ["method"] = "notifications/progress",
                ["params"] = new JsonObject
                {
                    ["progressToken"] = jeton.DeepClone(),
                    ["progress"] = ++adim,
                    ["message"] = mesaj.Length > 300 ? mesaj[..300] : mesaj,
                },
            });

        try
        {
            JsonNode sonuc = _araclar.Cagir(ad, argumanlar, ilerleme);
            return Icerik(sonuc, hata: false);
        }
        catch (AracHatasi h)
        {
            var o = new JsonObject { ["hata"] = h.Message };
            if (h.Ayrinti != null) o["ayrinti"] = h.Ayrinti;
            return Icerik(o, hata: true);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"[{ad}] beklenmeyen hata: {ex}");
            return Icerik(new JsonObject
            {
                ["hata"] = ex.Message,
                ["tur"] = ex.GetType().Name,
                ["yigin"] = ex.ToString().Length > 4000 ? ex.ToString()[..4000] : ex.ToString(),
            }, hata: true);
        }
    }

    private static readonly JsonSerializerOptions Girintili = new()
    {
        WriteIndented = true,
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private static JsonObject Icerik(JsonNode govde, bool hata) => new()
    {
        ["content"] = new JsonArray
        {
            new JsonObject { ["type"] = "text", ["text"] = govde.ToJsonString(Girintili) },
        },
        ["isError"] = hata,
    };

    private static JsonObject HataYaniti(JsonNode? id, int kod, string mesaj) => new()
    {
        ["jsonrpc"] = "2.0",
        ["id"] = id,
        ["error"] = new JsonObject { ["code"] = kod, ["message"] = mesaj },
    };

    private static readonly JsonSerializerOptions Sikistirilmis = new()
    {
        Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    private void Yaz(JsonNode mesaj)
    {
        lock (_cikis) _cikis.WriteLine(mesaj.ToJsonString(Sikistirilmis));
    }
}
