using System.Reflection;
using Microsoft.Extensions.Logging.Abstractions;
using Neo4j.Driver;
using ReadingJourneyApi.Database.Memgraph;
using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Repositories.Memgraph;
using Xunit;

namespace ReadingJourneyApi.Tests;

public sealed class MemgraphContextTests
{
    private static readonly GraphCommand Write = new("CREATE (:Example)", [], true);

    [Fact]
    public async Task IndependentWritesRunConcurrently()
    {
        TaskCompletionSource release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        DriverStub stub = new() { BeforeRun = _ => release.Task };
        MemgraphContext context = stub.Context();

        Task<List<int>> first = context.Run(Write, _ => 1, default);
        Task<List<int>> second = context.Run(Write, _ => 2, default);
        release.SetResult();

        await Task.WhenAll(first, second);
        Assert.Equal(2, stub.Peak);
        Assert.Equal(2, stub.Commits);
    }

    [Fact]
    public async Task ConflictRollsBackBeforeRetryingInANewSession()
    {
        DriverStub stub = new()
        {
            BeforeRun = attempt => attempt == 1
                ? throw new ClientException("Cannot resolve conflicting transactions.")
                : Task.CompletedTask,
        };

        await stub.Context().Run(Write, _ => 1, default);

        Assert.Equal(2, stub.Sessions);
        Assert.Equal(1, stub.Rollbacks);
        Assert.Equal(1, stub.Commits);
        Assert.Equal(1, stub.Peak);
    }

    [Fact]
    public async Task SerializationRejectionAtCommitCanBeRetried()
    {
        DriverStub stub = new()
        {
            Commit = attempt => attempt == 1
                ? throw new ClientException("Unable to commit due to serialization error.")
                : Task.CompletedTask,
        };

        await stub.Context().Run(Write, _ => 1, default);

        Assert.Equal(2, stub.Commits);
        Assert.Equal(2, stub.Sessions);
    }

    [Fact]
    public async Task AmbiguousCommitIsNeverReplayed()
    {
        DriverStub stub = new()
        {
            Commit = _ => throw new TransientException("Neo.TransientError.General.UnknownError", "Disconnected"),
        };

        await Assert.ThrowsAsync<TransientException>(() => stub.Context().Run(Write, _ => 1, default));
        Assert.Equal(1, stub.Commits);
        Assert.Equal(1, stub.Sessions);
    }

    [Fact]
    public async Task PersistentConflictsAreBounded()
    {
        DriverStub stub = new()
        {
            BeforeRun = _ => throw new TransientException("Neo.TransientError.Transaction.Conflict", "Conflict"),
        };

        await Assert.ThrowsAsync<GraphConflictException>(() => stub.Context().Run(Write, _ => 1, default));
        Assert.Equal(3, stub.Sessions);
        Assert.Equal(3, stub.Rollbacks);
        Assert.Equal(0, stub.Commits);
    }

    [Fact]
    public async Task CancellationRollsBackWithoutRetry()
    {
        using CancellationTokenSource cancellation = new();
        DriverStub stub = new() { BeforeRun = _ => cancellation.CancelAsync() };
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            stub.Context().Run(Write, _ => 1, cancellation.Token)
        );
        Assert.Equal(1, stub.Sessions);
        Assert.Equal(1, stub.Rollbacks);
        Assert.Equal(0, stub.Commits);
    }

    [Theory]
    [InlineData("LibraryItem(bookId)", 2)]
    [InlineData("LibraryItem(id)", 1)]
    [InlineData("User(mail)", 1)]
    public async Task OnlyABookIdRaceRepeatsTheLibraryMerge(string constraint, int attempts)
    {
        DriverStub stub = new()
        {
            Commit = _ => throw new ClientException(
                $"Unable to commit due to unique constraint violation on :{constraint}"
            ),
        };
        LibraryRepository repository = new(stub.Context());
        await Assert.ThrowsAsync<ClientException>(() =>
            repository.AddToLibraryAsync(new() { BookId = "edition" }, new(), Guid.NewGuid(), default)
        );
        Assert.Equal(attempts, stub.Sessions);
    }

    // Exercise the real executor and Neo4j result extensions without opening a Bolt connection.
    private sealed class DriverStub
    {
        private int active;
        public int Sessions { get; private set; }
        public int Rollbacks { get; private set; }
        public int Commits { get; private set; }
        public int Peak { get; private set; }
        public Func<int, Task> BeforeRun { get; init; } = _ => Task.CompletedTask;
        public Func<int, Task> Commit { get; init; } = _ => Task.CompletedTask;

        public MemgraphContext Context() =>
            new(Proxy.For<IDriver>(Handle), NullLogger<MemgraphContext>.Instance);

        private object Handle(string method)
        {
            switch (method)
            {
                case "AsyncSession":
                    Sessions++;
                    return Proxy.For<IAsyncSession>(Handle);
                case "BeginTransactionAsync":
                    return Task.FromResult(Proxy.For<IAsyncTransaction>(Handle));
                case "RunAsync":
                    return Run();
                case "CommitAsync":
                    return Commit(++Commits);
                case "RollbackAsync":
                    Rollbacks++;
                    return Task.CompletedTask;
                case "DisposeAsync":
                    return ValueTask.CompletedTask;
                case "GetAsyncEnumerator":
                    return AsyncEnumerable.Empty<IRecord>().GetAsyncEnumerator();
                case "FetchAsync":
                    return Task.FromResult(false);
                default:
                    throw new NotSupportedException(method);
            }
        }

        private async Task<IResultCursor> Run()
        {
            Peak = Math.Max(Peak, ++active);
            try
            {
                await BeforeRun(Sessions);
                return Proxy.For<IResultCursor>(Handle);
            }
            finally
            {
                active--;
            }
        }
    }

    public class Proxy : DispatchProxy
    {
        private Func<string, object> handler = null!;

        public static T For<T>(Func<string, object> handler) where T : class
        {
            T proxy = Create<T, Proxy>();
            ((Proxy)(object)proxy).handler = handler;
            return proxy;
        }

        protected override object Invoke(MethodInfo? method, object?[]? args) =>
            handler(method!.Name);
    }
}
