using EventService.DTOs;
using EventService.Entities;
using EventService.Enums;
using EventService.Services;
using Microsoft.EntityFrameworkCore;

namespace EventService.Tests;

[Collection(PostgresCollection.Name)]
public class InventoryConcurrencyTests(InventoryDatabaseFixture fixture) : IAsyncLifetime
{
    public Task InitializeAsync() => fixture.ResetDatabaseAsync();

    public Task DisposeAsync() => Task.CompletedTask;

    [Fact]
    public async Task ReserveAsync_ShouldNotOversell_When50RequestsCompeteFor10Tickets()
    {
        var (_, categories) = await fixture.SeedPublishedEventAsync(10);
        var categoryId = categories[0].Id;

        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var tasks = Enumerable.Range(0, 50).Select(async i =>
        {
            await using var db = fixture.CreateDbContext();
            var service = new InventoryService(db);
            var userId = Guid.CreateVersion7();
            var request = new CreateReservationRequest
            {
                TicketCategoryId = categoryId,
                Quantity = 1,
                IdempotencyKey = $"key-{i}"
            };

            await startGate.Task;
            return await service.ReserveAsync(userId, request, CancellationToken.None);
        }).ToArray();

        startGate.SetResult();
        var results = await Task.WhenAll(tasks);

        Assert.Equal(10, results.Count(r => r.Status == InventoryResultStatus.Created));
        Assert.Equal(40, results.Count(r => r.Status == InventoryResultStatus.InsufficientInventory));

        await using var verifyDb = fixture.CreateDbContext();
        var category = await verifyDb.TicketCategories.AsNoTracking().SingleAsync(t => t.Id == categoryId);
        var reservationCount = await verifyDb.Reservations.CountAsync(r => r.Status == ReservationStatus.Active);

        Assert.Equal(10, category.ReservedQuantity);
        Assert.Equal(0, category.SoldQuantity);
        Assert.Equal(10, reservationCount);
    }

    [Fact]
    public async Task ReserveAsync_ShouldBeIdempotent_UnderConcurrentDuplicateRequests()
    {
        var (_, categories) = await fixture.SeedPublishedEventAsync(10);
        var categoryId = categories[0].Id;
        var userId = Guid.CreateVersion7();
        const string idempotencyKey = "duplicate-key-1";

        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var tasks = Enumerable.Range(0, 10).Select(async _ =>
        {
            await using var db = fixture.CreateDbContext();
            var service = new InventoryService(db);
            var request = new CreateReservationRequest
            {
                TicketCategoryId = categoryId,
                Quantity = 2,
                IdempotencyKey = idempotencyKey
            };

            await startGate.Task;
            return await service.ReserveAsync(userId, request, CancellationToken.None);
        }).ToArray();

        startGate.SetResult();
        var results = await Task.WhenAll(tasks);

        Assert.Equal(1, results.Count(r => r.Status == InventoryResultStatus.Created));
        Assert.Equal(9, results.Count(r => r.Status == InventoryResultStatus.Success));
        Assert.Single(results.Select(r => r.Reservation!.Id).Distinct());

        await using var verifyDb = fixture.CreateDbContext();
        var category = await verifyDb.TicketCategories.AsNoTracking().SingleAsync(t => t.Id == categoryId);
        var reservationCount = await verifyDb.Reservations.CountAsync();

        Assert.Equal(2, category.ReservedQuantity);
        Assert.Equal(1, reservationCount);
    }

    [Fact]
    public async Task ReserveAsync_ShouldReturnWinningReservation_WhenDuplicateRetryCompetesForLastTicket()
    {
        var (_, categories) = await fixture.SeedPublishedEventAsync(1);
        var categoryId = categories[0].Id;
        var userId = Guid.CreateVersion7();
        const string idempotencyKey = "last-ticket-retry";

        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var tasks = Enumerable.Range(0, 2).Select(async _ =>
        {
            await using var db = fixture.CreateDbContext();
            var service = new InventoryService(db);
            var request = new CreateReservationRequest
            {
                TicketCategoryId = categoryId,
                Quantity = 1,
                IdempotencyKey = idempotencyKey
            };

            await startGate.Task;
            return await service.ReserveAsync(userId, request, CancellationToken.None);
        }).ToArray();

        startGate.SetResult();
        var results = await Task.WhenAll(tasks);

        Assert.Equal(1, results.Count(r => r.Status == InventoryResultStatus.Created));
        Assert.Equal(1, results.Count(r => r.Status == InventoryResultStatus.Success));
        Assert.Single(results.Select(r => r.Reservation!.Id).Distinct());

        await using var verifyDb = fixture.CreateDbContext();
        var category = await verifyDb.TicketCategories.AsNoTracking().SingleAsync(t => t.Id == categoryId);
        Assert.Equal(1, category.ReservedQuantity);
    }

    [Fact]
    public async Task ReserveAsync_ShouldRejectIdempotencyKey_WhenReusedWithDifferentPayload()
    {
        var (_, categories) = await fixture.SeedPublishedEventAsync(10);
        var categoryId = categories[0].Id;
        var userId = Guid.CreateVersion7();

        await using var db = fixture.CreateDbContext();
        var service = new InventoryService(db);

        var first = await service.ReserveAsync(userId, new CreateReservationRequest
        {
            TicketCategoryId = categoryId,
            Quantity = 1,
            IdempotencyKey = "shared-key"
        }, CancellationToken.None);

        var second = await service.ReserveAsync(userId, new CreateReservationRequest
        {
            TicketCategoryId = categoryId,
            Quantity = 2,
            IdempotencyKey = "shared-key"
        }, CancellationToken.None);

        Assert.Equal(InventoryResultStatus.Created, first.Status);
        Assert.Equal(InventoryResultStatus.IdempotencyKeyConflict, second.Status);

        var category = await db.TicketCategories.AsNoTracking().SingleAsync(t => t.Id == categoryId);
        Assert.Equal(1, category.ReservedQuantity);
    }

    [Fact]
    public async Task ConfirmAndRelease_ShouldAllowOnlyOneWinner_WhenRunConcurrently()
    {
        for (var iteration = 0; iteration < 10; iteration++)
        {
            await fixture.ResetDatabaseAsync();
            var (_, categories) = await fixture.SeedPublishedEventAsync(5);
            var categoryId = categories[0].Id;
            var userId = Guid.CreateVersion7();

            Guid reservationId;
            await using (var setupDb = fixture.CreateDbContext())
            {
                var setupService = new InventoryService(setupDb);
                var created = await setupService.ReserveAsync(userId, new CreateReservationRequest
                {
                    TicketCategoryId = categoryId,
                    Quantity = 3,
                    IdempotencyKey = $"race-{iteration}"
                }, CancellationToken.None);

                Assert.Equal(InventoryResultStatus.Created, created.Status);
                reservationId = created.Reservation!.Id;
            }

            var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

            var confirmTask = Task.Run(async () =>
            {
                await using var db = fixture.CreateDbContext();
                var service = new InventoryService(db);
                await startGate.Task;
                return await service.ConfirmAsync(reservationId, userId, CancellationToken.None);
            });

            var releaseTask = Task.Run(async () =>
            {
                await using var db = fixture.CreateDbContext();
                var service = new InventoryService(db);
                await startGate.Task;
                return await service.ReleaseAsync(reservationId, userId, CancellationToken.None);
            });

            startGate.SetResult();
            var results = await Task.WhenAll(confirmTask, releaseTask);

            var confirmResult = results[0];
            var releaseResult = results[1];

            await using var verifyDb = fixture.CreateDbContext();
            var category = await verifyDb.TicketCategories.AsNoTracking().SingleAsync(t => t.Id == categoryId);
            var reservation = await verifyDb.Reservations.AsNoTracking().SingleAsync(r => r.Id == reservationId);

            Assert.Equal(0, category.ReservedQuantity);

            if (reservation.Status == ReservationStatus.Confirmed)
            {
                Assert.Equal(InventoryResultStatus.Success, confirmResult.Status);
                Assert.Equal(InventoryResultStatus.AlreadyConfirmed, releaseResult.Status);
                Assert.Equal(3, category.SoldQuantity);
            }
            else
            {
                Assert.Equal(ReservationStatus.Released, reservation.Status);
                Assert.Equal(InventoryResultStatus.Success, releaseResult.Status);
                Assert.Equal(InventoryResultStatus.ReservationReleased, confirmResult.Status);
                Assert.Equal(0, category.SoldQuantity);
            }
        }
    }

    [Fact]
    public async Task ConfirmAndRelease_ShouldBeIdempotent_AndRejectExpiredReservation()
    {
        var (_, categories) = await fixture.SeedPublishedEventAsync(10);
        var categoryId = categories[0].Id;
        var userId = Guid.CreateVersion7();

        await using var db = fixture.CreateDbContext();
        var service = new InventoryService(db);

        // Confirm twice
        var res1 = await service.ReserveAsync(userId, new CreateReservationRequest
        {
            TicketCategoryId = categoryId,
            Quantity = 2,
            IdempotencyKey = "confirm-twice"
        }, CancellationToken.None);

        var confirm1 = await service.ConfirmAsync(res1.Reservation!.Id, userId, CancellationToken.None);
        var confirm2 = await service.ConfirmAsync(res1.Reservation!.Id, userId, CancellationToken.None);
        Assert.Equal(InventoryResultStatus.Success, confirm1.Status);
        Assert.Equal(InventoryResultStatus.Success, confirm2.Status);

        // Release twice
        var res2 = await service.ReserveAsync(userId, new CreateReservationRequest
        {
            TicketCategoryId = categoryId,
            Quantity = 3,
            IdempotencyKey = "release-twice"
        }, CancellationToken.None);

        var release1 = await service.ReleaseAsync(res2.Reservation!.Id, userId, CancellationToken.None);
        var release2 = await service.ReleaseAsync(res2.Reservation!.Id, userId, CancellationToken.None);
        Assert.Equal(InventoryResultStatus.Success, release1.Status);
        Assert.Equal(InventoryResultStatus.Success, release2.Status);

        // Already-expired active reservation cannot be confirmed
        var now = DateTime.UtcNow;
        var expired = new Reservation
        {
            TicketCategoryId = categoryId,
            UserId = userId,
            Quantity = 1,
            Status = ReservationStatus.Active,
            IdempotencyKey = "expired-key",
            CreatedAt = now.AddMinutes(-15),
            UpdatedAt = now.AddMinutes(-15),
            ExpiresAt = now.AddMinutes(-5)
        };
        db.Reservations.Add(expired);
        await db.TicketCategories
            .Where(t => t.Id == categoryId)
            .ExecuteUpdateAsync(s => s.SetProperty(t => t.ReservedQuantity, t => t.ReservedQuantity + 1));
        await db.SaveChangesAsync();

        var confirmExpired = await service.ConfirmAsync(expired.Id, userId, CancellationToken.None);
        Assert.Equal(InventoryResultStatus.ReservationExpired, confirmExpired.Status);

        var category = await db.TicketCategories.AsNoTracking().SingleAsync(t => t.Id == categoryId);
        Assert.Equal(1, category.ReservedQuantity);
        Assert.Equal(2, category.SoldQuantity);
    }

    [Fact]
    public async Task ExpireBatchAsync_ShouldNeverDoubleRelease_WhenMultipleWorkersRunConcurrently()
    {
        var (_, categories) = await fixture.SeedPublishedEventAsync(100, 100, 100);
        var now = DateTime.UtcNow;

        await using (var setupDb = fixture.CreateDbContext())
        {
            var totalsByCategory = new Dictionary<Guid, int>();

            for (var i = 0; i < 25; i++)
            {
                var category = categories[i % categories.Count];
                var quantity = (i % 3) + 1;

                setupDb.Reservations.Add(new Reservation
                {
                    TicketCategoryId = category.Id,
                    UserId = Guid.CreateVersion7(),
                    Quantity = quantity,
                    Status = ReservationStatus.Active,
                    IdempotencyKey = $"expired-{i}",
                    CreatedAt = now.AddMinutes(-20),
                    UpdatedAt = now.AddMinutes(-20),
                    ExpiresAt = now.AddMinutes(-10).AddSeconds(i)
                });

                totalsByCategory[category.Id] = totalsByCategory.GetValueOrDefault(category.Id) + quantity;
            }

            await setupDb.SaveChangesAsync();

            foreach (var (categoryId, totalQty) in totalsByCategory)
            {
                await setupDb.TicketCategories
                    .Where(t => t.Id == categoryId)
                    .ExecuteUpdateAsync(s => s.SetProperty(t => t.ReservedQuantity, totalQty));
            }
        }

        var startGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        var workerTasks = Enumerable.Range(0, 3).Select(async _ =>
        {
            await startGate.Task;
            var totalExpired = 0;

            while (true)
            {
                await using var db = fixture.CreateDbContext();
                var service = new InventoryService(db);
                var count = await service.ExpireBatchAsync(batchSize: 5, CancellationToken.None);
                totalExpired += count;

                if (count == 0)
                    break;
            }

            return totalExpired;
        }).ToArray();

        startGate.SetResult();
        var workerTotals = await Task.WhenAll(workerTasks);

        Assert.Equal(25, workerTotals.Sum());

        await using var verifyDb = fixture.CreateDbContext();
        var remainingActive = await verifyDb.Reservations.CountAsync(r => r.Status == ReservationStatus.Active);
        var expiredCount = await verifyDb.Reservations.CountAsync(r => r.Status == ReservationStatus.Expired);
        var updatedCategories = await verifyDb.TicketCategories.AsNoTracking().ToListAsync();

        Assert.Equal(0, remainingActive);
        Assert.Equal(25, expiredCount);
        Assert.All(updatedCategories, c => Assert.Equal(0, c.ReservedQuantity));
    }

    [Fact]
    public async Task ExpireBatchAsync_ShouldOnlyExpireOverdueActiveReservations()
    {
        var (_, categories) = await fixture.SeedPublishedEventAsync(20);
        var categoryId = categories[0].Id;
        var now = DateTime.UtcNow;

        Guid overdueId, futureId, confirmedId, releasedId;

        await using (var setupDb = fixture.CreateDbContext())
        {
            var overdue = new Reservation
            {
                TicketCategoryId = categoryId,
                UserId = Guid.CreateVersion7(),
                Quantity = 2,
                Status = ReservationStatus.Active,
                IdempotencyKey = "overdue",
                CreatedAt = now.AddMinutes(-15),
                UpdatedAt = now.AddMinutes(-15),
                ExpiresAt = now.AddMinutes(-1)
            };

            var future = new Reservation
            {
                TicketCategoryId = categoryId,
                UserId = Guid.CreateVersion7(),
                Quantity = 3,
                Status = ReservationStatus.Active,
                IdempotencyKey = "future",
                CreatedAt = now.AddMinutes(-1),
                UpdatedAt = now.AddMinutes(-1),
                ExpiresAt = now.AddMinutes(9)
            };

            var confirmed = new Reservation
            {
                TicketCategoryId = categoryId,
                UserId = Guid.CreateVersion7(),
                Quantity = 4,
                Status = ReservationStatus.Confirmed,
                IdempotencyKey = "confirmed",
                CreatedAt = now.AddMinutes(-15),
                UpdatedAt = now.AddMinutes(-10),
                ExpiresAt = now.AddMinutes(-5)
            };

            var released = new Reservation
            {
                TicketCategoryId = categoryId,
                UserId = Guid.CreateVersion7(),
                Quantity = 1,
                Status = ReservationStatus.Released,
                IdempotencyKey = "released",
                CreatedAt = now.AddMinutes(-15),
                UpdatedAt = now.AddMinutes(-10),
                ExpiresAt = now.AddMinutes(-5)
            };

            overdueId = overdue.Id;
            futureId = future.Id;
            confirmedId = confirmed.Id;
            releasedId = released.Id;

            setupDb.Reservations.AddRange(overdue, future, confirmed, released);
            await setupDb.SaveChangesAsync();

            await setupDb.TicketCategories
                .Where(t => t.Id == categoryId)
                .ExecuteUpdateAsync(s => s
                    .SetProperty(t => t.ReservedQuantity, 5)
                    .SetProperty(t => t.SoldQuantity, 4));
        }

        await using var db = fixture.CreateDbContext();
        var service = new InventoryService(db);
        var count = await service.ExpireBatchAsync(batchSize: 10, CancellationToken.None);

        Assert.Equal(1, count);

        var statuses = await db.Reservations.AsNoTracking()
            .ToDictionaryAsync(r => r.Id, r => r.Status);
        var category = await db.TicketCategories.AsNoTracking().SingleAsync(t => t.Id == categoryId);

        Assert.Equal(ReservationStatus.Expired, statuses[overdueId]);
        Assert.Equal(ReservationStatus.Active, statuses[futureId]);
        Assert.Equal(ReservationStatus.Confirmed, statuses[confirmedId]);
        Assert.Equal(ReservationStatus.Released, statuses[releasedId]);
        Assert.Equal(3, category.ReservedQuantity);
        Assert.Equal(4, category.SoldQuantity);
    }
}
