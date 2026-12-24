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
            session.IsPaused
        );
    }

    /// <summary>Maps the HTTP representation for use with an owner- and version-scoped update.</summary>
    public static ReadingSession FromDto(this ReadingSessionDto sessionDto)
    {
        return new(
            sessionDto.Id,
            sessionDto.CreatedAt,
            sessionDto.UpdatedAt,
            sessionDto.BookId,
            sessionDto.UserId,
            sessionDto.SessionStart,
            sessionDto.SessionStartPage,
            sessionDto.SessionEnd,
            sessionDto.SessionEndPage,
            sessionDto.IsPaused
        );
    }
}
