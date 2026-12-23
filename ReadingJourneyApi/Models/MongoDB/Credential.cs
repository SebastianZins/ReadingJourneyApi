using ReadingJourneyApi.Helpers;
using ReadingJourneyApi.Models.Base;

namespace ReadingJourneyApi.Models.MongoDB;

public sealed class Credential : MongoEntity
{
    public required Guid UserId { get; init; }
    public string PasswordHash { get; set; } = "";
    public long PasswordChangedAt { get; set; } = Timestamp.Now;
    public List<string> PasswordHistory { get; set; } = [];
    public Guid SecurityStamp { get; set; } = Guid.CreateVersion7();
}
