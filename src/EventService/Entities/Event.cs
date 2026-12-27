using EventService.Enums;

namespace EventService.Entities;

public class Event
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid OrganizerId { get; set; }

    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    public string Venue { get; set; } = string.Empty;

    public DateTime StartAt { get; set; }

    public DateTime EndAt { get; set; }

    public DateTime SalesStartAt { get; set; }

    public DateTime SalesEndAt { get; set; }

    public EventStatus Status { get; set; } = EventStatus.Draft;

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public ICollection<TicketCategory> TicketCategories { get; set; } = [];
}