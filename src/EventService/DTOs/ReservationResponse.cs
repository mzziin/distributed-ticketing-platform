namespace EventService.DTOs;

public record ReservationResponse(
    Guid Id,
    Guid TicketCategoryId,
    Guid UserId,
    int Quantity,
    string Status,
    DateTime ExpiresAt,
    DateTime CreatedAt,
    DateTime UpdatedAt
);
