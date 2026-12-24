using ReadingJourneyApi.Enums;
using ReadingJourneyApi.Models.Base;

namespace ReadingJourneyApi.Models.Memgraph.Nodes;

public class LibraryItem : GraphNode
{
    public string BookId { get; set; } = string.Empty;
    public bool IsHidden { get; set; } = false; // not in library anymore, but kept for statistics
    public int TotalPages { get; set; } = 0;
    public int ReadPages { get; set; } = 0;
    public long? Started { get; set; } = null;
    public long? Finished { get; set; } = null;
    public long? TotalReadingTime { get; set; } = null; // in ms
    public string Comment { get; set; } = string.Empty;
    public int? Rating { get; set; } = null; // between 1 and 5 (null is no rating given)
    public string Title { get; set; } = string.Empty;
    public string? Subtitle { get; set; }
    public List<string> Authors { get; set; } = new List<string>();
    public string? Publisher { get; set; }
    public string? PublishedDate { get; set; }
    public List<string> Categories { get; set; } = new List<string>();
    public EReadingStatus Status { get; set; } = EReadingStatus.UNREAD;

    public LibraryItem() { }

    public LibraryItem(
        Guid Id,
        long CreatedAt,
        long UpdatedAt,
        string BookId,
        bool IsHidden,
        int TotalPages,
        int ReadPages,
        long? Started,
        long? Finished,
        long? TotalReadingTime,
        string Comment,
        int? Rating,
        string Title,
        string? Subtitle,
        List<string> Authors,
        string? Publisher,
        string? PublishedDate,
        List<string> Categories,
        EReadingStatus Status
    )
    {
        this.Id = Id;
        this.CreatedAt = CreatedAt;
        this.UpdatedAt = UpdatedAt;
        this.BookId = BookId;
        this.IsHidden = IsHidden;
        this.TotalPages = TotalPages;
        this.ReadPages = ReadPages;
        this.Started = Started;
        this.Finished = Finished;
        this.TotalReadingTime = TotalReadingTime;
        this.Comment = Comment;
        this.Rating = Rating;
        this.Title = Title;
        this.Subtitle = Subtitle;
        this.Authors = Authors;
        this.Publisher = Publisher;
        this.PublishedDate = PublishedDate;
        this.Categories = Categories;
        this.Status = Status;
    }
}
