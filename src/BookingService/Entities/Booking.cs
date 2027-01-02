using BookingService.Enums;

namespace BookingService.Entities;

public class Booking
{
    public Guid Id { get; set; } = Guid.CreateVersion7();

    public Guid UserId { get; set; }

    public Guid EventId { get; set; }

    public Guid TicketCategoryId { get; set; }

    public Guid ReservationId { get; set; }

    public required string EventTitle { get; set; }

    public required string CategoryName { get; set; }

    public decimal UnitPrice { get; set; }

    public int Quantity { get; set; }

    public decimal TotalAmount { get; set; }

    public BookingStatus Status { get; set; } = BookingStatus.Pending;

    public required string IdempotencyKey { get; set; }

    public DateTime ExpiresAt { get; set; }

    public DateTime CreatedAt { get; set; } = DateTime.UtcNow;

    public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
}
