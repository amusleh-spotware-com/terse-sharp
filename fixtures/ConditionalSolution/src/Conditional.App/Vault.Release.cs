#if !DEBUG
namespace Conditional.App;

public partial class Vault
{
    public int Reveal() => Secret();
}
#endif
