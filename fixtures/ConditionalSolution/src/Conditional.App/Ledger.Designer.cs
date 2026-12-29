namespace Conditional.App;

public static class LedgerForm
{
#if !DEBUG
    public static int Entered() => Ledger.Enter(2);
#endif
}
