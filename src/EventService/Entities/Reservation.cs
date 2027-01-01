using EventService.Enums;

namespace EventService.Entities;

public class Reservation
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid TicketCategoryId { get; set; }

    public Guid UserId { get; set; }

    public int Quantity { get; set; }

    public ReservationStatus Status { get; set; } = ReservationStatus.Active;

    public required string IdempotencyKey { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;

    public TicketCategory TicketCategory { get; set; } = null!;
}
