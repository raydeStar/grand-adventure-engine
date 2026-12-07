using Discord.WebSocket;
using GAE.Core.Interfaces;
using GAE.Dashboard.Api.Hubs;
using GAE.Dashboard.Api.Controllers;
using GAE.Dashboard.Api.Security;
using GAE.Dashboard.Api.Services;
using GAE.Discord;
using GAE.Core.Registry;
using GAE.Engine;
using GAE.Engine.BlindAdventure;
using GAE.Engine.Configuration;
using GAE.Engine.Data;
using GAE.Engine.Registry;
using GAE.Engine.State;
using GAE.Engine.Worlds;
using GAE.Engine.WorldForge;
using GAE.Narrator;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.EntityFrameworkCore;
using Microsoft.AspNetCore.RateLimiting;
using System.Diagnostics;
using System.Net.Http.Headers;
using System.Threading.RateLimiting;
using YamlDotNet.Serialization;
using YamlDotNet.Serialization.NamingConventions;

var builder = WebApplication.CreateBuilder(args);

// Structured JSON logging in Production
if (builder.Environment.IsProduction())
{
    builder.Logging.AddJsonConsole(options =>
    {
        options.TimestampFormat = "yyyy-MM-ddTHH:mm:ss.fffZ";
        options.UseUtcTimestamp = true;
    });
}

// Load external config (with environment-specific overrides)
var configDir = Path.Combine(builder.Environment.ContentRootPath, "..", "..", "config");
if (builder.Environment.IsProduction() && Directory.Exists("/app/config"))
    configDir = "/app/config";

// Appending sources puts them above everything CreateBuilder already registered, so the
// command line has to be re-added last to keep the conventional precedence:
// command line > environment variables > appsettings.{Environment}.json > appsettings.json.
// Without the final AddCommandLine, config/appsettings.json silently outranks any
// --Key=Value override an operator passes on the command line.
builder.Configuration
    .AddJsonFile(Path.Combine(configDir, "appsettings.json"), optional: true, reloadOnChange: true)
    .AddJsonFile(Path.Combine(configDir, $"appsettings.{builder.Environment.EnvironmentName}.json"), optional: true, reloadOnChange: true)
    .AddEnvironmentVariables()
    .AddCommandLine(args);

// Load game rules from YAML
var rulesPath = Path.Combine(configDir, "game-rules.yaml");
var rulesYaml = File.Exists(rulesPath) ? await File.ReadAllTextAsync(rulesPath) : "";
var yamlDeserializer = new DeserializerBuilder()
    .WithNamingConvention(UnderscoredNamingConvention.Instance)
    .WithEnumNamingConvention(UnderscoredNamingConvention.Instance)
    .IgnoreUnmatchedProperties()
    .Build();
var gameRules = !string.IsNullOrEmpty(rulesYaml)
    ? yamlDeserializer.Deserialize<GameRulesConfig>(rulesYaml)
    : new GameRulesConfig();
builder.Services.AddSingleton(gameRules);

// State management — feature-flagged: PostgreSQL (default) or file-based (fallback)
var dataDir = builder.Configuration["DataDir"]
    ?? (builder.Environment.IsProduction() && Directory.Exists("/app/data")
        ? "/app/data"
        : Path.Combine(builder.Environment.ContentRootPath, "..", "..", "data"));
Directory.CreateDirectory(dataDir);

// PostgreSQL via EF Core — the only persistence path.
// Connection string is resolved from IConfiguration at service-resolution time
// so that test factory overrides (via ConfigureAppConfiguration) are visible.
builder.Services.AddDbContextFactory<GaeDbContext>((sp, options) =>
{
    var config = sp.GetRequiredService<IConfiguration>();
    var cs = config.GetConnectionString("GameDatabase")
        ?? "Host=localhost;Port=5432;Database=gae;Username=gae_app;Password=gae_dev_password";
    options.UseNpgsql(cs, npgsql => npgsql.MigrationsAssembly("GAE.Engine"));
});

builder.Services.AddSingleton<IStateManager, EfCoreStateManager>();
builder.Services.AddSingleton<IPlayerCommandGate, EfCorePlayerCommandGate>();
builder.Services.AddSingleton<IConversationLogger, EfCoreConversationLogger>();
builder.Services.AddSingleton<IWorldRepository, EfCoreWorldRepository>();

// Deferred narration: mechanics are delivered immediately and prose is backfilled by a worker, so a
// slow narrator costs the player a wait they can play through rather than a stalled turn.
builder.Services.AddSingleton<INarrationQueue, EfCoreNarrationQueue>();
builder.Services.AddSingleton<INarrationDelivery, NarrationDelivery>();
builder.Services.AddHostedService<NarrationBackfillService>();

// How long an action waits for prose before the mechanical result is returned with a placeholder.
// Zero disables deferral entirely and restores the old blocking behaviour.
var narrationForegroundBudget = TimeSpan.FromSeconds(
    Math.Clamp(builder.Configuration.GetValue<double?>("Narration:ForegroundBudgetSeconds") ?? 8, 0, 120));
builder.Services.AddSingleton<ContentSeedService>();

// File-based services — only used by DataMigrationService for one-time file→DB import
builder.Services.AddSingleton<InMemoryStateManager>();
builder.Services.AddSingleton<IStateJournal>(sp =>
    new FileStateJournal(
        Path.Combine(dataDir, "journal.jsonl"),
        sp.GetRequiredService<ILogger<FileStateJournal>>()));
builder.Services.AddSingleton<IStateCheckpointStore>(sp =>
    new FileStateCheckpointStore(
        Path.Combine(dataDir, "checkpoints"),
        sp.GetRequiredService<ILogger<FileStateCheckpointStore>>()));
builder.Services.AddSingleton<StateReplayService>();
builder.Services.AddSingleton<IStateReplayService>(sp => sp.GetRequiredService<StateReplayService>());
builder.Services.AddSingleton<DataMigrationService>();

builder.Services.AddSingleton<WorldBootstrapService>();

// World seeding config — used by admin reset endpoint
builder.Services.AddSingleton(new WorldSeedConfig
{
    LoreSeedPath = Path.Combine(configDir, "lore-seed.yaml"),
    YamlDeserializer = yamlDeserializer
});

// Engine
builder.Services.AddSingleton<IProbabilityEngine, ProbabilityEngine>();
builder.Services.AddSingleton<CommandParser>();

// Content Registries — loaded from YAML seeds, holds all game content definitions
builder.Services.AddSingleton<ContentRegistryService>();
builder.Services.AddSingleton<IContentRegistryService>(sp => sp.GetRequiredService<ContentRegistryService>());

builder.Services.AddSingleton<QuestEngine>();
builder.Services.AddSingleton<QuestTracker>();
builder.Services.AddSingleton<LoreTracker>();
builder.Services.AddSingleton<IBlindAdventureRoomGenerator, BlindAdventureRoomGenerator>();
builder.Services.AddSingleton<BlindAdventureService>();
// RealmTravelService registration deferred below INarratorService (depends on it)
builder.Services.AddSingleton<IGameEngine, GameEngine>();

// Narrator — LM Studio HTTP client
var lmStudioEndpoint = builder.Configuration["LmStudio:Endpoint"] ?? "http://localhost:1234";
var lmStudioModel = builder.Configuration["LmStudio:Model"] ?? "default";
var lmProvider = builder.Configuration["LmStudio:Provider"] ?? "OpenAICompatible";
var lmApiKey = builder.Configuration["LmStudio:ApiKey"];
var lmRetryCount = int.TryParse(builder.Configuration["LmStudio:RetryCount"], out var rc) ? rc : 1;
var lmRetryDelayMs = int.TryParse(builder.Configuration["LmStudio:RetryDelayMs"], out var rd) ? rd : 2000;
var lmContextLength = int.TryParse(builder.Configuration["LmStudio:ContextLength"], out var cl) ? cl : (int?)null;
var lmThink = bool.TryParse(builder.Configuration["LmStudio:Think"], out var think) ? think : (bool?)null;
var codexExecutable = builder.Configuration["LmStudio:CodexExecutable"] ?? "codex";
var codexReasoningEffort = builder.Configuration["LmStudio:CodexReasoningEffort"] ?? "max";
var codexTimeoutSeconds = int.TryParse(builder.Configuration["LmStudio:CodexTimeoutSeconds"], out var cts) ? cts : 300;
var codexWorkingDirectory = builder.Configuration["LmStudio:CodexWorkingDirectory"];

// Ordered fallbacks tried when the primary narrator fails, so a cheap preferred provider can lead
// while a locally hosted model stands behind it. Comma-separated, e.g. "OpenAICompatible,Ollama".
var lmFallbackProviders = (builder.Configuration["LmStudio:FallbackProviders"] ?? string.Empty)
    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
    .ToArray();
builder.Services.AddHttpClient("LmStudio", client =>
{
    client.BaseAddress = new Uri(lmStudioEndpoint + "/");
    client.Timeout = TimeSpan.FromSeconds(120);
    ApplyNarratorApiKey(client, lmApiKey);
});
builder.Services.AddSingleton<WorldKnowledgeBuilder>();
builder.Services.AddSingleton<INarratorService>(sp =>
{
    var inner = BuildNarrator(sp);

    // Deferral needs the queue, which needs the database. With no budget configured the narrator is
    // used directly, so tests and simple setups behave exactly as before.
    if (narrationForegroundBudget <= TimeSpan.Zero)
        return inner;

    return new DeferringNarratorService(
        inner,
        sp.GetRequiredService<INarrationQueue>(),
        sp.GetRequiredService<INarrationDelivery>(),
        sp.GetRequiredService<ILogger<DeferringNarratorService>>(),
        narrationForegroundBudget);
});

INarratorService BuildNarrator(IServiceProvider sp)
{
    var httpClient = sp.GetRequiredService<IHttpClientFactory>().CreateClient("LmStudio");
    var logger = sp.GetRequiredService<ILogger<NarratorService>>();
    var knowledge = sp.GetRequiredService<WorldKnowledgeBuilder>();
    var conversationLogger = sp.GetRequiredService<IConversationLogger>();
    var registry = sp.GetRequiredService<IContentRegistryService>();
    var worldContext = sp.GetService<IWorldContext>();
    var worldRepository = sp.GetService<IWorldRepository>();
    return new NarratorService(httpClient, logger, lmStudioModel, knowledge, conversationLogger, registry, worldContext, worldRepository, lmRetryCount, lmRetryDelayMs, lmProvider, lmContextLength, lmThink, codexExecutable, codexReasoningEffort, codexTimeoutSeconds, codexWorkingDirectory, lmFallbackProviders);
}

builder.Services.AddSingleton<IRealmTravelService>(sp =>
{
    var stateManager = sp.GetRequiredService<IStateManager>();
    var worldRepository = sp.GetRequiredService<IWorldRepository>();
    var logger = sp.GetRequiredService<ILogger<RealmTravelService>>();
    var rules = sp.GetService<GameRulesConfig>();
    var narrator = sp.GetService<INarratorService>();
    return new RealmTravelService(stateManager, worldRepository, logger, rules, narrator);
});

// Discord bot
var discordToken = builder.Configuration["Discord:Token"] ?? "";
var unchartedDiscord = builder.Configuration.GetValue<bool>("FirstContact:Enabled") &&
    builder.Configuration.GetValue<bool>("FirstContact:Uncharted:Enabled") &&
    builder.Configuration.GetValue<bool>("FirstContact:Uncharted:DiscordEnabled");
builder.Services.AddSingleton(new DiscordSocketConfig { GatewayIntents = Discord.GatewayIntents.AllUnprivileged | Discord.GatewayIntents.MessageContent });
builder.Services.AddSingleton<DiscordSocketClient>();
builder.Services.AddScoped<UnchartedDiscordDispatcher>();
if (!string.IsNullOrEmpty(discordToken) && discordToken != "YOUR_DISCORD_BOT_TOKEN_HERE")
{
    builder.Services.AddSingleton<DiscordBotService>(sp => new DiscordBotService(
        sp.GetRequiredService<DiscordSocketClient>(),
        sp.GetRequiredService<IGameEngine>(),
        sp.GetRequiredService<IStateManager>(),
        sp.GetRequiredService<INarratorService>(),
        sp.GetRequiredService<IWorldRepository>(),
        sp.GetRequiredService<IContentRegistryService>(),
        sp.GetRequiredService<GameRulesConfig>(),
        sp.GetRequiredService<ILogger<DiscordBotService>>(),
        discordToken,
        dataDir,
        unchartedDiscord ? sp.GetRequiredService<IServiceScopeFactory>() : null));
    builder.Services.AddHostedService(sp => sp.GetRequiredService<DiscordBotService>());
    builder.Services.AddSingleton<IDiscordNotifier>(sp => sp.GetRequiredService<DiscordBotService>());
}

// SignalR + Controllers
builder.Services.AddSignalR();
builder.Services.AddControllers();
builder.Services.AddScoped<FirstContactGate>();
builder.Services.AddScoped<FirstContactStore>();
builder.Services.AddScoped<IUnchartedGameMaster>(sp => sp.GetRequiredService<FirstContactStore>());
builder.Services.AddSingleton<ILibraryWikiReader>(_ => new LibraryWikiReader(
    builder.Configuration.GetSection("FirstContact:Library:Wiki:AllowedHosts").Get<string[]>() ?? [],
    builder.Configuration.GetValue("FirstContact:Library:Wiki:MaxPages", 8),
    builder.Configuration.GetValue("FirstContact:Library:Wiki:MaxBytes", 4 * 1024 * 1024),
    builder.Configuration.GetValue("FirstContact:Library:Wiki:DelayMs", 750)));
builder.Services.AddHostedService<LibraryIngestionService>();
builder.Services.AddHostedService<CampaignAnnouncerService>();
builder.Services.AddHttpClient<IFirstContactModel, FirstContactModel>(client => client.Timeout = TimeSpan.FromSeconds(60))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddHttpClient<IUnchartedModel, FirstContactModel>(client => client.Timeout = TimeSpan.FromSeconds(60))
    .ConfigurePrimaryHttpMessageHandler(() => new HttpClientHandler { AllowAutoRedirect = false });
builder.Services.AddSingleton<IWorldContext, WorldContext>();
builder.Services.AddSingleton<IGameEventBroadcaster, SignalRGameEventBroadcaster>();
builder.Services.Configure<DashboardAuthOptions>(builder.Configuration.GetSection(DashboardAuthOptions.SectionName));
builder.Services.AddSingleton<IDashboardAuthService, DashboardAuthService>();
// Persist DataProtection keys so auth cookies survive container restarts
builder.Services.AddDataProtection()
    .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(dataDir, "data-protection-keys")))
    .SetApplicationName("GAE-Dashboard");

builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.Cookie.Name = "gae.dashboard.auth";
        options.Cookie.HttpOnly = true;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
        options.SlidingExpiration = true;
        options.Events = DashboardSecurityExtensions.CreateCookieEvents();
    });
builder.Services.AddAuthorization(options =>
{
    options.AddPolicy(DashboardPolicies.UserAccess, policy =>
        policy.RequireAuthenticatedUser().RequireRole(DashboardRoles.User, DashboardRoles.Admin));

    options.AddPolicy(DashboardPolicies.AdminAccess, policy =>
        policy.RequireAuthenticatedUser().RequireRole(DashboardRoles.Admin));
});

var configuredLoginAttemptLimit = builder.Configuration.GetValue<int?>("DashboardAuth:LoginRateLimitPerMinute");
var loginAttemptLimit = builder.Environment.IsEnvironment("Test")
    ? 1_000
    : Math.Clamp(configuredLoginAttemptLimit ?? 10, 1, 10_000);
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;
    options.AddPolicy("dashboard-login", httpContext =>
        RateLimitPartition.GetFixedWindowLimiter(
            partitionKey: httpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown",
            factory: _ => new FixedWindowRateLimiterOptions
            {
                AutoReplenishment = true,
                PermitLimit = loginAttemptLimit,
                QueueLimit = 0,
                Window = TimeSpan.FromMinutes(1)
            }));
    options.OnRejected = async (context, cancellationToken) =>
    {
        context.HttpContext.Response.ContentType = "application/json";
        await context.HttpContext.Response.WriteAsJsonAsync(
            new { error = "Too many login attempts. Even the most suspicious portcullis needs a minute." },
            cancellationToken);
    };
});

// CORS for dashboard client
builder.Services.AddCors(options =>
{
    options.AddDefaultPolicy(policy =>
    {
        policy.WithOrigins("http://localhost:5173", "http://localhost:3001", "http://localhost:8080")
              .AllowAnyHeader()
              .AllowAnyMethod()
              .AllowCredentials();
    });
});

builder.Services.AddHttpClient();

var app = builder.Build();

var authService = app.Services.GetRequiredService<IDashboardAuthService>();
var authErrors = authService.GetStartupErrors(app.Environment.IsProduction());
if (authErrors.Count > 0)
{
    foreach (var error in authErrors)
        app.Logger.LogCritical("Dashboard authentication configuration rejected: {Error}", error);

    throw new InvalidOperationException(
        $"Unsafe dashboard authentication configuration. The gate remains barred: {string.Join(" ", authErrors)}");
}

foreach (var warning in authService.GetStartupWarnings())
{
    app.Logger.LogWarning("{Warning}", warning);
}

// State recovery — apply EF Core migrations
{
    var dbFactory = app.Services.GetRequiredService<IDbContextFactory<GaeDbContext>>();
    await using var db = await dbFactory.CreateDbContextAsync();
    await db.Database.MigrateAsync();
    app.Logger.LogInformation("Database migrations applied");

    // One-time data migration from file-based state (skip in test — no real data to import)
    if (!app.Environment.IsEnvironment("Test"))
    {
        var migrator = app.Services.GetRequiredService<DataMigrationService>();
        await migrator.MigrateAsync();

        // Optionally import historical journal and conversation logs
        var journalPath = Path.Combine(dataDir, "journal.jsonl");
        if (File.Exists(journalPath) && !await db.GameEvents.AnyAsync())
            await migrator.ImportJournalHistoryAsync(journalPath);

        var conversationsPath = Path.Combine(dataDir, "conversations.jsonl");
        if (File.Exists(conversationsPath) && !await db.ConversationLogs.AnyAsync())
            await migrator.ImportConversationHistoryAsync(conversationsPath);
    }
}

// Probe external services and log degraded mode warnings
try
{
    if (IsCodexCliProvider(lmProvider))
    {
        var codexVersion = await ProbeCodexCliAsync(codexExecutable);
        app.Logger.LogInformation("Codex CLI narrator available: {Version}. Expect deliberate latency; the butler is thinking very hard.", codexVersion);
    }
    else
    {
        using var probeClient = new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
        ApplyNarratorApiKey(probeClient, lmApiKey);
        var lmResponse = await probeClient.GetAsync(lmStudioEndpoint + GetNarratorModelsPath(lmProvider));
        if (!lmResponse.IsSuccessStatusCode)
            app.Logger.LogWarning("Narrator provider {Provider} is not responding at {Endpoint} — narration will use fallback text", lmProvider, lmStudioEndpoint);
    }
}
catch (Exception ex)
{
    app.Logger.LogWarning(ex, "Narrator provider {Provider} is unavailable — narration will use fallback text", lmProvider);
}

// ── Load content registries ──────────────────────────────────────────
var registryService = app.Services.GetRequiredService<ContentRegistryService>();

// Seed content from YAML on first run, then always load from DB
var contentSeed = app.Services.GetRequiredService<ContentSeedService>();
await contentSeed.SeedAndLoadAsync(registryService, configDir);

// Load GameRulesConfig from DB (seeding from YAML if DB is empty)
var dbRules = await contentSeed.SeedAndLoadGameRulesAsync(configDir);
gameRules.CharacterCreation = dbRules.CharacterCreation;
gameRules.Stats = dbRules.Stats;
gameRules.Combat = dbRules.Combat;
gameRules.SkillChecks = dbRules.SkillChecks;
gameRules.Rest = dbRules.Rest;
gameRules.Death = dbRules.Death;
gameRules.Loot = dbRules.Loot;
gameRules.Leveling = dbRules.Leveling;

// Additively seed missing curated room templates. Existing rooms are preserved so live state and
// admin edits survive content expansions.
using (var seedScope = app.Services.CreateScope())
{
    var stateManager = seedScope.ServiceProvider.GetRequiredService<IStateManager>();
    var lorePath = Path.Combine(configDir, "lore-seed.yaml");
    if (File.Exists(lorePath))
    {
        var loreYaml = await File.ReadAllTextAsync(lorePath);
        var lore = yamlDeserializer.Deserialize<LoreSeed>(loreYaml);
        var seeded = await SeedMissingWorldRoomsFromLore(lore, stateManager);
        app.Logger.LogInformation("Added {Count} missing rooms from lore-seed.yaml", seeded);
    }
} // end seedScope

var worldBootstrap = app.Services.GetRequiredService<WorldBootstrapService>();
await worldBootstrap.EnsureDefaultWorldAsync(gameRules);

if (app.Environment.IsProduction())
{
    app.UseExceptionHandler(errorApp =>
    {
        errorApp.Run(async context =>
        {
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            context.Response.ContentType = "application/problem+json";
            await context.Response.WriteAsJsonAsync(new
            {
                type = "about:blank",
                title = "The engine encountered an unexpected fault.",
                status = StatusCodes.Status500InternalServerError,
                detail = "The incident was recorded without exposing the machinery behind the curtain."
            });
        });
    });
}

app.Use(async (context, next) =>
{
    var headers = context.Response.Headers;
    headers.XContentTypeOptions = "nosniff";
    headers.XFrameOptions = "DENY";
    headers["Referrer-Policy"] = "no-referrer";
    headers["Permissions-Policy"] = "camera=(), microphone=(), geolocation=(), tools=(self)";
    headers.ContentSecurityPolicy = "default-src 'self'; script-src 'self'; style-src 'self' 'unsafe-inline'; font-src 'self'; img-src 'self' data:; connect-src 'self' ws: wss:; object-src 'none'; base-uri 'self'; frame-ancestors 'none'; form-action 'self'";
    await next();
});

app.UseDefaultFiles();
app.UseStaticFiles(new StaticFileOptions
{
    OnPrepareResponse = ctx =>
    {
        var request = ctx.Context.Request;
        var immutableAsset = request.Query.ContainsKey("v")
            || request.Path.StartsWithSegments("/fonts")
            || request.Path.StartsWithSegments("/vendor");
        ctx.Context.Response.Headers.CacheControl = immutableAsset
            ? "public, max-age=31536000, immutable"
            : "no-cache, no-store";
    }
});
app.UseRouting();
app.UseCors();
app.UseRateLimiter();
app.UseAuthentication();
app.UseMiddleware<WorldContextMiddleware>();
app.UseAuthorization();
app.MapControllers();
app.MapHub<GameHub>("/hubs/game");
app.MapGet("/health", () => Results.Ok(new { status = "healthy", timestamp = DateTimeOffset.UtcNow }));

// Liveness: is the process alive? (for orchestrator restarts)
app.MapGet("/health/live", () => Results.Ok(new { status = "alive" }));

// Readiness: can the service handle requests? (state recovered, core subsystems available)
app.MapGet("/health/ready", async (IStateManager sm) =>
{
    try
    {
        // Verify state manager is responsive
        await sm.GetRoomAsync("spawn");
        return Results.Ok(new { status = "ready", timestamp = DateTimeOffset.UtcNow });
    }
    catch (Exception ex)
    {
        var error = app.Environment.IsDevelopment() ? ex.Message : "Dependency check failed.";
        return Results.Json(new { status = "not-ready", error }, statusCode: 503);
    }
});

// Database: is the PostgreSQL backend reachable?
app.MapGet("/health/db", async (IServiceProvider sp) =>
{
    var factory = sp.GetService<IDbContextFactory<GaeDbContext>>();
    if (factory is null)
        return Results.Ok(new { status = "skipped", note = "PostgreSQL not configured" });

    try
    {
        await using var db = await factory.CreateDbContextAsync();
        var canConnect = await db.Database.CanConnectAsync();
        return canConnect
            ? Results.Ok(new { status = "healthy", service = "postgres" })
            : Results.Json(new { status = "unhealthy", service = "postgres", note = "CanConnect returned false" }, statusCode: 503);
    }
    catch (Exception ex)
    {
        var error = app.Environment.IsDevelopment() ? ex.Message : "Dependency check failed.";
        return Results.Json(new { status = "unhealthy", service = "postgres", error }, statusCode: 503);
    }
});

IResult? narratorHealthCache = null;
DateTimeOffset narratorHealthCacheExpiry = default;

app.MapGet("/health/narrator", async (HttpClient httpClient) =>
{
    if (narratorHealthCache is not null && DateTimeOffset.UtcNow < narratorHealthCacheExpiry)
        return narratorHealthCache;

    // Report every provider in the chain, so a degraded primary with a healthy fallback is visible
    // rather than looking like a total outage.
    var chain = new[] { lmProvider }.Concat(lmFallbackProviders)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToArray();
    if (chain.Length > 1)
    {
        var reports = new List<object>();
        var anyHealthy = false;
        foreach (var provider in chain)
        {
            try
            {
                if (IsCodexCliProvider(provider))
                {
                    var version = await ProbeCodexCliAsync(codexExecutable);
                    reports.Add(new { provider, status = "healthy", version });
                    anyHealthy = true;
                }
                else
                {
                    ApplyNarratorApiKey(httpClient, lmApiKey);
                    var probe = await httpClient.GetAsync(lmStudioEndpoint + GetNarratorModelsPath(provider));
                    reports.Add(new { provider, status = probe.IsSuccessStatusCode ? "healthy" : "unreachable" });
                    anyHealthy |= probe.IsSuccessStatusCode;
                }
            }
            catch (Exception ex)
            {
                var detail = app.Environment.IsDevelopment() ? ex.Message : "probe failed";
                reports.Add(new { provider, status = "unreachable", error = detail });
            }
        }

        narratorHealthCache = anyHealthy
            ? Results.Ok(new { status = "healthy", chain = reports })
            : Results.Json(new { status = "degraded", chain = reports, note = "Narration will use fallback text" }, statusCode: 503);
        narratorHealthCacheExpiry = DateTimeOffset.UtcNow.AddSeconds(60);
        return narratorHealthCache;
    }

    try
    {
        if (IsCodexCliProvider(lmProvider))
        {
            var version = await ProbeCodexCliAsync(codexExecutable);
            narratorHealthCache = Results.Ok(new { status = "healthy", service = lmProvider, model = lmStudioModel, version });
        }
        else
        {
            ApplyNarratorApiKey(httpClient, lmApiKey);
            var response = await httpClient.GetAsync(lmStudioEndpoint + GetNarratorModelsPath(lmProvider));
            narratorHealthCache = response.IsSuccessStatusCode
                ? Results.Ok(new { status = "healthy", service = lmProvider })
                : Results.Json(new { status = "degraded", service = lmProvider, note = "Narration will use fallback text" }, statusCode: 503);
        }
    }
    catch (Exception ex)
    {
        var error = app.Environment.IsDevelopment() ? ex.Message : "Narrator health check failed.";
        narratorHealthCache = Results.Json(new { status = "degraded", service = lmProvider, error, note = "Narration will use fallback text" }, statusCode: 503);
    }

    narratorHealthCacheExpiry = DateTimeOffset.UtcNow.AddSeconds(60);
    return narratorHealthCache;
});

app.Lifetime.ApplicationStarted.Register(() =>
    app.Logger.LogInformation("Grand Adventure Engine is ready. The dice are awake, the wards are sealed, and poor decisions may now commence."));

app.Run();

// ── World seeding helper ──────────────────────────────────────────────

static string GetNarratorModelsPath(string provider)
    => string.Equals(provider, "Ollama", StringComparison.OrdinalIgnoreCase)
        ? "/api/tags"
        : "/v1/models";

static bool IsCodexCliProvider(string provider)
    => string.Equals(provider, "CodexCli", StringComparison.OrdinalIgnoreCase);

static async Task<string> ProbeCodexCliAsync(string executable, CancellationToken ct = default)
{
    var startInfo = CodexCliLocator.CreateStartInfo(executable);
    startInfo.ArgumentList.Add("--version");

    using var process = Process.Start(startInfo)
        ?? throw new InvalidOperationException("Codex CLI health probe did not start. The wand appears to be decorative.");
    var stdoutTask = process.StandardOutput.ReadToEndAsync(ct);
    var stderrTask = process.StandardError.ReadToEndAsync(ct);
    await process.WaitForExitAsync(ct);
    var stdout = (await stdoutTask).Trim();
    var stderr = (await stderrTask).Trim();
    if (process.ExitCode != 0)
        throw new InvalidOperationException($"Codex CLI health probe exited with code {process.ExitCode}: {stderr}");
    return string.IsNullOrWhiteSpace(stdout) ? "version unavailable" : stdout;
}

static void ApplyNarratorApiKey(HttpClient client, string? apiKey)
{
    if (string.IsNullOrWhiteSpace(apiKey))
        return;

    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", apiKey.Trim());
}

static async Task<int> SeedMissingWorldRoomsFromLore(LoreSeed? lore, IStateManager stateManager)
{
    if (lore is null) return 0;

    var allLoreRooms = new List<LoreRoom>();
    if (lore.StartingRoom is not null)
        allLoreRooms.Add(lore.StartingRoom);
    if (lore.Rooms is not null)
        allLoreRooms.AddRange(lore.Rooms);

    var count = 0;
    foreach (var loreRoom in allLoreRooms.Where(room => !string.IsNullOrWhiteSpace(room.Id)))
    {
        if (await stateManager.GetRoomAsync(loreRoom.Id!) is not null)
            continue;

        await stateManager.SaveRoomAsync(ConvertLoreRoom(loreRoom));
        count++;
    }

    return count;
}

static GAE.Core.Models.Room ConvertLoreRoom(LoreRoom lr)
{
    var room = new GAE.Core.Models.Room
    {
        Id = lr.Id ?? Guid.NewGuid().ToString("N"),
        Name = lr.Name ?? "Unknown Room",
        Description = lr.Description ?? "An unremarkable room.",
        WorldIds = lr.WorldIds is { Count: > 0 } ? lr.WorldIds : [GAE.Core.Models.WorldDefaults.DefaultWorldId],
        IsDiscovered = true,
        DiscoveredAt = DateTimeOffset.UtcNow
    };

    if (lr.Exits is not null)
        foreach (var exit in lr.Exits)
            room.Exits[exit.Key] = exit.Value;

    if (lr.Npcs is not null)
        room.Npcs.AddRange(lr.Npcs.Select(ConvertLoreNpc));

    if (lr.Items is not null)
        room.Items.AddRange(lr.Items.Select(ConvertLoreItem));

    if (lr.EnvironmentTags is not null)
        room.EnvironmentTags.AddRange(lr.EnvironmentTags);

    return room;
}

static GAE.Core.Models.Npc ConvertLoreNpc(LoreNpc n)
{
    var npc = new GAE.Core.Models.Npc
    {
        Id = n.Id ?? Guid.NewGuid().ToString("N"),
        Name = n.Name ?? "Unknown",
        Personality = n.Personality ?? "",
        WorldIds = n.WorldIds is { Count: > 0 } ? n.WorldIds : [GAE.Core.Models.WorldDefaults.DefaultWorldId],
        Faction = n.Faction ?? "neutral",
        IsHostile = n.IsHostile,
        IsShopkeeper = n.IsShopkeeper,
        Level = n.Level ?? 1,
        Hp = n.Hp,
        MaxHp = n.MaxHp,
        AttackBonus = n.AttackBonus,
        DamageDice = n.DamageDice,
        Defense = n.Defense,
        QuestGiverPriority = n.QuestGiverPriority
    };

    if (n.KnowledgeScopes is not null)
        npc.KnowledgeScopes.AddRange(n.KnowledgeScopes);

    if (n.QuestsOffered is not null)
        npc.QuestsOffered.AddRange(n.QuestsOffered);

    if (n.Loot is not null)
        npc.LootTable.AddRange(n.Loot.Select(ConvertLoreItem));

    if (n.ShopInventory is not null)
        npc.ShopInventory.AddRange(n.ShopInventory.Select(ConvertLoreItem));

    return npc;
}

static GAE.Core.Models.InventoryItem ConvertLoreItem(LoreItem li)
{
    var itemType = Enum.TryParse<GAE.Core.Models.ItemType>(li.Type, true, out var parsed)
        ? parsed
        : GAE.Core.Models.ItemType.Misc;

    return new GAE.Core.Models.InventoryItem
    {
        Id = li.Id ?? Guid.NewGuid().ToString("N"),
        Name = li.Name ?? "Unknown Item",
        Description = li.Description ?? "",
        Type = itemType,
        Quantity = Math.Max(1, li.Quantity),
        Value = Math.Max(0, li.Value),
        DamageDice = li.DamageDice,
        DamageStat = li.DamageStat,
        ArmorValue = Math.Max(0, li.ArmorValue),
        IsEquippable = li.IsEquippable ?? GAE.Core.Models.InventoryItem.IsEquippableType(itemType),
        IsConsumable = li.IsConsumable ?? itemType is GAE.Core.Models.ItemType.Potion or GAE.Core.Models.ItemType.Scroll,
        IsTwoHanded = li.IsTwoHanded || li.Properties?.TwoHanded == true,
        Effect = li.Effect,
        StatBonuses = li.StatBonuses ?? new()
    };
}

// World seed config — allows admin endpoints to re-seed the world
public class WorldSeedConfig
{
    public string LoreSeedPath { get; set; } = string.Empty;
    public IDeserializer YamlDeserializer { get; set; } = null!;
}

// Lore seed DTOs for YAML deserialization
public class LoreSeed
{
    public LoreWorld? World { get; set; }
    public List<LoreRegion>? Regions { get; set; }
    public LoreRoom? StartingRoom { get; set; }
    public List<LoreRoom>? Rooms { get; set; }
    public List<LoreFaction>? Factions { get; set; }
}

public class LoreWorld { public string? Name { get; set; } public string? Description { get; set; } }
public class LoreRegion { public string? Id { get; set; } public string? Name { get; set; } public string? Description { get; set; } public List<string>? Tags { get; set; } }
public class LoreRoom
{
    public string? Id { get; set; }
    public string? Name { get; set; }
    public string? Description { get; set; }
    public Dictionary<string, string>? Exits { get; set; }
    public List<LoreNpc>? Npcs { get; set; }
    public List<LoreItem>? Items { get; set; }
    public List<string>? EnvironmentTags { get; set; }
    public List<string>? WorldIds { get; set; }
}
public class LoreNpc
{
    public string? Id { get; set; }
    public string? Name { get; set; }
    public string? Personality { get; set; }
    public string? Faction { get; set; }
    public List<string>? KnowledgeScopes { get; set; }
    public bool IsHostile { get; set; }
    public int? Level { get; set; }
    public int? Hp { get; set; }
    public int? MaxHp { get; set; }
    public int? AttackBonus { get; set; }
    public string? DamageDice { get; set; }
    public int? Defense { get; set; }
    public List<LoreItem>? Loot { get; set; }
    public bool IsShopkeeper { get; set; }
    public List<LoreItem>? ShopInventory { get; set; }
    public List<string>? QuestsOffered { get; set; }
    public int QuestGiverPriority { get; set; }
    public List<string>? WorldIds { get; set; }
}
public class LoreItem
{
    public string? Id { get; set; }
    public string? Name { get; set; }
    public string? Description { get; set; }
    public string? Type { get; set; }
    public int Quantity { get; set; } = 1;
    public int Value { get; set; }
    public string? DamageDice { get; set; }
    public string? DamageStat { get; set; }
    public int ArmorValue { get; set; }
    public bool? IsEquippable { get; set; }
    public bool? IsConsumable { get; set; }
    public bool IsTwoHanded { get; set; }
    public string? Effect { get; set; }
    public Dictionary<string, int>? StatBonuses { get; set; }
    public LoreItemProperties? Properties { get; set; }
}
public class LoreItemProperties
{
    public bool? TwoHanded { get; set; }
}
public class LoreFaction { public string? Id { get; set; } public string? Name { get; set; } public string? Description { get; set; } }

// Enables WebApplicationFactory<Program> in integration tests
public partial class Program { }
