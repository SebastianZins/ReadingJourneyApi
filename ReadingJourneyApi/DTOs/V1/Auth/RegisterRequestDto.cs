using System.ComponentModel.DataAnnotations;

public sealed record RegisterRequestDto(
    [Required, StringLength(80)] string Name,
    [Required, EmailAddress, StringLength(254)] string Mail,
    [Required, StringLength(1024)] string Password);
