using ReadingJourneyApi.Models.Base;

namespace ReadingJourneyApi.Models.MongoDB;

public sealed class MfaConfig : MongoEntity
{
    public required Guid UserId { get; init; }
    public required string ProtectedSecret { get; init; }
    public long LastStep { get; set; }
}
