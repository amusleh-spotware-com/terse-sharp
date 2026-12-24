using System.Buffers;
using System.Text;
using System.Text.Json;

namespace TerseSharp.Core;

internal static class JsonWalk
{
    private static readonly JsonReaderOptions Options = new() { AllowTrailingCommas = true, CommentHandling = JsonCommentHandling.Skip, MaxDepth = 512 };

    internal static Result<Range> Located(JsonQuery query, List<JsonStep> steps)
    {
        var rented = ArrayPool<byte>.Shared.Rent(Encoding.UTF8.GetByteCount(query.Text));

        try
        {
            var written = Encoding.UTF8.GetBytes(query.Text, rented);

            return Walked(rented.AsSpan(0, written), query, steps);
        }
        catch (JsonException failure)
        {
            return Result.Fail<Range>(Errors.Invalid(
                string.Create(CultureInfo.InvariantCulture, $"'{query.Label}' does not parse as JSON at line {failure.LineNumber + 1}"),
                "select= reads JSON, comments and trailing commas included; read that line with lines=, or drop select= for any other format"));
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }

    private static Result<Range> Walked(ReadOnlySpan<byte> utf8, JsonQuery query, List<JsonStep> steps)
    {
        var reader = new Utf8JsonReader(utf8, Options);
        var resolved = 0;

        reader.Read();

        foreach (var step in steps)
        {
            var container = reader;

            if (!Descended(ref reader, step))
                return Result.Fail<Range>(JsonMiss.Explained(query, step, resolved, container));

            resolved = step.End;
        }

        return Result.Ok(Spanned(utf8, ref reader));
    }

    private static Range Spanned(ReadOnlySpan<byte> utf8, ref Utf8JsonReader reader)
    {
        var opened = (int)reader.TokenStartIndex;
        var start = Encoding.UTF8.GetCharCount(utf8[..opened]);

        reader.Skip();

        return start..(start + Encoding.UTF8.GetCharCount(utf8[opened..(int)reader.BytesConsumed]));
    }

    private static bool Descended(ref Utf8JsonReader reader, JsonStep step) => (step.Name, reader.TokenType) switch
    {
        ({ } name, JsonTokenType.StartObject) => Named(ref reader, name),
        (null, JsonTokenType.StartArray) => Indexed(ref reader, step.Index),
        _ => false,
    };

    private static bool Named(ref Utf8JsonReader reader, string name)
    {
        while (reader.Read() && reader.TokenType is JsonTokenType.PropertyName)
        {
            var matched = reader.ValueTextEquals(name);

            reader.Read();

            if (matched)
                return true;

            reader.Skip();
        }

        return false;
    }

    private static bool Indexed(ref Utf8JsonReader reader, int index)
    {
        for (var at = 0; reader.Read() && reader.TokenType is not JsonTokenType.EndArray; at++)
        {
            if (at == index)
                return true;

            reader.Skip();
        }

        return false;
    }
}
