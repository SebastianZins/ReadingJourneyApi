using System.Security.Claims;
using ReadingJourneyApi.DTOs.V1.Library;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Mappings;
using ReadingJourneyApi.Models.Memgraph.Nodes;
using ReadingJourneyApi.Utils;

namespace ReadingJourneyApi.Services
{
    public class LibraryService(
        ILibraryRepository libraryRepo,
        ReadingSessionService readingSessionService
    )
    {
        /// <summary>Lists and maps the authenticated user's library entries with optional search and paging.</summary>
        public async Task<List<LibraryItemDto>> GetLibraryItemsAsync(
            ClaimsPrincipal claims,
            CancellationToken ct,
            GetLibraryItemsQueryDto requestData
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            List<LibraryItem> books = new List<LibraryItem>();
            if (requestData.ids != null)
            {
                books = await libraryRepo.GetLibraryItemsByIdsAsync(
                    ct,
                    requestData.ids,
                    userId,
                    requestData.orderAscending,
                    requestData.orderBy,
                    requestData.skip,
                    requestData.limit,
                    requestData.search
                );
            }
            else
            {
                books = await libraryRepo.GetLibraryItemsAsync(
                    ct,
                    userId,
                    requestData.orderAscending,
                    requestData.orderBy,
                    requestData.skip,
                    requestData.limit,
                    requestData.search
                );
            }
            return books.Select(b => b.ToDto()).ToList();
        }

        /// <summary>Returns the user's entry by provider ID, or null.</summary>
        public async Task<LibraryItemDto?> GetLibraryItemAsync(
            ClaimsPrincipal claims,
            string id,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            LibraryItem? book = await libraryRepo.GetLibraryItemAsync(id, userId, ct);
            return book?.ToDto();
        }

        /// <summary>Maps and saves an entry in the authenticated user's library.</summary>
        public async Task AddToLibraryAsync(
            ClaimsPrincipal claims,
            LibraryItemDto itemDto,
            CancellationToken ct
        )
        {
            LibraryItem item = itemDto.FromDto();

            Guid userId = UserHelper.GetUserId(claims);
            await libraryRepo.AddToLibraryAsync(item, userId, ct);
        }

        /// <summary>Removes an owned entry and then deletes MongoDB sessions for that internal item ID.</summary>
        public async Task RemoveFromLibraryAsync(
            ClaimsPrincipal claims,
            string id,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);

            LibraryItem? book = await libraryRepo.GetLibraryItemAsync(id, userId, ct);

            if (book != null)
            {
                await libraryRepo.RemoveFromLibraryAsync(id, userId, ct);

                await readingSessionService.DeleteAllBookSessionsAsync(ct, claims, book.BookId);
            }
        }

        /// <summary>Removes all entries and reading sessions belonging to the authenticated user.</summary>
        public async Task RemoveAllFromUserLibraryAsync(
            ClaimsPrincipal claims,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            await libraryRepo.RemoveAllFromUserLibraryAsync(userId, ct);
            await readingSessionService.DeleteAllUserSessionsAsync(ct, claims);
        }

        /// <summary>Marks the entry as hidden and retains its reading sessions.</summary>
        public async Task HideFromLibraryAsync(
            ClaimsPrincipal claims,
            string id,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            await libraryRepo.HideFromLibraryAsync(id, userId, ct);
        }

        /// <summary>Restores visibility of the user's entry.</summary>
        public async Task ShowInLibraryAsync(
            ClaimsPrincipal claims,
            string id,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            await libraryRepo.ShowInLibraryAsync(id, userId, ct);
        }

        /// <summary>Updates the user's comment on an owned entry.</summary>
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

        /// <summary>Updates or clears the rating on an owned entry.</summary>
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
    }
}
