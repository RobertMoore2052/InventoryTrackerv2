using InventoryTracker.Data;
using InventoryTracker.Data.Seeders;
using Microsoft.EntityFrameworkCore;
using Scalar.AspNetCore;
using Serilog;

var builder = WebApplication.CreateBuilder(args);

var logDirectory = Path.Combine(
    Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData),
    "InventoryTrackerV2",
    "Logs");

Directory.CreateDirectory(logDirectory);

Serilog.Debugging.SelfLog.Enable(Console.Error);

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
    var app = builder.Build();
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