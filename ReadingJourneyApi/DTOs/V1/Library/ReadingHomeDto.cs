using ReadingJourneyApi.DTOs.V1.BookData;

namespace ReadingJourneyApi.DTOs.V1.Library;

public sealed record ReadingHomeDto(
    ReadingSessionDto? Session,
    BookLibraryDataDto? SessionBook,
    List<BookLibraryDataDto> Books
);
