using ReadingJourneyApi.Interfaces.Database;

namespace ReadingJourneyApi.Database.Memgraph;

// Atomic reservations across all keys. A null ID covers every node of its label.
public sealed class ObjectLockManager : IObjectLockManager
{
    private readonly object gate = new();
    private readonly List<Ticket> tickets = [];
    private sealed class Ticket(GraphKey[] keys, bool write)
    {
        public GraphKey[] Keys => keys;
        public bool Write => write;
        public TaskCompletionSource Ready { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public bool Conflicts(Ticket other)
        {
            return (write || other.Write) && keys.Any(a => other.Keys.Any(b => a.Label == b.Label && (a.Id == null || b.Id == null || a.Id == b.Id)));
        }
    }
    private sealed class Lease(Action release) : IDisposable
    {
        private Action? action = release;
        public void Dispose()
        {
            Interlocked.Exchange(ref action, null)?.Invoke();
        }
    }
    private void Release(Ticket ticket)
    {
        lock (gate)
        {
            tickets.Remove(ticket);
            foreach (Ticket t in tickets)
            {
                if (!t.Ready.Task.IsCompleted && !tickets.TakeWhile(x => x != t).Any(t.Conflicts))
                {
                    t.Ready.TrySetResult();
                }
            }
        }
    }
    public async Task<IDisposable> AcquireAsync(IEnumerable<GraphKey> keys, bool write, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        Ticket ticket = new(keys.Distinct().ToArray(), write);
        if (ticket.Keys.Length == 0)
        {
            throw new ArgumentException("Missing lock keys");
        }

        lock (gate)
        {
            if (!tickets.Any(ticket.Conflicts))
            {
                ticket.Ready.SetResult();
            }

            tickets.Add(ticket);
        }
        try { await ticket.Ready.Task.WaitAsync(TimeSpan.FromSeconds(10), ct); ct.ThrowIfCancellationRequested(); return new Lease(() => Release(ticket)); }
        catch { Release(ticket); throw; }
    }
}
