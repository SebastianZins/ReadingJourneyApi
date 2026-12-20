using System.Diagnostics.CodeAnalysis;

public sealed class BookSearchQuery
{
    public required string? Language { get; set; }
    public required string? Search { get; set; }
    public required string? Title { get; set; }
    public required string? Author { get; set; }
    public required string? Publisher { get; set; }
    public required string? Subject { get; set; }
    public required string? Isbn { get; set; }
    public required string? Issn { get; set; }
    public required bool NegateTitle { get; set; } = false;
    public required bool NegateAuthor { get; set; } = false;
    public required bool NegatePublisher { get; set; } = false;
    public required bool NegateSubject { get; set; } = false;

    [SetsRequiredMembers]
    public BookSearchQuery(
        string? Language,
        string? Search,
        string? Title,
        string? Author,
        string? Publisher,
        string? Subject,
        string? Isbn,
        string? Issn,
        bool NegateTitle = false,
        bool NegateAuthor = false,
        bool NegatePublisher = false,
        bool NegateSubject = false
    )
    {
        this.Language = Language;
        this.Search = Search;
        this.Title = Title;
        this.Author = Author;
        this.Publisher = Publisher;
        this.Subject = Subject;
        this.Isbn = Isbn;
        this.Issn = Issn;
        this.NegateTitle = NegateTitle;
        this.NegateAuthor = NegateAuthor;
        this.NegatePublisher = NegatePublisher;
        this.NegateSubject = NegateSubject;
    }
}
