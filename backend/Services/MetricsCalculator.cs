namespace IncidentIQ.Services;

public record ServiceMetrics(int TotalChecks, double UptimePercent, double ErrorRatePercent, double AvgResponseMs, double P95ResponseMs, double MaxResponseMs, int DegradedChecks);
public record SeriesPoint(DateTime Time, double AvgResponseMs, int Checks, int Failed, double UptimePercent);

public static class MetricsCalculator
{
    public static ServiceMetrics Compute(IReadOnlyCollection<(bool Success, bool Degraded, long Ms)> checks)
    {
        if (checks.Count == 0) return new ServiceMetrics(0, 100, 0, 0, 0, 0, 0);
        var ok = checks.Count(c => c.Success);
        var latencies = checks.Where(c => c.Success).Select(c => (double)c.Ms).OrderBy(x => x).ToList();
        double avg = latencies.Count > 0 ? latencies.Average() : 0;
        double p95 = latencies.Count > 0 ? latencies[Math.Max(0, (int)Math.Ceiling(0.95 * latencies.Count) - 1)] : 0;
        double max = latencies.Count > 0 ? latencies[^1] : 0;
        return new ServiceMetrics(
            checks.Count,
            Math.Round(100.0 * ok / checks.Count, 2),
            Math.Round(100.0 * (checks.Count - ok) / checks.Count, 2),
            Math.Round(avg, 1), Math.Round(p95, 1), max,
            checks.Count(c => c.Degraded));
    }

    public static List<SeriesPoint> Bucket(IEnumerable<(DateTime At, bool Success, long Ms)> checks, TimeSpan bucket)
    {
        return checks
            .GroupBy(c => new DateTime(c.At.Ticks - c.At.Ticks % bucket.Ticks, DateTimeKind.Utc))
            .OrderBy(g => g.Key)
            .Select(g =>
            {
                var good = g.Where(x => x.Success).ToList();
                var failed = g.Count() - good.Count;
                return new SeriesPoint(g.Key, good.Count > 0 ? Math.Round(good.Average(x => (double)x.Ms), 1) : 0,
                    g.Count(), failed, Math.Round(100.0 * good.Count / g.Count(), 2));
            }).ToList();
    }
}
