namespace TerseSharp.Core;

public sealed class RealizationCrowd
{
    private readonly Lock gate = new();
    private readonly HashSet<Seat> seated = [];

    public Seat Join()
    {
        lock (gate)
        {
            var seat = new Seat(this, seated.Count);

            foreach (var other in seated)
                other.Others++;

            seated.Add(seat);

            return seat;
        }
    }

    private void Leave(Seat seat)
    {
        lock (gate)
            seated.Remove(seat);
    }

    public sealed class Seat : IDisposable
    {
        private readonly RealizationCrowd crowd;

        internal Seat(RealizationCrowd crowd, int others)
        {
            this.crowd = crowd;
            Others = others;
        }

        public int Others { get; internal set; }

        public void Dispose() => crowd.Leave(this);
    }
}
