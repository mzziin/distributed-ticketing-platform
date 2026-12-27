using AuthService.Data;
using AuthService.DTOs;
using AuthService.Entities;
using AuthService.Enums;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace AuthService.Services;

public class AuthService(
    AuthDbContext dbContext,
    IPasswordHasher<User> passwordHasher,
    JwtTokenService jwtTokenService,
    RefreshTokenService refreshTokenService
    )
{

    private LoginResponse CreateTokenPair(User user, DateTime refreshExpiresAt)
    {
        var accessToken = jwtTokenService.GenerateAccessToken(user);

        var refreshToken = refreshTokenService.GenerateToken();

        var entity = new RefreshToken
        {
            UserId = user.Id,
            TokenHash = refreshTokenService.HashToken(refreshToken),
            ExpiresAt = refreshExpiresAt
        };

        dbContext.RefreshTokens.Add(entity);

        return new LoginResponse(
            accessToken.AccessToken,
            refreshToken,
            "Bearer",
            accessToken.ExpiresIn
        );
    }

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

    public async Task<LoginResponse?> LoginAsync(LoginRequest request, CancellationToken ct)
    {
        var email = request.Email.Trim().ToLowerInvariant();

        var user = await dbContext.Users
            .FirstOrDefaultAsync(
                u => u.Email == email,
                ct
            );

        if (user is null)
            return null;
        

        var result = passwordHasher.VerifyHashedPassword(
            user,
            user.PasswordHash,
            request.Password
        );

        if (result == PasswordVerificationResult.Failed)
            return null;

        if (result == PasswordVerificationResult.SuccessRehashNeeded)
        {
            user.PasswordHash = passwordHasher.HashPassword(
                user,
                request.Password
            );

            user.UpdatedAt = DateTime.UtcNow;

            await dbContext.SaveChangesAsync(ct);
        }

        var response = CreateTokenPair(
            user,
            DateTime.UtcNow.AddDays(7)
        );

        await dbContext.SaveChangesAsync(ct);

        return response;
    }

    public async Task<LoginResponse?> RefreshAsync(RefreshRequest request, CancellationToken ct)
    {
        var tokenHash = refreshTokenService.HashToken(request.RefreshToken);

        var now = DateTime.UtcNow;

        var existingToken = await dbContext.RefreshTokens
            .AsNoTracking()
            .Include(t => t.User)
            .FirstOrDefaultAsync(t => t.TokenHash == tokenHash, ct);

        if (existingToken is null ||
            existingToken.RevokedAt is not null ||
            existingToken.ExpiresAt <= now)
        {
            return null;
        }

        await using var transaction = await dbContext.Database.BeginTransactionAsync(ct);

        var affectedRows = await dbContext.RefreshTokens
            .Where(t =>
                t.Id == existingToken.Id &&
                t.RevokedAt == null &&
                t.ExpiresAt > now
            )
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    t => t.RevokedAt,
                    (DateTime?)now
                ),
                ct
            );

        if (affectedRows == 0)
        {
            return null;
        }

        var response = CreateTokenPair(
            existingToken.User,
            existingToken.ExpiresAt
        );

        await dbContext.SaveChangesAsync(ct);

        await transaction.CommitAsync(ct);

        return response;
    }

    public async Task LogoutAsync(RefreshRequest request,CancellationToken ct)
    {
        var tokenHash = refreshTokenService.HashToken(request.RefreshToken);

        var now = DateTime.UtcNow;

        await dbContext.RefreshTokens
            .Where(t =>
                t.TokenHash == tokenHash &&
                t.RevokedAt == null
            )
            .ExecuteUpdateAsync(
                setters => setters.SetProperty(
                    t => t.RevokedAt,
                    (DateTime?)now
                ),ct
            );
    }

}