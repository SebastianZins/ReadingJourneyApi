using System.Security.Claims;
using ReadingJourneyApi.DTOs.V1.Library;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Mappings;
using ReadingJourneyApi.Models.Memgraph.Nodes;
using ReadingJourneyApi.Utils;

namespace ReadingJourneyApi.Services
{
    public class LibraryService(ILibraryRepository libraryRepo)
    {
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

        public async Task RemoveFromLibraryByIdAsync(
            ClaimsPrincipal claims,
            Guid id,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            await libraryRepo.RemoveFromLibraryByIdAsync(id, userId, ct);
        }

        public async Task RemoveFromLibraryByBookIdAsync(
            ClaimsPrincipal claims,
            string bookId,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            await libraryRepo.RemoveFromLibraryByBookIdAsync(bookId, userId, ct);
        }

        public async Task RemoveAllFromUserLibraryAsync(
            ClaimsPrincipal claims,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            await libraryRepo.RemoveAllFromUserLibraryAsync(userId, ct);
        }

        public async Task HideFromLibraryAsync(
            ClaimsPrincipal claims,
            Guid id,
            CancellationToken ct
        )
        {
            Guid userId = UserHelper.GetUserId(claims);
            await libraryRepo.HideFromLibraryAsync(id, userId, ct);
        }

        public async Task ShowInLibraryAsync(ClaimsPrincipal claims, Guid id, CancellationToken ct)
        {
            Guid userId = UserHelper.GetUserId(claims);
            await libraryRepo.ShowInLibraryAsync(id, userId, ct);
        }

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
