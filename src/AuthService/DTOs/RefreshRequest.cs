using System.ComponentModel.DataAnnotations;

namespace AuthService.DTOs;

public class RefreshRequest
{
    [Required]
    [StringLength(64, MinimumLength = 64)]
    public string RefreshToken { get; set; } = string.Empty;
}