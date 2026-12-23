using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.Memgraph.Nodes;

namespace ReadingJourneyApi.Tests;

sealed class TestGraph : IUserRepository, IGraphInitializer
{
    readonly Dictionary<Guid, User> nodes = [];

    public Task Initialize(CancellationToken ct) => Task.CompletedTask;

    public Task Check(CancellationToken ct) => Task.CompletedTask;

    public Task Create(User user, CancellationToken ct)
    {
        nodes.Add(user.Id, user);
        return Task.CompletedTask;
    }

    public Task<User?> ById(Guid id, CancellationToken ct) =>
        Task.FromResult(nodes.GetValueOrDefault(id));

    public Task<User?> ByMail(string mail, CancellationToken ct) =>
        Task.FromResult(nodes.Values.SingleOrDefault(u => u.Mail == mail));

    public Task<bool> Delete(Guid id, CancellationToken ct) => Task.FromResult(nodes.Remove(id));

    public Task<bool> Update(User user, CancellationToken ct)
    {
        nodes[user.Id] = user;
        return Task.FromResult(true);
    }
}
