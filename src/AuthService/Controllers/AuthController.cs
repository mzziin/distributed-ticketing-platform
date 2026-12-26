using AuthService.DTOs;
using Microsoft.AspNetCore.Mvc;

namespace AuthService.Controllers;

[ApiController]
[Route("auth")]
public class AuthController(Services.AuthService authService) : ControllerBase
{
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request, CancellationToken ct)
    {
        var response = await authService.RegisterAsync(request, ct);

        if (response is null)
        {
            return Conflict(new
            {
                Message = "Email is already registered."
            });
        }

        return StatusCode(StatusCodes.Status201Created, response);
    }
}