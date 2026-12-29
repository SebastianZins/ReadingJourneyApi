using ReadingJourneyApi.DTOs.V1.Library;
using ReadingJourneyApi.Models.MongoDB;

namespace ReadingJourneyApi.Mappings;

public static class ReadingSessionMapping
{
    /// <summary>Maps a persisted session to the HTTP representation.</summary>
    public static ReadingSessionDto ToDto(this ReadingSession session)
    {
        return new(
            session.Id,
            session.CreatedAt,
            session.UpdatedAt,
            session.BookId,
            session.UserId,
            session.SessionStart,
            session.SessionStartPage,
            session.SessionEnd,
            session.SessionEndPage,
            session.PagesRead,
            session.CycleId,
            session.ExcludeFromStatistics
        );
    }

    /// <summary>Maps the HTTP representation for use with an owner- and version-scoped update.</summary>
    public static ReadingSession FromDto(this ReadingSessionDto sessionDto)
    {
        return new ReadingSession
        {
            Id = sessionDto.Id,
            UpdatedAt = sessionDto.UpdatedAt,
            CreatedAt = sessionDto.CreatedAt,
            UserId = sessionDto.UserId,
            BookId = sessionDto.BookId,
            SessionStart = sessionDto.SessionStart,
            SessionStartPage = sessionDto.SessionStartPage,
            SessionEnd = sessionDto.SessionEnd,
            SessionEndPage = sessionDto.SessionEndPage,
            PagesRead = sessionDto.PagesRead,
            CycleId = sessionDto.CycleId,
            ExcludeFromStatistics = sessionDto.ExcludeFromStatistics,
        };
    }
}
