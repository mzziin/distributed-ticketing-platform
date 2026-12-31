using EventService.Data;
using EventService.DTOs;
using EventService.Entities;
using EventService.Enums;
using Microsoft.EntityFrameworkCore;

namespace EventService.Services;

public enum PublishEventStatus
{
    Success,
    NotFound,
    AlreadyPublished,
    NoTicketCategories,
    SalesWindowEnded
}

public record PublishEventResult(
    PublishEventStatus Status,
    EventResponse? Event = null
);

public enum UpdateEventStatus
{
    Success,
    NotFound,
    EventNotDraft
}

public record UpdateEventResult(
    UpdateEventStatus Status,
    EventResponse? Event = null
);

public class EventManagementService(EventDbContext context)
{
    public async Task<EventResponse> CreateAsync(
        CreateEventRequest request,
        Guid organizerId,
        CancellationToken ct)
    {
        var eventEntity = new Event
        {
            OrganizerId = organizerId,
            Title = request.Title.Trim(),
            Description = request.Description?.Trim(),
            Venue = request.Venue.Trim(),

            StartAt = request.StartAt!.Value.UtcDateTime,
            EndAt = request.EndAt!.Value.UtcDateTime,

            SalesStartAt = request.SalesStartAt!.Value.UtcDateTime,
            SalesEndAt = request.SalesEndAt!.Value.UtcDateTime,

            Status = EventStatus.Draft
        };

        context.Events.Add(eventEntity);

        await context.SaveChangesAsync(ct);

        return MapToResponse(eventEntity);
    }

    public async Task<EventResponse?> GetByIdAsync(
        Guid eventId,
        Guid? organizerId,
        CancellationToken ct)
    {
        var eventEntity = await context.Events
            .AsNoTracking()
            .FirstOrDefaultAsync(e =>
                e.Id == eventId &&
                (
                    e.Status == EventStatus.Published ||
                    e.OrganizerId == organizerId
                ),
                ct);

        return eventEntity is null
            ? null
            : MapToResponse(eventEntity);
    }

    public async Task<List<EventResponse>> GetMyEventsAsync(Guid organizerId, CancellationToken ct)
    {
        var events = await context.Events
            .AsNoTracking()
            .Where(e => e.OrganizerId == organizerId)
            .OrderByDescending(e => e.CreatedAt)
            .ToListAsync(ct);

        return events.Select(MapToResponse).ToList();
    }

    public async Task<PagedResponse<EventResponse>> GetPublishedEventsAsync(
        string? search,
        int page,
        int pageSize,
        CancellationToken ct)
    {
        var now = DateTime.UtcNow;

        var query = context.Events
            .AsNoTracking()
            .Where(e => e.Status == EventStatus.Published && e.EndAt > now);

        if (!string.IsNullOrWhiteSpace(search))
        {
            var trimmed = search.Trim()
                .Replace("\\", "\\\\")
                .Replace("%", "\\%")
                .Replace("_", "\\_");
            var pattern = $"%{trimmed}%";

            query = query.Where(e =>
                EF.Functions.ILike(e.Title, pattern) ||
                EF.Functions.ILike(e.Venue, pattern));
        }

        var totalCount = await query.CountAsync(ct);

        var items = await query
            .OrderBy(e => e.StartAt)
            .ThenBy(e => e.Id)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .Select(e => new EventResponse(
                e.Id,
                e.OrganizerId,
                e.Title,
                e.Description,
                e.Venue,
                e.StartAt,
                e.EndAt,
                e.SalesStartAt,
                e.SalesEndAt,
                e.Status.ToString(),
                e.CreatedAt,
                e.UpdatedAt))
            .ToListAsync(ct);

        var totalPages = (int)Math.Ceiling(totalCount / (double)pageSize);

        return new PagedResponse<EventResponse>(
            items,
            page,
            pageSize,
            totalCount,
            totalPages);
    }

    public async Task<UpdateEventResult> UpdateAsync(
        Guid eventId,
        Guid organizerId,
        UpdateEventRequest request,
        CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);

        var matches = await context.Events
            .FromSqlInterpolated(
                $"""
                SELECT * FROM "Events"
                WHERE "Id" = {eventId} AND "OrganizerId" = {organizerId}
                FOR UPDATE
                """)
            .ToListAsync(ct);

        var eventEntity = matches.FirstOrDefault();

        if (eventEntity is null)
            return new UpdateEventResult(UpdateEventStatus.NotFound);

        if (eventEntity.Status != EventStatus.Draft)
            return new UpdateEventResult(UpdateEventStatus.EventNotDraft);

        eventEntity.Title = request.Title.Trim();
        eventEntity.Description = request.Description?.Trim();
        eventEntity.Venue = request.Venue.Trim();
        eventEntity.StartAt = request.StartAt!.Value.UtcDateTime;
        eventEntity.EndAt = request.EndAt!.Value.UtcDateTime;
        eventEntity.SalesStartAt = request.SalesStartAt!.Value.UtcDateTime;
        eventEntity.SalesEndAt = request.SalesEndAt!.Value.UtcDateTime;
        eventEntity.UpdatedAt = DateTime.UtcNow;

        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return new UpdateEventResult(
            UpdateEventStatus.Success,
            MapToResponse(eventEntity));
    }

    public async Task<PublishEventResult> PublishAsync(
        Guid eventId,
        Guid organizerId,
        CancellationToken ct)
    {
        await using var transaction = await context.Database.BeginTransactionAsync(ct);

        var matches = await context.Events
            .FromSqlInterpolated(
                $"""
                SELECT * FROM "Events"
                WHERE "Id" = {eventId} AND "OrganizerId" = {organizerId}
                FOR UPDATE
                """)
            .ToListAsync(ct);

        var eventEntity = matches.FirstOrDefault();

        if (eventEntity is null)
            return new PublishEventResult(PublishEventStatus.NotFound);

        if (eventEntity.Status != EventStatus.Draft)
            return new PublishEventResult(PublishEventStatus.AlreadyPublished);

        var now = DateTime.UtcNow;

        if (eventEntity.SalesEndAt <= now)
            return new PublishEventResult(PublishEventStatus.SalesWindowEnded);

        var hasCategories = await context.TicketCategories
            .AsNoTracking()
            .AnyAsync(t => t.EventId == eventId, ct);

        if (!hasCategories)
            return new PublishEventResult(PublishEventStatus.NoTicketCategories);

        eventEntity.Status = EventStatus.Published;
        eventEntity.UpdatedAt = now;

        await context.SaveChangesAsync(ct);
        await transaction.CommitAsync(ct);

        return new PublishEventResult(
            PublishEventStatus.Success,
            MapToResponse(eventEntity));
    }

    private static EventResponse MapToResponse(Event e)
    {
        return new EventResponse(
            e.Id,
            e.OrganizerId,
            e.Title,
            e.Description,
            e.Venue,
            e.StartAt,
            e.EndAt,
            e.SalesStartAt,
            e.SalesEndAt,
            e.Status.ToString(),
            e.CreatedAt,
            e.UpdatedAt
        );
    }
}