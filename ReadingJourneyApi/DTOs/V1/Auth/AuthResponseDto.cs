using ReadingJourneyApi.DTOs.V1.User;

namespace ReadingJourneyApi.DTOs.V1.Auth;

public sealed record AuthResponseDto(
    string Status,
    UserDto? User = null,
    UserSettingsDto? Settings = null
);
