using System.Text;

namespace TerseSharp.Server;

internal static class StandardInput
{
    public static TextReader Utf8() => new StreamReader(Console.OpenStandardInput(), Encoding.UTF8);
}
