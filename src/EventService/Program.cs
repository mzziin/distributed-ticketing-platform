using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.IdentityModel.Tokens;
using System.Security.Cryptography;
using EventService.Data;
using Microsoft.EntityFrameworkCore;
using EventService.Services;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddOpenApi();
builder.Services.AddHealthChecks();
builder.Services.AddControllers();

builder.Services.AddScoped<EventManagementService>();
builder.Services.AddScoped<TicketCategoryService>();
builder.Services.AddScoped<InventoryService>();
builder.Services.AddHostedService<ReservationExpirationWorker>();
builder.Services.AddDbContext<EventDbContext>(options =>
    options.UseNpgsql(builder.Configuration.GetConnectionString("DefaultConnection"))
);

var jwt = builder.Configuration.GetRequiredSection("Jwt");

var publicKeyPath = jwt["PublicKeyPath"]
    ?? throw new InvalidOperationException(
        "JWT public key path missing."
    );

using var rsa = RSA.Create();

rsa.ImportFromPem(File.ReadAllText(publicKeyPath));

var securityKey = new RsaSecurityKey(
    rsa.ExportParameters(false)
);

builder.Services
    .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.MapInboundClaims = false;

        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = jwt["Issuer"],

            ValidateAudience = true,
            ValidAudience = jwt["Audience"],

            ValidateLifetime = true,
            RequireExpirationTime = true,

            ValidateIssuerSigningKey = true,
            RequireSignedTokens = true,
            IssuerSigningKey = securityKey,

            ValidAlgorithms = new[]
            {
                SecurityAlgorithms.RsaSha256
            },

            NameClaimType = "sub",
            RoleClaimType = "role",

            ClockSkew = TimeSpan.FromSeconds(30)
        };
    });

builder.Services.AddAuthorization();

var app = builder.Build();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
}

app.UseAuthentication();
app.UseAuthorization();

app.MapHealthChecks("/events/health");
app.MapControllers();

app.Run();
