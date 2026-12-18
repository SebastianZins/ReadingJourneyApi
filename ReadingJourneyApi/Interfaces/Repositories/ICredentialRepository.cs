public interface ICredentialRepository : IMongoRepository<Credential>
{
    Task<Credential?> ByUser(Guid userId, CancellationToken ct);
    Task<Credential?> ReplacePassword(Credential current, string hash, List<string> history, CancellationToken ct);
}
