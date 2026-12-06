using System.Collections.Concurrent;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using GAE.Engine.WorldForge;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;

namespace GAE.Integration.Tests;

public sealed class GreatLibraryTests(GreatLibraryFixture factory) : IClassFixture<GreatLibraryFixture>
{
    [Fact]
    public async Task ReviewedUploadGroundsSharedPlayAfterItsReleasePoint()
    {
        const string campaign = "library-weir";
        var setting = ContactCorpus.Settings[0];
        using var gm = factory.CreateAdminClient();
        using var player = factory.CreateUserClient();
        using var other = await factory.CreateRegisteredClientAsync("library-outsider", FirstContactPanel.LocalTestPassword);
        FirstContactPanel.EnableWrites(gm, player);
        await CreateCampaignAsync(gm, campaign);

        var paragraphs = setting.Drafts.Take(setting.Entries.Length).Select(draft => draft.Quote).ToArray();
        var extracted = string.Join("\n\n", paragraphs);
        var extractedHash = Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(extracted)));
        var html = $"<article><h1>Harbor ledger</h1>{string.Concat(paragraphs.Select(text => $"<p>{text}</p>"))}" +
                   "<script>False Dock is a location.</script></article>";
        var id = Guid.NewGuid();
        var queued = await UploadAsync(gm, campaign, id, "atlas", html);
        Assert.Equal(id, queued.Id);
        var finished = await UntilAsync(gm, campaign, id, job => job.Status is "complete" or "failed");
        Assert.True(finished.Status == "complete", finished.Message);
        Assert.Equal(1, finished.Revision);
        Assert.Equal(finished.Total, finished.Completed);
        Assert.Equal("complete", (await UploadAsync(gm, campaign, id, "atlas", html)).Status);

        var editor = await ClaimsAsync(gm, campaign);
        Assert.Equal(paragraphs.Length, editor.Length);
        Assert.All(editor, entry =>
        {
            Assert.Equal("pending", entry.Decision);
            Assert.Equal("Harbor ledger", entry.Citation.Locator!.Section);
            Assert.Equal(extractedHash, entry.Citation.Hash);
            Assert.Equal(entry.Citation.Quote, extracted.Substring(entry.Citation.Offset, entry.Citation.Length));
            Assert.NotNull(entry.Citation.OriginalHash);
        });
        Assert.Empty(await ClaimsAsync(player, campaign));
        using (var denied = await other.GetAsync(FirstContactPanel.Route($"{campaign}/library/claims")))
            Assert.Equal(HttpStatusCode.NotFound, denied.StatusCode);

        await FirstContactPanel.PutAsync(gm, $"{campaign}/library/sources/atlas/authority", new LibraryAuthority(65, 30, 2));
        foreach (var entry in editor)
            await ReviewAsync(gm, campaign, entry, entry.Predicate == "sound"
                ? new LibraryReview("corrected", "three quiet bells", "Compare the night-shift ledger.")
                : new LibraryReview("approved"));
        Assert.Empty(await ClaimsAsync(player, campaign));
        using (var locked = await player.PostAsJsonAsync(FirstContactPanel.Route($"{campaign}/explore"), new { destination = setting.Alias }))
            Assert.Equal(HttpStatusCode.NotFound, locked.StatusCode);

        await FirstContactPanel.PutAsync(gm, $"{campaign}/library/timeline", new { point = 2 });
        var reviewed = Assert.Single(await ClaimsAsync(player, campaign), entry => entry.Predicate == "sound");
        Assert.Equal("three quiet bells", reviewed.Value);
        Assert.Equal("gm", reviewed.Origin);
        Assert.Equal(65, reviewed.Authority);
        Assert.Null(reviewed.ReviewNote);
        Assert.Equal(editor.Single(entry => entry.Predicate == "sound").Citation, reviewed.Citation);
        var arrived = await FirstContactPanel.ExploreAsync(player, campaign, setting.Alias);
        Assert.Equal(setting.Place, arrived.Scene.Name);
        Assert.Equal(setting.Npc, arrived.Scene.Npc);
        Assert.Equal(setting.Object, arrived.Scene.Object);
        Assert.All(arrived.Scene.Evidence, citation => Assert.Equal("Harbor ledger", citation.Locator!.Section));
        Assert.Equal(arrived.Scene.Id, (await FirstContactPanel.ExploreAsync(player, campaign, setting.Place)).Scene.Id);
    }

    [Fact]
    public async Task CancelAndRetryKeepCompletedSegmentsWithoutPublishingAnIncompleteRevision()
    {
        const string campaign = "library-resume";
        const string first = "Pump Gallery is a location.";
        using var gm = factory.CreateAdminClient();
        FirstContactPanel.EnableWrites(gm);
        await CreateCampaignAsync(gm, campaign);
        var before = factory.Model.CallsFor(first);
        var queued = await UploadAsync(gm, campaign, Guid.NewGuid(), "checkpoint",
            $"<h1>First record</h1><p>{first}</p><h2>Second record</h2><p>{GreatLibraryModel.Second}</p>");
        try
        {
            await factory.Model.SecondStarted.Task.WaitAsync(TimeSpan.FromSeconds(20));
            var compiling = await UntilAsync(gm, campaign, queued.Id, job => job.Completed == 1);
            Assert.Equal("compiling", compiling.Status);
            Assert.Equal(2, compiling.Total);
            Assert.Empty(await ClaimsAsync(gm, campaign));
            await FirstContactPanel.PutAsync(gm, $"{campaign}/library/imports/{queued.Id}/cancel");
            Assert.Equal(1, (await UntilAsync(gm, campaign, queued.Id, job => job.Status == "cancelled")).Completed);
            await FirstContactPanel.PutAsync(gm, $"{campaign}/library/imports/{queued.Id}/retry");
        }
        finally
        {
            factory.Model.AllowSecond.TrySetResult();
        }

        var finished = await UntilAsync(gm, campaign, queued.Id, job => job.Status is "complete" or "failed");
        Assert.True(finished.Status == "complete", finished.Message);
        Assert.Equal(2, finished.Completed);
        Assert.Equal(before + 1, factory.Model.CallsFor(first));
        Assert.Equal(2, factory.Model.CallsFor(GreatLibraryModel.Second));
    }

    private static async Task CreateCampaignAsync(HttpClient gm, string id)
    {
        using var created = await gm.PostAsJsonAsync(FirstContactPanel.Route("campaigns"), new ContactCampaign(id, "Harbor Archive", "Quiet and practical"));
        created.EnsureSuccessStatusCode();
        await FirstContactPanel.PutAsync(gm, $"{id}/members/user");
    }

    internal static async Task<LibraryJob> UploadAsync(HttpClient gm, string campaign, Guid id, string source, string html,
        string visibility = "public", int revision = 0)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(id.ToString()), "Id");
        form.Add(new StringContent(source), "Source");
        form.Add(new StringContent("html"), "Format");
        form.Add(new StringContent(visibility), "Visibility");
        form.Add(new StringContent(revision.ToString(System.Globalization.CultureInfo.InvariantCulture)), "ExpectedRevision");
        form.Add(new ByteArrayContent(Encoding.UTF8.GetBytes(html)), "File", "archive.html");
        using var response = await gm.PostAsync(FirstContactPanel.Route($"{campaign}/library/imports"), form);
        Assert.True(response.StatusCode == HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<LibraryJob>())!;
    }

    internal static async Task<LibraryJob> UntilAsync(HttpClient gm, string campaign, Guid id, Func<LibraryJob, bool> predicate,
        TimeSpan? budget = null)
    {
        using var timeout = new CancellationTokenSource(budget ?? TimeSpan.FromSeconds(20));
        LibraryJob? last = null;
        try
        {
            while (true)
            {
                var jobs = await gm.GetFromJsonAsync<LibraryJob[]>(FirstContactPanel.Route($"{campaign}/library/imports"), timeout.Token);
                var job = Assert.Single(jobs!, item => item.Id == id);
                last = job;
                if (predicate(job)) return job;
                Assert.False(job.Status == "failed", job.Message);
                await Task.Delay(75, timeout.Token);
            }
        }
        catch (OperationCanceledException) when (timeout.IsCancellationRequested)
        {
            throw new TimeoutException($"Import {id} did not reach the expected condition. Last receipt: {last}");
        }
    }

    private static Task<ContactEntry[]> ClaimsAsync(HttpClient client, string campaign)
        => FirstContactPanel.GetAsync<ContactEntry[]>(client, $"{campaign}/library/claims");

    private static Task ReviewAsync(HttpClient gm, string campaign, ContactEntry entry, LibraryReview decision)
        => FirstContactPanel.PutAsync(gm, $"{campaign}/library/claims/{Uri.EscapeDataString(entry.Id)}", decision);
}

public sealed class GreatLibraryFixture : FirstContactFixture
{
    internal GreatLibraryModel Model { get; } = new();

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        base.ConfigureWebHost(builder);
        builder.ConfigureAppConfiguration((_, config) => config.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["FirstContact:Library:Enabled"] = "true"
        }));
        builder.ConfigureServices(services =>
        {
            services.RemoveAll<IFirstContactModel>();
            services.AddSingleton<IFirstContactModel>(Model);
        });
    }
}

internal sealed class GreatLibraryModel : IFirstContactModel
{
    internal const string Second = "The harbor register closes at sunset.";
    internal readonly TaskCompletionSource SecondStarted = new(TaskCreationOptions.RunContinuationsAsynchronously);
    internal readonly TaskCompletionSource AllowSecond = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ConcurrentDictionary<string, int> _calls = new();
    private readonly ScriptedContactModel _inner = new();

    public string CompilerVersion => _inner.CompilerVersion;
    internal int CallsFor(string text) => _calls.GetValueOrDefault(text);

    public async Task<IReadOnlyList<ContactDraft>> ExtractAsync(string text, CancellationToken ct)
    {
        var attempt = _calls.AddOrUpdate(text, 1, (_, count) => count + 1);
        if (text == Second && attempt == 1)
        {
            SecondStarted.TrySetResult();
            await AllowSecond.Task.WaitAsync(ct);
        }
        return await _inner.ExtractAsync(text, ct);
    }

    public Task<ContactSceneDraft> GenerateAsync(ContactSceneInput input, CancellationToken ct)
        => _inner.GenerateAsync(input, ct);
}
