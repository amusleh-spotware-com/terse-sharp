namespace Conditional.App;

#if LIVE
public class Depot : Spare;
#else
public class Depot : Store;
#endif
