using ReadingJourneyApi.Models.Base;

namespace ReadingJourneyApi.Models.Memgraph.Nodes;

public class LibraryItem : GraphNode
{
    public string BookId { get; set; } = string.Empty;
    public int TotalPages { get; set; } = 0;
    public string Title { get; set; } = string.Empty;
    public string? Subtitle { get; set; }
    public List<string> Authors { get; set; } = new List<string>();
    public string? Publisher { get; set; }
    public string? PublishedDate { get; set; }
    public string? Description { get; set; }
    public string? Issn { get; set; }
    public string? ISBN10 { get; set; }
    public string? ISBN13 { get; set; }
    public List<string> Categories { get; set; } = new List<string>();
    public string? SmallThumbnail { get; set; }
    public string? Thumbnail { get; set; }
    public string? Language { get; set; }
    public string? MaturityRating { get; set; }

    public LibraryItem() { }

    public LibraryItem(
        string BookId,
        int TotalPages,
        string Title,
        string? Subtitle,
        List<string> Authors,
        string? Publisher,
        string? PublishedDate,
        string? Description,
        string? ISBN10,
        string? ISBN13,
        List<string> Categories,
        string? SmallThumbnail,
        string? Thumbnail,
        string? Language,
        string? MaturityRating
    )
    {
        this.BookId = BookId;
        this.TotalPages = TotalPages;
        this.Title = Title;
        this.Subtitle = Subtitle;
        this.Authors = Authors;
        this.Publisher = Publisher;
        this.PublishedDate = PublishedDate;
        this.Description = Description;
        this.ISBN10 = ISBN10;
        this.ISBN13 = ISBN13;
        this.Categories = Categories;
        this.SmallThumbnail = SmallThumbnail;
        this.Thumbnail = Thumbnail;
        this.Language = Language;
        this.MaturityRating = MaturityRating;
    }
}
