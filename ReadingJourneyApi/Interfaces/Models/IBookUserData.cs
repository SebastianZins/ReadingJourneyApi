using ReadingJourneyApi.Enums;

namespace ReadingJourneyApi.Interfaces.Models
{
    public interface IBookUserData
    {
        int? ReadPages { get; }
        long? Started { get; }
        long? Finished { get; }
        long? TotalReadingTime { get; }
        string? Comment { get; }
        int? Rating { get; }
        EReadingStatus? Status { get; }
        bool? IsHidden { get; }
    }
}
