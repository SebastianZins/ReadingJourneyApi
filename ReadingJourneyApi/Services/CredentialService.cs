using ReadingJourneyApi.Configuration;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.MongoDB;
using ReadingJourneyApi.Validators;

namespace ReadingJourneyApi.Services;

public sealed class CredentialService(
    ICredentialRepository credentials,
    IPasswordHasher<Credential> hasher,
    PasswordValidator validator,
    IOptions<PasswordPolicy> settings
)
{
    public async Task<Credential?> Verify(Guid? id, string password, CancellationToken ct)
    {
        Credential? item = id.HasValue ? await credentials.ByUser(id.Value, ct) : null;
        if (item == null)
        {
            hasher.HashPassword(null!, password);
            return null;
        }
        return Matches(item, item.PasswordHash, password) ? item : null;
    }

    private bool Matches(Credential item, string hash, string password)
    {
        return hasher.VerifyHashedPassword(item, hash, password)
            != PasswordVerificationResult.Failed;
    }

    public async Task Create(Guid userId, string password, CancellationToken ct)
    {
        if (!validator.Valid(password))
        {
            throw new ArgumentException("Password length or content invalid");
        }

        Credential item = new() { UserId = userId };
        item.PasswordHash = hasher.HashPassword(item, password);
        await credentials.CreateAsync(item, ct);
    }

    public async Task<bool> Change(Credential item, string password, CancellationToken ct)
    {
        if (
            !validator.Valid(password)
            || Matches(item, item.PasswordHash, password)
            || item.PasswordHistory.Any(h => Matches(item, h, password))
        )
        {
            return false;
        }

        List<string> history = item
            .PasswordHistory.Prepend(item.PasswordHash)
            .Take(settings.Value.HistoryCount)
            .ToList();

        return await credentials.ReplacePassword(
                item,
                hasher.HashPassword(item, password),
                history,
                ct
            ) != null;
    }
}
