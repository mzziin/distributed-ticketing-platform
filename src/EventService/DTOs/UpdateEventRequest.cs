using System.ComponentModel.DataAnnotations;

namespace EventService.DTOs;

public class UpdateEventRequest
{
    [Required]
    [MaxLength(200)]
    public string Title { get; set; } = string.Empty;

    public string? Description { get; set; }

    [Required]
    [MaxLength(255)]
    public string Venue { get; set; } = string.Empty;

    [Required]
    public DateTimeOffset? StartAt { get; set; }

    [Required]
    public DateTimeOffset? EndAt { get; set; }

    [Required]
    public DateTimeOffset? SalesStartAt { get; set; }

    [Required]
    public DateTimeOffset? SalesEndAt { get; set; }
}
