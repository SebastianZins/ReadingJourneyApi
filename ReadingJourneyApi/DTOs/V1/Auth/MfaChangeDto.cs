namespace ReadingJourneyApi.DTOs.V1.Auth;

public sealed record EnrollmentDto(string Secret, string Ticket);
public sealed record MfaChangeDto(bool Enable, string Password, string Code, string? Ticket);
