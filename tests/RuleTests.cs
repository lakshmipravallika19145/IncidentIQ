using System.Net;
using IncidentIQ.Domain;
using IncidentIQ.Monitoring;
using IncidentIQ.Options;
using IncidentIQ.Security;
using IncidentIQ.Services;
using Xunit;

namespace IncidentIQ.Tests;

public class HealthEvaluatorTests
{
    private static MonitoredService Svc(int failures = 3, int recovery = 2) => new()
    { Name = "svc", Url = "http://x", ExpectedStatusCode = 200, LatencyThresholdMs = 500, FailureThreshold = failures, RecoveryThreshold = recovery };

    [Fact]
    public void Classify_UnreachableOrWrongStatusIsFailed()
    {
        var s = Svc();
        Assert.Equal(Verdict.Failed, HealthEvaluator.Classify(s, new CheckOutcome(false, null, 0, "boom")));
        Assert.Equal(Verdict.Failed, HealthEvaluator.Classify(s, new CheckOutcome(true, 500, 10, null)));
        Assert.Equal(Verdict.Failed, HealthEvaluator.Classify(s, new CheckOutcome(true, 204, 10, null)));
    }

    [Fact]
    public void Classify_SlowAndHealthy()
    {
        var s = Svc();
        Assert.Equal(Verdict.Slow, HealthEvaluator.Classify(s, new CheckOutcome(true, 200, 501, null)));
        Assert.Equal(Verdict.Healthy, HealthEvaluator.Classify(s, new CheckOutcome(true, 200, 500, null)));
    }

    [Fact]
    public void Down_OnlyAfterThresholdConsecutiveFailures()
    {
        var s = Svc(3);
        Assert.Equal(Transition.None, HealthEvaluator.Apply(s, Verdict.Failed));
        Assert.Equal(Transition.None, HealthEvaluator.Apply(s, Verdict.Failed));
        Assert.Equal(Transition.BecameDown, HealthEvaluator.Apply(s, Verdict.Failed));
        Assert.Equal(ServiceStatus.Down, s.Status);
        Assert.Equal(Transition.None, HealthEvaluator.Apply(s, Verdict.Failed)); // already down
    }

    [Fact]
    public void HealthyCheckResetsFailureStreak()
    {
        var s = Svc(3);
        HealthEvaluator.Apply(s, Verdict.Failed);
        HealthEvaluator.Apply(s, Verdict.Failed);
        HealthEvaluator.Apply(s, Verdict.Healthy);
        Assert.Equal(Transition.None, HealthEvaluator.Apply(s, Verdict.Failed));
        Assert.Equal(ServiceStatus.Healthy, s.Status);
    }

    [Fact]
    public void Recovery_RequiresConfiguredConsecutiveHealthyChecks()
    {
        var s = Svc(1, 3);
        Assert.Equal(Transition.BecameDown, HealthEvaluator.Apply(s, Verdict.Failed));
        Assert.Equal(Transition.None, HealthEvaluator.Apply(s, Verdict.Healthy));
        Assert.Equal(Transition.None, HealthEvaluator.Apply(s, Verdict.Healthy));
        Assert.Equal(Transition.Recovered, HealthEvaluator.Apply(s, Verdict.Healthy));
        Assert.Equal(ServiceStatus.Healthy, s.Status);
    }

    [Fact]
    public void SlowChecksDegrade_ThenRecover()
    {
        var s = Svc(2, 1);
        HealthEvaluator.Apply(s, Verdict.Healthy);
        Assert.Equal(Transition.None, HealthEvaluator.Apply(s, Verdict.Slow));
        Assert.Equal(Transition.BecameDegraded, HealthEvaluator.Apply(s, Verdict.Slow));
        Assert.Equal(ServiceStatus.Degraded, s.Status);
        Assert.Equal(Transition.Recovered, HealthEvaluator.Apply(s, Verdict.Healthy));
    }

    [Fact]
    public void FirstHealthyCheckMovesUnknownToHealthy()
    {
        var s = Svc();
        Assert.Equal(ServiceStatus.Unknown, s.Status);
        Assert.Equal(Transition.None, HealthEvaluator.Apply(s, Verdict.Healthy));
        Assert.Equal(ServiceStatus.Healthy, s.Status);
    }
}

public class TargetGuardTests
{
    private static TargetGuard Guard(bool allowPrivate = false, params string[] hosts) =>
        new(Microsoft.Extensions.Options.Options.Create(new MonitoringOptions { AllowPrivateNetworkTargets = allowPrivate, AllowedHosts = hosts }));

    [Theory]
    [InlineData("127.0.0.1", false)]
    [InlineData("10.1.2.3", false)]
    [InlineData("172.16.0.1", false)]
    [InlineData("172.32.0.1", true)]
    [InlineData("192.168.1.1", false)]
    [InlineData("169.254.169.254", false)]
    [InlineData("100.64.0.1", false)]
    [InlineData("8.8.8.8", true)]
    [InlineData("::1", false)]
    [InlineData("fd00::1", false)]
    [InlineData("fe80::1", false)]
    [InlineData("::ffff:10.0.0.1", false)]
    [InlineData("2606:4700:4700::1111", true)]
    public void IsPublicAddress(string ip, bool expected) => Assert.Equal(expected, TargetGuard.IsPublicAddress(IPAddress.Parse(ip)));

    [Theory]
    [InlineData("ftp://example.com/x")]
    [InlineData("not a url")]
    [InlineData("http://user:pw@example.com/")]
    [InlineData("http://127.0.0.1:8080/")]
    [InlineData("http://169.254.169.254/latest/meta-data")]
    public async Task Rejects(string url)
    {
        var (ok, _) = await Guard().ValidateAsync(url, default);
        Assert.False(ok);
    }

    [Fact]
    public async Task AllowsPrivateTargetsWhenConfigured()
    {
        Assert.True((await Guard(true).ValidateAsync("http://127.0.0.1:8090/health", default)).Ok);
        Assert.True((await Guard(false, "demo").ValidateAsync("http://demo:8090/health", default)).Ok);
    }

    [Fact]
    public async Task StillRejectsBadSchemeWhenPrivateAllowed()
    {
        Assert.False((await Guard(true).ValidateAsync("file:///etc/passwd", default)).Ok);
    }
}

public class DependencyGraphTests
{
    private static readonly Guid A = Guid.NewGuid(), B = Guid.NewGuid(), C = Guid.NewGuid();

    [Fact]
    public void DetectsDirectAndTransitiveCycles()
    {
        var edges = new[] { (B, A), (C, B) }; // C->B->A
        Assert.True(DependencyGraph.WouldCreateCycle(edges, A, [C]));
        Assert.True(DependencyGraph.WouldCreateCycle(edges, A, [A]));
        Assert.False(DependencyGraph.WouldCreateCycle(edges, C, [A]));
    }

    [Fact]
    public void ReachableFollowsEdges()
    {
        var edges = new[] { (C, B), (B, A) };
        Assert.Equal(new HashSet<Guid> { B, A }, DependencyGraph.Reachable(edges, C));
        Assert.Empty(DependencyGraph.Reachable(edges, A));
    }
}

public class IncidentWorkflowTests
{
    [Theory]
    [InlineData(IncidentStatus.Open, IncidentStatus.Acknowledged, true)]
    [InlineData(IncidentStatus.Open, IncidentStatus.Closed, false)]
    [InlineData(IncidentStatus.Investigating, IncidentStatus.Resolved, true)]
    [InlineData(IncidentStatus.Resolved, IncidentStatus.Closed, true)]
    [InlineData(IncidentStatus.Resolved, IncidentStatus.Investigating, true)]
    [InlineData(IncidentStatus.Closed, IncidentStatus.Open, false)]
    public void Transitions(IncidentStatus from, IncidentStatus to, bool allowed) => Assert.Equal(allowed, IncidentWorkflow.CanTransition(from, to));
}

public class ApiKeyTests
{
    [Fact]
    public void GeneratedKeysParseAndHashIsNotPlaintext()
    {
        var (full, prefix, hash) = ApiKeyService.Generate();
        Assert.True(ApiKeyService.TryParse(full, out var parsed));
        Assert.Equal(prefix, parsed);
        Assert.Equal(64, hash.Length);
        Assert.DoesNotContain(full, hash);
        Assert.Equal(hash, ApiKeyService.Hash(full));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("iq_short")]
    [InlineData("xx_12345678_aaaaaaaaaaaaaaaaaaaaaaaaaaaa")]
    [InlineData("iq_12345678")]
    public void RejectsMalformedKeys(string? key) => Assert.False(ApiKeyService.TryParse(key, out _));

    [Fact]
    public void KeysAreUnique() => Assert.NotEqual(ApiKeyService.Generate().FullKey, ApiKeyService.Generate().FullKey);
}

public class RedactorTests
{
    [Theory]
    [InlineData("login failed password=hunter2 for user", "hunter2")]
    [InlineData("Authorization: Bearer abc.def.ghi-123", "abc.def.ghi-123")]
    [InlineData("api_key: sk-live-ABCDEF", "sk-live-ABCDEF")]
    [InlineData("Host=db;Username=x;Password=SuperSecret;", "SuperSecret")]
    [InlineData("contact bob@example.com failed", "bob@example.com")]
    public void RemovesSecrets(string input, string secret) => Assert.DoesNotContain(secret, Redactor.Redact(input));

    [Fact]
    public void LeavesOrdinaryMessagesAlone() => Assert.Equal("Database connection failed", Redactor.Redact("Database connection failed"));
}

public class LogAnalyzerTests
{
    [Fact]
    public void NormalizeGroupsSimilarMessages() =>
        Assert.Equal(LogAnalyzer.Normalize("Timeout after 5021 ms calling 10.0.0.4:5432"), LogAnalyzer.Normalize("Timeout after 12 ms calling 10.0.0.9:5432"));

    [Fact]
    public void AnalyzeFindsPatternsAndHints()
    {
        var t = DateTime.UtcNow;
        var logs = new List<(DateTime, LogSeverity, string)>
        {
            (t, LogSeverity.Error, "Connection refused to 10.0.0.1"),
            (t, LogSeverity.Error, "Connection refused to 10.0.0.2"),
            (t, LogSeverity.Information, "started"),
        };
        var a = LogAnalyzer.Analyze(logs);
        Assert.Single(a.TopPatterns);
        Assert.Equal(2, a.TopPatterns[0].Count);
        Assert.Contains(a.Hints, h => h.Contains("Connection failures"));
        Assert.Equal(2, a.LevelCounts["Error"]);
    }
}

public class MetricsCalculatorTests
{
    [Fact]
    public void ComputesUptimeErrorRateAndPercentiles()
    {
        var checks = Enumerable.Range(1, 18).Select(i => (true, false, (long)i * 10))
            .Concat([(false, false, 0L), (false, false, 0L)]).ToList();
        var m = MetricsCalculator.Compute(checks);
        Assert.Equal(20, m.TotalChecks);
        Assert.Equal(90, m.UptimePercent);
        Assert.Equal(10, m.ErrorRatePercent);
        Assert.Equal(180, m.MaxResponseMs);
        Assert.Equal(180, m.P95ResponseMs);
    }

    [Fact]
    public void EmptyInputIsSafe() => Assert.Equal(0, MetricsCalculator.Compute([]).TotalChecks);
}
