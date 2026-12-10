namespace ChatbotAppDotNet.Infrastructure.Persistence;

// A lease covers the complete read/generate/save operation. Idle locks are removed.
public sealed class ConversationLocks
{
    private readonly Dictionary<Guid, Entry> entries = [];
    private readonly object sync = new();

    public async Task<IDisposable> AcquireAsync(Guid id, CancellationToken cancellationToken)
    {
        Entry entry;
        lock (sync)
        {
            if (!entries.TryGetValue(id, out entry!)) entries[id] = entry = new Entry();
            entry.Users++;
        }
        try { await entry.Gate.WaitAsync(cancellationToken); }
        catch { RemoveUser(id, entry); throw; }
        return new Lease(() =>
        {
            entry.Gate.Release();
            RemoveUser(id, entry);
        });
    }

    private void RemoveUser(Guid id, Entry entry)
    {
        lock (sync)
        {
            if (--entry.Users == 0)
            {
                entries.Remove(id);
                entry.Gate.Dispose();
            }
        }
    }

    private sealed class Entry
    {
        public SemaphoreSlim Gate { get; } = new(1, 1);
        public int Users { get; set; }
    }

    private sealed class Lease(Action release) : IDisposable
    {
        private Action? onDispose = release;
        public void Dispose() => Interlocked.Exchange(ref onDispose, null)?.Invoke();
    }
}
