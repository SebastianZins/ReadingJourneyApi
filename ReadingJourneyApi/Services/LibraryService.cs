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
            List<LibraryItem> books = await libraryRepo.GetLibraryItemsAsync(
                ct,
                userId,
                requestData.orderAscending,
                requestData.orderBy,
                requestData.skip,
                requestData.limit,
                requestData.search
            );
            return books.Select(b => b.ToDto()).ToList();
        }

        /// <summary>Lists the user's library entries matching internal IDs. Missing IDs are treated as an empty filter list.</summary>
        public async Task<List<LibraryItemDto>> GetLibraryItemsByIdsAsync(
            ClaimsPrincipal claims,
            CancellationToken ct,
            GetLibraryItemsQueryDto requestData
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            List<LibraryItem> books = await libraryRepo.GetLibraryItemsByIdsAsync(
                ct,
                requestData.ids ?? [],
                userId,
                requestData.orderAscending,
                requestData.orderBy,
                requestData.skip,
                requestData.limit,
                requestData.search
            );
            return books.Select(b => b.ToDto()).ToList();
        }

        /// <summary>Lists the user's library entries matching provider book IDs. Missing IDs are treated as an empty filter list.</summary>
        public async Task<List<LibraryItemDto>> GetLibraryItemsByBookIdsAsync(
            ClaimsPrincipal claims,
            CancellationToken ct,
            GetLibraryItemsQueryDto requestData
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            List<LibraryItem> books = await libraryRepo.GetLibraryItemsByBookIdsAsync(
                requestData.bookIds ?? [],
                userId,
                ct,
                requestData.orderAscending,
                requestData.orderBy,
                requestData.skip,
                requestData.limit,
                requestData.search
            );
            return books.Select(b => b.ToDto()).ToList();
        }

        /// <summary>Returns the user's entry by internal ID, or null.</summary>
        public async Task<LibraryItemDto?> GetLibraryItemByIdAsync(
            ClaimsPrincipal claims,
            Guid id,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            LibraryItem? book = await libraryRepo.GetLibraryItemByIdAsync(id, userId, ct);
            return book?.ToDto();
        }

        /// <summary>Returns the user's entry by provider ID, or null.</summary>
        public async Task<LibraryItemDto?> GetLibraryItemByBookIdAsync(
            ClaimsPrincipal claims,
            string bookId,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            LibraryItem? book = await libraryRepo.GetLibraryItemByBookIdAsync(bookId, userId, ct);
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
        public async Task RemoveFromLibraryByIdAsync(
            ClaimsPrincipal claims,
            Guid id,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);

            LibraryItem? book = await libraryRepo.GetLibraryItemByIdAsync(id, userId, ct);

            if (book != null)
            {
                await libraryRepo.RemoveFromLibraryByIdAsync(id, userId, ct);

                await readingSessionService.DeleteAllBookSessionsAsync(ct, claims, book.Id);
            }
        }

        /// <summary>Resolves the user's provider ID to an internal item ID, removes the entry and deletes its sessions.</summary>
        public async Task RemoveFromLibraryByBookIdAsync(
            ClaimsPrincipal claims,
            string bookId,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);

            LibraryItem? book = await libraryRepo.GetLibraryItemByBookIdAsync(bookId, userId, ct);

            if (book != null)
            {
                await libraryRepo.RemoveFromLibraryByBookIdAsync(bookId, userId, ct);

                await readingSessionService.DeleteAllBookSessionsAsync(ct, claims, book.Id);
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
            Guid id,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            await libraryRepo.HideFromLibraryAsync(id, userId, ct);
        }

        /// <summary>Restores visibility of the user's entry.</summary>
        public async Task ShowInLibraryAsync(ClaimsPrincipal claims, Guid id, CancellationToken ct)
        {
            Guid userId = UserHelper.GetUserId(claims);
            await libraryRepo.ShowInLibraryAsync(id, userId, ct);
        }

        /// <summary>Updates the user's comment on an owned entry.</summary>
        public async Task UpdateCommentAsync(
            ClaimsPrincipal claims,
            Guid id,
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
            Guid id,
            int? rating,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            await libraryRepo.UpdateRatingAsync(id, userId, rating, ct);
        }
    }
}
