using System.Security.Claims;
using ReadingJourneyApi.DTOs.V1.Library;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Mappings;
using ReadingJourneyApi.Models.MongoDB;
using ReadingJourneyApi.Utils;

namespace ReadingJourneyApi.Services
{
    public enum ReadingSessionUpdateResult { Updated, NotFound, Conflict }

    public class ReadingSessionService(IReadingSessionRepository readingSessionsRepo)
    {
        /// <summary>Queries the authenticated user's sessions and maps them to API DTOs.</summary>
        public async Task<List<ReadingSessionDto>> GetSessionsAsync(
            CancellationToken ct,
            ClaimsPrincipal claims,
            GetReadingSessionQueryDto requestData
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            List<ReadingSession> sessions = await readingSessionsRepo.GetSessionsAsync(
                ct,
                userId,
                requestData.BookId,
                requestData.OrderBy,
                requestData.OrderAscending,
                requestData.Skip,
                requestData.Limit,
                requestData.OnlyRunning,
                requestData.OnlyPaused
            );
            return sessions.Select(s => s.ToDto()).ToList();
        }

        /// <summary>Reads and maps one session owned by the authenticated user.</summary>
        public async Task<ReadingSessionDto?> GetSessionAsync(
            CancellationToken ct,
            ClaimsPrincipal claims,
            Guid sessionId
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            ReadingSession? session = await readingSessionsRepo.GetSessionAsync(
                ct,
                userId,
                sessionId
            );
            return session?.ToDto();
        }

        /// <summary>Deletes one session owned by the authenticated user.</summary>
        public async Task DeleteSessionAsync(
            CancellationToken ct,
            ClaimsPrincipal claims,
            Guid sessionId
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            await readingSessionsRepo.DeleteSessionAsync(ct, userId, sessionId);
        }

        /// <summary>Deletes the user's sessions for an internal library item ID.</summary>
        public async Task DeleteAllBookSessionsAsync(
            CancellationToken ct,
            ClaimsPrincipal claims,
            Guid bookId
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            await readingSessionsRepo.DeleteAllBookSessionsAsync(ct, userId, bookId);
        }

        /// <summary>Deletes all reading sessions of the authenticated user.</summary>
        public async Task DeleteAllUserSessionsAsync(CancellationToken ct, ClaimsPrincipal claims)
        {
            Guid userId = UserHelper.GetUserId(claims);
            await readingSessionsRepo.DeleteAllUserSessionsAsync(ct, userId);
        }

        /// <summary>Updates the user's session and distinguishes stale versions from IDs that do not belong to the user.</summary>
        public async Task<ReadingSessionUpdateResult> UpdateSessionAsync(
            CancellationToken ct,
            ClaimsPrincipal claims,
            ReadingSessionDto sessionDto
        )
        {
            Guid userId = UserHelper.GetUserId(claims);

            if (await readingSessionsRepo.UpdateSessionAsync(ct, userId, sessionDto.FromDto()))
            {
                return ReadingSessionUpdateResult.Updated;
            }

            return await readingSessionsRepo.GetSessionAsync(ct, userId, sessionDto.Id) is null
                ? ReadingSessionUpdateResult.NotFound
                : ReadingSessionUpdateResult.Conflict;
        }
    }
}
