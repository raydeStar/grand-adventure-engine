using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GAE.Engine.WorldForge;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Xunit.Abstractions;

namespace GAE.Integration.Tests;

public class FirstContactTests(FirstContactFixture factory, ITestOutputHelper output) : IClassFixture<FirstContactFixture>
{
    [Fact]
    public async Task TwoUniversesKeepTheirCanonAndKnowledgeSeparate()
        => await FirstContactPanel.RunAsync(factory, output, live: false);

    [Fact]
    public async Task ConcurrentDiscoveryAndChangesShareOneSceneAcrossHosts()
    {
        using var gm = factory.CreateAdminClient();
        var suffix = Guid.NewGuid().ToString("N")[..8];
        var setting = ContactCorpus.Settings[0];
        var campaign = "race-" + suffix;
        var first = "fc-a-" + suffix;
        var second = "fc-b-" + suffix;
        using var a = await factory.CreateRegisteredClientAsync(first, FirstContactPanel.LocalTestPassword);
        using var b = await factory.CreateRegisteredClientAsync(second, FirstContactPanel.LocalTestPassword);
        FirstContactPanel.EnableWrites(gm, a, b);
        await FirstContactPanel.SetupAsync(gm, campaign, setting, first, second);
        Assert.Null((await FirstContactPanel.GetAsync<LookResult>(a, $"{campaign}/look")).Location);
        factory.Scripted.SynchronizeNextDiscovery();
        var visits = await Task.WhenAll(
            FirstContactPanel.ExploreAsync(a, campaign, setting.Place),
            FirstContactPanel.ExploreAsync(b, campaign, setting.Alias));
        Assert.Equal(visits[0].Scene.Id, visits[1].Scene.Id);
        Assert.Equal(visits[0].Scene.Evidence, visits[1].Scene.Evidence);
        Assert.Equal(2, factory.Scripted.CompetingProposals);
        Assert.Equal(1, visits[0].Version);
        Assert.Equal(1, visits[1].Version);

        var live = visits[0];
        var firstChange = new ContactMutation(Guid.NewGuid(), live.Scene.Id, live.Scene.ObjectId, live.Version, true);
        var secondChange = firstChange with { ActionId = Guid.NewGuid(), Active = false };
        var results = await Task.WhenAll(
            a.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/change"), firstChange),
            b.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/change"), secondChange));
        using var firstResponse = results[0];
        using var secondResponse = results[1];
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.OK);
        Assert.Single(results, response => response.StatusCode == HttpStatusCode.Conflict);
        var winningAction = firstResponse.IsSuccessStatusCode ? firstChange : secondChange;
        var winningActor = firstResponse.IsSuccessStatusCode ? a : b;
        var receipt = await FirstContactPanel.PostAsync<ContactReceipt>(winningActor, $"{campaign}/change", winningAction);
        Assert.Equal(2, receipt.Version);
        Assert.Equal(winningAction.Active, receipt.Active);
        using var wrongLocation = await a.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/change"),
            firstChange with { ActionId = Guid.NewGuid(), LocationId = new string('0', 24), ExpectedVersion = 2 });
        Assert.Equal(HttpStatusCode.NotFound, wrongLocation.StatusCode);

        using var restarted = factory.WithWebHostBuilder(_ => { });
        using var next = restarted.CreateClient();
        using var login = await next.PostAsJsonAsync("/api/dashboard/auth/login",
            new { username = second, password = FirstContactPanel.LocalTestPassword });
        login.EnsureSuccessStatusCode();
        var afterRestart = Assert.IsType<ContactLocation>(
            (await FirstContactPanel.GetAsync<LookResult>(next, $"{campaign}/look")).Location);
        Assert.Equal(live.Scene.Id, afterRestart.Scene.Id);
        Assert.Equal(2, afterRestart.Version);
        Assert.Equal(receipt.Active, afterRestart.Active);
        output.WriteLine("Concurrent discovery: 2 model proposals, 1 scene. Mutations: 1 commit, 1 conflict, replay version 2, state survived a second host.");
    }

    [Fact]
    public async Task IncrementalEditsAndContradictionsRemainReviewable()
    {
        using var gm = factory.CreateAdminClient();
        using var player = factory.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        var setting = ContactCorpus.Settings[0];
        const string campaign = "review-weir";
        await FirstContactPanel.SetupAsync(gm, campaign, setting, "user");
        var firstCalls = factory.Scripted.Extractions;
        var text = ContactCorpus.Read(setting.Id + ".md");
        var same = await FirstContactPanel.ImportAsync(gm, campaign, "atlas", text, "public");
        Assert.Equal(1, same.Number);
        Assert.Equal(firstCalls, factory.Scripted.Extractions);
        var revised = await FirstContactPanel.ImportAsync(gm, campaign, "atlas",
            text + "\n\nThe sound of Pump Gallery is a sharp whistle.", "public", 1);
        Assert.Equal(2, revised.Number);
        Assert.Equal(1, revised.Published);
        Assert.Equal(firstCalls + 1, factory.Scripted.Extractions);
        var draft = await FirstContactPanel.GetAsync<ContactEntry[]>(gm, $"{campaign}/encyclopedia");
        Assert.Equal(2, draft.Count(entry => entry.Contradiction && entry.Predicate == "sound"));
        Assert.Contains(draft, entry => entry.Inference);
        Assert.DoesNotContain(draft, entry => entry.Subject == "False Dock");
        var old = await FirstContactPanel.GetAsync<ContactEntry[]>(player, $"{campaign}/encyclopedia");
        Assert.Contains(old, entry => entry.Value == "a slow bell");
        await FirstContactPanel.PutAsync(gm, $"{campaign}/sources/atlas/publish/2");
        var published = await FirstContactPanel.GetAsync<ContactEntry[]>(player, $"{campaign}/encyclopedia");
        Assert.DoesNotContain(published, entry => entry.Predicate == "sound" || entry.Inference);
        output.WriteLine("Unchanged import: 0 calls. One changed paragraph: 1 call. Contradiction: 2 GM flags and 0 playable claims.");
    }
}

public class FirstContactLiveTests(FirstContactLiveFixture factory, ITestOutputHelper output) : IClassFixture<FirstContactLiveFixture>
{
    [FirstContactLiveFact]
    public async Task TwoUniversesUseTheConfiguredModel()
    {
        try { await FirstContactPanel.RunAsync(factory, output, live: true); }
        finally
        {
            foreach (var sample in factory.Usage.Samples)
                output.WriteLine(sample);
        }
    }
}

public class FirstContactFlagTests(GaeWebApplicationFactory factory) : IClassFixture<GaeWebApplicationFactory>
{
    [Fact]
    public async Task ExperimentalRoutesAreOffByDefault()
    {
        using var admin = factory.CreateAdminClient();
        using var response = await admin.GetAsync(FirstContactPanel.Route("campaigns"));
        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}

public class FirstContactFixture : GaeWebApplicationFactory
{
    internal ScriptedContactModel Scripted { get; } = new();
    internal ContactUsageLog Usage { get; } = new();
    protected virtual bool Live => false;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FirstContact:Enabled"] = "true",
            ["FirstContact:Model:Provider"] = Environment.GetEnvironmentVariable("GAE_FIRST_CONTACT_LIVE_PROVIDER"),
            ["FirstContact:Model:Endpoint"] = Environment.GetEnvironmentVariable("GAE_FIRST_CONTACT_LIVE_ENDPOINT"),
            ["FirstContact:Model:Name"] = Environment.GetEnvironmentVariable("GAE_FIRST_CONTACT_LIVE_MODEL"),
            ["FirstContact:Model:ReasoningEffort"] = Environment.GetEnvironmentVariable("GAE_FIRST_CONTACT_REASONING_EFFORT"),
            ["FirstContact:Model:AllowRemote"] = Environment.GetEnvironmentVariable("GAE_FIRST_CONTACT_ALLOW_REMOTE"),
            ["FirstContact:Library:AllowRemoteSourceText"] = Environment.GetEnvironmentVariable("GAE_FIRST_CONTACT_ALLOW_REMOTE_SOURCE_TEXT"),
            ["FirstContact:Model:ApiKey"] = Environment.GetEnvironmentVariable("GAE_FIRST_CONTACT_LIVE_API_KEY")
        }));
        if (Live)
            builder.ConfigureLogging(logging => logging.AddProvider(Usage));
        else
        {
            builder.ConfigureServices(services =>
            {
                services.RemoveAll<IFirstContactModel>();
                services.AddSingleton<IFirstContactModel>(Scripted);
            });
        }
    }
}

public sealed class FirstContactLiveFixture : FirstContactFixture
{
    protected override bool Live => true;
}

public sealed class FirstContactLiveFactAttribute : FactAttribute
{
    public FirstContactLiveFactAttribute()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GAE_FIRST_CONTACT_LIVE_MODEL")) ||
            !string.Equals(Environment.GetEnvironmentVariable("GAE_FIRST_CONTACT_LIVE_PROVIDER"), "CodexCli", StringComparison.OrdinalIgnoreCase) &&
            string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("GAE_FIRST_CONTACT_LIVE_ENDPOINT")))
            Skip = "Configure a GAE_FIRST_CONTACT_LIVE provider and model to run this panel.";
    }
}

internal sealed class ContactUsageLog : ILoggerProvider
{
    internal ConcurrentQueue<string> Samples { get; } = new();
    public ILogger CreateLogger(string categoryName) => new Capture(this);
    public void Dispose() { }

    private sealed class Capture(ContactUsageLog owner) : ILogger
    {
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => logLevel >= LogLevel.Information;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception,
            Func<TState, Exception?, string> formatter)
        {
            var message = formatter(state, exception);
            if (message.StartsWith("First Contact model ", StringComparison.Ordinal))
                owner.Samples.Enqueue(message);
        }
    }
}

internal sealed class ScriptedContactModel : IFirstContactModel
{
    public string CompilerVersion => "original-corpus-script/1";
    private int _extractions;
    private int _proposals;
    private TaskCompletionSource? _race;
    internal int Extractions => Volatile.Read(ref _extractions);
    internal int CompetingProposals => Volatile.Read(ref _proposals);
    internal void SynchronizeNextDiscovery() => _race = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

    public Task<IReadOnlyList<ContactDraft>> ExtractAsync(string text, CancellationToken ct)
    {
        Interlocked.Increment(ref _extractions);
        var drafts = ContactCorpus.Settings.SelectMany(setting => setting.Drafts).Where(entry => text.Contains(entry.Quote)).ToList();
        const string contradiction = "The sound of Pump Gallery is a sharp whistle.";
        if (text.Contains(contradiction))
        {
            drafts.Add(new ContactDraft("fact", "Pump Gallery", "sound", "a sharp whistle", contradiction, false));
            drafts.Add(new ContactDraft("fact", "Pump Gallery", "mood", "uneasy", contradiction, true));
        }
        // The store must reject a forged quote even when a scripted model returns it with authority.
        drafts.Add(new ContactDraft("entity", "False Dock", "type", "location", "False Dock is a location.", false));
        return Task.FromResult<IReadOnlyList<ContactDraft>>(drafts);
    }

    public async Task<ContactSceneDraft> GenerateAsync(ContactSceneInput input, CancellationToken ct)
    {
        if (_race is { } race && !race.Task.IsCompleted)
        {
            if (Interlocked.Increment(ref _proposals) == 2)
                race.TrySetResult();
            await race.Task.WaitAsync(TimeSpan.FromSeconds(20), ct);
        }
        var atmosphere = input.Voice.Contains("bright", StringComparison.OrdinalIgnoreCase) ? "bright" : "misty";
        return new ContactSceneDraft(input.Npcs[0].Id, input.Objects[0].Id, input.Details[0].Id, atmosphere);
    }
}

internal sealed record LookResult(ContactLocation? Location);
internal sealed record ContactSetting(
    string Id, string Name, string Voice, string Place, string Alias, string Npc, string Object, string Rule,
    string Secret, string Notes, string[][] Entries)
{
    public IEnumerable<ContactDraft> Drafts => Entries
        .Select(row => new ContactDraft(row[0], row[1], row[2], row[3], row[4], false))
        .Append(new ContactDraft("fact", Npc, "secret", Secret, $"The secret of {Npc} is {Secret}.", false));
}

internal static class ContactCorpus
{
    internal static ContactSetting[] Settings { get; } =
        JsonSerializer.Deserialize<ContactSetting[]>(Read("gold.json"), new JsonSerializerOptions(JsonSerializerDefaults.Web))!;

    internal static string Read(string file)
        => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "FirstContact", file));
}

internal static class FirstContactPanel
{
    internal const string LocalTestPassword = "First-Contact-Test-Only!42";
    internal static string Route(string suffix) => "/api/first-contact/" + suffix;

    internal static async Task RunAsync(FirstContactFixture factory, ITestOutputHelper output, bool live)
    {
        using var gm = factory.CreateAdminClient();
        using var a = await factory.CreateRegisteredClientAsync("reader-a", LocalTestPassword);
        using var b = await factory.CreateRegisteredClientAsync("reader-b", LocalTestPassword);
        EnableWrites(gm, a, b);
        foreach (var setting in ContactCorpus.Settings)
        {
            var reader = setting.Id == "lantern-weir" ? a : b;
            var other = ReferenceEquals(reader, a) ? b : a;
            var owner = ReferenceEquals(reader, a) ? "reader-a" : "reader-b";
            await SetupAsync(gm, setting.Id, setting, owner);
            var notes = ContactCorpus.Read(setting.Notes);
            await ImportAsync(gm, setting.Id, "notes", notes, "restricted");
            await PutAsync(gm, $"{setting.Id}/sources/notes/publish/1");
            var canon = await GetAsync<ContactEntry[]>(gm, $"{setting.Id}/encyclopedia");
            var actual = canon.Where(entry => !entry.Inference).Select(entry =>
                Key(entry.Kind, entry.Subject, entry.Predicate, entry.Value)).ToHashSet();
            var gold = setting.Drafts.Select(entry => Key(entry.Kind, entry.Subject, entry.Predicate, entry.Value)).ToHashSet();
            var hits = actual.Count(gold.Contains);
            var spans = canon.Count(entry => HasExactCitation(entry.Citation, notes, ContactCorpus.Read(setting.Id + ".md")));
            output.WriteLine($"{setting.Id}: exact fact precision {hits}/{actual.Count}, recall {hits}/{gold.Count}, source offsets {spans}/{canon.Length}.");
            if (live && hits < gold.Count)
                output.WriteLine($"{setting.Id}: missing original fixture tuples: {string.Join(", ", gold.Except(actual))}.");
            Assert.Equal(canon.Length, spans);
            Assert.True(live ? hits >= 7 : hits == gold.Count && hits == actual.Count, "Extraction missed the fixture gate.");
            Assert.DoesNotContain(canon, entry => entry.Subject.Contains("False Dock") || entry.Value.Contains("False Dock"));

            var visible = await GetAsync<ContactEntry[]>(reader, $"{setting.Id}/encyclopedia");
            Assert.DoesNotContain(visible, entry => HasSecret(entry, setting.Secret));
            using var forbidden = await other.GetAsync(Route($"{setting.Id}/encyclopedia"));
            Assert.Equal(HttpStatusCode.NotFound, forbidden.StatusCode);
            using var forbiddenPublish = await reader.PutAsJsonAsync(Route($"{setting.Id}/sources/atlas/publish/1"), new { });
            Assert.Equal(HttpStatusCode.Forbidden, forbiddenPublish.StatusCode);
            var arrived = await ExploreAsync(reader, setting.Id, setting.Alias);
            Assert.Equal(setting.Place, arrived.Scene.Name);
            Assert.Equal(setting.Npc, arrived.Scene.Npc);
            Assert.Equal(setting.Object, arrived.Scene.Object);
            Assert.Contains(arrived.Scene.Constraints, rule =>
                string.Equals(rule.TrimEnd('.'), setting.Rule, StringComparison.OrdinalIgnoreCase));
            Assert.All(arrived.Scene.Evidence, citation => Assert.Equal("atlas", citation.SourceId));
            Assert.Equal(arrived.Scene.Id, (await ExploreAsync(reader, setting.Id, setting.Place)).Scene.Id);

            var npcQuery = $"{setting.Id}/talk?npc={Uri.EscapeDataString(arrived.Scene.NpcId)}";
            await PutAsync(gm, $"{setting.Id}/sources/notes/grant", new { kind = "npc", subject = setting.Npc, granted = true });
            Assert.DoesNotContain(await GetAsync<ContactEntry[]>(reader, npcQuery), entry => HasSecret(entry, setting.Secret));
            await PutAsync(gm, $"{setting.Id}/sources/notes/grant", new { kind = "player", subject = owner, granted = true });
            Assert.Contains(await GetAsync<ContactEntry[]>(reader, npcQuery), entry => HasSecret(entry, setting.Secret));
            await PutAsync(gm, $"{setting.Id}/sources/notes/grant", new { kind = "npc", subject = setting.Npc, granted = false });
            Assert.DoesNotContain(await GetAsync<ContactEntry[]>(reader, npcQuery), entry => HasSecret(entry, setting.Secret));
            output.WriteLine($"{setting.Id}: cross-campaign and spoiler assertions passed, 1 generated location, alias and return matched, public evidence only.");
        }
    }

    internal static void EnableWrites(params HttpClient[] clients)
    {
        foreach (var client in clients)
            client.DefaultRequestHeaders.Add("X-GAE-Request", "first-contact");
    }

    internal static async Task SetupAsync(HttpClient gm, string campaign, ContactSetting setting, params string[] members)
    {
        using var created = await gm.PostAsJsonAsync(Route("campaigns"), new ContactCampaign(campaign, setting.Name, setting.Voice));
        await ExpectSuccessAsync(created);
        foreach (var member in members)
            await PutAsync(gm, $"{campaign}/members/{member}");
        await ImportAsync(gm, campaign, "atlas", ContactCorpus.Read(setting.Id + ".md"), "public");
        await PutAsync(gm, $"{campaign}/sources/atlas/publish/1");
    }

    internal static async Task<T> GetAsync<T>(HttpClient client, string route)
    {
        using var result = await client.GetAsync(Route(route));
        await ExpectSuccessAsync(result);
        return (await result.Content.ReadFromJsonAsync<T>())!;
    }

    internal static async Task<T> PostAsync<T>(HttpClient client, string route, object data)
    {
        using var result = await client.PostAsJsonAsync(Route(route), data);
        await ExpectSuccessAsync(result);
        return (await result.Content.ReadFromJsonAsync<T>())!;
    }

    internal static async Task PutAsync(HttpClient client, string route, object? data = null)
    {
        using var result = await client.PutAsJsonAsync(Route(route), data);
        await ExpectSuccessAsync(result);
    }

    internal static Task<ContactRevision> ImportAsync(HttpClient gm, string campaign, string source, string text,
        string visibility, int previous = 0)
        => PostAsync<ContactRevision>(gm, $"{campaign}/sources", new ContactImport(source, text, "markdown", visibility, previous));

    internal static Task<ContactLocation> ExploreAsync(HttpClient client, string campaign, string destination)
        => PostAsync<ContactLocation>(client, $"{campaign}/explore", new { destination });

    private static async Task ExpectSuccessAsync(HttpResponseMessage response)
        => Assert.True(response.IsSuccessStatusCode, $"{response.StatusCode} {await response.Content.ReadAsStringAsync()}");

    private static string Key(params string[] values)
        => string.Join("|", values.Select(value => value.Trim().ToLowerInvariant()));

    private static bool HasSecret(ContactEntry entry, string secret)
        => entry.Value.Contains(secret, StringComparison.OrdinalIgnoreCase)
           || entry.Citation.Quote.Contains(secret, StringComparison.OrdinalIgnoreCase);

    private static bool HasExactCitation(ContactCitation citation, string notes, string atlas)
    {
        var text = citation.SourceId == "atlas" ? atlas : notes;
        var hash = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(text)));
        return citation.Revision == 1 && citation.Hash == hash && citation.Offset >= 0 &&
            citation.Length <= text.Length - citation.Offset && text.Substring(citation.Offset, citation.Length) == citation.Quote;
    }
}
