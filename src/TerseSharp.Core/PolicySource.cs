using Microsoft.CodeAnalysis;

namespace TerseSharp.Core;

public readonly record struct PolicySource(string Path, string Before, string After, Project? Owner = null);
