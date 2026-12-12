namespace IncidentIQ.Domain;

public enum ServiceStatus { Unknown, Healthy, Degraded, Down, Paused }
public enum IncidentSeverity { Low, Medium, High, Critical }
public enum IncidentStatus { Open, Acknowledged, Investigating, Resolved, Closed }
/// <summary>Project-level role. Ordered so that comparisons express "at least".</summary>
public enum ProjectRole { Viewer = 0, Developer = 1, Owner = 2 }
public enum LogSeverity { Debug, Information, Warning, Error, Critical }

public static class Roles
{
    public const string Admin = "Admin";
    public const string Developer = "Developer";
    public const string Viewer = "Viewer";
    public static readonly string[] All = [Admin, Developer, Viewer];
}

public static class Policies
{
    public const string DeveloperOrAdmin = "DeveloperOrAdmin";
    public const string AdminOnly = "AdminOnly";
}
