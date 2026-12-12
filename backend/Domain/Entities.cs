using Microsoft.AspNetCore.Identity;

namespace IncidentIQ.Domain;

public class ApplicationUser : IdentityUser
{
    public string DisplayName { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
}

public class Project
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string OwnerId { get; set; } = "";
    public int RetentionDays { get; set; } = 30;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public List<MonitoredService> Services { get; set; } = [];
    public List<ProjectMember> Members { get; set; } = [];
}

public class ProjectMember
{
    public Guid ProjectId { get; set; }
    public Project? Project { get; set; }
    public string UserId { get; set; } = "";
    public ApplicationUser? User { get; set; }
    public ProjectRole Role { get; set; } = ProjectRole.Viewer;
    public DateTime AddedAt { get; set; } = DateTime.UtcNow;
}

public class ApiKey
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ProjectId { get; set; }
    public Project? Project { get; set; }
    public string Name { get; set; } = "";
    /// <summary>Public, non-secret lookup prefix (shown in the UI).</summary>
    public string Prefix { get; set; } = "";
    /// <summary>SHA-256 (hex) of the full key. The plaintext is never stored.</summary>
    public string KeyHash { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedById { get; set; }
    public DateTime? LastUsedAt { get; set; }
    public DateTime? RevokedAt { get; set; }
}

public class MonitoredService
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ProjectId { get; set; }
    public Project? Project { get; set; }
    public string Name { get; set; } = "";
    public string? Description { get; set; }
    public string Url { get; set; } = "";
    public string Method { get; set; } = "GET";
    public int IntervalSeconds { get; set; } = 30;
    public int TimeoutSeconds { get; set; } = 10;
    public int ExpectedStatusCode { get; set; } = 200;
    public int LatencyThresholdMs { get; set; } = 1000;
    /// <summary>Consecutive bad checks required before the service is declared Down/Degraded.</summary>
    public int FailureThreshold { get; set; } = 3;
    /// <summary>Consecutive healthy checks required before recovery is declared.</summary>
    public int RecoveryThreshold { get; set; } = 2;
    public bool IsEnabled { get; set; } = true;
    public ServiceStatus Status { get; set; } = ServiceStatus.Unknown;
    public int ConsecutiveFailures { get; set; }
    public int ConsecutiveSlow { get; set; }
    public int ConsecutiveHealthy { get; set; }
    public DateTime? LastCheckAt { get; set; }
    public int? LastStatusCode { get; set; }
    public long? LastResponseTimeMs { get; set; }
    public DateTime NextCheckAt { get; set; } = DateTime.UtcNow;
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}

/// <summary>ServiceId depends on DependsOnServiceId (the upstream).</summary>
public class ServiceDependency
{
    public Guid ServiceId { get; set; }
    public MonitoredService? Service { get; set; }
    public Guid DependsOnServiceId { get; set; }
    public MonitoredService? DependsOnService { get; set; }
}

public class HealthCheckResult
{
    public long Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid ServiceId { get; set; }
    public MonitoredService? Service { get; set; }
    public DateTime CheckedAt { get; set; } = DateTime.UtcNow;
    public int? StatusCode { get; set; }
    public long ResponseTimeMs { get; set; }
    /// <summary>Reachable and returned the expected status code.</summary>
    public bool Success { get; set; }
    /// <summary>Successful but slower than the latency threshold.</summary>
    public bool Degraded { get; set; }
    public string? Error { get; set; }
    public string Trigger { get; set; } = "scheduled";
}

public class Incident
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid ProjectId { get; set; }
    public Project? Project { get; set; }
    public Guid ServiceId { get; set; }
    public MonitoredService? Service { get; set; }
    public string Title { get; set; } = "";
    public IncidentSeverity Severity { get; set; } = IncidentSeverity.High;
    public IncidentStatus Status { get; set; } = IncidentStatus.Open;
    public string? AssigneeId { get; set; }
    public string? RootCause { get; set; }
    public string? DetectionReason { get; set; }
    public DateTime StartedAt { get; set; } = DateTime.UtcNow;
    public DateTime? AcknowledgedAt { get; set; }
    public DateTime? ResolvedAt { get; set; }
    /// <summary>Root incident this one is correlated with (dependency-driven).</summary>
    public Guid? ParentIncidentId { get; set; }
    public Incident? ParentIncident { get; set; }
    public List<IncidentEvent> Events { get; set; } = [];
}

public class IncidentEvent
{
    public long Id { get; set; }
    public Guid IncidentId { get; set; }
    public Incident? Incident { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
    public string Type { get; set; } = "note";
    public string Message { get; set; } = "";
    public string? ActorId { get; set; }
}

public class IncidentReport
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public Guid IncidentId { get; set; }
    public Incident? Incident { get; set; }
    /// <summary>"ai" (Groq) or "heuristic" (rule-based fallback).</summary>
    public string Kind { get; set; } = "heuristic";
    public string? Model { get; set; }
    public string Content { get; set; } = "";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public string? CreatedById { get; set; }
}

public class LogEntry
{
    public long Id { get; set; }
    public Guid ProjectId { get; set; }
    public Guid? ServiceId { get; set; }
    public MonitoredService? Service { get; set; }
    public DateTime Timestamp { get; set; } = DateTime.UtcNow;
    public LogSeverity Level { get; set; } = LogSeverity.Error;
    public string Message { get; set; } = "";
    public string? Source { get; set; }
}

public class Notification
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    public string UserId { get; set; } = "";
    public Guid ProjectId { get; set; }
    public Guid? IncidentId { get; set; }
    public string Title { get; set; } = "";
    public string Message { get; set; } = "";
    public string Severity { get; set; } = "info";
    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    public DateTime? ReadAt { get; set; }
}

public class AuditLog
{
    public long Id { get; set; }
    public Guid? ProjectId { get; set; }
    public string? ActorId { get; set; }
    public string Action { get; set; } = "";
    public string? Details { get; set; }
    public DateTime At { get; set; } = DateTime.UtcNow;
}
