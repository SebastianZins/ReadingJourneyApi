using ReadingJourneyApi.Database.MongoDB;
using ReadingJourneyApi.DTOs.V1.User;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.MongoDB;

namespace ReadingJourneyApi.Repositories.MongoDB;

public sealed class UserSettingsRepository : IUserSettingsRepository
{
    private readonly IMongoCollection<UserSettings> _data;

    public UserSettingsRepository(MongoContext db)
    {
        _data = db.UserSettings;
    }

    /// <inheritdoc/>
    public Task Create(Guid userId, CancellationToken ct)
    {
        return _data.InsertOneAsync(new() { UserId = userId }, cancellationToken: ct);
    }

    /// <inheritdoc/>
    public Task Delete(Guid userId, CancellationToken ct)
    {
        return _data.DeleteOneAsync(x => x.UserId == userId, ct);
    }

    /// <inheritdoc/>
    public async Task<UserSettings> Get(Guid userId, CancellationToken ct)
    {
        return await _data.Find(x => x.UserId == userId).SingleOrDefaultAsync(ct)
            ?? new UserSettings { UserId = userId };
    }

    /// <inheritdoc/>
    public Task Update(Guid userId, UpdateUserSettingsDto changes, CancellationToken ct)
    {
        UserSettings defaults = new() { UserId = userId };
        UpdateDefinitionBuilder<UserSettings> update = Builders<UserSettings>.Update;
        UpdateDefinition<UserSettings> fields = update.Combine(
            changes.BookView is { } view
                ? update.Set(x => x.BookView, view)
                : update.SetOnInsert(x => x.BookView, defaults.BookView),
            changes.Theme is { } theme
                ? update.Set(x => x.Theme, theme)
                : update.SetOnInsert(x => x.Theme, defaults.Theme)
        );
        return _data.UpdateOneAsync(
            x => x.UserId == userId,
            fields,
            new UpdateOptions { IsUpsert = true },
            ct
        );
    }
}
