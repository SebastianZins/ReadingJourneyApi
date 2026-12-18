public sealed class CredentialService(ICredentialRepository credentials, IPasswordHasher<Credential> hasher, PasswordValidator validator, IOptions<PasswordPolicy> settings)
{
    public async Task<Credential?> Verify(Guid? id, string password, CancellationToken ct)
    {
        var item = id.HasValue ? await credentials.ByUser(id.Value, ct) : null;
        if (item == null) { hasher.HashPassword(null!, password); return null; }
        return Matches(item, item.PasswordHash, password) ? item : null;
    }
    bool Matches(Credential item, string hash, string password) => hasher.VerifyHashedPassword(item, hash, password) != PasswordVerificationResult.Failed;
    public async Task Create(Guid userId, string password, CancellationToken ct)
    {
        if (!validator.Valid(password)) throw new ArgumentException("Password length or content invalid");
        var item = new Credential { UserId = userId };
        item.PasswordHash = hasher.HashPassword(item, password);
        await credentials.CreateAsync(item, ct);
    }
    public async Task<bool> Change(Credential item, string password, CancellationToken ct)
    {
        if (!validator.Valid(password) || Matches(item, item.PasswordHash, password) || item.PasswordHistory.Any(h => Matches(item, h, password))) return false;
        var history = item.PasswordHistory.Prepend(item.PasswordHash).Take(settings.Value.HistoryCount).ToList();
        return await credentials.ReplacePassword(item, hasher.HashPassword(item, password), history, ct) != null;
    }
}
