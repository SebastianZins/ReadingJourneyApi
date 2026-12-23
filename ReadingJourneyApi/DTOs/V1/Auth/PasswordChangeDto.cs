namespace ReadingJourneyApi.DTOs.V1.Auth;

public sealed record PasswordChangeDto(string CurrentPassword, string NewPassword);
