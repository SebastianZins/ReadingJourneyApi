using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.HttpOverrides;
using ReadingJourneyApi.Helpers;
using ReadingJourneyApi.Middleware;
using ReadingJourneyApi.Services;

namespace ReadingJourneyApi.Extensions;

public static class SecurityExtensions
{
    public static void AddSecurity(this IServiceCollection services, IConfiguration cfg, bool local)
    {
        if (local)
        {
            services.AddCors(o =>
                o.AddDefaultPolicy(policy =>
                    policy
                        .WithOrigins("http://localhost:4200")
                        .AllowAnyMethod()
                        .WithHeaders("Content-Type", "X-RJ-XSRF-TOKEN")
                        .AllowCredentials()
                )
            );
        }
        services.AddProblemDetails(o =>
            o.CustomizeProblemDetails = c =>
            {
                c.ProblemDetails.Extensions.TryAdd("traceId", c.HttpContext.TraceIdentifier);
                c.ProblemDetails.Extensions.TryAdd(
                    "errorCode",
                    c.ProblemDetails.Status switch
                    {
                        401 => "UNAUTHORIZED",
                        403 => "FORBIDDEN",
                        429 => "RATE_LIMITED",
                        _ => "HTTP_" + c.ProblemDetails.Status,
                    }
                );
            }
        );
        services.AddDataProtection().SetApplicationName("ReadingJourneyApi");
        services.AddSingleton(_ =>
        {
            byte[] bytes = Convert.FromBase64String(cfg.Need("Auth:SigningKey"));
            return bytes.Length < 32
                ? throw new InvalidOperationException(
                    "Auth__SigningKey needs 32 random bytes or more"
                )
                : new SymmetricSecurityKey(bytes);
        });
        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services
            .AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<SymmetricSecurityKey>(
                (o, key) =>
                {
                    o.MapInboundClaims = false;
                    o.IncludeErrorDetails = false;
                    o.SaveToken = false;
                    o.TokenValidationParameters = new()
                    {
                        ValidIssuer = TokenService.Issuer,
                        ValidAudience = TokenService.Audience,
                        IssuerSigningKey = key,
                        ValidateIssuerSigningKey = true,
                        ValidateLifetime = true,
                        ValidateIssuer = true,
                        ValidateAudience = true,
                        ClockSkew = TimeSpan.Zero,
                        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    };
                    o.Events = new()
                    {
                        OnMessageReceived = context =>
                        {
                            context.Token = context.Request.Cookies[AuthCookies.Access];
                            if (string.IsNullOrEmpty(context.Token))
                            {
                                context.NoResult();
                            }

                            return Task.CompletedTask;
                        },
                        OnTokenValidated = Validate,
                        OnAuthenticationFailed = context =>
                        {
                            context
                                .HttpContext.RequestServices.GetRequiredService<ILoggerFactory>()
                                .CreateLogger("Authentication")
                                .LogWarning(
                                    "JWT validation failed [{TraceId}]\n{StackTrace}",
                                    context.HttpContext.TraceIdentifier,
                                    ErrorLog.Stack(context.Exception)
                                );
                            return Task.CompletedTask;
                        },
                    };
                }
            );
        services.AddAuthorization(o =>
            o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build()
        );
        services.AddAntiforgery(o =>
        {
            o.Cookie.Name = "RJ-CSRF";
            o.Cookie.HttpOnly = true;
            o.Cookie.SameSite = SameSiteMode.Strict;
            o.Cookie.Path = "/";
            o.Cookie.SecurePolicy = local
                ? CookieSecurePolicy.SameAsRequest
                : CookieSecurePolicy.Always;
            o.HeaderName = "X-RJ-XSRF-TOKEN";
            o.SuppressReadingTokenFromFormBody = true;
        });
        services.AddRateLimiter(o =>
        {
            o.RejectionStatusCode = 429;
            o.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(ctx =>
            {
                bool strict =
                    ctx.GetEndpoint()
                        ?.Metadata.GetMetadata<Microsoft.AspNetCore.Mvc.Controllers.ControllerActionDescriptor>()
                        ?.ActionName
                    is "Login"
                        or "Register"
                        or "Verify"
                        or "PrepareMfa"
                        or "ConfigureMfa"
                        or "Password";
                return RateLimitPartition.GetFixedWindowLimiter(
                    $"{ctx.Connection.RemoteIpAddress}:{strict}",
                    _ =>
                        new()
                        {
                            Window = TimeSpan.FromMinutes(1),
                            PermitLimit = strict ? 12 : 180,
                            QueueLimit = 0,
                        }
                );
            });
        });
    }

    private static async Task Validate(TokenValidatedContext context)
    {
        if (
            !Guid.TryParse(context.Principal?.FindFirst("sid")?.Value, out Guid sid)
            || !Guid.TryParse(context.Principal?.FindFirst("sub")?.Value, out Guid uid)
            || !await context
                .HttpContext.RequestServices.GetRequiredService<SessionService>()
                .Active(sid, uid, context.HttpContext.RequestAborted)
        )
        {
            context.Fail("Session expired");
        }
    }

    public static void UseSecurity(this WebApplication app, bool local)
    {
        if (app.Configuration["ReverseProxy:KnownProxy"] is { Length: > 0 } proxy)
        {
            var options = new ForwardedHeadersOptions
            {
                ForwardedHeaders =
                    ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto,
                ForwardLimit = 1,
            };
            options.KnownIPNetworks.Clear();
            options.KnownProxies.Clear();
            options.KnownProxies.Add(IPAddress.Parse(proxy));
            app.UseForwardedHeaders(options);
        }
        app.UseMiddleware<ExceptionMiddleware>();
        app.UseMiddleware<SecurityHeadersMiddleware>();
        app.UseStatusCodePages();
        if (!local)
        {
            app.UseHsts();
            app.Use(
                async (ctx, next) =>
                {
                    if (!ctx.Request.IsHttps)
                    {
                        ctx.Response.StatusCode = 400;
                        return;
                    }
                    await next();
                }
            );
        }
        app.UseRouting();
        if (local)
            app.UseCors();
        app.UseRateLimiter();

        app.UseMiddleware<XsrfMiddleware>();
        // A missing endpoint must not trigger the fallback authorization challenge.
        app.Use(
            async (ctx, next) =>
            {
                if (ctx.GetEndpoint() is null)
                {
                    ctx.Response.StatusCode = StatusCodes.Status404NotFound;
                    return;
                }
                await next();
            }
        );
        app.UseAuthentication();
        app.UseAuthorization();
    }
}
