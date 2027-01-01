using System.Security.Claims;
using EventService.DTOs;
using EventService.Services;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace EventService.Controllers;

[ApiController]
[Route("events/reservations")]
[Authorize]
public class ReservationsController(InventoryService inventoryService) : ControllerBase
{
    [HttpPost]
    public async Task<IActionResult> Reserve(CreateReservationRequest request, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var userId))
            return Unauthorized();

        var result = await inventoryService.ReserveAsync(userId, request, ct);

        return result.Status switch
        {
            InventoryResultStatus.Created => CreatedAtAction(
                nameof(GetById),
                new { id = result.Reservation!.Id },
                result.Reservation),
            InventoryResultStatus.Success => Ok(result.Reservation),
            InventoryResultStatus.NotFound => NotFound(),
            InventoryResultStatus.EventNotPublished => Conflict(new
            {
                Message = "Tickets can only be reserved for published events."
            }),
            InventoryResultStatus.SalesNotOpen => Conflict(new
            {
                Message = "Ticket sales are not currently open for this event."
            }),
            InventoryResultStatus.InsufficientInventory => Conflict(new
            {
                Message = "Not enough tickets are available for this category."
            }),
            InventoryResultStatus.IdempotencyKeyConflict => Conflict(new
            {
                Message = "This idempotency key was already used for a different reservation request."
            }),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

    [HttpGet("{id:guid}")]
    public async Task<IActionResult> GetById(Guid id, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var userId))
            return Unauthorized();

        var result = await inventoryService.GetByIdAsync(id, userId, ct);

        return result is null ? NotFound() : Ok(result);
    }

    [HttpPost("{id:guid}/confirm")]
    public async Task<IActionResult> Confirm(Guid id, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var userId))
            return Unauthorized();

        var result = await inventoryService.ConfirmAsync(id, userId, ct);

        return result.Status switch
        {
            InventoryResultStatus.Success => Ok(result.Reservation),
            InventoryResultStatus.NotFound => NotFound(),
            InventoryResultStatus.ReservationExpired => Conflict(new
            {
                Message = "This reservation has expired."
            }),
            InventoryResultStatus.ReservationReleased => Conflict(new
            {
                Message = "This reservation has already been released."
            }),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }

    [HttpPost("{id:guid}/release")]
    public async Task<IActionResult> Release(Guid id, CancellationToken ct)
    {
        if (!Guid.TryParse(User.FindFirstValue("sub"), out var userId))
            return Unauthorized();

        var result = await inventoryService.ReleaseAsync(id, userId, ct);

        return result.Status switch
        {
            InventoryResultStatus.Success => Ok(result.Reservation),
            InventoryResultStatus.NotFound => NotFound(),
            InventoryResultStatus.AlreadyConfirmed => Conflict(new
            {
                Message = "Cannot release a reservation that has already been confirmed."
            }),
            InventoryResultStatus.ReservationExpired => Conflict(new
            {
                Message = "This reservation has already expired."
            }),
            _ => StatusCode(StatusCodes.Status500InternalServerError)
        };
    }
}
