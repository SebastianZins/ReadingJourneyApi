using Neo4j.Driver;
using ReadingJourneyApi.Configuration;
using ReadingJourneyApi.Database.Memgraph;
using ReadingJourneyApi.Database.MongoDB;
using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Interfaces.Repositories;
using ReadingJourneyApi.Repositories.Google;
using ReadingJourneyApi.Repositories.Memgraph;
using ReadingJourneyApi.Repositories.MongoDB;

namespace ReadingJourneyApi.Extensions;

public static class StorageExtensions
{
    public static string Need(this IConfiguration config, string key)
    {
        return !string.IsNullOrWhiteSpace(config[key])
            ? config[key]!
            : throw new InvalidOperationException($"Missing {key.Replace(":", "__")}");
    }

    /// <summary>Registers database clients, initializers and scoped repositories.</summary>
    public static void AddStorage(this IServiceCollection services, IConfiguration config)
    {
        // mongo initializer and context
        IConfigurationSection mongoConfigSection = config.GetSection("Mongo");
        OptionsBuilder<MongoOptions> mongoOptions = services
            .AddOptions<MongoOptions>()
            .Bind(mongoConfigSection);
        mongoOptions.Validate(
            o =>
                !new[] { o.Host, o.Database, o.AuthSource, o.Username, o.Password }.Any(
                    string.IsNullOrWhiteSpace
                ),
            "Check Mongo__Username, Mongo__Password and Mongo settings."
        );

        services.AddSingleton<IMongoClient>(sp =>
        {
            MongoOptions o = sp.GetRequiredService<IOptions<MongoOptions>>().Value;
            return new MongoClient(
                new MongoClientSettings
                {
                    Server = new(o.Host, o.Port),
                    Credential = MongoCredential.CreateCredential(
                        o.AuthSource,
                        o.Username,
                        o.Password
                    ),
                    UseTls = o.Tls,
                    ServerSelectionTimeout = TimeSpan.FromSeconds(5),
                }
            );
        });
        services.AddSingleton<IMongoDatabase>(sp =>
            sp.GetRequiredService<IMongoClient>()
                .GetDatabase(sp.GetRequiredService<IOptions<MongoOptions>>().Value.Database)
        );
        services.AddSingleton<IDriver>(sp =>
        {
            MemgraphOptions o = sp.GetRequiredService<IOptions<MemgraphOptions>>().Value;
            return GraphDatabase.Driver(o.BoltUri, AuthTokens.Basic(o.Username, o.Password));
        });
        services.AddSingleton<MongoContext>();
        services.AddSingleton<MongoInitializer>();

        // memgpraph initializer and context
        IConfigurationSection memgraphConfigSection = config.GetSection("Memgraph");
        OptionsBuilder<MemgraphOptions> memgraphOptions = services
            .AddOptions<MemgraphOptions>()
            .Bind(memgraphConfigSection);
        memgraphOptions.Validate(
            o =>
                Uri.TryCreate(o.BoltUri, UriKind.Absolute, out _)
                && !string.IsNullOrWhiteSpace(o.Username)
                && !string.IsNullOrWhiteSpace(o.Password),
            "Check Memgraph__Username, Memgraph__Password and BoltUri."
        );
        services.AddSingleton<IGraphInitializer, MemgraphInitializer>();
        services.AddSingleton<IGraphExecutor, MemgraphContext>();
        services.AddSingleton<GraphClient>();

        // google books service initialization
        IConfigurationSection googleBooksConfigSection = config.GetSection("GoogleBooksApi");
        OptionsBuilder<GoogleBooksApiOptions> googleBooksOptions = services
            .AddOptions<GoogleBooksApiOptions>()
            .Bind(googleBooksConfigSection);
        googleBooksOptions.Validate(
            o =>
                Uri.TryCreate(o.Url, UriKind.Absolute, out Uri? uri)
                && uri.Scheme == Uri.UriSchemeHttps
                && !string.IsNullOrWhiteSpace(o.Key),
            "Check GoogleBooksApi__Url and GoogleBooksApi__Key."
        );
        services
            .AddHttpClient<GoogleBooksApi>()
            .ConfigurePrimaryHttpMessageHandler(() =>
                new HttpClientHandler { AllowAutoRedirect = false }
            );

        // initialize repositories
        services.AddScoped<IUserRepository, UserRepository>();
        services.AddScoped<ILibraryRepository, LibraryRepository>();
        services.AddScoped<ISessionRepository, SessionRepository>();
        services.AddScoped<IMfaChallengeRepository, MfaChallengeRepository>();
        services.AddScoped<IMfaConfigRepository, MfaConfigRepository>();
        services.AddScoped<ICredentialRepository, CredentialRepository>();
        services.AddScoped<IUserSettingsRepository, UserSettingsRepository>();
        services.AddScoped<IReadingSessionRepository, ReadingSessionRepository>();
    }
}
