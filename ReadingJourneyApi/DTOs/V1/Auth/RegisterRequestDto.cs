using System.ComponentModel.DataAnnotations;

namespace ReadingJourneyApi.DTOs.V1.Auth;

public sealed record RegisterRequestDto(
    [Required, StringLength(80)] string Name,
    [Required, EmailAddress, StringLength(254)] string Mail,
    [Required, StringLength(1024)] string Password);
