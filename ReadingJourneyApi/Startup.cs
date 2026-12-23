using ReadingJourneyApi.Database.MongoDB;
using ReadingJourneyApi.Extensions;
using ReadingJourneyApi.Interfaces.Database;
using ReadingJourneyApi.Services;

namespace ReadingJourneyApi;

public sealed class Startup(IConfiguration config, IWebHostEnvironment environment)
{
    public void ConfigureServices(IServiceCollection services)
    {
        services.AddControllers();
        services.AddApiVersioning(o => { o.ReportApiVersions = true; o.ApiVersionReader = new UrlSegmentApiVersionReader(); }).AddMvc();
        services.AddStorage(config);
        services.AddApplication(config);
        services.AddSecurity(config, environment.IsDevelopment());
    }

    public async Task<bool> ConfigureAsync(WebApplication app, string[] args)
    {
        await using AsyncServiceScope scope = app.Services.CreateAsyncScope();
        IServiceProvider services = scope.ServiceProvider;
        services.GetRequiredService<SymmetricSecurityKey>();
        await services.GetRequiredService<IGraphInitializer>().Initialize(default);
        await services.GetRequiredService<MongoInitializer>().Initialize(default);
        if (args.Contains("--create-user"))
        {
            await services.GetRequiredService<UserService>().Create(config.Need("Account:Name"), config.Need("Account:Mail"), config.Need("Account:Password"), config["Account:TotpSecret"]);
            return false;
        }
        app.UseSecurity(environment.IsDevelopment());
        app.MapControllers();
        return true;
    }
}
