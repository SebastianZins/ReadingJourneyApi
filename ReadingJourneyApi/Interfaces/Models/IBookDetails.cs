namespace ReadingJourneyApi.Interfaces.Models
{
    public interface IBookDetails
    {
        string Id { get; }
        string Title { get; }
        string? Subtitle { get; }
        List<string> Authors { get; }
        string? Publisher { get; }
        string? PublishedDate { get; }
        string? Description { get; }
        string? ISBN10 { get; }
        string? ISBN13 { get; }
        string? SmallThumbnail { get; }
        string? Thumbnail { get; }
        string? Language { get; }
        string? MaturityRating { get; }
        List<string> Categories { get; }
        int TotalPages { get; }
    }
}
