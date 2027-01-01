using EventService.Data;
using EventService.DTOs;
using EventService.Entities;
using EventService.Enums;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EventService.Services;

public enum InventoryResultStatus
{
    Created,
    Success,
    NotFound,
    EventNotPublished,
    SalesNotOpen,
    InsufficientInventory,
    IdempotencyKeyConflict,
    ReservationExpired,
    ReservationReleased,
    AlreadyConfirmed
}

public record InventoryResult(
    InventoryResultStatus Status,
    ReservationResponse? Reservation = null
);

public class InventoryService(EventDbContext context)
{
    private static readonly TimeSpan ReservationDuration = TimeSpan.FromMinutes(10);

    public async Task<InventoryResult> ReserveAsync(
        Guid userId,
        CreateReservationRequest request,
        CancellationToken ct)
    {
        var ticketCategoryId = request.TicketCategoryId!.Value;
        var idempotencyKey = request.IdempotencyKey.Trim();

        var existing = await FindByIdempotencyKeyAsync(userId, idempotencyKey, ct);
        if (existing is not null)
        {
            return ResolveExistingReservation(existing, ticketCategoryId, request.Quantity);
        }

        var checkIdempotencyAfterRollback = false;

        await using (var transaction = await context.Database.BeginTransactionAsync(ct))
        {
            var categoryInfo = await context.TicketCategories
                .AsNoTracking()
                .Where(t => t.Id == ticketCategoryId)
                .Select(t => new
                {
                    t.Event.Status,
                    t.Event.SalesStartAt,
                    t.Event.SalesEndAt
                })
                .FirstOrDefaultAsync(ct);

            if (categoryInfo is null)
                return new InventoryResult(InventoryResultStatus.NotFound);

            if (categoryInfo.Status != EventStatus.Published)
                return new InventoryResult(InventoryResultStatus.EventNotPublished);

            var now = DateTime.UtcNow;

            if (now < categoryInfo.SalesStartAt || now >= categoryInfo.SalesEndAt)
                return new InventoryResult(InventoryResultStatus.SalesNotOpen);

            var updatedCategories = await context.TicketCategories
                .Where(t =>
                    t.Id == ticketCategoryId &&
                    (long)t.ReservedQuantity + t.SoldQuantity + request.Quantity <= t.Capacity)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(t => t.ReservedQuantity, t => t.ReservedQuantity + request.Quantity)
                    .SetProperty(t => t.UpdatedAt, now),
                    ct);

            if (updatedCategories == 0)
            {
                // Transaction will roll back; check if a concurrent request with the same key just won.
                checkIdempotencyAfterRollback = true;
            }
            else
            {
                var reservation = new Reservation
                {
                    TicketCategoryId = ticketCategoryId,
                    UserId = userId,
                    Quantity = request.Quantity,
                    Status = ReservationStatus.Active,
                    IdempotencyKey = idempotencyKey,
                    ExpiresAt = now.Add(ReservationDuration),
                    CreatedAt = now,
                    UpdatedAt = now
                };

                context.Reservations.Add(reservation);

                try
                {
                    await context.SaveChangesAsync(ct);
                    await transaction.CommitAsync(ct);

                    return new InventoryResult(
                        InventoryResultStatus.Created,
                        MapToResponse(reservation));
                }
                catch (DbUpdateException ex) when (IsDuplicateIdempotencyKeyViolation(ex))
                {
                    // Transaction is aborted; dispose/rollback before reading the winning row.
                    checkIdempotencyAfterRollback = true;
                }
            }
        }

        if (checkIdempotencyAfterRollback)
        {
            var winner = await FindByIdempotencyKeyAsync(userId, idempotencyKey, ct);
            if (winner is not null)
            {
                return ResolveExistingReservation(winner, ticketCategoryId, request.Quantity);
            }
        }

        return new InventoryResult(InventoryResultStatus.InsufficientInventory);
    }

    public async Task<InventoryResult> ConfirmAsync(
        Guid reservationId,
        Guid userId,
        CancellationToken ct)
    {
        var now = DateTime.UtcNow;

        await using (var transaction = await context.Database.BeginTransactionAsync(ct))
        {
            var affected = await context.Reservations
                .Where(r =>
                    r.Id == reservationId &&
                    r.UserId == userId &&
                    r.Status == ReservationStatus.Active &&
                    r.ExpiresAt > now)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(r => r.Status, ReservationStatus.Confirmed)
                    .SetProperty(r => r.UpdatedAt, now),
                    ct);

            if (affected == 1)
            {
                var updatedReservation = await context.Reservations
                    .AsNoTracking()
                    .FirstAsync(r => r.Id == reservationId, ct);

                await context.TicketCategories
                    .Where(t => t.Id == updatedReservation.TicketCategoryId)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(t => t.ReservedQuantity, t => t.ReservedQuantity - updatedReservation.Quantity)
                        .SetProperty(t => t.SoldQuantity, t => t.SoldQuantity + updatedReservation.Quantity)
                        .SetProperty(t => t.UpdatedAt, now),
                        ct);

                await transaction.CommitAsync(ct);

                return new InventoryResult(
                    InventoryResultStatus.Success,
                    MapToResponse(updatedReservation));
            }
        }

        var existing = await context.Reservations
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == reservationId && r.UserId == userId, ct);

        if (existing is null)
            return new InventoryResult(InventoryResultStatus.NotFound);

        return existing.Status switch
        {
            ReservationStatus.Confirmed => new InventoryResult(
                InventoryResultStatus.Success,
                MapToResponse(existing)),
            ReservationStatus.Released => new InventoryResult(InventoryResultStatus.ReservationReleased),
            _ => new InventoryResult(InventoryResultStatus.ReservationExpired)
        };
    }

    public async Task<InventoryResult> ReleaseAsync(
        Guid reservationId,
        Guid userId,
        CancellationToken ct)
    {
        var now = DateTime.UtcNow;

        await using (var transaction = await context.Database.BeginTransactionAsync(ct))
        {
            var affected = await context.Reservations
                .Where(r =>
                    r.Id == reservationId &&
                    r.UserId == userId &&
                    r.Status == ReservationStatus.Active)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(r => r.Status, ReservationStatus.Released)
                    .SetProperty(r => r.UpdatedAt, now),
                    ct);

            if (affected == 1)
            {
                var updatedReservation = await context.Reservations
                    .AsNoTracking()
                    .FirstAsync(r => r.Id == reservationId, ct);

                await context.TicketCategories
                    .Where(t => t.Id == updatedReservation.TicketCategoryId)
                    .ExecuteUpdateAsync(setters => setters
                        .SetProperty(t => t.ReservedQuantity, t => t.ReservedQuantity - updatedReservation.Quantity)
                        .SetProperty(t => t.UpdatedAt, now),
                        ct);

                await transaction.CommitAsync(ct);

                return new InventoryResult(
                    InventoryResultStatus.Success,
                    MapToResponse(updatedReservation));
            }
        }

        var existing = await context.Reservations
            .AsNoTracking()
            .FirstOrDefaultAsync(r => r.Id == reservationId && r.UserId == userId, ct);

        if (existing is null)
            return new InventoryResult(InventoryResultStatus.NotFound);

        return existing.Status switch
        {
            ReservationStatus.Released => new InventoryResult(
                InventoryResultStatus.Success,
                MapToResponse(existing)),
            ReservationStatus.Confirmed => new InventoryResult(InventoryResultStatus.AlreadyConfirmed),
            _ => new InventoryResult(InventoryResultStatus.ReservationExpired)
        };
    }

    public async Task<ReservationResponse?> GetByIdAsync(
        Guid reservationId,
        Guid userId,
        CancellationToken ct)
    {
        return await context.Reservations
            .AsNoTracking()
            .Where(r => r.Id == reservationId && r.UserId == userId)
            .Select(r => new ReservationResponse(
                r.Id,
                r.TicketCategoryId,
                r.UserId,
                r.Quantity,
                r.Status.ToString(),
                r.ExpiresAt,
                r.CreatedAt,
                r.UpdatedAt))
            .FirstOrDefaultAsync(ct);
    }

    public async Task<int> ExpireBatchAsync(int batchSize, CancellationToken ct)
    {
        var now = DateTime.UtcNow;

        await using var transaction = await context.Database.BeginTransactionAsync(ct);

        var expired = await context.Reservations
            .FromSqlInterpolated(
                $"""
                SELECT * FROM "Reservations"
                WHERE "Status" = 'Active' AND "ExpiresAt" <= {now}
                ORDER BY "ExpiresAt"
                LIMIT {batchSize}
                FOR UPDATE SKIP LOCKED
                """)
            .ToListAsync(ct);

        if (expired.Count == 0)
            return 0;

        foreach (var reservation in expired)
        {
            reservation.Status = ReservationStatus.Expired;
            reservation.UpdatedAt = now;
        }

        await context.SaveChangesAsync(ct);

        // Update categories in deterministic Id order to avoid deadlocks between concurrent workers.
        var categoryTotals = expired
            .GroupBy(r => r.TicketCategoryId)
            .Select(g => new
            {
                TicketCategoryId = g.Key,
                Quantity = g.Sum(r => r.Quantity)
            })
            .OrderBy(g => g.TicketCategoryId)
            .ToList();

        foreach (var item in categoryTotals)
        {
            await context.TicketCategories
                .Where(t => t.Id == item.TicketCategoryId)
                .ExecuteUpdateAsync(setters => setters
                    .SetProperty(t => t.ReservedQuantity, t => t.ReservedQuantity - item.Quantity)
                    .SetProperty(t => t.UpdatedAt, now),
                    ct);
        }

        await transaction.CommitAsync(ct);

        return expired.Count;
    }

    private Task<Reservation?> FindByIdempotencyKeyAsync(
        Guid userId,
        string idempotencyKey,
        CancellationToken ct) =>
        context.Reservations
            .AsNoTracking()
            .FirstOrDefaultAsync(
                r => r.UserId == userId && r.IdempotencyKey == idempotencyKey,
                ct);

    private static InventoryResult ResolveExistingReservation(
        Reservation existing,
        Guid ticketCategoryId,
        int quantity)
    {
        if (existing.TicketCategoryId != ticketCategoryId || existing.Quantity != quantity)
            return new InventoryResult(InventoryResultStatus.IdempotencyKeyConflict);

        return new InventoryResult(
            InventoryResultStatus.Success,
            MapToResponse(existing));
    }

    private static bool IsDuplicateIdempotencyKeyViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException pgException &&
        pgException.SqlState == PostgresErrorCodes.UniqueViolation &&
        pgException.ConstraintName == "IX_Reservations_UserId_IdempotencyKey";

    private static ReservationResponse MapToResponse(Reservation r) =>
        new(
            r.Id,
            r.TicketCategoryId,
            r.UserId,
            r.Quantity,
            r.Status.ToString(),
            r.ExpiresAt,
            r.CreatedAt,
            r.UpdatedAt);
}
