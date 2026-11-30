using System.Diagnostics;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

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

using var shutdown = new CancellationTokenSource();

Process? apiProcess = null;
Process? webProcess = null;

Console.CancelKeyPress += (_, e) =>
{
    e.Cancel = true;
    shutdown.Cancel();
};

try
{
    Console.Title = "InventoryTracker Launcher";

    Console.WriteLine("Starting InventoryTracker...");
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

    // Start the API.
    Console.WriteLine("Starting InventoryTracker API...");

    apiProcess = StartApplication(apiPath);

    await WaitForPortAsync(
        apiProcess,
        apiPort,
        shutdown.Token);

    Console.WriteLine("API is ready.");

    // Start the Web application.
    Console.WriteLine("Starting InventoryTracker Web...");

    webProcess = StartApplication(webPath);

    await WaitForPortAsync(
        webProcess,
        webPort,
        shutdown.Token);

    if (apiProcess.HasExited)
    {
        throw new InvalidOperationException(
            "The API stopped unexpectedly.");
    }

    Console.WriteLine("Web application is ready.");

    // Open the default browser.
    using var browser = Process.Start(new ProcessStartInfo
    {
        FileName = webUrl,
        UseShellExecute = true
    });

    Console.WriteLine();
    Console.WriteLine("InventoryTracker is running.");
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
    Console.WriteLine("Shutting down InventoryTracker...");
}
catch (Exception ex)
{
    Console.WriteLine();
    Console.WriteLine($"Startup or runtime error: {ex.Message}");

    Environment.ExitCode = 1;
}
finally
{
    StopApplication(webProcess, shutdown.IsCancellationRequested);
    StopApplication(apiProcess, shutdown.IsCancellationRequested);

    Console.WriteLine("InventoryTracker has stopped.");
}

static Process StartApplication(string executablePath)
{
    var startInfo = new ProcessStartInfo
    {
        FileName = executablePath,
        WorkingDirectory = Path.GetDirectoryName(executablePath)!,
        UseShellExecute = false,
        CreateNoWindow = false
    };

    startInfo.ArgumentList.Add("--environment");
    startInfo.ArgumentList.Add("Standalone");

    return Process.Start(startInfo)
        ?? throw new InvalidOperationException(
            $"Unable to start {executablePath}.");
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

static void StopApplication(Process? process, bool allowGracefulExit)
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
        Console.WriteLine($"Shutdown warning: {ex.Message}");
    }
    finally
    {
        process.Dispose();
    }
}
