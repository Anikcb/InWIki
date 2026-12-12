using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace InWiki.Core.Documents;

/// <summary>Brings the SQLite database up to the latest schema on startup.</summary>
public static class DatabaseMigrator
{
    public static async Task MigrateAsync(InWikiDbContext db, CancellationToken ct = default)
    {
        await BaselineOldDatabaseAsync(db, ct);
        await db.Database.MigrateAsync(ct);
    }

    /// <summary>
    /// Databases made by older versions (with EnsureCreated) already have the Documents table
    /// but no migration history. Mark the first migration as applied so Migrate doesn't try to
    /// create the table again, and only adds what is new.
    /// </summary>
    private static async Task BaselineOldDatabaseAsync(InWikiDbContext db, CancellationToken ct)
    {
        if (!await TableExistsAsync(db, "Documents", ct) || await TableExistsAsync(db, "__EFMigrationsHistory", ct))
            return;

        var history = db.GetService<IHistoryRepository>();
        var firstMigration = db.Database.GetMigrations().First();
        await db.Database.ExecuteSqlRawAsync(history.GetCreateIfNotExistsScript(), ct);
        await db.Database.ExecuteSqlRawAsync(
            history.GetInsertScript(new HistoryRow(firstMigration, ProductInfo.GetVersion())), ct);
    }

    private static async Task<bool> TableExistsAsync(InWikiDbContext db, string table, CancellationToken ct)
    {
        await db.Database.OpenConnectionAsync(ct);
        try
        {
            using var command = db.Database.GetDbConnection().CreateCommand();
            command.CommandText = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = $name";
            var parameter = command.CreateParameter();
            parameter.ParameterName = "$name";
            parameter.Value = table;
            command.Parameters.Add(parameter);
            return Convert.ToInt64(await command.ExecuteScalarAsync(ct)) > 0;
        }
        finally
        {
            await db.Database.CloseConnectionAsync();
        }
    }
}
