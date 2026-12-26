using ReadingJourneyApi.Models.Base;

namespace ReadingJourneyApi.Models.MongoDB
{
    public class ReadingSession : MongoEntity
    {
        /// <summary>References LibraryItem.BookId. A reader can have many sessions for the same book.</summary>
        public string BookId { get; set; } = string.Empty;
        public Guid UserId { get; set; } = Guid.Empty;
        public long SessionStart { get; set; } = DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
        public int SessionStartPage { get; set; } = 0;
        public long? SessionEnd { get; set; } = null;
        public int? SessionEndPage { get; set; } = null;
        public bool IsPaused { get; set; } = false;

        public ReadingSession() { }

        public ReadingSession(
            Guid Id,
            long CreatedAt,
            long UpdatedAt,
            string BookId,
            Guid UserId,
            long SessionStart,
            int SessionStartPage,
            long? SessionEnd,
            int? SessionEndPage,
            bool IsPaused
        )
        {
            this.Id = Id;
            this.CreatedAt = CreatedAt;
            this.UpdatedAt = UpdatedAt;
            this.BookId = BookId;
            this.UserId = UserId;
            this.SessionStart = SessionStart;
            this.SessionStartPage = SessionStartPage;
            this.SessionEnd = SessionEnd;
            this.SessionEndPage = SessionEndPage;
            this.IsPaused = IsPaused;
        }
    }
}
