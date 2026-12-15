using MediCare.Data;
using MediCare.Data.Repositories;
using MediCare.Data.Seed;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace MediCare.Tests.Helpers;

// Owner: Natalie. A real ApplicationDbContext on in-memory SQLite, created from the model (EnsureCreated), one per test class.
// Use it to test real services without SQL Server. SQL Server specifics (migration, IDENTITY_INSERT) are not covered here.
public sealed class TestDb : IDisposable
{
    private readonly SqliteConnection _connection = new("DataSource=:memory:");

    public TestDb()
    {
        _connection.Open();
        Db = new ApplicationDbContext(new DbContextOptionsBuilder<ApplicationDbContext>().UseSqlite(_connection).Options);
        Db.Database.EnsureCreated();
        Uow = new UnitOfWork(Db);
    }

    public ApplicationDbContext Db { get; }
    public IUnitOfWork Uow { get; }

    // Roles, specializations and clinic settings only (no demo users).
    public Task SeedReferenceDataAsync() => DbSeeder.SeedAsync(Db, includeDemoData: false);

    public void Dispose()
    {
        Db.Dispose();
        _connection.Dispose();
    }
}
