using Mongo2Go;
using MongoDB.Driver;

namespace ReadingJourneyApi.Tests;

public sealed class MongoTestFixture : IDisposable
{
    private readonly MongoDbRunner runner = MongoDbRunner.Start();

    public IMongoDatabase CreateDatabase()
    {
        return new MongoClient(runner.ConnectionString)
            .GetDatabase("test_" + Guid.NewGuid().ToString("N"));
    }

    public void Dispose() => runner.Dispose();
}
