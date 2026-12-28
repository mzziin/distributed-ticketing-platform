using EventService.Data;
using EventService.DTOs;
using EventService.Entities;
using EventService.Enums;
using Microsoft.EntityFrameworkCore;

namespace EventService.Services;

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

    public async Task<List<EventResponse>> GetMyEventsAsync(
        Guid organizerId,
        CancellationToken ct)
    {
        var events = await context.Events
            .AsNoTracking()
            .Where(e => e.OrganizerId == organizerId)
            .OrderByDescending(e => e.CreatedAt)
            .ToListAsync(ct);

        return events.Select(MapToResponse).ToList();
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