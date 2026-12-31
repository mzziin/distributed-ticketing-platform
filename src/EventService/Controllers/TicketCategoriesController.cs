using System.Security.Claims;
using EventService.DTOs;
using EventService.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EventService.Controllers;

[ApiController]
[Route("events/{eventId:guid}/ticket-categories")]
public class TicketCategoriesController(TicketCategoryService ticketCategoryService) : ControllerBase
{
    [HttpPost]
    [Authorize(Roles = "Organizer")]
    public async Task<IActionResult> Create(
        Guid eventId,
        CreateTicketCategoryRequest request,
        CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var organizerId))
            return Unauthorized();

        var result = await ticketCategoryService.CreateAsync(eventId, organizerId, request, ct);

        return result.Status switch
        {
            TicketCategoryResultStatus.Success => CreatedAtAction(
                nameof(GetById),
                new { eventId, categoryId = result.Category!.Id },
                result.Category),
            TicketCategoryResultStatus.NotFound => NotFound(),
            TicketCategoryResultStatus.EventNotDraft => Conflict(new
            {
                Message = "Ticket categories can only be added while the event is in Draft status."
            }),
            TicketCategoryResultStatus.DuplicateName => Conflict(new
            {
                Message = "A ticket category with this name already exists for this event."
            }),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

    [HttpPut("{categoryId:guid}")]
    [Authorize(Roles = "Organizer")]
    public async Task<IActionResult> Update(
        Guid eventId,
        Guid categoryId,
        UpdateTicketCategoryRequest request,
        CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var organizerId))
            return Unauthorized();

        var result = await ticketCategoryService.UpdateAsync(eventId, categoryId, organizerId, request, ct);

        return result.Status switch
        {
            TicketCategoryResultStatus.Success => Ok(result.Category),
            TicketCategoryResultStatus.NotFound => NotFound(),
            TicketCategoryResultStatus.EventNotDraft => Conflict(new
            {
                Message = "Ticket categories can only be updated while the event is in Draft status."
            }),
            TicketCategoryResultStatus.DuplicateName => Conflict(new
            {
                Message = "A ticket category with this name already exists for this event."
            }),
            TicketCategoryResultStatus.CapacityTooLow => Conflict(new
            {
                Message = "Capacity cannot be less than the number of reserved and sold tickets."
            }),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

    [HttpDelete("{categoryId:guid}")]
    [Authorize(Roles = "Organizer")]
    public async Task<IActionResult> Delete(Guid eventId, Guid categoryId, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var organizerId))
            return Unauthorized();

        var result = await ticketCategoryService.DeleteAsync(eventId, categoryId, organizerId, ct);

        return result.Status switch
        {
            TicketCategoryResultStatus.Success => NoContent(),
            TicketCategoryResultStatus.NotFound => NotFound(),
            TicketCategoryResultStatus.EventNotDraft => Conflict(new
            {
                Message = "Ticket categories can only be deleted while the event is in Draft status."
            }),
            TicketCategoryResultStatus.HasAllocatedTickets => Conflict(new
            {
                Message = "Cannot delete a ticket category that has reserved or sold tickets."
            }),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

    [HttpGet]
    [AllowAnonymous]
    public async Task<IActionResult> GetByEvent(Guid eventId, CancellationToken ct)
    {
        var organizerId = GetOrganizerIdOrNull();

        var result = await ticketCategoryService.GetByEventIdAsync(eventId, organizerId, ct);

        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("{categoryId:guid}")]
    [AllowAnonymous]
    public async Task<IActionResult> GetById(Guid eventId, Guid categoryId, CancellationToken ct)
    {
        var organizerId = GetOrganizerIdOrNull();

        var result = await ticketCategoryService.GetByIdAsync(eventId, categoryId, organizerId, ct);

        return result is null ? NotFound() : Ok(result);
    }

    private Guid? GetOrganizerIdOrNull()
    {
        if (User.IsInRole("Organizer") && Guid.TryParse(User.FindFirstValue("sub"), out var userId))
            return userId;

        return null;
    }
}
