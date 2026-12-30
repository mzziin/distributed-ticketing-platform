using EventService.Data;
using EventService.DTOs;
using EventService.Entities;
using EventService.Enums;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace EventService.Services;

public enum TicketCategoryResultStatus
{
    Success,
    NotFound,
    EventNotDraft,
    DuplicateName,
    CapacityTooLow
}

public record TicketCategoryResult(
    TicketCategoryResultStatus Status,
    TicketCategoryResponse? Category = null
);

public class TicketCategoryService(EventDbContext context)
{
    public async Task<TicketCategoryResult> CreateAsync(
        Guid eventId,
        Guid organizerId,
        CreateTicketCategoryRequest request,
        CancellationToken ct)
    {
        var eventEntity = await context.Events
            .AsNoTracking()
            .FirstOrDefaultAsync(e => e.Id == eventId && e.OrganizerId == organizerId, ct);

        if (eventEntity is null)
            return new TicketCategoryResult(TicketCategoryResultStatus.NotFound);

        if (eventEntity.Status != EventStatus.Draft)
            return new TicketCategoryResult(TicketCategoryResultStatus.EventNotDraft);

        var category = new TicketCategory
        {
            EventId = eventId,
            Name = request.Name.Trim(),
            Description = request.Description?.Trim(),
            Price = request.Price,
            Capacity = request.Capacity
        };

        context.TicketCategories.Add(category);

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsDuplicateNameViolation(ex))
        {
            return new TicketCategoryResult(TicketCategoryResultStatus.DuplicateName);
        }

        return new TicketCategoryResult(
            TicketCategoryResultStatus.Success,
            MapToResponse(category));
    }

    public async Task<TicketCategoryResult> UpdateAsync(
        Guid eventId,
        Guid categoryId,
        Guid organizerId,
        UpdateTicketCategoryRequest request,
        CancellationToken ct)
    {
        var category = await context.TicketCategories
            .Include(t => t.Event)
            .FirstOrDefaultAsync(
                t => t.Id == categoryId &&
                     t.EventId == eventId &&
                     t.Event.OrganizerId == organizerId,
                ct);

        if (category is null)
            return new TicketCategoryResult(TicketCategoryResultStatus.NotFound);

        if (category.Event.Status != EventStatus.Draft)
            return new TicketCategoryResult(TicketCategoryResultStatus.EventNotDraft);

        if (request.Capacity < (long)category.ReservedQuantity + category.SoldQuantity)
            return new TicketCategoryResult(TicketCategoryResultStatus.CapacityTooLow);

        category.Name = request.Name.Trim();
        category.Description = request.Description?.Trim();
        category.Price = request.Price;
        category.Capacity = request.Capacity;
        category.UpdatedAt = DateTime.UtcNow;

        try
        {
            await context.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (IsDuplicateNameViolation(ex))
        {
            return new TicketCategoryResult(TicketCategoryResultStatus.DuplicateName);
        }

        return new TicketCategoryResult(
            TicketCategoryResultStatus.Success,
            MapToResponse(category));
    }

    public async Task<List<TicketCategoryResponse>?> GetByEventIdAsync(
        Guid eventId,
        Guid? organizerId,
        CancellationToken ct)
    {
        var canView = await context.Events
            .AsNoTracking()
            .AnyAsync(
                e => e.Id == eventId &&
                     (e.Status == EventStatus.Published ||
                      (organizerId.HasValue && e.OrganizerId == organizerId.Value)),
                ct);

        if (!canView)
            return null;

        return await context.TicketCategories
            .AsNoTracking()
            .Where(t => t.EventId == eventId)
            .OrderBy(t => t.CreatedAt)
            .ThenBy(t => t.Name)
            .Select(t => new TicketCategoryResponse(
                t.Id,
                t.EventId,
                t.Name,
                t.Description,
                t.Price,
                t.Capacity,
                t.ReservedQuantity,
                t.SoldQuantity,
                t.Capacity - t.ReservedQuantity - t.SoldQuantity,
                t.CreatedAt,
                t.UpdatedAt))
            .ToListAsync(ct);
    }

    public async Task<TicketCategoryResponse?> GetByIdAsync(
        Guid eventId,
        Guid categoryId,
        Guid? organizerId,
        CancellationToken ct)
    {
        return await context.TicketCategories
            .AsNoTracking()
            .Where(t =>
                t.Id == categoryId &&
                t.EventId == eventId &&
                (t.Event.Status == EventStatus.Published ||
                 (organizerId.HasValue && t.Event.OrganizerId == organizerId.Value)))
            .Select(t => new TicketCategoryResponse(
                t.Id,
                t.EventId,
                t.Name,
                t.Description,
                t.Price,
                t.Capacity,
                t.ReservedQuantity,
                t.SoldQuantity,
                t.Capacity - t.ReservedQuantity - t.SoldQuantity,
                t.CreatedAt,
                t.UpdatedAt))
            .FirstOrDefaultAsync(ct);
    }

    private static bool IsDuplicateNameViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException pgException &&
        pgException.SqlState == PostgresErrorCodes.UniqueViolation &&
        pgException.ConstraintName == "IX_TicketCategories_EventId_Name";

    private static TicketCategoryResponse MapToResponse(TicketCategory t) =>
        new(
            t.Id,
            t.EventId,
            t.Name,
            t.Description,
            t.Price,
            t.Capacity,
            t.ReservedQuantity,
            t.SoldQuantity,
            t.Capacity - t.ReservedQuantity - t.SoldQuantity,
            t.CreatedAt,
            t.UpdatedAt);
}
