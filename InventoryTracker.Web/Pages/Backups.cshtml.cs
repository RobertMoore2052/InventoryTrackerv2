using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.RazorPages;

namespace InventoryTracker.Web.Pages;

public class BackupsModel : PageModel
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IWebHostEnvironment _environment;
    private readonly ILogger<BackupsModel> _logger;

    public string? SuccessMessage { get; private set; }

    public string? ErrorMessage { get; private set; }

    public BackupsModel(
        IHttpClientFactory httpClientFactory,
        IWebHostEnvironment environment,
        ILogger<BackupsModel> logger)
    {
        _httpClientFactory = httpClientFactory;
        _environment = environment;
        _logger = logger;
    }

    public IActionResult OnGet()
    {
        if (!_environment.IsEnvironment("Standalone"))
        {
            return NotFound();
        }

        return Page();
    }

    public async Task<IActionResult> OnPostAsync()
    {
        if (!_environment.IsEnvironment("Standalone"))
        {
            return NotFound();
        }

        try
        {
            var client = _httpClientFactory.CreateClient(
                "InventoryTrackerApi");

            using var response = await client.PostAsync(
                "api/backups", null);

            if (response.IsSuccessStatusCode)
            {
                SuccessMessage =
                    "Database backup created successfully.";
            }
            else
            {
                ErrorMessage =
                    "Database backup could not be created. " +
                    "Review the application logs.";

                _logger.LogWarning(
                    "Backup request returned HTTP {StatusCode}.",
                    (int)response.StatusCode);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex, "Manual backup request failed.");

            ErrorMessage =
                "Unable to complete the database backup.";
        }

        return Page();
    }
}
