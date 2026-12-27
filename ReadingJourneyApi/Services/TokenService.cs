using Microsoft.IdentityModel.JsonWebTokens;
using System.Security.Claims;
using ReadingJourneyApi.DTOs.V1.User;
using ReadingJourneyApi.Helpers;
using ReadingJourneyApi.Models.Internal;
using ReadingJourneyApi.Models.MongoDB;
using SessionOptions = ReadingJourneyApi.Configuration.SessionOptions;

namespace ReadingJourneyApi.Services;

public sealed class TokenService(SymmetricSecurityKey key, TimeProvider clock, IOptions<SessionOptions> settings)
{
    public const string Issuer = "ReadingJourneyApi", Audience = "ReadingJourneyApp";

    public Grant Issue(
        UserDto user,
        Session session,
        string refresh,
        UserSettingsDto? preferences
    )
    {
        long now = clock.At();
        long end = Math.Min(now + (settings.Value.AccessMinutes * 60000L), session.ExpiresAt);
        string token = new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            Issuer = Issuer,
            Audience = Audience,
            IssuedAt = Timestamp.Utc(now),
            NotBefore = Timestamp.Utc(now),
            Expires = Timestamp.Utc(end),
            Subject = new ClaimsIdentity([new("sub", session.UserId.ToString()), new("sid", session.Id.ToString())]),
            SigningCredentials = new(key, SecurityAlgorithms.HmacSha256)
        });
        return new(new("authenticated", user, preferences), token, refresh, session.Remember ? end : null, session.Remember ? session.ExpiresAt : null);
    }
}
