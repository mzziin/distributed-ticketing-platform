using System.ComponentModel.DataAnnotations;

namespace EventService.DTOs;

public class CreateReservationRequest
{
    [Required]
    public Guid? TicketCategoryId { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Quantity must be greater than 0.")]
    public int Quantity { get; set; }

    [Required]
    [MaxLength(100)]
    public string IdempotencyKey { get; set; } = string.Empty;
}
