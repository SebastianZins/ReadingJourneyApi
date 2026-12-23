using ReadingJourneyApi.Helpers;

namespace ReadingJourneyApi;

public partial class Program
{
    public static async Task Main(string[] args)
    {
        using ILoggerFactory startupLogs = LoggerFactory.Create(logging => logging.AddConsole().AddDebug());
        try
        {
            WebApplicationBuilder builder = WebApplication.CreateBuilder(args);
            Startup startup = new(builder.Configuration, builder.Environment);
            builder.WebHost.ConfigureKestrel(o => { o.AddServerHeader = false; o.Limits.MaxRequestBodySize = 65536; });
            startup.ConfigureServices(builder.Services);
            WebApplication app = builder.Build();
            if (await startup.ConfigureAsync(app, args))
            {
                await app.RunAsync();
            }
        }
        catch (Exception ex) when (ex is not HostAbortedException)
        {
            startupLogs.CreateLogger("Startup").LogCritical("API startup or host failure\n{StackTrace}", ErrorLog.Stack(ex));
            throw;
        }
    }
}
