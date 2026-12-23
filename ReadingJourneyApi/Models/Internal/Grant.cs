using ReadingJourneyApi.DTOs.V1.Auth;

namespace ReadingJourneyApi.Models.Internal;

// Server-only result. The controller returns only Response.
public sealed record Grant(
    AuthResponseDto Response,
    string? Access = null,
    string? Refresh = null,
    long? AccessExpiry = null,
    long? RefreshExpiry = null,
    string? Challenge = null,
    long? ChallengeExpiry = null
);
