using MongoDB.Bson;
using System.Linq.Expressions;
using ReadingJourneyApi.Models.Base;
using ReadingJourneyApi.Models.MongoDB;

namespace ReadingJourneyApi.Database.MongoDB;

public sealed class MongoInitializer(MongoContext db, IMongoDatabase database)
{
    public async Task Initialize(CancellationToken ct)
    {
        // Earlier prototypes used string keys and stored TOTP inside credentials.
        foreach (string? name in new[] { "credentials", "sessions", "mfaChallenges", "mfaConfigs" })
        {
            IMongoCollection<BsonDocument> raw = database.GetCollection<BsonDocument>(name);
            if (await raw.Find(Builders<BsonDocument>.Filter.Type("_id", BsonType.String)).AnyAsync(ct))
            {
                throw new InvalidOperationException($"Legacy {name} found. Back up and migrate string IDs before starting v1.");
            }
        }
        IndexKeysDefinitionBuilder<ReadingSession> keys = Builders<ReadingSession>.IndexKeys;
        await db.Collection<ReadingSession>("readingSessions").Indexes.CreateManyAsync(
            [
                new(keys.Ascending(x => x.UserId), new CreateIndexOptions<ReadingSession>
                {
                    Name = "one_active_reader",
                    Unique = true,
                    PartialFilterExpression = Builders<ReadingSession>.Filter.Eq(x => x.SessionEnd, null)
                }),
                new(keys.Ascending(x => x.UserId).Descending(x => x.SessionStart)),
                new(keys.Ascending(x => x.UserId).Ascending(x => x.BookId).Descending(x => x.SessionStart)),
                new(keys.Ascending(x => x.UserId).Ascending(x => x.CycleId)),
                new(keys.Ascending(x => x.CycleId).Ascending(x => x.SessionStart))
            ],
            cancellationToken: ct
        );
        await db.Collection<ReadingCycle>("readingCycles").Indexes.CreateOneAsync(
            new CreateIndexModel<ReadingCycle>(Builders<ReadingCycle>.IndexKeys.Ascending(x => x.UserId).Ascending(x => x.BookId)),
            cancellationToken: ct
        );
        await Unique<Credential>("credentials", x => x.UserId, ct);
        await Unique<MfaConfig>("mfaConfigs", x => x.UserId, ct);
        await Unique<Session>("sessions", x => x.RefreshHash, ct);
        await Unique<MfaChallenge>("mfaChallenges", x => x.TokenHash, ct);
        await Expiry<Session>("sessions", ct);
        await Expiry<MfaChallenge>("mfaChallenges", ct);
    }
    private Task Unique<T>(string name, Expression<Func<T, object>> key, CancellationToken ct) where T : MongoEntity
    {
        return db.Collection<T>(name).Indexes.CreateOneAsync(new CreateIndexModel<T>(Builders<T>.IndexKeys.Ascending(key), new() { Unique = true }), cancellationToken: ct);
    }

    private async Task Expiry<T>(string name, CancellationToken ct) where T : ExpiringEntity
    {
        IMongoIndexManager<T> indexes = db.Collection<T>(name).Indexes;
        await indexes.CreateOneAsync(new CreateIndexModel<T>(Builders<T>.IndexKeys.Ascending(x => x.PurgeAt), new() { ExpireAfter = TimeSpan.Zero }), cancellationToken: ct);
        await indexes.CreateOneAsync(new CreateIndexModel<T>(Builders<T>.IndexKeys.Ascending(x => x.UserId)), cancellationToken: ct);
    }
}
