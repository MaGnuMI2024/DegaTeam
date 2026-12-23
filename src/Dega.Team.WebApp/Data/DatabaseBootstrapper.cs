using Microsoft.EntityFrameworkCore;

namespace Dega.Team.WebApp.Data;

public static class DatabaseBootstrapper
{
    public static async Task InitializeAsync(ApplicationDbContext db, IHostEnvironment environment)
    {
        // The delivered local build starts from a clean SQLite file. EF creates its
        // original schema; the small additive block below adds the moderation fields
        // and tables used by this release without requiring a hand-edited snapshot.
        await db.Database.MigrateAsync();

        if (!await ColumnExistsAsync(db, "AspNetUsers", "IsBanned"))
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE AspNetUsers ADD COLUMN IsBanned INTEGER NOT NULL DEFAULT 0;");
        if (!await ColumnExistsAsync(db, "AspNetUsers", "BanReason"))
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE AspNetUsers ADD COLUMN BanReason TEXT NULL;");
        if (!await ColumnExistsAsync(db, "AspNetUsers", "BannedAt"))
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE AspNetUsers ADD COLUMN BannedAt TEXT NULL;");
        if (!await ColumnExistsAsync(db, "AspNetUsers", "BannedByUserId"))
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE AspNetUsers ADD COLUMN BannedByUserId TEXT NULL;");

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS UserComplaints (
                Id INTEGER NOT NULL CONSTRAINT PK_UserComplaints PRIMARY KEY AUTOINCREMENT,
                ReporterUserId TEXT NOT NULL,
                TargetUserId TEXT NOT NULL,
                Reason TEXT NOT NULL,
                Details TEXT NOT NULL,
                Status INTEGER NOT NULL,
                CreatedAt TEXT NOT NULL,
                ReviewedAt TEXT NULL,
                ReviewedByUserId TEXT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS IX_UserComplaints_ReporterUserId_TargetUserId
                ON UserComplaints (ReporterUserId, TargetUserId);
            CREATE INDEX IF NOT EXISTS IX_UserComplaints_TargetUserId_Status
                ON UserComplaints (TargetUserId, Status);

            CREATE TABLE IF NOT EXISTS EventVenueOverrides (
                Id INTEGER NOT NULL CONSTRAINT PK_EventVenueOverrides PRIMARY KEY AUTOINCREMENT,
                EventTitle TEXT NOT NULL,
                CampusId TEXT NOT NULL,
                BuildingId TEXT NOT NULL,
                UpdatedAt TEXT NOT NULL,
                UpdatedByUserId TEXT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS IX_EventVenueOverrides_EventTitle
                ON EventVenueOverrides (EventTitle);

            CREATE TABLE IF NOT EXISTS EventAdminOverrides (
                Id INTEGER NOT NULL CONSTRAINT PK_EventAdminOverrides PRIMARY KEY AUTOINCREMENT,
                EventKey TEXT NOT NULL,
                Title TEXT NOT NULL,
                Category TEXT NOT NULL,
                DateText TEXT NOT NULL,
                Location TEXT NOT NULL,
                Body TEXT NOT NULL,
                ParsedDate TEXT NULL,
                IsDeleted INTEGER NOT NULL,
                UpdatedAt TEXT NOT NULL,
                UpdatedByUserId TEXT NULL
            );
            CREATE UNIQUE INDEX IF NOT EXISTS IX_EventAdminOverrides_EventKey
                ON EventAdminOverrides (EventKey);
            """);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE TABLE IF NOT EXISTS EventSubmissions (
                Id INTEGER NOT NULL CONSTRAINT PK_EventSubmissions PRIMARY KEY AUTOINCREMENT,
                Title TEXT NOT NULL,
                Category TEXT NOT NULL,
                EventDate TEXT NOT NULL,
                Location TEXT NOT NULL,
                Description TEXT NOT NULL,
                ImageUrl TEXT NOT NULL,
                SourceUrl TEXT NOT NULL,
                SubmittedByUserId TEXT NOT NULL,
                Status INTEGER NOT NULL DEFAULT 0,
                ReviewComment TEXT NOT NULL DEFAULT '',
                SubmittedAt TEXT NOT NULL,
                ReviewedAt TEXT NULL,
                ReviewedByUserId TEXT NULL,
                PublishedEventId INTEGER NULL
            );
            CREATE INDEX IF NOT EXISTS IX_EventSubmissions_Status_SubmittedAt
                ON EventSubmissions (Status, SubmittedAt);
            CREATE INDEX IF NOT EXISTS IX_EventSubmissions_SubmittedByUserId
                ON EventSubmissions (SubmittedByUserId);
            """);

        await db.Database.ExecuteSqlRawAsync("""
            CREATE UNIQUE INDEX IF NOT EXISTS IX_Teams_EventTitle ON Teams (EventTitle);
            CREATE UNIQUE INDEX IF NOT EXISTS IX_EventRegistrations_UserId_EventTitle
                ON EventRegistrations (UserId, EventTitle);
            CREATE UNIQUE INDEX IF NOT EXISTS IX_TeamJoinRequests_TeamId_UserId
                ON TeamJoinRequests (TeamId, UserId);
            CREATE INDEX IF NOT EXISTS IX_TeamJoinRequests_Status ON TeamJoinRequests (Status);
            """);
    }

    private static async Task<bool> ColumnExistsAsync(ApplicationDbContext db, string table, string column)
    {
        var connection = db.Database.GetDbConnection();
        var shouldClose = connection.State != System.Data.ConnectionState.Open;
        if (shouldClose) await connection.OpenAsync();
        try
        {
            await using var command = connection.CreateCommand();
            command.CommandText = $"PRAGMA table_info([{table}]);";
            await using var reader = await command.ExecuteReaderAsync();
            while (await reader.ReadAsync())
                if (string.Equals(reader.GetString(1), column, StringComparison.OrdinalIgnoreCase))
                    return true;
            return false;
        }
        finally
        {
            if (shouldClose) await connection.CloseAsync();
        }
    }
}
