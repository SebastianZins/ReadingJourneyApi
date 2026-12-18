var builder = WebApplication.CreateBuilder(args);
var startup = new Startup(builder.Configuration, builder.Environment);
builder.WebHost.ConfigureKestrel(o => { o.AddServerHeader = false; o.Limits.MaxRequestBodySize = 65536; });
startup.ConfigureServices(builder.Services);
var app = builder.Build();
if (await startup.ConfigureAsync(app, args)) await app.RunAsync();
public partial class Program { }
