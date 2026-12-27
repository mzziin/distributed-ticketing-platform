using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace BookingService.Controllers;

[ApiController]
[Route("bookings/auth-test")]
public class AuthTestController : ControllerBase
{
    [Authorize(Roles = "Attendee")]
    [HttpGet]
    public IActionResult AttendeeOnly()
    {
        return Ok(new
        {
            UserId = User.FindFirst("sub")?.Value,
            Role = User.FindFirst("role")?.Value
        });
    }
}