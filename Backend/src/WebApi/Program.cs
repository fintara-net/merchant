using Serilog;
using PermissionApp.Application;
using PermissionApp.Infrastructure;
using PermissionApp.Infrastructure.Persistence;
using PermissionApp.WebApi.ErrorHandling;
using PermissionApp.WebApi.Logging;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;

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

    // Add services to the container.
    // Learn more about configuring OpenAPI at https://aka.ms/aspnet/openapi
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

    builder.Services.AddControllers();

    // Allows any origin to call this API, including with the refresh cookie attached.
    // AllowAnyOrigin() can't be combined with AllowCredentials() (the CORS spec forbids a
    // wildcard origin alongside credentials) - SetIsOriginAllowed(_ => true) is the
    // ASP.NET Core way to get the same effective "any origin" behavior while staying valid:
    // it reflects back whatever Origin the browser actually sent instead of a literal "*".
    builder.Services.AddCors(options =>
    {
        options.AddPolicy("SvelteKitDev", policy =>
        {
            policy
                .SetIsOriginAllowed(_ => true)
                .AllowAnyHeader()
                .AllowAnyMethod()
                .AllowCredentials();
        });
    });

    builder.Services.AddHttpContextAccessor();

    builder.Services.AddApplicationServices(builder.Configuration);
    builder.Services.AddInfrastructureServices(builder.Configuration);
    builder.Services.AddHostedService<LogLevelRefreshService>();

    //default claims mapping disabled to avoid issues with claim types like "sub" being mapped to ClaimTypes.NameIdentifier
    System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler.DefaultMapInboundClaims = false;

    //jwt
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

    //serilog request logging
    app.UseSerilogRequestLogging();

    // Configure the HTTP request pipeline.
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
    }

    app.UseHttpsRedirection();

    app.UseCors("SvelteKitDev");

    app.UseAuthentication();
    app.UseAuthorization();

    app.MapControllers();

    using (var scope = app.Services.CreateScope())
    {
        // Applies any pending EF Core migrations on startup, so a fresh environment doesn't need
        // a manual `dotnet ef database update` before the app can run - the seeding calls below
        // depend on the schema already existing, so this must happen first.
        var dbContext = scope.ServiceProvider.GetRequiredService<AppDbContext>();
        await dbContext.Database.MigrateAsync();

        await PermissionApp.WebApi.SeedData.SeedSuperAdminAsync(scope.ServiceProvider);
        await PermissionApp.WebApi.SeedData.SeedSampleTenantsAsync(scope.ServiceProvider);
        await PermissionApp.WebApi.SeedData.SeedMenusAsync(scope.ServiceProvider);
        await PermissionApp.WebApi.SeedData.SeedLogLevelSettingsAsync(scope.ServiceProvider);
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
