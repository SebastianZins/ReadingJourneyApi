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
    public List<string> Categories { get; set; } = new List<string>();

    public LibraryItem() { }

    public LibraryItem(
        string BookId,
        int TotalPages,
        string Title,
        string? Subtitle,
        List<string> Authors,
        string? Publisher,
        string? PublishedDate,
        List<string> Categories
    )
    {
        this.BookId = BookId;
        this.TotalPages = TotalPages;
        this.Title = Title;
        this.Subtitle = Subtitle;
        this.Authors = Authors;
        this.Publisher = Publisher;
        this.PublishedDate = PublishedDate;
        this.Categories = Categories;
    }
}
