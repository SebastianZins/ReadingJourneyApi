using ReadingJourneyApi.Models.Memgraph.Nodes;

namespace ReadingJourneyApi.Interfaces.Repositories;

public interface IUserRepository : IGraphRepository<User>
{
    Task<User?> ByMail(string mail, CancellationToken ct);
    Task Check(CancellationToken ct);
}
