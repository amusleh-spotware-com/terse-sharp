namespace TerseSharp.Core;

internal sealed class ResxEntries(ResxEntry[]? read)
{
    public bool IsRead => read is not null;

    public ResxEntry[] All { get; } = read ?? [];

    public ResxEntry[] Translatable { get; } = Array.TrueForAll(read ?? [], static entry => entry.IsTranslatable)
        ? read ?? []
        : Array.FindAll(read ?? [], static entry => entry.IsTranslatable);

    public bool HasDesignerState => Array.Exists(All, static entry => entry.IsDesignerState);

    public bool IsSorted
    {
        get
        {
            for (var index = 1; index < Translatable.Length; index++)
            {
                if (string.CompareOrdinal(Translatable[index - 1].Name, Translatable[index].Name) > 0)
                    return false;
            }

            return true;
        }
    }
}
