using ReadingJourneyApi.Models.Base;

namespace ReadingJourneyApi.Models.MongoDB
{
    public class ReadingSession : MongoEntity
    {
        public required Guid BookId { get; set; } = Guid.Empty;
        public required Guid UserId { get; set; } = Guid.Empty;
        public required long SessionStart { get; set; } =
            DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        public required int SessionStartPage { get; set; } = 0;
        public long? SessionEnd { get; set; } = null;
        public int? SessionEndPage { get; set; } = null;
        public bool IsPaused { get; set; } = false;
    }
}
