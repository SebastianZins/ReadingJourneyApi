using System.Security.Claims;
using DnsClient;
using ReadingJourneyApi.DTOs.V1.BookData;
using ReadingJourneyApi.DTOs.V1.Library;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Mappings;
using ReadingJourneyApi.Models.Memgraph.Nodes;
using ReadingJourneyApi.Models.Memgraph.Relationships;
using ReadingJourneyApi.Utils;

namespace ReadingJourneyApi.Services
{
    public class LibraryService(
        ILibraryRepository libraryRepo,
        ReadingSessionService readingSessionService,
        ReadingWorkflow workflow
    )
    {
        /// <summary>
        /// Lists and sorts the authenticated user's filtered library entries.
        /// </summary>
        public async Task<List<BookLibraryDataDto>> GetLibraryItemsAsync(
            ClaimsPrincipal claims,
            CancellationToken ct,
            GetLibraryItemsQueryDto requestData
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            string? graphOrder = requestData.orderBy == "lastRead" || BookOrdering.Handles(requestData.orderBy)
                ? null
                : requestData.orderBy ?? "createdAt";
            List<Tuple<LibraryItem, HasInLibrary>> books = await libraryRepo.GetLibraryItemsAsync(
                ct,
                userId,
                graphOrder,
                requestData.orderAscending,
                requestData.ids,
                requestData.search,
                requestData.language,
                requestData.title,
                requestData.author,
                requestData.publisher,
                requestData.subject,
                requestData.isbn,
                requestData.issn,
                requestData.status
            );
            List<BookLibraryDataDto> results = books
                .Select(b => b.Item1.ToDto(b.Item2))
                .ToList();
            if (requestData.orderBy == "lastRead" && results.Count > 1)
            {
                Dictionary<string, long> times = await readingSessionService.LastReadByBookAsync(
                    userId,
                    ct
                );
                return BookOrdering.ByValue<BookLibraryDataDto, long?>(
                    results,
                    book => times.TryGetValue(book.Id, out long time) ? time : null,
                    requestData.orderAscending
                );
            }

            return BookOrdering.Sort(results, requestData.orderBy, requestData.orderAscending);
        }

        /// <summary>
        /// Returns the user's entry by provider ID, or null.
        /// </summary>
        public async Task<BookLibraryDataDto?> GetLibraryItemAsync(
            ClaimsPrincipal claims,
            string id,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            Tuple<LibraryItem, HasInLibrary>? book = await libraryRepo.GetLibraryItemAsync(
                id,
                userId,
                ct
            );
            return book?.Item1.ToDto(book.Item2);
        }

        /// <summary>
        /// Maps and saves an entry in the authenticated user's library.
        /// </summary>
        public async Task AddToLibraryAsync(
            ClaimsPrincipal claims,
            BookLibraryDataDto itemDto,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            await libraryRepo.AddToLibraryAsync(
                itemDto.NodeFromDto(),
                itemDto.RelFromDto(),
                userId,
                ct
            );
        }

        /// <summary>
        /// Removes an owned entry and then deletes MongoDB sessions for that provider book ID.
        /// </summary>
        public async Task RemoveFromLibraryAsync(
            ClaimsPrincipal claims,
            string id,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);

            await ReadingWorkflow.SerializeAsync(userId, async () =>
            {
                if (await libraryRepo.GetLibraryItemAsync(id, userId, ct) == null)
                    return;
                await libraryRepo.RemoveFromLibraryAsync(id, userId, ct);
                await readingSessionService.DeleteAllBookSessionsAsync(ct, claims, id);
                await workflow.ClearAsync(userId, id, ct);
            }, ct);
        }

        /// <summary>
        /// Removes all entries and reading sessions belonging to the authenticated user.
        /// </summary>
        public async Task RemoveAllFromUserLibraryAsync(
            ClaimsPrincipal claims,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            await ReadingWorkflow.SerializeAsync(userId, async () =>
            {
                await libraryRepo.RemoveAllFromUserLibraryAsync(userId, ct);
                await readingSessionService.DeleteAllUserSessionsAsync(ct, claims);
                await workflow.ClearAsync(userId, null, ct);
            }, ct);
        }

        /// <summary>
        /// Marks the entry as hidden and retains its reading sessions.
        /// </summary>
        public async Task HideFromLibraryAsync(
            ClaimsPrincipal claims,
            string id,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            await libraryRepo.HideFromLibraryAsync(id, userId, ct);
        }

        /// <summary>
        /// Restores visibility of the user's entry.
        /// </summary>
        public async Task ShowInLibraryAsync(
            ClaimsPrincipal claims,
            string id,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            await libraryRepo.ShowInLibraryAsync(id, userId, ct);
        }

        /// <summary>
        /// Updates the user's comment on an owned entry.
        /// </summary>
        public async Task UpdateCommentAsync(
            ClaimsPrincipal claims,
            string id,
            string comment,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            await libraryRepo.UpdateCommentAsync(id, userId, comment, ct);
        }

        /// <summary>
        /// Updates or clears the rating on an owned entry.
        /// </summary>
        public async Task UpdateRatingAsync(
            ClaimsPrincipal claims,
            string id,
            int? rating,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            await libraryRepo.UpdateRatingAsync(id, userId, rating, ct);
        }

        /// <summary>
        /// Loads reading data of specified book for a user
        /// </summary>
        public async Task<HasInLibrary?> GetUserDataForBookId(
            ClaimsPrincipal claims,
            string id,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            HasInLibrary? userData = await libraryRepo.GetUserDataByBookIdAsync(id, userId, ct);
            return userData;
        }

        /// <summary>
        /// Loads reading data of specified books for a user
        /// </summary>
        public async Task<Dictionary<string, HasInLibrary>> GetUserDataForBookIds(
            ClaimsPrincipal claims,
            List<string> ids,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            List<Tuple<string, HasInLibrary>> userData =
                await libraryRepo.GetUserDataByBookIdsAsync(ids, userId, ct);
            return userData.ToDictionary((book) => book.Item1, (book) => book.Item2);
        }
    }
}
