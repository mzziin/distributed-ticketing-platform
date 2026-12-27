using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EventService.Controllers;

[ApiController]
[Route("events/auth-test")]
public class AuthTestController : ControllerBase
{
    [Authorize]
    [HttpGet]
    public IActionResult GetUser()
    {
        return Ok(new
        {
            UserId = User.FindFirst("sub")?.Value,
            Role = User.FindFirst("role")?.Value
        });
    }

    [Authorize(Roles = "Organizer")]
    [HttpGet("organizer")]
    public IActionResult OrganizerOnly()
    {
        return Ok("Organizer access granted.");
    }
}