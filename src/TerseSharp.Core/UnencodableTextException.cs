using System.Text;

namespace TerseSharp.Core;

public sealed class UnencodableTextException(string filePath, Encoding encoding, Exception innerException)
    : InvalidOperationException(string.Create(CultureInfo.InvariantCulture, $"'{filePath}' is saved as {encoding.WebName}, which cannot store the new text."), innerException)
{
    public TerseError Refusal { get; } = EncodingGate.Refusal(filePath, encoding);
}
