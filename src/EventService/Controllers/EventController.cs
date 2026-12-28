using System.Security.Claims;
using EventService.DTOs;
using EventService.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EventService.Controllers;

[ApiController]
[Route("events")]
public class EventsController(EventManagementService eventService) : ControllerBase
{
    [HttpPost]
    [Authorize(Roles = "Organizer")]
    public async Task<IActionResult> Create(CreateEventRequest request,CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"),out var organizerId))
        {
            return Unauthorized();
        }

        if (request.StartAt >= request.EndAt)
        {
            ModelState.AddModelError(
                nameof(request.EndAt),
                "Event end time must be after its start time."
            );
        }

        if (request.SalesStartAt >= request.SalesEndAt)
        {
            ModelState.AddModelError(
                nameof(request.SalesEndAt),
                "Sales end time must be after sales start time."
            );
        }

        if (request.SalesEndAt > request.StartAt)
        {
            ModelState.AddModelError(
                nameof(request.SalesEndAt),
                "Ticket sales cannot end after the event starts."
            );
        }

        if (!ModelState.IsValid)
        {
            return ValidationProblem(ModelState);
        }

        var result = await eventService.CreateAsync(
            request,
            organizerId,
            ct
        );

        return CreatedAtAction(
            nameof(GetById),
            new { id = result.Id },
            result
        );
    }

    [HttpGet("{id:guid}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        Guid? organizerId = null;

        if (User.IsInRole("Organizer") && Guid.TryParse(User.FindFirstValue("sub"), out var userId))
        {
            organizerId = userId;
        }

        var result = await eventService.GetByIdAsync(id, organizerId, ct);

        return result is null? NotFound() : Ok(result);
    }

    [HttpGet("me")]
    [Authorize(Roles = "Organizer")]
    public async Task<IActionResult> GetMyEvents(CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var organizerId))
        {
            return Unauthorized();
        }

        var result = await eventService.GetMyEventsAsync(organizerId, ct);

        return Ok(result);
    }
}