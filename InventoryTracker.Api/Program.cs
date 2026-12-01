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

    // Initialize the local database for standalone installations
    if (app.Environment.IsEnvironment("Standalone"))
    {
        using var scope = app.Services.CreateScope();

        var context = scope.ServiceProvider
            .GetRequiredService<InventoryTrackerDbContext>();

        app.Logger.LogInformation(
            "Initializing InventoryTracker database.");

        await DatabaseInitializer.InitializeAsync(context);

        app.Logger.LogInformation(
            "InventoryTracker database initialization completed.");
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