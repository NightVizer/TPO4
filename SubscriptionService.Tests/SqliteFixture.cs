using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using SubscriptionService.Data;

namespace SubscriptionService.Tests;

public abstract class SqliteFixture
{
    private SqliteConnection _connection = null!;
    protected AppDbContext Db { get; private set; } = null!;

    [SetUp]
    public async Task CreateDatabase()
    {
        _connection = new SqliteConnection("Data Source=:memory:;Foreign Keys=True");
        await _connection.OpenAsync();
        var options = new DbContextOptionsBuilder<AppDbContext>().UseSqlite(_connection).Options;
        Db = new AppDbContext(options);
        await Db.Database.EnsureCreatedAsync();
    }

    [TearDown]
    public async Task DisposeDatabase()
    {
        await Db.DisposeAsync();
        await _connection.DisposeAsync();
    }
}
