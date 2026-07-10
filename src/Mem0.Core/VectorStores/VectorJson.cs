using System.Globalization;
using System.Text;
using System.Text.Json;

namespace Mem0.VectorStores;

/// <summary>
/// Converts embedding vectors to/from the JSON-array text form that SQL Server's
/// native <c>VECTOR</c> type accepts (e.g. <c>[0.1,0.2,0.3]</c>). Values are
/// written with invariant culture and round-trippable precision.
/// </summary>
public static class VectorJson
{
    /// <summary>Serialize a vector to a compact JSON array string, e.g. "[0.1,0.2]".</summary>
    public static string Serialize(float[] vector)
    {
        var sb = new StringBuilder(vector.Length * 8 + 2);
        sb.Append('[');
        for (var i = 0; i < vector.Length; i++)
        {
            if (i > 0) sb.Append(',');
            sb.Append(vector[i].ToString("R", CultureInfo.InvariantCulture));
        }
        sb.Append(']');
        return sb.ToString();
    }

    /// <summary>Parse a JSON array string (as returned by CAST(vector AS NVARCHAR(MAX))) back to a vector.</summary>
    public static float[] Deserialize(string json)
    {
        if (string.IsNullOrWhiteSpace(json)) return Array.Empty<float>();
        using var doc = JsonDocument.Parse(json);
        var arr = doc.RootElement;
        var result = new float[arr.GetArrayLength()];
        var i = 0;
        foreach (var el in arr.EnumerateArray())
            result[i++] = el.GetSingle();
        return result;
    }
}
