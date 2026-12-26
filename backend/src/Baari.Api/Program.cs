using System.IO.Compression;
using Baari.Api.Auth;
using Baari.Api.Committees;
using Baari.Api.Common;
using Baari.Api.Demo;
using Baari.Api.Draws;
using Baari.Api.Notifications;
using Baari.Api.Payments;
using Baari.Api.Reminders;
using Baari.Api.Swaps;
using Baari.Domain;
using Baari.Infrastructure;
using Baari.Infrastructure.Data;
using Baari.Infrastructure.Email;
using Baari.Infrastructure.Storage;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.AspNetCore.SignalR;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.IdentityModel.Tokens;

var builder = WebApplication.CreateBuilder(args);
var config = builder.Configuration;
var services = builder.Services;

// Payment proofs, the signing key and (without a mail server) emails are kept here.
var dataFolder = Path.GetFullPath(config["Storage:Path"] ?? Path.Combine(builder.Environment.ContentRootPath, "App_Data"));
var appUrl = (config["App:Url"] ?? "http://localhost:5173").TrimEnd('/');

builder.WebHost.ConfigureKestrel(kestrel => kestrel.AddServerHeader = false);

// ── Data ─────────────────────────────────────────────────────────────
services.AddDbContext<AppDb>(options => options
    .UseNpgsql(config.GetConnectionString("Db") ?? throw new InvalidOperationException("Set ConnectionStrings:Db."))
    .UseSnakeCaseNamingConvention());
services.TryAddSingleton(TimeProvider.System);
services.AddSingleton<PakistanClock>();
services.AddSingleton(new ProofStorage(Path.Combine(dataFolder, "proofs")));

// ── Accounts ─────────────────────────────────────────────────────────
services.AddSingleton(_ => SigningKey.Load(config["Jwt:Key"], Path.Combine(dataFolder, "keys")));
services.AddSingleton<IPasswordHasher<User>, PasswordHasher<User>>();
services.AddSingleton<LoginThrottle>();
services.AddScoped<AuthService>();
services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme).Configure<SigningKey, TimeProvider>((options, key, time) =>
{
    options.MapInboundClaims = false;
    options.TokenValidationParameters = new TokenValidationParameters
    {
        ValidIssuer = AuthService.Issuer,
        ValidAudience = AuthService.Issuer,
        IssuerSigningKey = key.Key,
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        LifetimeValidator = (notBefore, expires, _, _) =>
        {
            var now = time.GetUtcNow().UtcDateTime;
            return expires > now && (notBefore is null || notBefore <= now.AddSeconds(30));
        },
    };
    options.Events = new JwtBearerEvents
    {
        // Browsers can't add headers to a WebSocket, so the live connection sends its token in the address.
        OnMessageReceived = context =>
        {
            if (context.Request.Path.StartsWithSegments("/hubs")) context.Token = context.Request.Query["access_token"];
            return Task.CompletedTask;
        },
    };
});
services.AddAuthorization();
Limits.Add(services, config);

// ── Committees ───────────────────────────────────────────────────────
services.AddScoped<CommitteeWork>();
services.AddScoped<CommitteeReader>();
services.AddScoped<CommitteeActions>();
services.AddScoped<MemberActions>();
services.AddScoped<PaymentActions>();
services.AddScoped<PayoutActions>();
services.AddScoped<SwapActions>();
services.AddScoped<Dashboard>();

// ── Live draw ────────────────────────────────────────────────────────
services.AddSignalR().AddJsonProtocol(options => ApiJson.Configure(options.PayloadSerializerOptions));
services.AddSingleton<IUserIdProvider, UserIdFromToken>();
services.AddSingleton<DrawAudience>();
services.AddSingleton<LiveUpdates>();
services.AddSingleton(config.GetSection("Draw").Get<DrawTiming>() ?? new DrawTiming());
services.AddScoped<DrawActions>();
services.AddSingleton<DrawRunner>();
services.AddHostedService(provider => provider.GetRequiredService<DrawRunner>());

// ── Reminders and email ──────────────────────────────────────────────
var smtp = config.GetSection("Smtp").Get<SmtpOptions>() ?? new SmtpOptions();
services.AddSingleton<IEmailSender>(string.IsNullOrWhiteSpace(smtp.Host)
    ? new FolderEmailSender(Path.Combine(dataFolder, "mail"), smtp.From)
    : new SmtpEmailSender(smtp));
services.AddSingleton(new EmailComposer(appUrl));
services.AddSingleton(config.GetSection("Reminders").Get<ReminderOptions>() ?? new ReminderOptions());
services.AddScoped<ReminderService>();
services.AddHostedService<ReminderWorker>();
services.AddSingleton<EmailWorker>();
services.AddHostedService(provider => provider.GetRequiredService<EmailWorker>());

// ── Web ──────────────────────────────────────────────────────────────
services.ConfigureHttpJsonOptions(options => ApiJson.Configure(options.SerializerOptions));
services.AddProblemDetails();
services.AddExceptionHandler<ErrorHandler>();
services.AddValidation();
services.AddOpenApi();
// Built files are compressed over HTTPS too. API answers aren't, because they can hold secrets next to other people's text.
services.AddResponseCompression();
services.Configure<BrotliCompressionProviderOptions>(options => options.Level = CompressionLevel.Optimal);
services.Configure<GzipCompressionProviderOptions>(options => options.Level = CompressionLevel.Optimal);
services.AddHealthChecks().AddCheck<DatabaseCheck>("database");
DemoData.AddTo(services, config);

var app = builder.Build();

await app.Services.GetRequiredService<IServiceScopeFactory>().MigrateAsync(app.Lifetime.ApplicationStopping);
await DemoData.SeedAsync(app.Services, app.Lifetime.ApplicationStopping);

app.UseExceptionHandler();
app.UseStatusCodePages();
app.UseSafeHeaders();
app.UseResponseCompression();
app.UseAuthentication();
app.UseRateLimiter();
app.UseAuthorization();

var api = app.MapGroup("/api");
api.MapAuth();
api.MapCommittees();
api.MapPayments();
api.MapDraws();
api.MapSwaps();
api.MapNotifications();
api.MapGet("/about", () => new { demo = config.GetValue("Seed:Demo", false) });
api.MapFallback(() => Results.Problem(statusCode: 404, title: "Not found", extensions: new Dictionary<string, object?> { ["code"] = "not_found" }));

app.MapHub<LiveHub>("/hubs/live");
app.MapHealthChecks("/healthz");
if (app.Environment.IsDevelopment()) app.MapOpenApi();
app.MapPages();

app.Run();

public partial class Program;
