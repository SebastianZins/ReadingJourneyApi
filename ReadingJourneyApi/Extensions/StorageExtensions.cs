using Neo4j.Driver;
public static class StorageExtensions
{
    public static string Need(this IConfiguration cfg, string key)
    {
        return !string.IsNullOrWhiteSpace(cfg[key]) ? cfg[key]! : throw new InvalidOperationException($"Missing {key.Replace(":", "__")}");
    }

    public static void AddStorage(this IServiceCollection services, IConfiguration cfg)
    {
        services.AddOptions<MongoOptions>().Bind(cfg.GetSection("Mongo")).Validate(o =>
        o.Port is > 0 and <= 65535 && !new[] { o.Host, o.Database, o.AuthSource, o.Username, o.Password }.Any(string.IsNullOrWhiteSpace), "Check Mongo__Username, Mongo__Password and Mongo settings.");
        services.AddOptions<MemgraphOptions>().Bind(cfg.GetSection("Memgraph")).Validate(o =>
        Uri.TryCreate(o.BoltUri, UriKind.Absolute, out _) && !string.IsNullOrWhiteSpace(o.Username) && !string.IsNullOrWhiteSpace(o.Password), "Check Memgraph__Username, Memgraph__Password and BoltUri.");
        services.AddSingleton<IMongoClient>(sp =>
        {
            MongoOptions o = sp.GetRequiredService<IOptions<MongoOptions>>().Value;
            return new MongoClient(new MongoClientSettings
            {
                Server = new(o.Host, o.Port),
                Credential = MongoCredential.CreateCredential(o.AuthSource, o.Username, o.Password),
                UseTls = o.Tls,
                ServerSelectionTimeout = TimeSpan.FromSeconds(5)
            });
        });
        services.AddSingleton<IMongoDatabase>(sp => sp.GetRequiredService<IMongoClient>().GetDatabase(sp.GetRequiredService<IOptions<MongoOptions>>().Value.Database));
        services.AddSingleton<IDriver>(sp =>
        {
            MemgraphOptions o = sp.GetRequiredService<IOptions<MemgraphOptions>>().Value;
            return GraphDatabase.Driver(o.BoltUri, AuthTokens.Basic(o.Username, o.Password));
        });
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
