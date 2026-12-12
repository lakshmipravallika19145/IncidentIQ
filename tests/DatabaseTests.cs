using IncidentIQ.Domain;
using IncidentIQ.Monitoring;
using IncidentIQ.Options;
using IncidentIQ.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace IncidentIQ.Tests;

public class IncidentCorrelationTests
{
    private static async Task<(IncidentIQ.Data.AppDbContext db, IncidentService svc, MonitoredService database, MonitoredService api)> ArrangeAsync()
    {
        var (db, _) = TestDb.Create();
        var project = new Project { Name = "p", OwnerId = "owner" };
        db.Projects.Add(project);
        var database = new MonitoredService { ProjectId = project.Id, Name = "database", Url = "http://db", Status = ServiceStatus.Down, FailureThreshold = 3, RecoveryThreshold = 2 };
        var api = new MonitoredService { ProjectId = project.Id, Name = "api", Url = "http://api", Status = ServiceStatus.Down, FailureThreshold = 3, RecoveryThreshold = 2 };
        db.Services.AddRange(database, api);
        db.Dependencies.Add(new ServiceDependency { ServiceId = api.Id, DependsOnServiceId = database.Id });
        await db.SaveChangesAsync();
        var hub = new FakeHub();
        return (db, new IncidentService(db, new NotificationService(db, hub), hub, NullLogger<IncidentService>.Instance), database, api);
    }

    private static readonly CheckOutcome Down = new(true, 503, 12, null);

    [Fact]
    public async Task DownstreamFailureAfterUpstream_IsLinkedToRoot()
    {
        var (db, svc, database, api) = await ArrangeAsync();
        await svc.HandleTransitionAsync(database, Transition.BecameDown, Down, default);
        await svc.HandleTransitionAsync(api, Transition.BecameDown, Down, default);

        var root = await db.Incidents.SingleAsync(i => i.ServiceId == database.Id);
        var child = await db.Incidents.SingleAsync(i => i.ServiceId == api.Id);
        Assert.Null(root.ParentIncidentId);
        Assert.Equal(root.Id, child.ParentIncidentId);
    }

    [Fact]
    public async Task UpstreamFailureAfterDownstream_StillCorrelates()
    {
        var (db, svc, database, api) = await ArrangeAsync();
        await svc.HandleTransitionAsync(api, Transition.BecameDown, Down, default);
        await svc.HandleTransitionAsync(database, Transition.BecameDown, Down, default);

        var root = await db.Incidents.SingleAsync(i => i.ServiceId == database.Id);
        var child = await db.Incidents.SingleAsync(i => i.ServiceId == api.Id);
        Assert.Equal(root.Id, child.ParentIncidentId);
    }

    [Fact]
    public async Task OnlyOneActiveIncidentPerService_AndEscalation()
    {
        var (db, svc, database, _) = await ArrangeAsync();
        database.Status = ServiceStatus.Degraded;
        await svc.HandleTransitionAsync(database, Transition.BecameDegraded, new CheckOutcome(true, 200, 2000, null), default);
        database.Status = ServiceStatus.Down;
        await svc.HandleTransitionAsync(database, Transition.BecameDown, Down, default);

        var incident = await db.Incidents.SingleAsync();
        Assert.Equal(IncidentSeverity.Critical, incident.Severity);
    }

    [Fact]
    public async Task Recovery_ResolvesIncident()
    {
        var (db, svc, database, _) = await ArrangeAsync();
        await svc.HandleTransitionAsync(database, Transition.BecameDown, Down, default);
        database.Status = ServiceStatus.Healthy;
        await svc.HandleTransitionAsync(database, Transition.Recovered, new CheckOutcome(true, 200, 5, null), default);

        var incident = await db.Incidents.SingleAsync();
        Assert.Equal(IncidentStatus.Resolved, incident.Status);
        Assert.NotNull(incident.ResolvedAt);
    }

    [Fact]
    public async Task ManualUpdateRejectsInvalidTransition()
    {
        var (db, svc, database, _) = await ArrangeAsync();
        await svc.HandleTransitionAsync(database, Transition.BecameDown, Down, default);
        var incident = await db.Incidents.SingleAsync();

        var error = await svc.ApplyManualUpdateAsync(incident, IncidentStatus.Closed, null, false, null, "u", "User", default);
        Assert.NotNull(error);
        Assert.Null(await svc.ApplyManualUpdateAsync(incident, IncidentStatus.Acknowledged, null, false, "Bad deploy", "u", "User", default));
        Assert.NotNull(incident.AcknowledgedAt);
        Assert.Equal("Bad deploy", incident.RootCause);
    }
}

public class RetentionTests
{
    [Fact]
    public async Task PurgesOnlyDataOlderThanProjectRetention()
    {
        var (db, _) = TestDb.Create();
        var project = new Project { Name = "p", OwnerId = "o", RetentionDays = 7 };
        var service = new MonitoredService { ProjectId = project.Id, Name = "s", Url = "http://s" };
        db.Projects.Add(project);
        db.Services.Add(service);
        var now = DateTime.UtcNow;
        db.HealthChecks.AddRange(
            new HealthCheckResult { ProjectId = project.Id, ServiceId = service.Id, CheckedAt = now.AddDays(-10), Success = true },
            new HealthCheckResult { ProjectId = project.Id, ServiceId = service.Id, CheckedAt = now.AddDays(-1), Success = true });
        db.Logs.AddRange(
            new LogEntry { ProjectId = project.Id, Timestamp = now.AddDays(-9), Message = "old" },
            new LogEntry { ProjectId = project.Id, Timestamp = now.AddHours(-1), Message = "new" });
        await db.SaveChangesAsync();

        var result = await new RetentionService(db, Microsoft.Extensions.Options.Options.Create(new MonitoringOptions())).PurgeAsync(now, default);

        Assert.Equal(1, result.Checks);
        Assert.Equal(1, result.Logs);
        Assert.Equal("new", (await db.Logs.SingleAsync()).Message);
    }
}
