using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;

namespace TerseSharp.Dashboard.Charts;

public static class Pretty
{
    private static readonly JsonWriterOptions Indented = new() { Indented = true, Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    public static string Json(string text)
    {
        try
        {
            using var document = JsonDocument.Parse(text);
            using var buffer = new MemoryStream();

            using (var writer = new Utf8JsonWriter(buffer, Indented))
                document.WriteTo(writer);

            return Encoding.UTF8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length);
        }
        catch (JsonException)
        {
            return text;
        }
    }
}
