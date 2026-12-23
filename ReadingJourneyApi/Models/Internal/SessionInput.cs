namespace ReadingJourneyApi.Models.Internal;

public sealed record SessionInput(string? Refresh, Guid? Sid, string? Challenge);
