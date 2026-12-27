using System.Collections;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Text.Json.Nodes;

namespace KirisDone.Mcp;

/// <summary>
/// Core'un duz alanli siniflarini (DoneRow, ShearRow, KapasiteSonucu ...) JSON'a cevirir.
/// Core'a hic dokunmadan: yansima ile public alan + ozellikler. NaN/sonsuz -> null
/// (ETABS'ta "deger yok" demek; JSON'da sayi olarak yazilamaz).
/// </summary>
internal static class JsonYaz
{
    public static JsonNode? Deger(object? v, int derinlik = 0)
    {
        if (v == null) return null;
        if (derinlik > 4) return v.ToString();

        switch (v)
        {
            case string s: return s;
            case bool b: return b;
            case double d: return Sayi(d);
            case float f: return Sayi(f);
            case int i: return i;
            case long l: return l;
            case Enum e: return e.ToString();
        }

        var tip = v.GetType();

        if (v is ITuple t && tip.IsValueType)
        {
            var dizi = new JsonArray();
            for (int i = 0; i < t.Length; i++) dizi.Add(Deger(t[i], derinlik + 1));
            return dizi;
        }

        if (v is IEnumerable liste)
        {
            var dizi = new JsonArray();
            foreach (var x in liste) dizi.Add(Deger(x, derinlik + 1));
            return dizi;
        }

        return Nesne(v, derinlik + 1);
    }

    public static JsonObject Nesne(object v, int derinlik = 0)
    {
        var o = new JsonObject();
        var tip = v.GetType();

        foreach (var f in tip.GetFields(BindingFlags.Public | BindingFlags.Instance))
            o[f.Name] = Deger(f.GetValue(v), derinlik);

        foreach (var p in tip.GetProperties(BindingFlags.Public | BindingFlags.Instance))
        {
            if (p.GetIndexParameters().Length > 0 || !p.CanRead) continue;
            try { o[p.Name] = Deger(p.GetValue(v), derinlik); }
            catch { /* hesaplanan ozellik patlarsa atla */ }
        }

        return o;
    }

    public static JsonNode? Sayi(double d) =>
        double.IsNaN(d) || double.IsInfinity(d) ? null : JsonValue.Create(Math.Round(d, 6));
}
