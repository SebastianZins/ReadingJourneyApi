using ReadingJourneyApi.Enums;
using ReadingJourneyApi.Models.Base;

namespace ReadingJourneyApi.Models.Memgraph.Relationships;

/// <summary>
/// Identifies the HAS_IN_LIBRARY relationship from a User to a LibraryItem.
/// </summary>
public class HasInLibrary : GraphRelationship
{
    public string? CurrentReadingCycleId { get; set; }
    public bool IsHidden { get; set; }
    public int ReadPages { get; set; } = 0;
    public long? Started { get; set; } = null;
    public long? Finished { get; set; } = null;
    public long? TotalReadingTime { get; set; } = null; // in ms
    public string Comment { get; set; } = string.Empty;
    public int? Rating { get; set; } = null; // between 1 and 5 (null is no rating given)
    public EReadingStatus Status { get; set; } = EReadingStatus.UNREAD;

    public HasInLibrary()
        : base("HAS_IN_LIBRARY") { }

    public HasInLibrary(
        int ReadPages,
        long? Started,
        long? Finished,
        long? TotalReadingTime,
        string Comment,
        int? Rating,
        EReadingStatus Status
    )
        : base("HAS_IN_LIBRARY")
    {
        this.ReadPages = ReadPages;
        this.Started = Started;
        this.Finished = Finished;
        this.TotalReadingTime = TotalReadingTime;
        this.Comment = Comment;
        this.Rating = Rating;
        this.Status = Status;
    }
}
