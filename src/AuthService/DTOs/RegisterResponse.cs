namespace AuthService.DTOs;

public record RegisterResponse(
    Guid Id,
    string FullName,
    string Email,
    string Role,
    DateTime CreatedAt
);
