public abstract class ExpiringEntity : MongoEntity
{
    public required Guid UserId { get; init; }
    public long ExpiresAt { get; set; }
    [MongoDB.Bson.Serialization.Attributes.BsonElement("purgeAt")]
    public DateTime PurgeAt => Timestamp.Utc(ExpiresAt);
}
