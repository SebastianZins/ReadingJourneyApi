using ReadingJourneyApi.DTOs.V1.Library;
using ReadingJourneyApi.Models.MongoDB;

namespace ReadingJourneyApi.Mappings;

public static class ReadingSessionMapping
{
    public static ReadingSessionDto ToDto(this ReadingSession session)
    {
        return new(
            session.Id,
            session.CreatedAt,
            session.UpdatedAt,
            session.LibraryItemId,
            session.BookId,
            session.SessionStart,
            session.SessionStartPage,
            session.SessionEnd,
            session.SessionEndPage,
            session.IsPaused
        );
    }
}
