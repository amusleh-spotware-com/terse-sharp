using System.Buffers.Binary;
using System.Reflection.Metadata;
using System.Reflection.Metadata.Ecma335;
using System.Reflection.PortableExecutable;

namespace TerseSharp.UnitTests.Dashboard;

internal sealed record ContractGetters(HashSet<string> Used, IReadOnlyList<string> Unused)
{
    private const string Contracts = "TerseSharp.Dashboard.Contracts";
    private const string SentByThePage = "ClearRequest";
    private const byte Call = 0x28;
    private const byte VirtualCall = 0x6F;
    private const int TokenBytes = 4;

    public static ContractGetters Read(string assembly)
    {
        using var file = new PEReader(File.OpenRead(assembly));
        var metadata = file.GetMetadataReader();
        var getters = Getters(metadata);
        var used = metadata.TypeDefinitions
            .Select(metadata.GetTypeDefinition)
            .Where(type => !IsContract(metadata, type))
            .SelectMany(static type => type.GetMethods())
            .Select(metadata.GetMethodDefinition)
            .Where(static method => method.RelativeVirtualAddress > 0)
            .SelectMany(method => Called(file.GetMethodBody(method.RelativeVirtualAddress).GetILBytes() ?? []))
            .Where(getters.ContainsKey)
            .Select(token => getters[token])
            .ToHashSet(StringComparer.Ordinal);

        return new(used, [.. getters.Values.Where(name => !used.Contains(name)).Order(StringComparer.Ordinal)]);
    }

    private static Dictionary<int, string> Getters(MetadataReader metadata) => metadata.TypeDefinitions
        .Select(metadata.GetTypeDefinition)
        .Where(type => IsContract(metadata, type) && type.Attributes.HasFlag(System.Reflection.TypeAttributes.Sealed) && IsAnswer(metadata.GetString(type.Name)))
        .SelectMany(type => type.GetProperties().Select(metadata.GetPropertyDefinition).Select(property => (Type: metadata.GetString(type.Name), Name: metadata.GetString(property.Name), property.GetAccessors().Getter)))
        .Where(property => property.Name is not "EqualityContract" && !metadata.GetMethodDefinition(property.Getter).Attributes.HasFlag(System.Reflection.MethodAttributes.Static))
        .ToDictionary(static property => MetadataTokens.GetToken(property.Getter), static property => property.Type + "." + property.Name);

    private static bool IsAnswer(string type) =>
        !type.EndsWith("Json", StringComparison.Ordinal) && !string.Equals(type, SentByThePage, StringComparison.Ordinal);

    private static bool IsContract(MetadataReader metadata, TypeDefinition type)
    {
        var outer = type;

        while (!outer.GetDeclaringType().IsNil)
            outer = metadata.GetTypeDefinition(outer.GetDeclaringType());

        return string.Equals(metadata.GetString(outer.Namespace), Contracts, StringComparison.Ordinal);
    }

    private static IEnumerable<int> Called(byte[] body)
    {
        for (var at = 0; at + TokenBytes < body.Length; at++)
        {
            if (body[at] is Call or VirtualCall)
                yield return BinaryPrimitives.ReadInt32LittleEndian(body.AsSpan(at + 1, TokenBytes));
        }
    }
}
