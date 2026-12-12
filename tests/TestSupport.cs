using IncidentIQ.Data;
using IncidentIQ.Hubs;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace IncidentIQ.Tests;

public static class TestDb
{
    /// <summary>SQLite in-memory gives real relational behaviour (unique indexes, ExecuteDelete) without needing Postgres.</summary>
    public static (AppDbContext Db, SqliteConnection Connection) Create()
    {
        var connection = new SqliteConnection("DataSource=:memory:");
        connection.Open();
        var db = new AppDbContext(new DbContextOptionsBuilder<AppDbContext>().UseSqlite(connection).Options);
        db.Database.EnsureCreated();
        return (db, connection);
    }
}

public sealed class FakeHub : IHubContext<LiveHub>
{
    public IHubClients Clients { get; } = new FakeClients();
    public IGroupManager Groups { get; } = new FakeGroups();

    private sealed class Proxy : IClientProxy
    {
        public Task SendCoreAsync(string method, object?[] args, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }

    private sealed class FakeClients : IHubClients
    {
        private readonly IClientProxy _p = new Proxy();
        public IClientProxy All => _p;
        public IClientProxy AllExcept(IReadOnlyList<string> excludedConnectionIds) => _p;
        public IClientProxy Client(string connectionId) => _p;
        public IClientProxy Clients(IReadOnlyList<string> connectionIds) => _p;
        public IClientProxy Group(string groupName) => _p;
        public IClientProxy GroupExcept(string groupName, IReadOnlyList<string> excludedConnectionIds) => _p;
        public IClientProxy Groups(IReadOnlyList<string> groupNames) => _p;
        public IClientProxy User(string userId) => _p;
        public IClientProxy Users(IReadOnlyList<string> userIds) => _p;
    }

    private sealed class FakeGroups : IGroupManager
    {
        public Task AddToGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) => Task.CompletedTask;
        public Task RemoveFromGroupAsync(string connectionId, string groupName, CancellationToken cancellationToken = default) => Task.CompletedTask;
    }
}
