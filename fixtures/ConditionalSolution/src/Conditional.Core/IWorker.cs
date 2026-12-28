namespace Conditional.Core;

public interface IWorker
{
    int Run(int count);
}

public abstract class Job
{
    public abstract int Start();
}
