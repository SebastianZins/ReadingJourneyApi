public sealed class MfaConfigRepository(MongoContext db, TimeProvider clock) : MongoRepository<MfaConfig>(db, "mfaConfigs", clock), IMfaConfigRepository
{
    public Task<MfaConfig?> ByUser(Guid userId, CancellationToken ct) => One(x => x.UserId == userId, ct);
    public Task<MfaConfig?> Claim(Guid id, long step, CancellationToken ct) => Change(x => x.Id == id && x.LastStep < step, Builders<MfaConfig>.Update.Set(x => x.LastStep, step), ct);
}
