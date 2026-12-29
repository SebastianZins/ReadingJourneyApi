using System.Security.Cryptography;
using Microsoft.AspNetCore.DataProtection;
using OtpNet;
using ReadingJourneyApi.DTOs.V1.Auth;
using ReadingJourneyApi.Configuration;
using ReadingJourneyApi.Helpers;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.Internal;
using ReadingJourneyApi.Models.MongoDB;

namespace ReadingJourneyApi.Services;

public sealed class MfaService(
    IMfaConfigRepository configs,
    IMfaChallengeRepository challenges,
    ICredentialRepository credentials,
    CredentialService passwords,
    ISessionRepository sessions,
    IDataProtectionProvider provider,
    IOptions<MfaOptions> options,
    TimeProvider clock)
{
    private readonly IDataProtector protector = provider.CreateProtector("ReadingJourney.TOTP.v1");

    private ITimeLimitedDataProtector Enrollment(Credential item) =>
        provider.CreateProtector("ReadingJourney.Enrollment.v1", item.UserId.ToString(), item.SecurityStamp.ToString())
            .ToTimeLimitedDataProtector();

    public async Task<EnrollmentDto?> Prepare(Guid user, CancellationToken ct)
    {
        Credential? item = await credentials.ByUser(user, ct);
        if (item == null || await configs.ByUser(user, ct) != null)
            return null;
        string secret = Base32Encoding.ToString(KeyGeneration.GenerateRandomKey(20));
        return new(secret, Enrollment(item).Protect(secret, TimeSpan.FromMinutes(5)));
    }

    public async Task<bool> Configure(Guid user, MfaChangeDto input, CancellationToken ct)
    {
        if (input.Password.Length is 0 or > 1024 || input.Code.Length != 6 || !input.Code.All(char.IsAsciiDigit))
            return false;
        Credential? item = await passwords.Verify(user, input.Password, ct);
        if (item == null)
            return false;
        MfaConfig? current = await configs.ByUser(user, ct);
        string secret;
        if (input.Enable)
        {
            if (current != null || string.IsNullOrEmpty(input.Ticket) || input.Ticket.Length > 2048)
                return false;
            try
            {
                secret = Enrollment(item).Unprotect(input.Ticket);
            }
            catch (Exception ex) when (ex is CryptographicException or FormatException)
            {
                return false;
            }
        }
        else
        {
            if (current == null)
                return false;
            secret = protector.Unprotect(current.ProtectedSecret);
        }

        Totp totp = new(Base32Encoding.ToBytes(secret));
        if (!totp.VerifyTotp(clock.GetUtcNow().UtcDateTime, input.Code, out long step, new VerificationWindow(1, 1)))
            return false;
        if (current != null && await configs.Claim(current.Id, step, ct) == null)
            return false;

        // Finish a confirmed change even when the browser disconnects.
        CancellationToken finish = CancellationToken.None;
        if (current == null)
        {
            MfaConfig added = new() { UserId = user, ProtectedSecret = protector.Protect(secret), LastStep = step };
            try
            {
                await configs.CreateAsync(added, finish);
            }
            catch (MongoWriteException ex) when (ex.WriteError.Category == ServerErrorCategory.DuplicateKey)
            {
                return false;
            }
            if (await credentials.RotateStamp(item, finish) == null)
            {
                await configs.DeleteAsync(added.Id, finish);
                return false;
            }
        }
        else if (await credentials.RotateStamp(item, finish) == null || !await configs.DeleteAsync(current.Id, finish))
            return false;

        await sessions.Revoke(user, item.SecurityStamp, finish);
        await challenges.Revoke(user, item.SecurityStamp, finish);
        return true;
    }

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
