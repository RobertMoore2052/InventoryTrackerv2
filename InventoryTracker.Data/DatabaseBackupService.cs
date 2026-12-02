using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;

namespace InventoryTracker.Data;

public static class DatabaseBackupService
{
    private const int AutomaticRetention = 14;

    private static readonly object BackupLock = new();

    public static string GetDatabasePath(
        InventoryTrackerDbContext context)
    {
        var connectionString =
            context.Database.GetConnectionString()
            ?? throw new InvalidOperationException(
                "Database connection string was not found.");

        var settings =
            new SqliteConnectionStringBuilder(connectionString);

        return Path.GetFullPath(settings.DataSource);
    }

    public static string? CreateAutomaticBackup(
        InventoryTrackerDbContext context)
    {
        lock (BackupLock)
        {
            var directory = GetBackupDirectory(
                context, "Automatic");

            Directory.CreateDirectory(directory);

            var today = DateTime.Now.ToString("yyyyMMdd");

            var existingBackup = Directory
                .EnumerateFiles(
                    directory,
                    $"InventoryTracker-{today}-*.db")
                .Any();

            if (existingBackup)
            {
                return null;
            }

            return CreateBackup(context, directory);
        }
    }

    public static string CreatePreMigrationBackup(
        InventoryTrackerDbContext context)
    {
        lock (BackupLock)
        {
            return CreateBackup(
                context,
                GetBackupDirectory(context, "PreMigration"));
        }
    }

    public static string CreateManualBackup(
        InventoryTrackerDbContext context)
    {
        lock (BackupLock)
        {
            return CreateBackup(
                context,
                GetBackupDirectory(context, "Manual"));
        }
    }

    public static void ApplyAutomaticRetention(
        InventoryTrackerDbContext context)
    {
        lock (BackupLock)
        {
            var directory = GetBackupDirectory(
                context, "Automatic");

            if (!Directory.Exists(directory))
            {
                return;
            }

            var expiredBackups = Directory
                .EnumerateFiles(
                    directory, "InventoryTracker-*.db")
                .OrderByDescending(File.GetLastWriteTimeUtc)
                .Skip(AutomaticRetention)
                .ToList();

            foreach (var backup in expiredBackups)
            {
                File.Delete(backup);
            }
        }
    }

    private static string GetBackupDirectory(
        InventoryTrackerDbContext context,
        string backupType)
    {
        var databasePath = GetDatabasePath(context);

        var dataDirectory =
            Path.GetDirectoryName(databasePath)
            ?? throw new InvalidOperationException(
                "Database directory was not found.");

        return Path.Combine(
            dataDirectory,
            "Backups",
            backupType);
    }

    private static string CreateBackup(
        InventoryTrackerDbContext context,
        string directory)
    {
        var databasePath = GetDatabasePath(context);

        if (!File.Exists(databasePath))
        {
            throw new FileNotFoundException(
                "The source database does not exist.",
                databasePath);
        }

        Directory.CreateDirectory(directory);

        var timestamp =
            DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");

        var identifier = Guid.NewGuid().ToString("N");

        var backupPath = Path.Combine(
            directory,
            $"InventoryTracker-{timestamp}-{identifier}.db");

        var temporaryPath = backupPath + ".partial";

        var sourceSettings =
            new SqliteConnectionStringBuilder(
                context.Database.GetConnectionString()!)
            {
                DataSource = databasePath,
                Mode = SqliteOpenMode.ReadWrite,
                Pooling = false
            };

        var destinationSettings =
            new SqliteConnectionStringBuilder
            {
                DataSource = temporaryPath,
                Mode = SqliteOpenMode.ReadWriteCreate,
                Pooling = false
            };

        try
        {
            using (var source = new SqliteConnection(
                sourceSettings.ToString()))
            using (var destination = new SqliteConnection(
                destinationSettings.ToString()))
            {
                source.Open();
                destination.Open();

                // Create a consistent SQLite snapshot.
                source.BackupDatabase(destination);

                // Ensure the backup is a standalone database file.
                using var journalCommand =
                    destination.CreateCommand();

                journalCommand.CommandText =
                    "PRAGMA journal_mode = DELETE;";

                var journalMode =
                    journalCommand.ExecuteScalar()?.ToString();

                if (!string.Equals(
                    journalMode,
                    "delete",
                    StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        "Backup journal mode could not be configured.");
                }

                // Verify database integrity.
                using var integrityCommand =
                    destination.CreateCommand();

                integrityCommand.CommandText =
                    "PRAGMA integrity_check;";

                var result =
                    integrityCommand.ExecuteScalar()?.ToString();

                if (!string.Equals(
                    result,
                    "ok",
                    StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        "Backup integrity verification failed.");
                }
            }

            // Publish the backup only after successful verification.
            File.Move(temporaryPath, backupPath);

            return backupPath;
        }
        catch
        {
            // Remove incomplete backup files when possible.
            foreach (var suffix in new[]
            {
                "", "-wal", "-shm", "-journal"
            })
            {
                try
                {
                    File.Delete(temporaryPath + suffix);
                }
                catch (IOException)
                {
                    // Preserve the original backup exception.
                }
                catch (UnauthorizedAccessException)
                {
                    // Preserve the original backup exception.
                }
            }

            throw;
        }
    }
}
