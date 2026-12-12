using IncidentIQ.Contracts;
using IncidentIQ.Data;
using IncidentIQ.Domain;
using IncidentIQ.Options;
using IncidentIQ.Security;
using IncidentIQ.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Options;

namespace IncidentIQ.Controllers;

/// <summary>Creates a ready-made demo project wired to the bundled demo-services container.</summary>
[Route("api/demo")]
public class DemoController(AppDbContext db, ProjectAccess access, IOptions<DemoOptions> options) : ApiBase(access)
{
    [HttpPost("seed"), Authorize(Policy = Policies.DeveloperOrAdmin)]
    public async Task<ActionResult<ProjectDto>> Seed(CancellationToken ct)
    {
        if (!options.Value.Enabled) return NotFound();
        var baseUrl = options.Value.BaseUrl.TrimEnd('/');

        var project = new Project { Name = $"Demo Shop {DateTime.UtcNow:HHmmss}", Description = "Sample microservices for trying IncidentIQ.", OwnerId = UserId };
        project.Members.Add(new ProjectMember { UserId = UserId, Role = ProjectRole.Owner });
        db.Projects.Add(project);

        MonitoredService Make(string name, string path) => new()
        {
            ProjectId = project.Id, Name = name, Url = $"{baseUrl}/{path}/health", IntervalSeconds = 5, TimeoutSeconds = 5,
            LatencyThresholdMs = 1000, FailureThreshold = 3, RecoveryThreshold = 2, Status = ServiceStatus.Unknown,
        };
        var database = Make("database", "database");
        var auth = Make("auth", "auth");
        var payment = Make("payment", "payment");
        var orders = Make("orders", "orders");
        db.Services.AddRange(database, auth, payment, orders);
        db.Dependencies.AddRange(
            new ServiceDependency { ServiceId = auth.Id, DependsOnServiceId = database.Id },
            new ServiceDependency { ServiceId = payment.Id, DependsOnServiceId = database.Id },
            new ServiceDependency { ServiceId = orders.Id, DependsOnServiceId = auth.Id },
            new ServiceDependency { ServiceId = orders.Id, DependsOnServiceId = payment.Id });
        db.Audit(project.Id, UserId, "demo.seed", project.Name);
        await db.SaveChangesAsync(ct);
        return new ProjectDto(project.Id, project.Name, project.Description, project.RetentionDays, project.CreatedAt, nameof(ProjectRole.Owner), 4, 0);
    }
}
