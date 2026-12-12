using System.Diagnostics;
using IncidentIQ.Domain;

namespace IncidentIQ.Monitoring;

/// <summary>Performs a single real HTTP probe against a monitored service.</summary>
public class HealthCheckRunner(IHttpClientFactory clients, TargetGuard guard)
{
    public const string ClientName = "monitor";

    public async Task<CheckOutcome> ProbeAsync(MonitoredService s, CancellationToken ct)
    {
        var (ok, reason) = await guard.ValidateAsync(s.Url, ct);
        if (!ok) return new CheckOutcome(false, null, 0, "Blocked target: " + reason);

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(Math.Clamp(s.TimeoutSeconds, 1, 120)));
        var sw = Stopwatch.StartNew();
        try
        {
            using var request = new HttpRequestMessage(new HttpMethod(s.Method), s.Url);
            request.Headers.UserAgent.ParseAdd("IncidentIQ-Monitor/1.0");
            using var response = await clients.CreateClient(ClientName)
                .SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
            sw.Stop();
            return new CheckOutcome(true, (int)response.StatusCode, sw.ElapsedMilliseconds, null);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            sw.Stop();
            return new CheckOutcome(false, null, sw.ElapsedMilliseconds, $"Request timed out after {s.TimeoutSeconds}s");
        }
        catch (HttpRequestException ex)
        {
            sw.Stop();
            return new CheckOutcome(false, null, sw.ElapsedMilliseconds, Truncate(ex.InnerException?.Message ?? ex.Message));
        }
    }

    private static string Truncate(string s) => s.Length <= 300 ? s : s[..300];
}
