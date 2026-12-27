using System.Diagnostics.CodeAnalysis;

namespace ReadingJourneyApi.Models.BookSearch;

public sealed class BookSearchQuery
{
    public required int Page { get; set; }
    public required string? Language { get; set; }
    public required string? Search { get; set; }
    public required string? Title { get; set; }
    public required string? Author { get; set; }
    public required string? Publisher { get; set; }
    public required string? Subject { get; set; }
    public required string? Isbn { get; set; }
    public required string? Issn { get; set; }

    public string? OrderBy { get; init; }
    public bool OrderAscending { get; init; } = true;

    [SetsRequiredMembers]
    public BookSearchQuery(
        int Page,
        string? Language,
        string? Search,
        string? Title,
        string? Author,
        string? Publisher,
        string? Subject,
        string? Isbn,
        string? Issn
    )
    {
        this.Page = Page;
        this.Language = Language;
        this.Search = Search;
        this.Title = Title;
        this.Author = Author;
        this.Publisher = Publisher;
        this.Subject = Subject;
        this.Isbn = Isbn;
        this.Issn = Issn;
    }
}
