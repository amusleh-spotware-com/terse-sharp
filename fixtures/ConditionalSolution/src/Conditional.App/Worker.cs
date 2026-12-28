using Conditional.Core;

namespace Conditional.App;

public class Worker : IWorker
{
    public int Run(int count) => count;
}

public class Import : Job
{
    public override int Start() => 1;
}
