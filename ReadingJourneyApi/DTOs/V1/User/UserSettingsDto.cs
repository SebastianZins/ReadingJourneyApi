using ReadingJourneyApi.Enums;

namespace ReadingJourneyApi.DTOs.V1.User;

public sealed record UserSettingsDto(BookView BookView, Theme Theme);

public sealed record UpdateUserSettingsDto(BookView? BookView, Theme? Theme);
