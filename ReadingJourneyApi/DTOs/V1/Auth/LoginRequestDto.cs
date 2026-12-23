namespace ReadingJourneyApi.DTOs.V1.Auth;

public sealed record LoginRequestDto(string Mail, string Password, bool RememberMe);
