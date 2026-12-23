namespace ReadingJourneyApi.DTOs.V1.BookSearch;

public sealed record BookSearchQueryDto(
    int Page,
    string? Language,
    string? Search,
    string? Title,
    string? Author,
    string? Publisher,
    string? Subject,
    string? Isbn,
    string? Issn,
    bool? NegateTitle,
    bool? NegateAuthor,
    bool? NegatePublisher,
    bool? NegateSubject
);
