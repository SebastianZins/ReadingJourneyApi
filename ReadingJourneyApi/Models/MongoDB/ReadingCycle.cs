using ReadingJourneyApi.Enums;
using ReadingJourneyApi.Models.Base;

namespace ReadingJourneyApi.Models.MongoDB;

public sealed record PagePosition(long At, int Page);

public sealed class ReadingCycle : MongoEntity
{
    public Guid UserId { get; set; }
    public string BookId { get; set; } = "";
    public EReadingStatus Status { get; set; }
    [System.Text.Json.Serialization.JsonIgnore]
    public List<PagePosition> Positions { get; set; } = [];
    public int InitialPage { get; set; }
    public int ReadPages { get; set; }
    [global::MongoDB.Bson.Serialization.Attributes.BsonIgnore]
    public long AllTimeDuration { get; set; }
    public long InitialDuration { get; set; }
    public long TotalReadingTime { get; set; }
    public long Started { get; set; }
    public long? Finished { get; set; }
    public long? LastRead { get; set; }
    public long LastDuration { get; set; }
    public long PositivePages { get; set; }
    public int SessionCount { get; set; }
}
