using ReadingJourneyApi.DTOs.V1.User;
using ReadingJourneyApi.Helpers;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.Internal;
using ReadingJourneyApi.Models.MongoDB;
using SessionOptions = ReadingJourneyApi.Configuration.SessionOptions;

namespace ReadingJourneyApi.Services;

public sealed class SessionService(
        ISessionRepository sessions,
        ICredentialRepository credentials,
        UserService users,
        TokenService tokens,
        IOptions<SessionOptions> options,
        TimeProvider clock
    )
{
    public async Task<bool> Active(Guid sid, Guid uid, CancellationToken ct)
    {
        Session? s = await sessions.GetByIdAsync(sid, ct);
        return s != null
            && s.UserId == uid
            && s.ExpiresAt > clock.At()
            && s.Limit > clock.At()
            && (await credentials.ByUser(uid, ct))?.SecurityStamp == s.SecurityStamp;
    }

    public async Task<Grant> Begin(UserDto user, Guid stamp, bool remember, CancellationToken ct)
    {
        long now = clock.At();
        long limit = options.Value.Limit(now, remember);
        string raw = Secrets.Token();
        Session s = new()
        {
            UserId = user.Id,
            SecurityStamp = stamp,
            RefreshHash = Secrets.Hash(raw),
            Remember = remember,
            Limit = limit,
            ExpiresAt = options.Value.Deadline(now, remember, limit)
        };
        UserSettingsDto preferences = await users.Settings(user.Id, ct);
        await sessions.CreateAsync(s, ct);
        return tokens.Issue(user, s, raw, preferences);
    }

    public async Task<Grant?> Renew(string? raw, Guid? sid, bool check, CancellationToken ct)
    {
        if (raw == null)
        {
            return null;
        }

        string hash = Secrets.Hash(raw);
        Session? s = await sessions.ForRefresh(hash, ct);
        if (s == null || (await credentials.ByUser(s.UserId, ct))?.SecurityStamp != s.SecurityStamp)
        {
            return null;
        }

        UserDto? user = await users.Profile(s.UserId, ct);
        if (user == null)
        {
            return null;
        }

        UserSettingsDto? preferences = check ? await users.Settings(user.Id, ct) : null;
        if (check && !s.Remember && sid == s.Id)
        {
            return new(new("authenticated", user, preferences));
        }

        string replacement = Secrets.Token();
        Session? updated = await sessions.Rotate(hash, Secrets.Hash(replacement), options.Value.Deadline(clock.At(), s.Remember, s.Limit), ct);
        return updated == null ? null : tokens.Issue(user, updated, replacement, preferences);
    }

    public Task Logout(string? raw, Guid? sid, CancellationToken ct)
    {
        return sessions.Logout(raw == null ? null : Secrets.Hash(raw), sid, ct);
    }
}
