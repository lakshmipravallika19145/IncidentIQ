using IncidentIQ.Domain;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace IncidentIQ.Data;

public class AppDbContext(DbContextOptions<AppDbContext> options) : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Project> Projects => Set<Project>();
    public DbSet<ProjectMember> ProjectMembers => Set<ProjectMember>();
    public DbSet<ApiKey> ApiKeys => Set<ApiKey>();
    public DbSet<MonitoredService> Services => Set<MonitoredService>();
    public DbSet<ServiceDependency> Dependencies => Set<ServiceDependency>();
    public DbSet<HealthCheckResult> HealthChecks => Set<HealthCheckResult>();
    public DbSet<Incident> Incidents => Set<Incident>();
    public DbSet<IncidentEvent> IncidentEvents => Set<IncidentEvent>();
    public DbSet<IncidentReport> IncidentReports => Set<IncidentReport>();
    public DbSet<LogEntry> Logs => Set<LogEntry>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<ApplicationUser>().Property(u => u.DisplayName).HasMaxLength(120);

        b.Entity<Project>(e =>
        {
            e.Property(p => p.Name).HasMaxLength(120).IsRequired();
            e.Property(p => p.Description).HasMaxLength(1000);
            e.Property(p => p.OwnerId).HasMaxLength(450).IsRequired();
            e.HasIndex(p => p.OwnerId);
        });

        b.Entity<ProjectMember>(e =>
        {
            e.HasKey(m => new { m.ProjectId, m.UserId });
            e.Property(m => m.Role).HasConversion<string>().HasMaxLength(20);
            e.HasOne(m => m.Project).WithMany(p => p.Members).HasForeignKey(m => m.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(m => m.User).WithMany().HasForeignKey(m => m.UserId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(m => m.UserId);
        });

        b.Entity<ApiKey>(e =>
        {
            e.Property(k => k.Name).HasMaxLength(100).IsRequired();
            e.Property(k => k.Prefix).HasMaxLength(16).IsRequired();
            e.Property(k => k.KeyHash).HasMaxLength(64).IsRequired();
            e.HasIndex(k => k.Prefix).IsUnique();
            e.HasOne(k => k.Project).WithMany().HasForeignKey(k => k.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<MonitoredService>(e =>
        {
            e.ToTable("Services");
            e.Property(s => s.Name).HasMaxLength(120).IsRequired();
            e.Property(s => s.Description).HasMaxLength(500);
            e.Property(s => s.Url).HasMaxLength(2000).IsRequired();
            e.Property(s => s.Method).HasMaxLength(10);
            e.Property(s => s.Status).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(s => new { s.ProjectId, s.Name }).IsUnique();
            e.HasIndex(s => new { s.IsEnabled, s.NextCheckAt });
            e.HasOne(s => s.Project).WithMany(p => p.Services).HasForeignKey(s => s.ProjectId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<ServiceDependency>(e =>
        {
            e.HasKey(d => new { d.ServiceId, d.DependsOnServiceId });
            e.HasOne(d => d.Service).WithMany().HasForeignKey(d => d.ServiceId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(d => d.DependsOnService).WithMany().HasForeignKey(d => d.DependsOnServiceId).OnDelete(DeleteBehavior.Cascade);
            e.HasIndex(d => d.DependsOnServiceId);
        });

        b.Entity<HealthCheckResult>(e =>
        {
            e.Property(c => c.Error).HasMaxLength(500);
            e.Property(c => c.Trigger).HasMaxLength(20);
            e.HasIndex(c => new { c.ServiceId, c.CheckedAt });
            e.HasIndex(c => new { c.ProjectId, c.CheckedAt });
            e.HasOne(c => c.Service).WithMany().HasForeignKey(c => c.ServiceId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<Incident>(e =>
        {
            e.Property(i => i.Title).HasMaxLength(250).IsRequired();
            e.Property(i => i.Severity).HasConversion<string>().HasMaxLength(20);
            e.Property(i => i.Status).HasConversion<string>().HasMaxLength(20);
            e.Property(i => i.RootCause).HasMaxLength(2000);
            e.Property(i => i.DetectionReason).HasMaxLength(1000);
            e.HasIndex(i => new { i.ProjectId, i.StartedAt });
            // At most one unresolved incident per service.
            e.HasIndex(i => i.ServiceId).IsUnique().HasFilter("\"ResolvedAt\" IS NULL");
            e.HasOne(i => i.Project).WithMany().HasForeignKey(i => i.ProjectId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(i => i.Service).WithMany().HasForeignKey(i => i.ServiceId).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(i => i.ParentIncident).WithMany().HasForeignKey(i => i.ParentIncidentId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<IncidentEvent>(e =>
        {
            e.Property(x => x.Type).HasMaxLength(30);
            e.Property(x => x.Message).HasMaxLength(2000);
            e.HasIndex(x => new { x.IncidentId, x.At });
            e.HasOne(x => x.Incident).WithMany(i => i.Events).HasForeignKey(x => x.IncidentId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<IncidentReport>(e =>
        {
            e.Property(r => r.Kind).HasMaxLength(20);
            e.Property(r => r.Model).HasMaxLength(100);
            e.HasOne(r => r.Incident).WithMany().HasForeignKey(r => r.IncidentId).OnDelete(DeleteBehavior.Cascade);
        });

        b.Entity<LogEntry>(e =>
        {
            e.Property(l => l.Level).HasConversion<string>().HasMaxLength(20);
            e.Property(l => l.Message).HasMaxLength(4000).IsRequired();
            e.Property(l => l.Source).HasMaxLength(200);
            e.HasIndex(l => new { l.ProjectId, l.Timestamp });
            e.HasIndex(l => new { l.ServiceId, l.Timestamp });
            e.HasOne(l => l.Service).WithMany().HasForeignKey(l => l.ServiceId).OnDelete(DeleteBehavior.SetNull);
        });

        b.Entity<Notification>(e =>
        {
            e.Property(n => n.Title).HasMaxLength(250);
            e.Property(n => n.Message).HasMaxLength(1000);
            e.Property(n => n.Severity).HasMaxLength(20);
            e.HasIndex(n => new { n.UserId, n.CreatedAt });
        });

        b.Entity<AuditLog>(e =>
        {
            e.Property(a => a.Action).HasMaxLength(100);
            e.Property(a => a.Details).HasMaxLength(2000);
            e.HasIndex(a => new { a.ProjectId, a.At });
        });
    }
}
