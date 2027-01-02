using EventService.Data;
using EventService.Entities;
using EventService.Enums;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EventService.Tests;

[CollectionDefinition(Name)]
public class PostgresCollection : ICollectionFixture<InventoryDatabaseFixture>
{
    public const string Name = "Postgres";
}

public class InventoryDatabaseFixture : IAsyncLifetime
{
    private readonly string _connectionString;

    public InventoryDatabaseFixture()
    {
        _connectionString = Environment.GetEnvironmentVariable("TEST_EVENT_DB_CONNECTION")
            ?? throw new InvalidOperationException(
                "Environment variable TEST_EVENT_DB_CONNECTION is not set. " +
                "Point it at a dedicated test database (its name must contain 'test'), e.g. " +
                "Host=127.0.0.1;Port=5433;Database=event_test_db;Username=event_user;Password=...");

        var builder = new NpgsqlConnectionStringBuilder(_connectionString);
        if (string.IsNullOrWhiteSpace(builder.Database) ||
            !builder.Database.Contains("test", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException(
                $"Refusing to run destructive test setup against database '{builder.Database}'. " +
                "The test database name must contain 'test'.");
        }
    }

    public EventDbContext CreateDbContext()
    {
        var options = new DbContextOptionsBuilder<EventDbContext>()
            .UseNpgsql(_connectionString)
            .Options;

        return new EventDbContext(options);
    }

    public async Task InitializeAsync()
    {
        await using var db = CreateDbContext();
        await db.Database.MigrateAsync();
    }

    public Task DisposeAsync() => Task.CompletedTask;

    public async Task ResetDatabaseAsync()
    {
        await using var db = CreateDbContext();
        await db.Database.ExecuteSqlRawAsync(
            """TRUNCATE TABLE "Reservations", "TicketCategories", "Events" CASCADE;""");
    }

    public async Task<(Event Event, List<TicketCategory> Categories)> SeedPublishedEventAsync(
        params int[] categoryCapacities)
    {
        var now = DateTime.UtcNow;

        var ev = new Event
        {
            OrganizerId = Guid.CreateVersion7(),
            Title = "Concurrency Test Event",
            Venue = "Test Arena",
            SalesStartAt = now.AddHours(-1),
            SalesEndAt = now.AddHours(2),
            StartAt = now.AddHours(3),
            EndAt = now.AddHours(5),
            Status = EventStatus.Published,
            CreatedAt = now,
            UpdatedAt = now
        };

        var categories = categoryCapacities
            .Select((capacity, index) => new TicketCategory
            {
                EventId = ev.Id,
                Name = $"Tier-{index + 1}",
                Price = 50m,
                Capacity = capacity,
                ReservedQuantity = 0,
                SoldQuantity = 0,
                CreatedAt = now,
                UpdatedAt = now
            })
            .ToList();

        await using var db = CreateDbContext();
        db.Events.Add(ev);
        db.TicketCategories.AddRange(categories);
        await db.SaveChangesAsync();

        return (ev, categories);
    }
}
