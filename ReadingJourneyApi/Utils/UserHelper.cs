using System.Security.Claims;

namespace ReadingJourneyApi.Utils;

public static class UserHelper
{
    public static Guid GetUserId(ClaimsPrincipal user)
    {
        return TryGetUserId(user, out Guid userId)
            ? userId
            : throw new InvalidOperationException("Authenticated user ID is missing or invalid.");
    }

    public static bool TryGetUserId(ClaimsPrincipal user, out Guid userId)
    {
        userId = default;
        return user.Identity?.IsAuthenticated == true
            && Guid.TryParse(user.FindFirst("sub")?.Value, out userId);
    }
}
