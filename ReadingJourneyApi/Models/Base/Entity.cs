using ReadingJourneyApi.Helpers;

namespace ReadingJourneyApi.Models.Base;

public abstract class Entity
{
    public Guid Id { get; init; } = Guid.CreateVersion7();
    public long CreatedAt { get; set; } = Timestamp.Now;
    public long UpdatedAt { get; set; } = Timestamp.Now;
}
