using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Security.Cryptography;
using Microsoft.IdentityModel.Tokens;
using AuthService.Entities;
using AuthService.DTOs;

namespace AuthService.Services;

public class JwtTokenService
{
    private readonly string _issuer;
    private readonly string _audience;
    private readonly int _expirationMinutes;
    private readonly SigningCredentials _signingCredentials;

    public JwtTokenService(IConfiguration configuration)
    {
        _issuer = configuration["Jwt:Issuer"]
            ?? throw new InvalidOperationException("JWT issuer missing.");

        _audience = configuration["Jwt:Audience"]
            ?? throw new InvalidOperationException("JWT audience missing.");

        _expirationMinutes = configuration
            .GetValue<int>("Jwt:AccessTokenExpirationMinutes");

        if (_expirationMinutes <= 0)
        {
            throw new InvalidOperationException(
                "Invalid JWT expiration."
            );
        }

        var privateKeyPath = configuration["Jwt:PrivateKeyPath"]
            ?? throw new InvalidOperationException(
                "JWT private key path missing."
            );

        using var rsa = RSA.Create();

        rsa.ImportFromPem(
            File.ReadAllText(privateKeyPath)
        );

        var securityKey = new RsaSecurityKey(
            rsa.ExportParameters(true)
        );

        _signingCredentials = new SigningCredentials(
            securityKey,
            SecurityAlgorithms.RsaSha256
        );
    }

    public LoginResponse GenerateAccessToken(User user)
    {
        var now = DateTime.UtcNow;
        var expiresAt = now.AddMinutes(_expirationMinutes);

        var claims = new[]
        {
            new Claim(
                JwtRegisteredClaimNames.Sub,
                user.Id.ToString()
            ),
            new Claim(
                "role",
                user.Role.ToString()
            ),
            new Claim(
                JwtRegisteredClaimNames.Jti,
                Guid.NewGuid().ToString()
            ),
            new Claim(
                JwtRegisteredClaimNames.Iat,
                new DateTimeOffset(now)
                    .ToUnixTimeSeconds().ToString(),
                ClaimValueTypes.Integer64
            )
        };

        var token = new JwtSecurityToken(
            issuer: _issuer,
            audience: _audience,
            claims: claims,
            notBefore: now,
            expires: expiresAt,
            signingCredentials: _signingCredentials
        );

        var accessToken = new JwtSecurityTokenHandler()
            .WriteToken(token);

        return new LoginResponse(
            accessToken,
            "Bearer",
            _expirationMinutes * 60
        );
    }
}