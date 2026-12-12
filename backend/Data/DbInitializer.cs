using IncidentIQ.Domain;
using IncidentIQ.Options;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;

namespace IncidentIQ.Data;

public static class DbInitializer
{
    public static async Task InitializeAsync(IServiceProvider services, CancellationToken ct = default)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var log = sp.GetRequiredService<ILoggerFactory>().CreateLogger("DbInitializer");
        var db = sp.GetRequiredService<AppDbContext>();

        // Prefer migrations when the project ships them; otherwise create the schema directly.
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                if (db.Database.GetMigrations().Any()) await db.Database.MigrateAsync(ct);
                else await db.Database.EnsureCreatedAsync(ct);
                break;
            }
            catch (Exception ex) when (attempt < 10)
            {
                log.LogWarning(ex, "Database not ready (attempt {Attempt}/10), retrying...", attempt);
                await Task.Delay(TimeSpan.FromSeconds(3), ct);
            }
        }

        var roles = sp.GetRequiredService<RoleManager<IdentityRole>>();
        foreach (var role in Roles.All)
            if (!await roles.RoleExistsAsync(role)) await roles.CreateAsync(new IdentityRole(role));

        var seed = sp.GetRequiredService<IOptions<AdminSeedOptions>>().Value;
        if (!string.IsNullOrWhiteSpace(seed.Email) && !string.IsNullOrWhiteSpace(seed.Password))
        {
            var users = sp.GetRequiredService<UserManager<ApplicationUser>>();
            var admin = await users.FindByEmailAsync(seed.Email);
            if (admin is null)
            {
                admin = new ApplicationUser { UserName = seed.Email, Email = seed.Email, DisplayName = "Administrator", EmailConfirmed = true };
                var result = await users.CreateAsync(admin, seed.Password);
                if (!result.Succeeded)
                {
                    log.LogError("Could not seed admin user: {Errors}", string.Join("; ", result.Errors.Select(e => e.Description)));
                    return;
                }
                log.LogInformation("Seeded admin user {Email}", seed.Email);
            }
            if (!await users.IsInRoleAsync(admin, Roles.Admin)) await users.AddToRoleAsync(admin, Roles.Admin);
        }
    }
}
