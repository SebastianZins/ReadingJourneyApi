using System.Linq.Expressions;
public sealed class MongoInitializer(MongoContext db)
{
    public async Task Initialize(CancellationToken ct)
    {
        await Unique<Credential>("credentials", x => x.UserId, ct);
        await Unique<MfaConfig>("mfaConfigs", x => x.UserId, ct);
        await Unique<Session>("sessions", x => x.RefreshHash, ct);
        await Unique<MfaChallenge>("mfaChallenges", x => x.TokenHash, ct);
        await Expiry<Session>("sessions", ct);
        await Expiry<MfaChallenge>("mfaChallenges", ct);
    }
    Task Unique<T>(string name, Expression<Func<T, object>> key, CancellationToken ct) where T : MongoEntity =>
    db.Collection<T>(name).Indexes.CreateOneAsync(new CreateIndexModel<T>(Builders<T>.IndexKeys.Ascending(key), new() { Unique = true }), cancellationToken: ct);
    async Task Expiry<T>(string name, CancellationToken ct) where T : ExpiringEntity
    {
        var indexes = db.Collection<T>(name).Indexes;
        await indexes.CreateOneAsync(new CreateIndexModel<T>(Builders<T>.IndexKeys.Ascending(x => x.PurgeAt), new() { ExpireAfter = TimeSpan.Zero }), cancellationToken: ct);
        await indexes.CreateOneAsync(new CreateIndexModel<T>(Builders<T>.IndexKeys.Ascending(x => x.UserId)), cancellationToken: ct);
    }
}
