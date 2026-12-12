using System.Collections.Concurrent;

namespace IncidentIQ.Monitoring;

/// <summary>Prevents two health checks for the same service from running at the same time (scheduled or manual).</summary>
public sealed class CheckCoordinator
{
    private readonly ConcurrentDictionary<Guid, byte> _running = new();
    public bool TryBegin(Guid serviceId) => _running.TryAdd(serviceId, 0);
    public void End(Guid serviceId) => _running.TryRemove(serviceId, out _);
    public bool IsRunning(Guid serviceId) => _running.ContainsKey(serviceId);
    public int ActiveCount => _running.Count;
}
