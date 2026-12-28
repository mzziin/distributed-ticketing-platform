namespace EventService.DTOs;

public record EventResponse(
    Guid Id,
    Guid OrganizerId,
    string Title,
    string? Description,
    string Venue,
    DateTime StartAt,
    DateTime EndAt,
    DateTime SalesStartAt,
    DateTime SalesEndAt,
    string Status,
    DateTime CreatedAt,
    DateTime UpdatedAt
);