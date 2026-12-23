using System.Linq.Expressions;
using ReadingJourneyApi.Database.MongoDB;
using ReadingJourneyApi.Helpers;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.Base;

namespace ReadingJourneyApi.Repositories.Base;

public abstract class MongoRepository<T>(MongoContext context, string name, TimeProvider clock)
    : IMongoRepository<T>
    where T : MongoEntity
{
    protected readonly IMongoCollection<T> Data = context.Collection<T>(name);
    protected long Now => clock.At();

    protected async Task<T?> One(Expression<Func<T, bool>> filter, CancellationToken ct)
    {
        return await Data.Find(filter).FirstOrDefaultAsync(ct);
    }

    protected async Task<long> DeleteMany(Expression<Func<T, bool>> filter, CancellationToken ct)
    {
        return (await Data.DeleteManyAsync(filter, ct)).DeletedCount;
    }

    protected async Task<T?> Change(
        Expression<Func<T, bool>> filter,
        UpdateDefinition<T> update,
        CancellationToken ct
    )
    {
        return await Data.FindOneAndUpdateAsync(
            filter,
            update.Set(x => x.UpdatedAt, Now),
            new FindOneAndUpdateOptions<T> { ReturnDocument = ReturnDocument.After },
            ct
        );
    }

    protected async Task<T?> Take(Expression<Func<T, bool>> filter, CancellationToken ct)
    {
        return await Data.FindOneAndDeleteAsync(filter, cancellationToken: ct);
    }

    /// <summary>Reads a page of matching documents ordered by ID.</summary>
    protected async Task<List<T>> Page(
        Expression<Func<T, bool>> filter,
        int skip,
        int limit,
        CancellationToken ct
    )
    {
        return await Data.Find(filter)
            .SortBy(x => x.Id)
            .Skip(skip)
            .Limit(Math.Clamp(limit, 1, 100))
            .ToListAsync(ct);
    }

    /// <summary>Reads a page of matching documents ordered by ID.</summary>
    protected async Task<List<T>> PageSorted(
        Expression<Func<T, bool>> filter,
        int skip,
        int limit,
        string sortBy,
        bool sortAscending,
        CancellationToken ct
    )
    {
        SortDefinition<T> sort;
        if (sortAscending)
        {
            sort = Builders<T>.Sort.Ascending(sortBy);
        }
        else
        {
            sort = Builders<T>.Sort.Descending(sortBy);
        }

        return await Data.Find(filter)
            .Sort(sort)
            .Skip(skip)
            .Limit(Math.Clamp(limit, 1, 100))
            .ToListAsync(ct);
    }

    /// <summary>Finds a document by its internal ID.</summary>
    public async Task<T?> GetByIdAsync(Guid id, CancellationToken ct)
    {
        return await One(x => x.Id == id, ct);
    }

    /// <summary>Checks whether the given document ID exists.</summary>
    public async Task<bool> ExistsAsync(Guid id, CancellationToken ct)
    {
        return await Data.Find(x => x.Id == id).AnyAsync(ct);
    }

    /// <summary>Counts the documents in the collection.</summary>
    public async Task<long> CountAsync(CancellationToken ct)
    {
        return await Data.CountDocumentsAsync(FilterDefinition<T>.Empty, cancellationToken: ct);
    }

    /// <summary>Stamps and inserts a new document.</summary>
    public async Task CreateAsync(T item, CancellationToken ct)
    {
        item.CreatedAt = item.UpdatedAt = Now;
        await Data.InsertOneAsync(item, cancellationToken: ct);
    }

    public async Task<bool> UpdateAsync(T item, CancellationToken ct)
    {
        long original = item.UpdatedAt;
        item.UpdatedAt = Math.Max(Now, original + 1);
        return (
                await Data.ReplaceOneAsync(
                    x => x.Id == item.Id && x.UpdatedAt == original,
                    item,
                    cancellationToken: ct
                )
            ).MatchedCount == 1;
    }

    public async Task<bool> DeleteAsync(Guid id, CancellationToken ct)
    {
        return (await Data.DeleteOneAsync(x => x.Id == id, ct)).DeletedCount == 1;
    }
}
