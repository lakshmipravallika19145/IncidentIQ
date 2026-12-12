using System.Text.RegularExpressions;
using IncidentIQ.Domain;

namespace IncidentIQ.Services;

public record LogPattern(string Pattern, int Count, string Level, string Example, DateTime LastSeen);
public record HourBucket(DateTime Hour, int Errors, int Total);
public record LogAnalysis(Dictionary<string, int> LevelCounts, List<LogPattern> TopPatterns, List<HourBucket> ByHour, List<string> Hints);

/// <summary>Rule-based log analysis: groups similar messages, finds error spikes and emits likely-cause hints.</summary>
public static partial class LogAnalyzer
{
    [GeneratedRegex(@"\b[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}\b")] private static partial Regex GuidRx();
    [GeneratedRegex(@"\b\d{1,3}(\.\d{1,3}){3}(:\d+)?\b")] private static partial Regex IpRx();
    [GeneratedRegex(@"\b0x[0-9a-fA-F]+\b|\b[0-9a-fA-F]{16,}\b")] private static partial Regex HexRx();
    [GeneratedRegex(@"\b\d+(\.\d+)?\b")] private static partial Regex NumRx();
    [GeneratedRegex(@"\s+")] private static partial Regex WsRx();

    private static readonly (Regex Pattern, string Hint)[] HintRules =
    [
        (new(@"timed? ?out|timeout|deadline exceeded", RegexOptions.IgnoreCase), "Timeouts observed: check upstream latency, connection pool exhaustion, and request timeout settings."),
        (new(@"connection (refused|reset|closed)|ECONNREFUSED|ECONNRESET|no route to host|network is unreachable", RegexOptions.IgnoreCase), "Connection failures observed: the dependency may be down, restarting, or unreachable (firewall/DNS/network)."),
        (new(@"out of memory|OutOfMemory|OOM|memory limit|heap", RegexOptions.IgnoreCase), "Memory pressure indicators: look for leaks, oversized payloads, or container memory limits."),
        (new(@"too many connections|connection pool|pool exhausted|max_connections", RegexOptions.IgnoreCase), "Connection pool saturation: review pool size, leaked connections and slow queries."),
        (new(@"deadlock|lock wait|could not obtain lock", RegexOptions.IgnoreCase), "Database locking contention: inspect long transactions and lock ordering."),
        (new(@"unauthorized|forbidden|401|403|invalid token|expired", RegexOptions.IgnoreCase), "Authentication/authorization failures: verify credentials, token expiry and recent secret rotation."),
        (new(@"dns|name resolution|getaddrinfo|unknown host", RegexOptions.IgnoreCase), "DNS resolution problems: verify service discovery and DNS configuration."),
        (new(@"disk|no space left|ENOSPC", RegexOptions.IgnoreCase), "Disk space exhaustion: check volumes, log rotation and temp files."),
        (new(@"certificate|ssl|tls|handshake", RegexOptions.IgnoreCase), "TLS/certificate errors: check certificate expiry and trust chain."),
        (new(@"rate limit|429|throttl", RegexOptions.IgnoreCase), "Rate limiting/throttling: a client or dependency is limiting request volume."),
        (new(@"null ?reference|NullPointer|undefined is not|cannot read propert", RegexOptions.IgnoreCase), "Null/undefined access errors: likely a code defect or an unexpected payload shape after a recent deploy."),
    ];

    public static string Normalize(string message)
    {
        var s = GuidRx().Replace(message, "<guid>");
        s = IpRx().Replace(s, "<ip>");
        s = HexRx().Replace(s, "<hex>");
        s = NumRx().Replace(s, "<n>");
        s = WsRx().Replace(s, " ").Trim();
        return s.Length > 160 ? s[..160] : s;
    }

    public static List<string> Hints(IEnumerable<string> messages)
    {
        var all = messages.ToList();
        return HintRules.Where(r => all.Any(m => r.Pattern.IsMatch(m))).Select(r => r.Hint).ToList();
    }

    public static LogAnalysis Analyze(IReadOnlyCollection<(DateTime Timestamp, LogSeverity Level, string Message)> logs, int top = 8)
    {
        var levels = logs.GroupBy(l => l.Level).ToDictionary(g => g.Key.ToString(), g => g.Count());

        var patterns = logs
            .Where(l => l.Level >= LogSeverity.Warning)
            .GroupBy(l => Normalize(l.Message))
            .Select(g =>
            {
                var latest = g.OrderByDescending(x => x.Timestamp).First();
                var worst = g.Max(x => x.Level);
                return new LogPattern(g.Key, g.Count(), worst.ToString(), latest.Message.Length > 300 ? latest.Message[..300] : latest.Message, latest.Timestamp);
            })
            .OrderByDescending(p => p.Count).ThenByDescending(p => p.LastSeen)
            .Take(top).ToList();

        var byHour = logs
            .GroupBy(l => new DateTime(l.Timestamp.Year, l.Timestamp.Month, l.Timestamp.Day, l.Timestamp.Hour, 0, 0, DateTimeKind.Utc))
            .OrderBy(g => g.Key)
            .Select(g => new HourBucket(g.Key, g.Count(x => x.Level >= LogSeverity.Error), g.Count()))
            .ToList();

        return new LogAnalysis(levels, patterns, byHour, Hints(logs.Where(l => l.Level >= LogSeverity.Warning).Select(l => l.Message)));
    }
}
