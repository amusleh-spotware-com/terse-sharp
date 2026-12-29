#if LIVE
using Sender = Conditional.App.Fake;
#else
using Sender = Conditional.App.Mail;
#endif

namespace Conditional.App;

public static class Postman
{
    public static int Direct() => Mail.Send(1);
#if !DEBUG
    public static int Aliased() => Sender.Send(2);
#endif
#if LIVE
    public static int Live() => Mail.Send(3);
#endif
}
