using Microsoft.AspNetCore.DataProtection;
using OtpNet;
using ReadingJourneyApi.Configuration;
using ReadingJourneyApi.Helpers;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.Internal;
using ReadingJourneyApi.Models.MongoDB;

namespace ReadingJourneyApi.Services;

public sealed class MfaService(
    IMfaConfigRepository configs,
    IMfaChallengeRepository challenges,
    IDataProtectionProvider provider,
    IOptions<MfaOptions> options,
    TimeProvider clock)
{
    private readonly IDataProtector protector = provider.CreateProtector("ReadingJourney.TOTP.v1");

    public async Task<MfaConfig?> Setup(Guid id, string? secret, CancellationToken ct)
    {
        if (string.IsNullOrWhiteSpace(secret))
        {
            return null;
        }

        if (Base32Encoding.ToBytes(secret).Length < 20)
        {
            throw new ArgumentException("TOTP secret too short");
        }

        MfaConfig config = new() { UserId = id, ProtectedSecret = protector.Protect(secret) };
        await configs.CreateAsync(config, ct);
        return config;
    }

    public async Task<Grant> Start(Credential item, bool remember, CancellationToken ct)
    {
        string raw = Secrets.Token();
        long expires = clock.At() + (options.Value.ChallengeMinutes * 60000L);
        await challenges.CreateAsync(new()
        {
            UserId = item.UserId,
            SecurityStamp = item.SecurityStamp,
            TokenHash = Secrets.Hash(raw),
            ExpiresAt = expires,
            Remember = remember
        }, ct);
        return new(new("mfaRequired"), Challenge: raw, ChallengeExpiry: expires);
    }

    public async Task<MfaChallenge?> Verify(string? raw, string code, CancellationToken ct)
    {
        if (raw == null || code.Length != 6 || !code.All(char.IsAsciiDigit))
        {
            return null;
        }

        string hash = Secrets.Hash(raw);
        MfaChallenge? pending = await challenges.Attempt(hash, options.Value.MaxAttempts, ct);
        if (pending == null)
        {
            return null;
        }

        MfaConfig? config = await configs.ByUser(pending.UserId, ct);
        if (config == null)
        {
            return null;
        }

        Totp totp = new(Base32Encoding.ToBytes(protector.Unprotect(config.ProtectedSecret)));
        return !totp.VerifyTotp(clock.GetUtcNow().UtcDateTime, code, out long step, new VerificationWindow(1, 1))
            ? null
            : await challenges.Consume(hash, ct) == null || await configs.Claim(config.Id, step, ct) == null ? null : pending;
    }

    public async Task Cancel(string? raw, CancellationToken ct)
    {
        if (raw != null)
        {
            await challenges.Consume(Secrets.Hash(raw), ct);
        }
    }
}
