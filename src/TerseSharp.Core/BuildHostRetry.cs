namespace TerseSharp.Core;

internal static class BuildHostRetry
{
    public static bool Once(Func<bool> apply, Func<bool> untouched)
    {
        try
        {
            return apply();
        }
        catch (Exception exception) when (Errors.IsBuildHostFailure(exception) && Errors.MissingSdk(exception) is null)
        {
            if (!untouched())
                throw;
        }

        return apply();
    }
}
