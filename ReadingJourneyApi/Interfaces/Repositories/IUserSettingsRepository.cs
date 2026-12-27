using ReadingJourneyApi.Models.MongoDB;
using ReadingJourneyApi.DTOs.V1.User;

namespace ReadingJourneyApi.Interfaces.Repositories;

public interface IUserSettingsRepository
{
    Task Create(Guid userId, CancellationToken ct);
    Task Delete(Guid userId, CancellationToken ct);
    Task<UserSettings> Get(Guid userId, CancellationToken ct);
    Task Update(Guid userId, UpdateUserSettingsDto changes, CancellationToken ct);
}
