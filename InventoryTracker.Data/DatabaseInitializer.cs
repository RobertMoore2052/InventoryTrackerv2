using Microsoft.EntityFrameworkCore;

namespace InventoryTracker.Data;

public static class DatabaseInitializer
{
    public static async Task InitializeAsync(
        InventoryTrackerDbContext context)
    {
        await context.Database.MigrateAsync();
    }
}