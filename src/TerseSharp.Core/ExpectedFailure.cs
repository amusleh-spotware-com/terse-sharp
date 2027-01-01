namespace TerseSharp.Core;

public static class ExpectedFailure
{
    public static bool IsOfAWrite(Exception exception) => exception is IOException or UnauthorizedAccessException or UnencodableTextException;

    public static TerseError Described(Exception exception) => exception switch
    {
        WriteDeniedException denied => Errors.WriteDenied(denied.FilePath, denied.ReadOnly),
        UnencodableTextException unencodable => unencodable.Refusal,
        IOException locked when Errors.IsSharingViolation(locked) => Errors.Locked(locked),
        _ => Errors.Invalid(
            string.Create(CultureInfo.InvariantCulture, $"{exception.GetType().Name}: {exception.Message}"),
            "check the arguments; use search_symbols or find_files to get a valid id or path"),
    };
}
