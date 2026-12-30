namespace EventService.DTOs;

public record TicketCategoryResponse(
    Guid Id,
    Guid EventId,
    string Name,
    string? Description,
    decimal Price,
    int Capacity,
    int ReservedQuantity,
    int SoldQuantity,
    int AvailableQuantity,
    DateTime CreatedAt,
    DateTime UpdatedAt
);
