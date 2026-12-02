using InventoryTracker.Data;
using InventoryTracker.Data.Seeders;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;
using Serilog;
using System.Security.Cryptography;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

var logDirectory = Path.Combine(
    Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData),
    "InventoryTrackerV2",
    "Logs");

if (builder.Environment.IsEnvironment("Standalone"))
{
    Directory.CreateDirectory(logDirectory);
}

using var standaloneLogger =
    builder.Environment.IsEnvironment("Standalone")
        ? new LoggerConfiguration()
            .MinimumLevel.Information()
            .MinimumLevel.Override(
                "Microsoft", Serilog.Events.LogEventLevel.Warning)
            .MinimumLevel.Override(
                "Microsoft.Hosting.Lifetime",
                Serilog.Events.LogEventLevel.Information)
            .Enrich.FromLogContext()
            .WriteTo.Console()
            .WriteTo.File(
                Path.Combine(logDirectory, "api-.log"),
                rollingInterval: RollingInterval.Day,
                fileSizeLimitBytes: 5 * 1024 * 1024,
                rollOnFileSizeLimit: true,
                retainedFileCountLimit: 14,
                outputTemplate:
                    "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} " +
                    "[{Level:u3}] {SourceContext} " +
                    "{Message:lj}{NewLine}{Exception}")
            .CreateLogger()
        : null;

if (standaloneLogger is not null)
{
    builder.Logging.ClearProviders();
    builder.Logging.AddSerilog(
        standaloneLogger, dispose: false);

    standaloneLogger.Information(
        "InventoryTracker API starting.");
}

// Add services to the container.

builder.Services.AddControllers();
builder.Services.AddOpenApi();

builder.Services.AddDbContext<InventoryTrackerDbContext>(options =>
    options.UseSqlite(DatabaseSettings.GetConnectionString()));

try
{
    string? standaloneApiToken = null;

    if (builder.Environment.IsEnvironment("Standalone"))
    {
        standaloneApiToken = Environment.GetEnvironmentVariable(
            "INVENTORYTRACKER_SESSION_TOKEN");

        if (string.IsNullOrWhiteSpace(standaloneApiToken))
        {
            throw new InvalidOperationException(
                "Standalone API requires a session token. " +
                "Start InventoryTracker using its Launcher.");
        }
    }

    var app = builder.Build();

    if (standaloneApiToken is not null)
    {
        var expectedToken = Encoding.UTF8.GetBytes(
            standaloneApiToken);

        app.Use(async (context, next) =>
        {
            if (!context.Request.Headers.TryGetValue(
                    "X-InventoryTracker-Token",
                    out var suppliedToken) ||
                suppliedToken.Count != 1 ||
                !CryptographicOperations.FixedTimeEquals(
                    expectedToken,
                    Encoding.UTF8.GetBytes(
                        suppliedToken.ToString())))
            {
                context.Response.StatusCode =
                    StatusCodes.Status401Unauthorized;

                await context.Response.WriteAsync(
                    "Unauthorized request.");

                return;
            }

            await next(context);
        });
    }

    // Initialize and protect the standalone database.
    if (app.Environment.IsEnvironment("Standalone"))
    {
        using var scope = app.Services.CreateScope();

        var context = scope.ServiceProvider
            .GetRequiredService<InventoryTrackerDbContext>();

        var databasePath =
            DatabaseBackupService.GetDatabasePath(context);

        app.Logger.LogInformation(
            "Initializing InventoryTracker database.");

        // Protect existing data before applying schema changes.
        if (File.Exists(databasePath))
        {
            var pendingMigrations = (
                await context.Database.GetPendingMigrationsAsync()
            ).ToList();

            if (pendingMigrations.Count > 0)
            {
                app.Logger.LogInformation(
                    "{MigrationCount} pending migrations detected.",
                    pendingMigrations.Count);

                var backupPath =
                    DatabaseBackupService
                        .CreatePreMigrationBackup(context);

                app.Logger.LogInformation(
                    "Pre-migration backup created: {BackupName}",
                    Path.GetFileName(backupPath));
            }
        }

        // Create the database or apply pending migrations.
        await DatabaseInitializer.InitializeAsync(context);

        app.Logger.LogInformation(
            "InventoryTracker database initialization completed.");

        // Create the daily recovery point.
        try
        {
            var automaticBackup =
                DatabaseBackupService
                    .CreateAutomaticBackup(context);

            if (automaticBackup is not null)
            {
                app.Logger.LogInformation(
                    "Automatic database backup created: {BackupName}",
                    Path.GetFileName(automaticBackup));
            }
            else
            {
                app.Logger.LogInformation(
                    "Today's automatic backup already exists.");
            }
        }
        catch (Exception ex)
        {
            app.Logger.LogError(
                ex, "Automatic database backup failed.");
        }

        // Enforce automatic backup retention.
        try
        {
            DatabaseBackupService
                .ApplyAutomaticRetention(context);
        }
        catch (Exception ex)
        {
            app.Logger.LogWarning(
                ex, "Automatic backup retention cleanup failed.");
        }
    }



    // Seed the database when explicitely enabled
    if (app.Environment.IsDevelopment() &&
        app.Configuration.GetValue<bool>("SeedSampleData"))
    {
        using var scope = app.Services.CreateScope();

        var context = scope.ServiceProvider
            .GetRequiredService<InventoryTrackerDbContext>();

        await DbSeeder.SeedAsync(context);
    }

    // Configure the HTTP request pipeline.
    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi();
        app.MapScalarApiReference();
    }

    if (!app.Environment.IsEnvironment("Standalone"))
    {
        app.UseHttpsRedirection();
    }

    app.UseAuthorization();

    app.MapControllers();

    if (app.Environment.IsEnvironment("Standalone"))
    {
        app.MapPost(
            "/api/backups",
            IResult (InventoryTrackerDbContext context) =>
            {
                try
                {
                    var backupPath =
                        DatabaseBackupService
                            .CreateManualBackup(context);

                    var fileName =
                        Path.GetFileName(backupPath);

                    app.Logger.LogInformation(
                        "Manual database backup created: {BackupName}",
                        fileName);

                    return Results.Ok(new
                    {
                        FileName = fileName
                    });
                }
                catch (Exception ex)
                {
                    app.Logger.LogError(
                        ex, "Manual database backup failed.");

                    return Results.Problem(
                        title: "Database backup failed.",
                        statusCode: 500);
                }
            });
    }

    app.Run();
}
catch (Exception ex)
{
    standaloneLogger?.Fatal(
        ex, "InventoryTracker API terminated unexpectedly.");

    throw;
}
public partial class Program
{

}