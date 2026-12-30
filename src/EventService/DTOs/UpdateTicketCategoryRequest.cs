using System.ComponentModel.DataAnnotations;

namespace EventService.DTOs;

public class UpdateTicketCategoryRequest
{
    [Required]
    [MaxLength(100)]
    public string Name { get; set; } = string.Empty;

    public string? Description { get; set; }

    [Range(typeof(decimal), "0", "9999999999.99", ErrorMessage = "Price must be between 0 and 9999999999.99.")]
    public decimal Price { get; set; }

    [Range(1, int.MaxValue, ErrorMessage = "Capacity must be greater than 0.")]
    public int Capacity { get; set; }
}
