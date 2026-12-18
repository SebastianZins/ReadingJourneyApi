using var startupLogs = LoggerFactory.Create(logging => logging.AddConsole().AddDebug());
try
{
    var builder = WebApplication.CreateBuilder(args);
    var startup = new Startup(builder.Configuration, builder.Environment);
    builder.WebHost.ConfigureKestrel(o => { o.AddServerHeader = false; o.Limits.MaxRequestBodySize = 65536; });
    startup.ConfigureServices(builder.Services);
    var app = builder.Build();
    if (await startup.ConfigureAsync(app, args)) await app.RunAsync();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    startupLogs.CreateLogger("Startup").LogCritical("API startup or host failure\n{StackTrace}", ErrorLog.Stack(ex));
    throw;
}

public partial class Program { }
