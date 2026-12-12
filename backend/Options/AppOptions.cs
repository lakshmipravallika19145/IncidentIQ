namespace IncidentIQ.Options;

public class JwtOptions
{
    public string Secret { get; set; } = "";
    public string Issuer { get; set; } = "IncidentIQ";
    public string Audience { get; set; } = "IncidentIQ";
    public int ExpiryMinutes { get; set; } = 480;
}

public class MonitoringOptions
{
    /// <summary>Allow monitored URLs that resolve to private/loopback addresses (needed for Docker demo). Keep false in production (SSRF protection).</summary>
    public bool AllowPrivateNetworkTargets { get; set; }
    /// <summary>Hostnames that are always allowed regardless of resolved address.</summary>
    public string[] AllowedHosts { get; set; } = [];
    public int MaxConcurrentChecks { get; set; } = 10;
    public int PollIntervalSeconds { get; set; } = 2;
    public int DefaultRetentionDays { get; set; } = 30;
    public int RetentionSweepMinutes { get; set; } = 60;
}

public class GroqOptions
{
    public string ApiKey { get; set; } = "";
    public string Model { get; set; } = "llama-3.3-70b-versatile";
    public string BaseUrl { get; set; } = "https://api.groq.com/openai/v1/";
}

public class AdminSeedOptions
{
    public string Email { get; set; } = "";
    public string Password { get; set; } = "";
}

public class DemoOptions
{
    public bool Enabled { get; set; } = true;
    public string BaseUrl { get; set; } = "http://demo:8090";
}
