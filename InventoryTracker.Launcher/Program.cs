using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using InventoryTracker.Launcher;
using Serilog;
using System.Security.Cryptography;

const int apiPort = 5181;
const int webPort = 5180;

const string webUrl = "http://127.0.0.1:5180";

// Locate the installation directory.
var installationDirectory = Path.GetFullPath(
    Path.Combine(AppContext.BaseDirectory, ".."));

var apiPath = Path.Combine(
    installationDirectory,
    "Api",
    "InventoryTracker.Api.exe");

var webPath = Path.Combine(
    installationDirectory,
    "Web",
    "InventoryTracker.Web.exe");

// Prevent duplicate launcher instances in this Windows session.
using var instance = new Mutex(
    false,
    @"Local\InventoryTrackerV2.Launcher",
    out bool createdNew);

if (!createdNew)
{
    Console.WriteLine("InventoryTracker is already running.");
    return;
}

var logDirectory = Path.Combine(
    Environment.GetFolderPath(
        Environment.SpecialFolder.LocalApplicationData),
    "InventoryTrackerV2",
    "Logs");

Directory.CreateDirectory(logDirectory);

using var launcherLogger = new LoggerConfiguration()
    .MinimumLevel.Information()
    .WriteTo.Console()
    .WriteTo.File(
        Path.Combine(logDirectory, "launcher-.log"),
        rollingInterval: RollingInterval.Day,
        fileSizeLimitBytes: 5 * 1024 * 1024,
        rollOnFileSizeLimit: true,
        retainedFileCountLimit: 14,
        outputTemplate:
            "{Timestamp:yyyy-MM-dd HH:mm:ss.fff zzz} " +
            "[{Level:u3}] {Message:lj}{NewLine}{Exception}")
    .CreateLogger();

using var shutdown = new CancellationTokenSource();

Process? apiProcess = null;
Process? webProcess = null;

WindowsProcessJob? processJob = null;

Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    shutdown.Cancel();
};

try
{
    Console.Title = "InventoryTracker Launcher";

    launcherLogger.Information(
        "Starting InventoryTracker.");
    Console.WriteLine();

    // Verify both published executables exist.
    if (!File.Exists(apiPath))
    {
        throw new FileNotFoundException(
            "InventoryTracker API was not found.", apiPath);
    }

    if (!File.Exists(webPath))
    {
        throw new FileNotFoundException(
            "InventoryTracker Web was not found.", webPath);
    }

    // Verify the required ports are available.
    EnsurePortAvailable(apiPort);
    EnsurePortAvailable(webPort);

    // Create a Windows Job Object for managed server processes.
    processJob = new WindowsProcessJob();

    // Generate a cryptographically secure session token.
    var sessionToken = Convert.ToHexString(
        RandomNumberGenerator.GetBytes(32));

    // Make the token available to child processes.
    Environment.SetEnvironmentVariable(
        "INVENTORYTRACKER_SESSION_TOKEN",
        sessionToken,
        EnvironmentVariableTarget.Process);

    launcherLogger.Information(
        "Application session credentials initialized.");

    launcherLogger.Information("Process lifecycle protection enabled.");

    // Start the API.
    launcherLogger.Information("Starting InventoryTracker API...");

    apiProcess = processJob.StartApplication(apiPath);

    await WaitForPortAsync(
        apiProcess,
        apiPort,
        shutdown.Token);

    launcherLogger.Information("API is ready.");

    // Start the Web application.
    launcherLogger.Information("Starting InventoryTracker Web...");

    webProcess = processJob.StartApplication(webPath);

    // Both server processes have inherited the token.
    Environment.SetEnvironmentVariable(
        "INVENTORYTRACKER_SESSION_TOKEN",
        null,
        EnvironmentVariableTarget.Process);

    await WaitForPortAsync(
        webProcess,
        webPort,
        shutdown.Token);

    if (apiProcess.HasExited)
    {
        throw new InvalidOperationException(
            "The API stopped unexpectedly.");
    }

    launcherLogger.Information("Web application is ready.");

    // Open the default browser.
    using var browser = Process.Start(new ProcessStartInfo
    {
        FileName = webUrl,
        UseShellExecute = true
    });

    Console.WriteLine();
    launcherLogger.Information("InventoryTracker is running.");
    Console.WriteLine($"Application URL: {webUrl}");
    Console.WriteLine("Press Ctrl+C to stop InventoryTracker.");

    // Monitor both application processes.
    while (!shutdown.IsCancellationRequested)
    {
        if (apiProcess.HasExited ||
            webProcess.HasExited)
        {
            throw new InvalidOperationException(
                "An application process stopped unexpectedly.");
        }

        await Task.Delay(500, shutdown.Token);
    }
}
catch (OperationCanceledException)
    when (shutdown.IsCancellationRequested)
{
    launcherLogger.Information("Shutting down InventoryTracker...");
}
catch (Exception ex)
{
    launcherLogger.Error(
        ex, "InventoryTracker startup or runtime failure.");

    Environment.ExitCode = 1;
}
finally
{
    Environment.SetEnvironmentVariable(
        "INVENTORYTRACKER_SESSION_TOKEN",
        null,
        EnvironmentVariableTarget.Process);

    try
    {
        StopApplication(
            webProcess,
            shutdown.IsCancellationRequested,
            launcherLogger);

        StopApplication(
            apiProcess,
            shutdown.IsCancellationRequested,
            launcherLogger);
    }
    finally
    {
        // Terminate any remaining associated processes.
        processJob?.Dispose();
    }

    launcherLogger.Information("InventoryTracker has stopped.");
}

static void EnsurePortAvailable(int port)
{
    var listeners = IPGlobalProperties
        .GetIPGlobalProperties()
        .GetActiveTcpListeners();

    if (listeners.Any(endpoint => endpoint.Port == port))
    {
        throw new InvalidOperationException(
            $"Port {port} is already in use.");
    }
}

static async Task WaitForPortAsync(
    Process process,
    int port,
    CancellationToken cancellationToken)
{
    using var timeout =
        CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken);

    timeout.CancelAfter(TimeSpan.FromSeconds(60));

    try
    {
        while (true)
        {
            timeout.Token.ThrowIfCancellationRequested();

            if (process.HasExited)
            {
                throw new InvalidOperationException(
                    $"Application exited with code {process.ExitCode}.");
            }

            try
            {
                using var client = new TcpClient();

                await client.ConnectAsync(
                    IPAddress.Loopback,
                    port,
                    timeout.Token);

                if (!process.HasExited)
                {
                    return;
                }
            }
            catch (SocketException)
            {
                // The application is still starting.
            }

            await Task.Delay(500, timeout.Token);
        }
    }
    catch (OperationCanceledException)
        when (!cancellationToken.IsCancellationRequested)
    {
        throw new TimeoutException(
            $"Application did not start on port {port} within 60 seconds.");
    }
}

static void StopApplication(Process? process, bool allowGracefulExit, Serilog.ILogger logger)
{
    if (process is null)
    {
        return;
    }

    try
    {
        if (!process.HasExited)
        {
            if (allowGracefulExit && process.WaitForExit(5000))
            {
                return;
            }

            process.Kill(entireProcessTree: true);
            process.WaitForExit(5000);
        }
    }
    catch (Exception ex)
    {
        logger.Warning(
            ex, "An application process encountered a shutdown error.");
    }
    finally
    {
        process.Dispose();
    }
}
