using MongoDB.Bson.Serialization.Attributes;
using ReadingJourneyApi.Enums;

namespace ReadingJourneyApi.Models.MongoDB;

public sealed record ReadingGoals(int? Books = null, int? Pages = null, int? Minutes = null, int? Days = null);

public sealed class UserSettings
{
    [BsonId]
    public required Guid UserId { get; init; }

    [BsonElement("bookView")]
    public BookView BookView { get; init; } = BookView.Card;

    [BsonElement("theme")]
    public Theme Theme { get; init; } = Theme.Dark;

    [BsonElement("readingGoals")]
    public Dictionary<string, ReadingGoals> ReadingGoals { get; init; } = [];
}
