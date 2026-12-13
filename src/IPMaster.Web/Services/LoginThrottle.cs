namespace IPMaster.Web.Services;

/// <summary>Limitation en mémoire des tentatives de connexion et de code d'accès.</summary>
public sealed class LoginThrottle
{
    private static readonly TimeSpan Window = TimeSpan.FromMinutes(15);
    private const int MaxFailures = 5;
    private readonly Dictionary<string, Queue<DateTime>> _failures = new(StringComparer.OrdinalIgnoreCase);
    private readonly object _gate = new();

    public bool IsLocked(string key)
    {
        lock (_gate)
        {
            var queue = Clean(key);
            return queue.Count >= MaxFailures;
        }
    }

    public void Fail(string key)
    {
        lock (_gate)
        {
            var queue = Clean(key);
            queue.Enqueue(DateTime.UtcNow);
        }
    }

    public void Success(string key)
    {
        lock (_gate) _failures.Remove(key);
    }

    private Queue<DateTime> Clean(string key)
    {
        if (!_failures.TryGetValue(key, out var queue))
        {
            queue = new Queue<DateTime>();
            _failures[key] = queue;
        }

        var limit = DateTime.UtcNow - Window;
        while (queue.Count > 0 && queue.Peek() < limit) queue.Dequeue();
        return queue;
    }
}
