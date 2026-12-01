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
                Path.Combine(logDirectory, "web-.log"),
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
        "InventoryTracker Web starting.");
}

// Add services to the container.
builder.Services.AddRazorPages();
builder.Services.AddHttpClient("InventoryTrackerApi", client =>
    {
        client.BaseAddress = new Uri(
            builder.Configuration["ApiBaseUrl"]!);
    });

try
{
    var app = builder.Build();

    // Configure the HTTP request pipeline.
    if (!app.Environment.IsDevelopment())
    {
        app.UseExceptionHandler("/Error");
        // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
        app.UseHsts();
    }

    var isStandalone =
        app.Environment.IsEnvironment("Standalone");

    // Configure the HTTP request pipeline.
    if (!app.Environment.IsDevelopment())
    {
        app.UseExceptionHandler("/Error");

        if (!isStandalone)
        {
            app.UseHsts();
        }
    }

    if (!isStandalone)
    {
        app.UseHttpsRedirection();
    }

    app.UseRouting();

    app.UseAuthorization();

    app.MapStaticAssets();
    app.MapRazorPages()
       .WithStaticAssets();

    app.Run();
}
catch (Exception ex)
{
    standaloneLogger?.Fatal(
        ex, "InventoryTracker Web terminated unexpectedly.");

    throw;
}