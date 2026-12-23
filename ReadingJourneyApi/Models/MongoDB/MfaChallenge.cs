using ReadingJourneyApi.Models.Base;

namespace ReadingJourneyApi.Models.MongoDB;

public sealed class MfaChallenge : ExpiringEntity
{
    public required Guid SecurityStamp { get; init; }
    public required string TokenHash { get; init; }
    public bool Remember { get; init; }
    public int Attempts { get; set; }
}
