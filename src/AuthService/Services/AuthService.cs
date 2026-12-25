using AuthService.Data;
using AuthService.DTOs;
using AuthService.Entities;
using AuthService.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AuthService.Services;

public class AuthService(AuthDbContext dbContext,IPasswordHasher<User> passwordHasher)
{
    public async Task<RegisterResponse?> RegisterAsync(RegisterRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim().ToLowerInvariant();

        var exists = await dbContext.Users
            .AnyAsync(u => u.Email == email, ct);

        if (exists)
            return null;

        var user = new User
        {
            FullName = request.FullName.Trim(),
            Email = email,
            Role = Enum.Parse<UserRole>(request.Role),
            PasswordHash = string.Empty
        };

        user.PasswordHash = passwordHasher.HashPassword(
            user,
            request.Password
        );

        dbContext.Users.Add(user);

        try
        {
            await dbContext.SaveChangesAsync(ct);
        }
        catch (DbUpdateException ex) when (
            ex.InnerException is PostgresException pgException &&
            pgException.SqlState == PostgresErrorCodes.UniqueViolation &&
            pgException.ConstraintName == "IX_Users_Email"
        )
        {
            return null;
        }

        return new RegisterResponse(
            user.Id,
            user.FullName,
            user.Email,
            user.Role.ToString(),
            user.CreatedAt
        );
    }
}