using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Baari.Api.Auth;
using Baari.Api.Committees;
using Baari.Api.Common;
using Baari.Api.Demo;
using Baari.Domain;
using Baari.Infrastructure.Data;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace Baari.Api.Tests;

/// <summary>
/// The whole API on its own empty PostgreSQL database. Each test class gets one, so classes run side by
/// side. Start the database first with <c>npm run db</c>, or point BAARI_TEST_DB at another server.
/// </summary>
public class TestApp : WebApplicationFactory<Program>, IAsyncLifetime
{
    private static readonly string PostgresServer = Environment.GetEnvironmentVariable("BAARI_TEST_DB")
        ?? "Host=127.0.0.1;Port=5433;Username=baari;Password=baari";
    private static int _people;

    public static readonly JsonSerializerOptions Json = MakeJson();
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "baari-tests", Guid.NewGuid().ToString("N"));

    public string ConnectionString { get; } = $"{PostgresServer};Database=baari_test_{Guid.NewGuid():N};Maximum Pool Size=20;Options=-c synchronous_commit=off";
    public AdjustableClock Clock { get; } = new(TimeProvider.System);

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Testing");
        builder.UseSetting("ConnectionStrings:Db", ConnectionString);
        builder.UseSetting("Storage:Path", _folder);
        builder.UseSetting("Reminders:Enabled", "false");
        builder.UseSetting("Draw:CountdownMs", "300");
        builder.UseSetting("Draw:RevealMs", "120");
        builder.UseSetting("RateLimits:GuessablePerMinute", "100000");
        builder.UseSetting("Logging:LogLevel:Default", "Error");
        builder.ConfigureTestServices(services =>
        {
            services.AddSingleton<TimeProvider>(Clock);
            // Hashing is slow on purpose. Hundreds of test accounts don't need that.
            services.Configure<PasswordHasherOptions>(options => options.IterationCount = 1000);
        });
    }

    public async ValueTask InitializeAsync()
    {
        // Midday in Pakistan on a fixed date, so no test depends on when it runs.
        Clock.MoveTo(new DateTimeOffset(2027, 1, 5, 7, 0, 0, TimeSpan.Zero));
        await using var connection = new NpgsqlConnection(PostgresServer + ";Database=postgres");
        try
        {
            await connection.OpenAsync();
        }
        catch (NpgsqlException e)
        {
            throw new InvalidOperationException("The tests need PostgreSQL. Start it with: npm run db", e);
        }

        _ = Services;
    }

    public override async ValueTask DisposeAsync()
    {
        await base.DisposeAsync();
        NpgsqlConnection.ClearAllPools();
        await using var connection = new NpgsqlConnection(PostgresServer + ";Database=postgres");
        await connection.OpenAsync();
        await using var drop = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{new NpgsqlConnectionStringBuilder(ConnectionString).Database}\" WITH (FORCE)", connection);
        await drop.ExecuteNonQueryAsync();
        if (Directory.Exists(_folder)) Directory.Delete(_folder, recursive: true);
        GC.SuppressFinalize(this);
    }

    public DateOnly Today => DateOnly.FromDateTime(Clock.GetUtcNow().ToOffset(TimeSpan.FromHours(5)).DateTime);

    public static string NextPhone() => $"0300{Interlocked.Increment(ref _people):0000000}";

    /// <summary>Signs someone up and returns them, signed in.</summary>
    public Task<Person> NewPersonAsync(string name, string? email = null, string language = "en") =>
        EnterAsync("/api/auth/register", new { name, phone = NextPhone(), email, password = "a good password", language });

    public Task<Person> SignInAsync(string account, string password = "a good password") => EnterAsync("/api/auth/sign-in", new { account, password });

    private async Task<Person> EnterAsync(string path, object body)
    {
        var client = CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        var session = await ReadAsync<SessionView>(await client.PostAsJsonAsync(path, body, Json));
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", session.AccessToken);
        return new Person(client, session.User, session.AccessToken);
    }

    /// <summary>A committee whose members all have accounts. The first person is the organizer.</summary>
    public async Task<(Guid Id, Person[] People)> NewCommitteeAsync(string[] names, TurnMethod method = TurnMethod.Fixed, long amount = 10_000,
        int graceDays = 0, DateOnly? firstDueDate = null, bool start = true)
    {
        var people = await Task.WhenAll(names.Select(name => NewPersonAsync(name)));
        var organizer = people[0];
        var created = await organizer.PostAsync<CreatedView>("/api/committees", new
        {
            terms = new { name = "Khan family", amount, frequency = "monthly", firstDueDate = firstDueDate ?? Today, graceDays, remindDaysBefore = 3, turnMethod = method },
            organizerShares = 1,
            members = names.Skip(1).Select(name => new { name, shares = 1 }),
        });
        var view = await organizer.CommitteeAsync(created.Id);
        foreach (var person in people.Skip(1))
            await person.PostAsync($"/api/join/{view.Members.Single(m => m.Name == person.Name).ClaimCode}");
        if (start && method != TurnMethod.DrawOnce) await organizer.PostAsync($"/api/committees/{created.Id}/start", new { settledRounds = 0 });
        return (created.Id, people);
    }

    public async Task<T> DbAsync<T>(Func<AppDb, Task<T>> query)
    {
        await using var scope = Services.CreateAsyncScope();
        return await query(scope.ServiceProvider.GetRequiredService<AppDb>());
    }

    public static async Task<T> ReadAsync<T>(HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} from {response.RequestMessage?.RequestUri?.PathAndQuery}: {text}");
        return JsonSerializer.Deserialize<T>(text, Json)!;
    }

    private static JsonSerializerOptions MakeJson()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        ApiJson.Configure(options);
        return options;
    }
}

/// <summary>Someone using the app. Every call expects success; <see cref="RefusedAsync"/> expects the opposite.</summary>
public sealed class Person(HttpClient http, UserView user, string token)
{
    public static readonly byte[] Png = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 1, 2, 3, 4];

    public string Name => user.Name;
    public Guid UserId => user.Id;
    public UserView User => user;
    public string Token => token;
    public HttpClient Http => http;

    public Task<CommitteeView> CommitteeAsync(Guid id) => GetAsync<CommitteeView>($"/api/committees/{id}");

    public async Task<T> GetAsync<T>(string path) => await TestApp.ReadAsync<T>(await http.GetAsync(path));

    public async Task<T> PostAsync<T>(string path, object? body = null) => await TestApp.ReadAsync<T>(await SendAsync(HttpMethod.Post, path, body));

    public Task PostAsync(string path, object? body = null) => OkAsync(HttpMethod.Post, path, body);

    public async Task OkAsync(HttpMethod method, string path, object? body = null)
    {
        var response = await SendAsync(method, path, body);
        Assert.True(response.IsSuccessStatusCode, $"{(int)response.StatusCode} from {path}: {await response.Content.ReadAsStringAsync()}");
    }

    public Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body = null) =>
        http.SendAsync(new HttpRequestMessage(method, path) { Content = body is null ? null : JsonContent.Create(body, options: TestApp.Json) });

    /// <summary>Checks that a call is refused with this status and returns the error code.</summary>
    public async Task<string> RefusedAsync(HttpStatusCode expected, HttpMethod method, string path, object? body = null) =>
        await CodeAsync(expected, await SendAsync(method, path, body));

    public static async Task<string> CodeAsync(HttpStatusCode expected, HttpResponseMessage response)
    {
        var text = await response.Content.ReadAsStringAsync();
        Assert.True(expected == response.StatusCode, $"Expected {(int)expected}, got {(int)response.StatusCode} from {response.RequestMessage?.RequestUri?.PathAndQuery}: {text}");
        return JsonDocument.Parse(text).RootElement.TryGetProperty("code", out var code) ? code.GetString()! : "";
    }

    public async Task<InstallmentView> InstallmentAsync(Guid committeeId, int round, string? member = null)
    {
        var view = await CommitteeAsync(committeeId);
        var memberId = member is null ? view.MyMemberId : view.Members.Single(m => m.Name == member).Id;
        return view.Installments.Single(i => i.Round == round && i.MemberId == memberId);
    }

    public Task<HttpResponseMessage> SendProofAsync(Guid committeeId, Guid installmentId, DateOnly paidOn, byte[]? file = null, string? reference = null, string method = "easypaisa", string fileName = "receipt.png")
    {
        var form = new MultipartFormDataContent
        {
            { new StringContent(method), "method" },
            { new StringContent(paidOn.ToString("yyyy-MM-dd")), "paidOn" },
        };
        if (reference is not null) form.Add(new StringContent(reference), "reference");
        if (file is not { Length: 0 }) form.Add(new ByteArrayContent(file ?? [.. Png, .. Guid.NewGuid().ToByteArray()]), "file", fileName);
        return http.PostAsync($"/api/committees/{committeeId}/installments/{installmentId}/proof", form);
    }

    /// <summary>Sends proof for a round and returns the id the organizer needs to answer it.</summary>
    public async Task PayAsync(Guid committeeId, int round, DateOnly paidOn)
    {
        var response = await SendProofAsync(committeeId, (await InstallmentAsync(committeeId, round)).Id, paidOn);
        Assert.True(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
    }

    public async Task RecordAsync(Guid committeeId, int round, string member, DateOnly paidOn) =>
        await PostAsync($"/api/committees/{committeeId}/installments/{(await InstallmentAsync(committeeId, round, member)).Id}/record", new { method = "cash", paidOn });
}
