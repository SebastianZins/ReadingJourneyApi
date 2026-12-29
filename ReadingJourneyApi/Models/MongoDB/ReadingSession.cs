using ReadingJourneyApi.Models.Base;

namespace ReadingJourneyApi.Models.MongoDB
{
    [global::MongoDB.Bson.Serialization.Attributes.BsonIgnoreExtraElements]
    public class ReadingSession : MongoEntity
    {
        /// <summary>References LibraryItem.BookId. A reader can have many sessions for the same book.</summary>
        public string BookId { get; set; } = string.Empty;
        public Guid UserId { get; set; } = Guid.Empty;
        public long SessionStart { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        public int SessionStartPage { get; set; } = 0;
        public long? SessionEnd { get; set; } = null;
        public int? SessionEndPage { get; set; } = null;
        public int PagesRead { get; set; }
        public bool ExcludeFromStatistics { get; set; }
        public Guid? CycleId { get; set; }
    }
}
