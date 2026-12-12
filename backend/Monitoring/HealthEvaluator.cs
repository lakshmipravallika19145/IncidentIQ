using IncidentIQ.Domain;

namespace IncidentIQ.Monitoring;

public record CheckOutcome(bool Reachable, int? StatusCode, long LatencyMs, string? Error)
{
    public string Describe() => Error ?? (StatusCode is null ? "no response" : $"HTTP {StatusCode}");
}

public enum Verdict { Healthy, Slow, Failed }
public enum Transition { None, BecameDown, BecameDegraded, Recovered }

/// <summary>Pure state machine that turns probe outcomes into service status transitions.</summary>
public static class HealthEvaluator
{
    public static Verdict Classify(MonitoredService s, CheckOutcome o)
    {
        if (!o.Reachable || o.StatusCode != s.ExpectedStatusCode) return Verdict.Failed;
        return o.LatencyMs > s.LatencyThresholdMs ? Verdict.Slow : Verdict.Healthy;
    }

    public static Transition Apply(MonitoredService s, Verdict verdict)
    {
        switch (verdict)
        {
            case Verdict.Failed:
                s.ConsecutiveFailures++; s.ConsecutiveSlow = 0; s.ConsecutiveHealthy = 0;
                if (s.ConsecutiveFailures >= s.FailureThreshold && s.Status != ServiceStatus.Down)
                {
                    s.Status = ServiceStatus.Down;
                    return Transition.BecameDown;
                }
                return Transition.None;

            case Verdict.Slow:
                s.ConsecutiveSlow++; s.ConsecutiveFailures = 0; s.ConsecutiveHealthy = 0;
                if (s.ConsecutiveSlow >= s.FailureThreshold &&
                    s.Status is ServiceStatus.Healthy or ServiceStatus.Unknown or ServiceStatus.Paused)
                {
                    s.Status = ServiceStatus.Degraded;
                    return Transition.BecameDegraded;
                }
                return Transition.None;

            default:
                s.ConsecutiveHealthy++; s.ConsecutiveFailures = 0; s.ConsecutiveSlow = 0;
                if (s.Status is ServiceStatus.Down or ServiceStatus.Degraded)
                {
                    if (s.ConsecutiveHealthy < s.RecoveryThreshold) return Transition.None;
                    s.Status = ServiceStatus.Healthy;
                    return Transition.Recovered;
                }
                s.Status = ServiceStatus.Healthy;
                return Transition.None;
        }
    }
}
