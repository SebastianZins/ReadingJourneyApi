namespace ReadingJourneyApi.DTOs.V1.User;

public sealed record UserDto(Guid Id, string Name, string Mail, bool MfaActive);
