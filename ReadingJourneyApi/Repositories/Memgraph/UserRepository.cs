using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Models.Memgraph.Nodes;
using ReadingJourneyApi.Repositories.Base;

namespace ReadingJourneyApi.Repositories.Memgraph;

public sealed class UserRepository(IGraphExecutor db, TimeProvider clock)
    : MemgraphRepository<User>(db, clock),
        IUserRepository
{
    /// <summary>Finds the graph user with the given email address.</summary>
    public async Task<User?> ByMail(string mail, CancellationToken ct)
    {
        return await Client.Match<User>("u").Where(u => u.Mail == mail).Return().SingleOrDefaultAsync(ct);
    }

    public async Task Check(CancellationToken ct)
    {
        await Executor.Run(new("RETURN 1", [], [new("Health")]), _ => true, ct);
    }
}
