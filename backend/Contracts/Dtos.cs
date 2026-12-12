using System.ComponentModel.DataAnnotations;
using IncidentIQ.Domain;

namespace IncidentIQ.Contracts;

// ---------- Requests ----------
public class RegisterRequest
{
    [Required, EmailAddress, StringLength(254)] public string Email { get; set; } = "";
    [Required, StringLength(128, MinimumLength = 10)] public string Password { get; set; } = "";
    [StringLength(120)] public string? DisplayName { get; set; }
    /// <summary>Developer (default) or Viewer. Admin accounts cannot be self-registered.</summary>
    public string? Role { get; set; }
}

public class LoginRequest
{
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required] public string Password { get; set; } = "";
}

public class SetRoleRequest { [Required] public string Role { get; set; } = ""; }

public class ProjectRequest
{
    [Required, StringLength(120, MinimumLength = 2)] public string Name { get; set; } = "";
    [StringLength(1000)] public string? Description { get; set; }
    [Range(1, 365)] public int RetentionDays { get; set; } = 30;
}

public class MemberRequest
{
    [Required, EmailAddress] public string Email { get; set; } = "";
    [Required] public string Role { get; set; } = nameof(ProjectRole.Viewer);
}

public class UpdateMemberRequest { [Required] public string Role { get; set; } = nameof(ProjectRole.Viewer); }

public class ApiKeyRequest { [Required, StringLength(100, MinimumLength = 2)] public string Name { get; set; } = ""; }

public class ServiceRequest
{
    [Required, StringLength(120, MinimumLength = 2)] public string Name { get; set; } = "";
    [StringLength(500)] public string? Description { get; set; }
    [Required, StringLength(2000)] public string Url { get; set; } = "";
    [RegularExpression("^(GET|HEAD)$", ErrorMessage = "Method must be GET or HEAD.")] public string Method { get; set; } = "GET";
    [Range(5, 3600)] public int IntervalSeconds { get; set; } = 30;
    [Range(1, 120)] public int TimeoutSeconds { get; set; } = 10;
    [Range(100, 599)] public int ExpectedStatusCode { get; set; } = 200;
    [Range(10, 120000)] public int LatencyThresholdMs { get; set; } = 1000;
    [Range(1, 20)] public int FailureThreshold { get; set; } = 3;
    [Range(1, 20)] public int RecoveryThreshold { get; set; } = 2;
    public bool IsEnabled { get; set; } = true;
    public List<Guid>? DependsOn { get; set; }
}

public class DependenciesRequest { public List<Guid> DependsOn { get; set; } = []; }

public class UpdateIncidentRequest
{
    public string? Status { get; set; }
    public string? AssigneeId { get; set; }
    public bool ClearAssignee { get; set; }
    [StringLength(2000)] public string? RootCause { get; set; }
}

public class IngestLogRequest
{
    public Guid? ServiceId { get; set; }
    [StringLength(120)] public string? ServiceName { get; set; }
    public string Level { get; set; } = "Error";
    [Required, StringLength(8000)] public string Message { get; set; } = "";
    public DateTime? Timestamp { get; set; }
    [StringLength(200)] public string? Source { get; set; }
}

public class IngestBatchRequest { [Required, MinLength(1), MaxLength(500)] public List<IngestLogRequest> Logs { get; set; } = []; }

// ---------- Responses ----------
public record UserDto(string Id, string Email, string DisplayName, IReadOnlyList<string> Roles);
public record AuthResponse(string Token, DateTime ExpiresAt, UserDto User);
public record ProjectDto(Guid Id, string Name, string? Description, int RetentionDays, DateTime CreatedAt, string Role, int ServiceCount, int OpenIncidents);
public record MemberDto(string UserId, string Email, string DisplayName, string Role, DateTime AddedAt);
public record ApiKeyDto(Guid Id, string Name, string Prefix, DateTime CreatedAt, DateTime? LastUsedAt, DateTime? RevokedAt);
public record ApiKeyCreatedDto(ApiKeyDto Key, string PlainTextKey);

public record ServiceDto(Guid Id, Guid ProjectId, string Name, string? Description, string Url, string Method, int IntervalSeconds,
    int TimeoutSeconds, int ExpectedStatusCode, int LatencyThresholdMs, int FailureThreshold, int RecoveryThreshold, bool IsEnabled,
    string Status, DateTime? LastCheckAt, int? LastStatusCode, long? LastResponseTimeMs, List<Guid> DependsOn);

public record CheckDto(long Id, Guid ServiceId, DateTime CheckedAt, int? StatusCode, long ResponseTimeMs, bool Success, bool Degraded, string? Error, string Trigger);

public record IncidentDto(Guid Id, Guid ProjectId, Guid ServiceId, string ServiceName, string Title, string Severity, string Status,
    string? AssigneeId, string? AssigneeName, string? RootCause, DateTime StartedAt, DateTime? AcknowledgedAt, DateTime? ResolvedAt,
    Guid? ParentIncidentId, string? DetectionReason, int ChildCount);
public record IncidentEventDto(long Id, DateTime At, string Type, string Message, string? Actor);
public record IncidentReportDto(Guid Id, string Kind, string? Model, string Content, DateTime CreatedAt);
public record RelatedIncidentDto(Guid Id, string Title, string ServiceName, string Severity, string Status);
public record IncidentDetailDto(IncidentDto Incident, List<IncidentEventDto> Events, RelatedIncidentDto? Parent,
    List<RelatedIncidentDto> Children, List<IncidentReportDto> Reports);

public record LogDto(long Id, Guid? ServiceId, string? ServiceName, DateTime Timestamp, string Level, string Message, string? Source);
public record PagedResult<T>(IReadOnlyList<T> Items, int Total, int Page, int PageSize);

public record NotificationDto(Guid Id, Guid ProjectId, Guid? IncidentId, string Title, string Message, string Severity, DateTime CreatedAt, bool IsRead);
public record NotificationListDto(int Unread, List<NotificationDto> Items);

public record GraphNode(Guid Id, string Name, string Status, string Url, bool HasOpenIncident);
public record GraphEdge(Guid Source, Guid Target);
public record GraphDto(List<GraphNode> Nodes, List<GraphEdge> Edges);

public record AdminUserDto(string Id, string Email, string DisplayName, IReadOnlyList<string> Roles, DateTime CreatedAt, bool LockedOut);

public static class Mapping
{
    public static ServiceDto ToDto(this MonitoredService s, List<Guid> dependsOn) => new(
        s.Id, s.ProjectId, s.Name, s.Description, s.Url, s.Method, s.IntervalSeconds, s.TimeoutSeconds, s.ExpectedStatusCode,
        s.LatencyThresholdMs, s.FailureThreshold, s.RecoveryThreshold, s.IsEnabled, s.Status.ToString(),
        s.LastCheckAt, s.LastStatusCode, s.LastResponseTimeMs, dependsOn);

    public static CheckDto ToDto(this HealthCheckResult c) =>
        new(c.Id, c.ServiceId, c.CheckedAt, c.StatusCode, c.ResponseTimeMs, c.Success, c.Degraded, c.Error, c.Trigger);

    public static ApiKeyDto ToDto(this ApiKey k) => new(k.Id, k.Name, k.Prefix, k.CreatedAt, k.LastUsedAt, k.RevokedAt);
}
