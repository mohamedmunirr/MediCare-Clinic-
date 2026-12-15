using MediCare.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Metadata;
using Microsoft.EntityFrameworkCore.Migrations;
using Xunit;

namespace MediCare.Tests.Seed;

// Day 9 schema freeze. These tests fail when someone changes an entity or a configuration
// without adding a migration, or adds a text column with no maximum length (FR-DB-07).
// They build the SQL Server model only; no database connection is opened.
public class MigrationFreezeTests
{
    private static ApplicationDbContext CreateContext() =>
        new(new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseSqlServer("Server=unused;Database=unused;TrustServerCertificate=True")
            .Options);

    [Fact]
    public void Model_matches_the_latest_migration_snapshot()
    {
        using var db = CreateContext();
        var snapshot = db.GetService<IMigrationsAssembly>().ModelSnapshot;
        Assert.NotNull(snapshot);

        var snapshotModel = snapshot!.Model;
        if (snapshotModel is IMutableModel mutable)
            snapshotModel = mutable.FinalizeModel();
        snapshotModel = db.GetService<IModelRuntimeInitializer>().Initialize(snapshotModel, designTime: true, validationLogger: null);

        var differences = db.GetService<IMigrationsModelDiffer>().GetDifferences(
            snapshotModel.GetRelationalModel(),
            db.GetService<IDesignTimeModel>().Model.GetRelationalModel());

        Assert.True(differences.Count == 0,
            "The model has changes that are not in a migration. Ask the migration owner to add one: " +
            string.Join(", ", differences.Select(d => d.GetType().Name)));
    }

    [Fact]
    public void Every_text_column_of_our_own_tables_has_a_max_length()
    {
        using var db = CreateContext();
        var model = db.GetService<IDesignTimeModel>().Model;

        // Identity's own columns (hashes, stamps, claims) keep the framework's defaults.
        var identityTables = new HashSet<string>
        {
            "AspNetRoles", "AspNetRoleClaims", "AspNetUserClaims", "AspNetUserLogins", "AspNetUserRoles", "AspNetUserTokens"
        };
        var identityUserColumns = new HashSet<string>
        {
            "PasswordHash", "SecurityStamp", "ConcurrencyStamp", "PhoneNumber"
        };

        var unbounded = model.GetEntityTypes()
            .Where(e => e.GetTableName() is { } t && !identityTables.Contains(t))
            .SelectMany(e => e.GetProperties()
                .Where(p => p.ClrType == typeof(string) && p.GetColumnType().EndsWith("(max)", StringComparison.OrdinalIgnoreCase))
                .Where(p => !(e.GetTableName() == "AspNetUsers" && identityUserColumns.Contains(p.Name)))
                .Select(p => $"{e.GetTableName()}.{p.Name}"))
            .ToList();

        Assert.True(unbounded.Count == 0, "Text columns without a max length: " + string.Join(", ", unbounded));
    }
}
