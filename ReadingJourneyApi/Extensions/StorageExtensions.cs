using Neo4j.Driver;
public static class StorageExtensions
{
    public static string Need(this IConfiguration cfg, string key) => !string.IsNullOrWhiteSpace(cfg[key]) ? cfg[key]! : throw new InvalidOperationException($"Missing {key.Replace(":", "__")}");
    public static void AddStorage(this IServiceCollection services, IConfiguration cfg)
    {
        services.AddSingleton<IMongoDatabase>(_ =>
       {
           var settings = new MongoClientSettings
           {
               Server = new(cfg.Need("Mongo:Host"), cfg.GetValue<int>("Mongo:Port")),
               Credential = MongoCredential.CreateCredential(cfg.Need("Mongo:AuthSource"), cfg.Need("Mongo:Username"), cfg.Need("Mongo:Password")),
               UseTls = cfg.GetValue<bool>("Mongo:Tls"),
               ServerSelectionTimeout = TimeSpan.FromSeconds(5)
           };
           return new MongoClient(settings).GetDatabase(cfg.Need("Mongo:Database"));
       });
        services.AddSingleton<IDriver>(_ => GraphDatabase.Driver(cfg.Need("Memgraph:BoltUri"), AuthTokens.Basic(cfg.Need("Memgraph:Username"), cfg.Need("Memgraph:Password"))));

        services.AddSingleton<MongoContext>();
        services.AddSingleton<MongoInitializer>();
        services.AddSingleton<IGraphInitializer, MemgraphInitializer>();
        services.AddSingleton<IObjectLockManager, ObjectLockManager>();
        services.AddSingleton<IGraphExecutor, MemgraphContext>();
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ISessionRepository, SessionRepository>();
        services.AddScoped<IMfaChallengeRepository, MfaChallengeRepository>();
        services.AddScoped<IMfaConfigRepository, MfaConfigRepository>();
        services.AddScoped<ICredentialRepository, CredentialRepository>();
    }
}
