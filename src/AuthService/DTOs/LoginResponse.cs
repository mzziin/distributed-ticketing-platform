namespace AuthService.DTOs;

public record LoginResponse(
    string AccessToken,
    string TokenType,
    int ExpiresIn
);