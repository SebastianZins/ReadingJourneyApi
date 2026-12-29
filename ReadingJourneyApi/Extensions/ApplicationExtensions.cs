using ReadingJourneyApi.Configuration;
using ReadingJourneyApi.Interfaces.Services;
using ReadingJourneyApi.Models.MongoDB;
using ReadingJourneyApi.Services;
using ReadingJourneyApi.Validators;
using SessionOptions = ReadingJourneyApi.Configuration.SessionOptions;

namespace ReadingJourneyApi.Extensions;

public static class ApplicationExtensions
{
    public static void AddApplication(this IServiceCollection services, IConfiguration config)
    {
        services.AddSingleton(TimeProvider.System);
        services.AddSingleton<IPasswordHasher<Credential>, PasswordHasher<Credential>>();
        services.Configure<PasswordHasherOptions>(o => o.IterationCount = 220000);
        services
            .AddOptions<PasswordPolicy>()
            .Bind(config.GetSection("Password"))
            .Validate(o =>
                o.HistoryCount is >= 0 and <= 50
                && o.MinimumLength >= 8
                && o.MaximumLength >= o.MinimumLength
                && o.MaximumLength <= 1024
            )
            .ValidateOnStart();
        services
            .AddOptions<MfaOptions>()
            .Bind(config.GetSection("Mfa"))
            .Validate(o => o.MaxAttempts is > 0 and <= 20 && o.ChallengeMinutes is > 0 and <= 30)
            .ValidateOnStart();
        services
            .AddOptions<SessionOptions>()
            .Bind(config.GetSection("Session"))
            .Validate(o =>
                o.AccessMinutes > 0
                && o.IdleMinutes >= o.AccessMinutes
                && o.MaximumHours > 0
                && o.RememberIdleDays > 0
                && o.RememberMaximumDays >= o.RememberIdleDays
            )
            .ValidateOnStart();
        services.AddScoped<PasswordValidator>();
        services.AddScoped<UserService>();
        services.AddScoped<CredentialService>();
        services.AddScoped<SessionService>();
        services.AddScoped<TokenService>();
        services.AddScoped<MfaService>();
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<GoogleBooksService>();
        services.AddScoped<ReadingSessionService>();
        services.AddScoped<ReadingWorkflow>();
        services.AddScoped<ReadingStatistics>();
        services.AddScoped<LibraryService>();
    }
}
