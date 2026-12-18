public abstract class ExpiringEntity : MongoEntity
{
    public required Guid UserId { get; init; }
    public long ExpiresAt { get; set; }
    public DateTime PurgeAt { get => Timestamp.Utc(ExpiresAt); private set { } }
}
