using PermissionApp.WebApi;
using PermissionApp.WebApi.Authentication;
using Serilog;
using PermissionApp.Application;
using PermissionApp.Infrastructure;
using PermissionApp.Infrastructure.Persistence;
using PermissionApp.WebApi.ErrorHandling;
using PermissionApp.WebApi.Logging;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.EntityFrameworkCore;
using PermissionApp.WebApi.RateLimiting;

Log.Logger = new LoggerConfiguration()
    .WriteTo.Console()
    .CreateBootstrapLogger();

try
{
    var builder = WebApplication.CreateBuilder(args);

    // Singleton so the same LoggingLevelSwitch instances the Serilog pipeline is wired to
    // below are the exact ones LogLevelRefreshService mutates later - registered here (not
    // inside the UseSerilog callback) because that callback only gets an IServiceProvider,
    // not the IServiceCollection, so it can resolve already-registered singletons but can't
    // register new ones itself.
    builder.Services.AddSingleton<LogLevelSwitchRegistry>();

    builder.Host.UseSerilog((context, services, configuration) =>
    {
        var registry = services.GetRequiredService<LogLevelSwitchRegistry>();

        // Settings-table read happens here, before the Serilog pipeline (and therefore every
        // ILogger<T> in the app) exists at all. On a freshly-migrated database this table
        // genuinely won't exist yet the very first time this runs - any failure here (missing
        // table, DB unreachable, anything) must fall back to appsettings.json's levels rather
        // than stop the app from starting. Logging must never be the reason startup fails.
        //
        // Deliberately NOT resolving AppDbContext (or ILogLevelSettingsRepository) through the
        // DI container here: AddDbContext's options callback resolves
        // AuditableEntitySaveChangesInterceptor, which needs IHttpContextAccessor - and
        // resolving anything DI-wired to EF from inside this exact callback can trigger
        // Microsoft.Extensions.Logging's own lazy ILoggerFactory construction, which
        // re-invokes every registered logging configuration delegate, including this one -
        // infinite recursion (confirmed empirically, not theoretical). A throwaway,
        // DI-independent context sidesteps all of that; Phase 2's background service reads
        // the same table the normal way, since by then the host has fully finished building.
        try
        {
            var options = new DbContextOptionsBuilder<AppDbContext>()
                .UseNpgsql(context.Configuration.GetConnectionString("DefaultConnection"))
                .Options;
            using var dbContext = new AppDbContext(options);
            var rows = dbContext.LogLevelSettings.ToList();
            registry.Seed(rows, context.Configuration);
        }
        catch (Exception ex)
        {
            Log.Warning(ex, "Could not read LogLevelSettings at startup - falling back to appsettings.json levels");
            registry.Seed(Array.Empty<PermissionApp.Domain.Entities.LogLevelSetting>(), context.Configuration);
        }

        configuration
            .ReadFrom.Configuration(context.Configuration)
            .ReadFrom.Services(services)
            .MinimumLevel.ControlledBy(registry.Default)
            .Enrich.FromLogContext();

        foreach (var (module, levelSwitch) in registry.Modules)
        {
            configuration.MinimumLevel.Override(module, levelSwitch);
        }
    });

    builder.Services.AddExceptionHandler<GlobalExceptionHandler>();
    builder.Services.AddProblemDetails();

    builder.Services.AddOpenApi(options =>
    {
        // Shared instance - reused as both the Components entry AND the per-operation requirement
        // key below, so the JSON serializer can resolve it back to the "Bearer" name in both places.
        var bearerScheme = new Microsoft.OpenApi.OpenApiSecurityScheme
        {
            Type = Microsoft.OpenApi.SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            In = Microsoft.OpenApi.ParameterLocation.Header,
            Description = "Paste the access token returned by POST /api/v1/auth/login (without the word \"Bearer\")."
        };

        // Registers the "Bearer" security scheme so Swagger UI shows an Authorize button.
        options.AddDocumentTransformer((document, context, cancellationToken) =>
        {
            document.Components ??= new Microsoft.OpenApi.OpenApiComponents();
            document.Components.SecuritySchemes ??= new Dictionary<string, Microsoft.OpenApi.IOpenApiSecurityScheme>();
            document.Components.SecuritySchemes["Bearer"] = bearerScheme;
            return Task.CompletedTask;
        });

        // Adds the lock icon to any endpoint that has [Authorize] on it (every controller in this
        // app pairs [Authorize] at class level with [RequirePermission] per action, so checking for
        // IAuthorizeData metadata alone correctly catches every protected endpoint).
        options.AddOperationTransformer((operation, context, cancellationToken) =>
        {
            var requiresAuth = context.Description.ActionDescriptor.EndpointMetadata
                .OfType<Microsoft.AspNetCore.Authorization.IAuthorizeData>()
                .Any();

            if (requiresAuth)
            {
                operation.Security ??= new List<Microsoft.OpenApi.OpenApiSecurityRequirement>();
                operation.Security.Add(new Microsoft.OpenApi.OpenApiSecurityRequirement
                {
                    [new Microsoft.OpenApi.OpenApiSecuritySchemeReference("Bearer", context.Document)] = new List<string>()
                });
            }

            return Task.CompletedTask;
        });
    });

    builder.Services.AddControllers(MvcSetup.Configure);

    // Only the origins listed under Cors:AllowedOrigins may call the API from a browser.
    // In development the Vite dev server forwards /api to this app, so no origin is needed.
    var allowedOrigins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
    builder.Services.AddCors(options =>
    {
        options.AddPolicy(CorsPolicyName, policy =>
        {
            policy
                .WithOrigins(allowedOrigins)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials();
        });
    });

    // Behind nginx every request arrives from nginx itself. Take the real client IP and the
    // https scheme from the X-Forwarded-For / X-Forwarded-Proto headers nginx adds, so rate
    // limits are per visitor and HTTPS redirects don't loop. Only proxies on this machine
    // (loopback, the default) or listed under ForwardedHeaders:KnownProxies are trusted;
    // anyone else sending these headers is ignored.
    builder.Services.Configure<ForwardedHeadersOptions>(options =>
    {
        options.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
        options.ForwardLimit = 1;
        foreach (var proxy in builder.Configuration.GetSection("ForwardedHeaders:KnownProxies").Get<string[]>() ?? [])
        {
            options.KnownProxies.Add(System.Net.IPAddress.Parse(proxy));
        }
    });

    builder.Services.AddAuthRateLimiting(builder.Configuration);

    builder.Services.AddOptions<RefreshCookieSettings>()
        .Bind(builder.Configuration.GetSection(RefreshCookieSettings.SectionName))
        .Validate(s => s.Path.StartsWith('/'), "RefreshCookie:Path must start with /")
        .Validate(s => s.SecurePolicy is Microsoft.AspNetCore.Http.CookieSecurePolicy.Always or Microsoft.AspNetCore.Http.CookieSecurePolicy.SameAsRequest,
            "RefreshCookie:SecurePolicy must be Always or SameAsRequest")
        .ValidateOnStart();

    builder.Services.AddHttpContextAccessor();

    builder.Services.AddApplicationServices(builder.Configuration);
    builder.Services.AddInfrastructureServices(builder.Configuration);
    var storageRoot = PermissionApp.Infrastructure.Storage.StorageSetup.AddFileStorage(
        builder.Services, builder.Configuration, builder.Environment.ContentRootPath, builder.Environment.IsProduction());
    builder.Services.AddHostedService<LogLevelRefreshService>();
    // Sends queued emails (and any other outbox work) in the background, with retries
    builder.Services.AddHostedService<PermissionApp.WebApi.Outbox.OutboxWorker>();
    builder.Services.AddHostedService<PermissionApp.WebApi.Uploads.MerchantUploadSweeperWorker>();

    //default claims mapping disabled to avoid issues with claim types like "sub" being mapped to ClaimTypes.NameIdentifier
    System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler.DefaultMapInboundClaims = false;

    // Required settings: refuse to start while one is empty or still a placeholder, rather than
    // run with a fake issuer or fail later with a confusing database error. In production they
    // come from environment variables.
    static bool IsPlaceholder(string? value) =>
        string.IsNullOrWhiteSpace(value)
        || value.StartsWith("your_", StringComparison.OrdinalIgnoreCase)
        || value.Contains("REPLACE_", StringComparison.OrdinalIgnoreCase)
        || value.Contains("CHANGE_ME", StringComparison.OrdinalIgnoreCase);

    foreach (var key in new[] { "ConnectionStrings:DefaultConnection", "JwtSettings:Issuer", "JwtSettings:Audience", "JwtSettings:SecretKey", "AllowedHosts" })
    {
        if (IsPlaceholder(builder.Configuration[key]))
        {
            throw new InvalidOperationException(
                $"{key} is not set (or is still a placeholder). Set it in appsettings.Development.json or the {key.Replace(":", "__")} environment variable.");
        }
    }

    // HMAC-SHA256 needs a key of at least 256 bits; anything shorter is rejected up front.
    var jwtSecret = builder.Configuration["JwtSettings:SecretKey"];
    if (System.Text.Encoding.UTF8.GetByteCount(jwtSecret!) < 32)
    {
        throw new InvalidOperationException(
            "JwtSettings:SecretKey must be set to a random value of at least 32 characters (e.g. in appsettings.Development.json or the JwtSettings__SecretKey environment variable).");
    }

    // Authenticator secrets are encrypted with this key; refuse to start without a valid one
    PermissionApp.Infrastructure.Authentication.AesGcmSecretProtector.ParseKey(
        builder.Configuration[$"{PermissionApp.Application.Features.Authentication.TwoFactor.TwoFactorSettings.SectionName}:EncryptionKey"]);

    builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer(options =>
        {
            options.TokenValidationParameters = new Microsoft.IdentityModel.Tokens.TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidateAudience = true,
                ValidateLifetime = true,
                ValidateIssuerSigningKey = true,
                ValidIssuer = builder.Configuration["JwtSettings:Issuer"],
                ValidAudience = builder.Configuration["JwtSettings:Audience"],
                IssuerSigningKey = new Microsoft.IdentityModel.Tokens.SymmetricSecurityKey(
                    System.Text.Encoding.UTF8.GetBytes(builder.Configuration["JwtSettings:SecretKey"] ?? throw new InvalidOperationException("JWT Secret Key is not configured."))),
                RoleClaimType = "role"
            };
        });

    var app = builder.Build();

    if (!app.Environment.IsDevelopment()
        && app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<RefreshCookieSettings>>().Value.SecurePolicy
            != Microsoft.AspNetCore.Http.CookieSecurePolicy.Always)
    {
        Log.Warning("RefreshCookie:SecurePolicy is SameAsRequest: sessions also work over plain http. Use this only on a test server");
    }

    // First, so everything after it (logging, HTTPS redirect, rate limits) sees the real client
    app.UseForwardedHeaders();

    app.UseSerilogRequestLogging();

    if (app.Environment.IsDevelopment())
    {
        app.MapOpenApi();
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint("/openapi/v1.json", "PermissionApp API v1");
        });
    }
    else
    {
        app.UseExceptionHandler();
        // Browsers remember to use HTTPS only for this host
        app.UseHsts();
    }

    app.UseHttpsRedirection();

    // The browser cancelled the request (navigated away, or the page re-requested the same
    // data). Nobody is waiting for an answer, so this isn't a server error: no 500, no stack trace.
    app.Use(async (context, next) =>
    {
        try
        {
            await next();
        }
        catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
        {
            if (!context.Response.HasStarted)
            {
                context.Response.StatusCode = 499; // "client closed request"
            }
        }
    });

    // Security headers for API responses: no sniffing, no framing, no caching of personal data.
    // Swagger UI (development only) lives outside /api and keeps its own needs.
    app.Use(async (context, next) =>
    {
        var headers = context.Response.Headers;
        headers["X-Content-Type-Options"] = "nosniff";
        headers["X-Frame-Options"] = "DENY";
        headers["Referrer-Policy"] = "no-referrer";
        if (context.Request.Path.StartsWithSegments("/api"))
        {
            headers["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
            headers["Cache-Control"] = "no-store";
        }
        await next();
    });

    // Product photos, read-only and without sign-in: an <img> can't send a token. Only the products
    // folder is served, so loan documents in the same storage stay private.
    // Every upload gets a new name, so a file never changes and can be cached for good.
    if (storageRoot is not null)
    {
        var publicFolder = Path.Combine(storageRoot.Path, PermissionApp.Application.Common.Storage.StorageKeys.PublicFolder);
        Directory.CreateDirectory(publicFolder);
        app.UseStaticFiles(new StaticFileOptions
        {
            FileProvider = new Microsoft.Extensions.FileProviders.PhysicalFileProvider(publicFolder),
            RequestPath = "/files/" + PermissionApp.Application.Common.Storage.StorageKeys.PublicFolder,
            OnPrepareResponse = file =>
                file.Context.Response.Headers.CacheControl = "public, max-age=31536000, immutable"
        });
    }

    app.UseCors(CorsPolicyName);

    app.UseRateLimiter();

    app.UseAuthentication();
    app.UseSessionGate();
    app.UseAuthorization();

    app.MapControllers();

    // Up or down for monitoring and smoke tests: no sign-in, no details about the setup
    app.MapGet("/health", async (AppDbContext db, HttpContext http, CancellationToken ct) =>
    {
        bool up;
        try
        {
            up = await db.Database.CanConnectAsync(ct);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            up = false;
        }

        http.Response.Headers.CacheControl = "no-store";
        return up
            ? Results.Ok(new { status = "Healthy", database = "Up" })
            : Results.Json(new { status = "Unhealthy", database = "Down" }, statusCode: StatusCodes.Status503ServiceUnavailable);
    }).AllowAnonymous();

    using (var scope = app.Services.CreateScope())
    {
        // Applies any pending EF Core migrations on startup, so a fresh environment doesn't need
        // a manual `dotnet ef database update` before the app can run - the seeding calls below
        // depend on the schema already existing, so this must happen first.
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await dbContext.Database.MigrateAsync();

        await PermissionApp.WebApi.SeedData.SeedSuperAdminAsync(scope.ServiceProvider);
        await PermissionApp.WebApi.SeedData.SeedLogLevelSettingsAsync(scope.ServiceProvider);
        // Settings Demo:Merchant (only when its password is set): adds what's missing, changes nothing
        await scope.ServiceProvider.GetRequiredService<PermissionApp.Application.Features.Authentication.DemoMerchantSeeder>().SeedAsync();
        // ...its branches, outlets and the branch manager, outlet manager and viewer demo users
        await scope.ServiceProvider.GetRequiredService<PermissionApp.Application.Features.Authentication.DemoOrganisationSeeder>().SeedAsync();
        // An empty catalog gets the three categories, and the sample products where the demo merchant is set up
        await scope.ServiceProvider.GetRequiredService<PermissionApp.Application.Features.Products.ProductCatalogSeeder>().SeedAsync();
    }

    // `dotnet run -- reset-2fa <username>` and friends: do the job and exit without serving
    if (await PermissionApp.WebApi.ServerCommands.TryRunAsync(args, app.Services))
    {
        return;
    }

    // Say so loudly: 2FA switched off for everyone
    PermissionApp.Application.Features.Authentication.TwoFactor.TwoFactorPolicy.WarnIfDisabled(
        app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<PermissionApp.Application.Features.Authentication.TwoFactor.TwoFactorSettings>>().Value,
        app.Logger);

    // Say how loans reach the banks
    PermissionApp.Infrastructure.PlusGateway.PlusGatewaySetup.LogStartup(
        app.Services.GetRequiredService<PermissionApp.Infrastructure.PlusGateway.PlusGatewayStatus>(), app.Logger);

    // Say whether online payments are read from the payment gateway
    PermissionApp.Infrastructure.Transactions.TransactionsSetup.LogStartup(app.Services, app.Logger);

    // Say so loudly: these accounts make changes without a 2FA check
    var demoAccounts = app.Services.GetRequiredService<PermissionApp.Application.Features.Authentication.DemoAccounts>();
    if (demoAccounts.Usernames.Count > 0)
    {
        app.Logger.LogWarning("Demo accounts may make changes without two-factor authentication: {Usernames}",
            string.Join(", ", demoAccounts.Usernames));
    }

    app.Run();
}
catch (Exception ex)
{
    Log.Fatal(ex, "Application terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}

public partial class Program
{
    private const string CorsPolicyName = "Frontend";
}
