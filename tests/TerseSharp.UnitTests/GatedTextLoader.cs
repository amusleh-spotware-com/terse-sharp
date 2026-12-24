using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace TerseSharp.UnitTests;

internal sealed class GatedTextLoader(Task opened) : TextLoader
{
    public override async Task<TextAndVersion> LoadTextAndVersionAsync(LoadTextOptions options, CancellationToken cancellationToken)
    {
        await opened.WaitAsync(cancellationToken);

        return TextAndVersion.Create(SourceText.From(string.Empty), VersionStamp.Default);
    }
}
