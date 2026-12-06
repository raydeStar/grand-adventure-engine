using System.Collections.Concurrent;
using System.IO.Compression;
using System.Net;
using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text;
using GAE.Engine.Data;
using GAE.Engine.WorldForge;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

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
    public async Task ReviewedPdfAndEpubClaimsKeepTheirArtifactLocators()
    {
        const string campaign = "library-book-formats";
        const string pageText = "Pump Gallery is a location.";
        const string chapterText = "Keeper Sedge is an NPC.";
        const string chapterName = "Harbor watch";
        const string chapterFile = "book/watch.xhtml";

        var pdf = new PdfDocumentBuilder();
        var font = pdf.AddStandard14Font(Standard14Font.Helvetica);
        pdf.AddPage(300, 300);
        pdf.AddPage(300, 300).AddText(pageText, 12, new PdfPoint(24, 240), font);
        using var epub = new MemoryStream();
        using (var archive = new ZipArchive(epub, ZipArchiveMode.Create, leaveOpen: true))
        {
            WriteEntry(archive, "META-INF/container.xml", "<container><rootfiles><rootfile full-path='book/index.opf'/></rootfiles></container>");
            WriteEntry(archive, "book/index.opf", """
                <package><manifest><item id="watch" href="watch.xhtml" media-type="application/xhtml+xml"/></manifest>
                <spine><itemref idref="watch"/></spine></package>
                """);
            WriteEntry(archive, chapterFile, $"<h1>{chapterName}</h1><p>{chapterText}</p>");
        }

        using var gm = factory.CreateAdminClient();
        using var player = factory.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await CreateCampaignAsync(gm, campaign);

        var fixtures = new[]
        {
            (Format: "pdf", Bytes: pdf.Build(), Quote: pageText, Locator: new LibraryLocator(Page: 2)),
            (Format: "epub", Bytes: epub.ToArray(), Quote: chapterText,
                Locator: new LibraryLocator(Chapter: chapterName, Section: chapterName, ArchiveEntry: chapterFile))
        };
        foreach (var fixture in fixtures)
        {
            var queued = await UploadBytesAsync(gm, campaign, Guid.NewGuid(), fixture.Format, fixture.Format, fixture.Bytes);
            var finished = await UntilAsync(gm, campaign, queued.Id, job => job.Status == "complete");
            Assert.Equal(1, finished.Revision);
            Assert.Equal(1, finished.Completed);
        }

        var pending = await ClaimsAsync(gm, campaign);
        Assert.Equal(fixtures.Length, pending.Length);
        Assert.Empty(await ClaimsAsync(player, campaign));
        foreach (var fixture in fixtures)
        {
            var claim = Assert.Single(pending, entry => entry.Citation.SourceId == fixture.Format);
            var citation = claim.Citation;
            Assert.Equal("pending", claim.Decision);
            Assert.Equal(fixture.Quote, citation.Quote);
            Assert.Equal(0, citation.Offset);
            Assert.Equal(fixture.Quote.Length, citation.Length);
            Assert.Equal(fixture.Locator, citation.Locator);
            Assert.Equal(Convert.ToHexStringLower(SHA256.HashData(fixture.Bytes)), citation.OriginalHash);
            await ReviewAsync(gm, campaign, claim, new LibraryReview("approved"));
        }

        var published = await ClaimsAsync(player, campaign);
        Assert.Equal(pending.Length, published.Length);
        foreach (var entry in published)
        {
            Assert.Equal("approved", entry.Decision);
            Assert.Equal(Assert.Single(pending, claim => claim.Id == entry.Id).Citation, entry.Citation);
        }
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

    [Fact]
    public async Task UnchangedWikiPagesRetainTheirCitationsAndSaveAChangedCompilerResult()
    {
        const string campaign = "library-wiki-compiler";
        const string source = "port-wiki";
        using var gm = factory.CreateAdminClient();
        using var player = factory.CreateUserClient();
        FirstContactPanel.EnableWrites(gm, player);
        await CreateCampaignAsync(gm, campaign);

        var id = Guid.NewGuid();
        var first = await ImportWikiAsync(gm, campaign, id, source, 0);
        Assert.Equal(1, first.Revision);
        Assert.Equal(2, first.Completed);
        var original = Assert.Single(await ClaimsAsync(gm, campaign));
        Assert.Equal(GreatLibraryFixture.WikiRoot, original.Citation.Locator!.Url);
        Assert.Equal("Harbor survey", original.Citation.Locator.Section);
        await ReviewAsync(gm, campaign, original, new LibraryReview("approved"));
        Assert.Equal(1, (await ImportWikiAsync(gm, campaign, id, source, 0)).Revision);
        Assert.Equal(1, factory.Wiki.Fetches);

        factory.Model.LibraryCompilerVersion = "original-corpus-script/2";
        try
        {
            var recompiled = await ImportWikiAsync(gm, campaign, Guid.NewGuid(), source, 1);
            Assert.Equal(2, recompiled.Revision);
            Assert.Equal(2, recompiled.Completed);
            Assert.Equal(0, recompiled.Reused);
            var claims = await ClaimsAsync(gm, campaign);
            var carried = Assert.Single(claims, item => item.Predicate == original.Predicate);
            Assert.Equal("approved", carried.Decision);
            Assert.Equal(original.Citation with { Revision = 2 }, carried.Citation);
            var added = Assert.Single(claims, item => item.Predicate == "bell material");
            Assert.Equal("pending", added.Decision);
            Assert.Equal(GreatLibraryFixture.WikiChapter, added.Citation.Locator!.Url);
            Assert.Equal("Tide bell", added.Citation.Locator.Section);
            Assert.Equal(GreatLibraryFixture.WikiBell, added.Citation.Quote);
            Assert.Equal("approved", Assert.Single(await ClaimsAsync(player, campaign)).Decision);

            var sameCompiler = await ImportWikiAsync(gm, campaign, Guid.NewGuid(), source, 2);
            Assert.Equal(2, sameCompiler.Revision);
            Assert.Equal(2, sameCompiler.Reused);
            Assert.Equal(3, factory.Wiki.Fetches);
        }
        finally
        {
            factory.Model.LibraryCompilerVersion = factory.Model.CompilerVersion;
        }
    }

    private static async Task<LibraryJob> ImportWikiAsync(HttpClient gm, string campaign, Guid id, string source, int revision)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(id.ToString()), "Id");
        form.Add(new StringContent(source), "Source");
        form.Add(new StringContent("wiki"), "Format");
        form.Add(new StringContent("public"), "Visibility");
        form.Add(new StringContent(revision.ToString(System.Globalization.CultureInfo.InvariantCulture)), "ExpectedRevision");
        form.Add(new StringContent(GreatLibraryFixture.WikiRoot), "Url");
        form.Add(new StringContent("2"), "PageLimit");
        using var response = await gm.PostAsync(FirstContactPanel.Route($"{campaign}/library/imports"), form);
        Assert.True(response.StatusCode == HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
        return await UntilAsync(gm, campaign, id, job => job.Status == "complete");
    }

    internal static async Task CreateCampaignAsync(HttpClient gm, string id)
    {
        using var created = await gm.PostAsJsonAsync(FirstContactPanel.Route("campaigns"), new ContactCampaign(id, "Harbor Archive", "Quiet and practical"));
        created.EnsureSuccessStatusCode();
        await FirstContactPanel.PutAsync(gm, $"{id}/members/user");
    }

    internal static Task<LibraryJob> UploadAsync(HttpClient gm, string campaign, Guid id, string source, string html,
        string visibility = "public", int revision = 0)
        => UploadBytesAsync(gm, campaign, id, source, "html", Encoding.UTF8.GetBytes(html), visibility, revision);

    private static async Task<LibraryJob> UploadBytesAsync(HttpClient gm, string campaign, Guid id, string source, string format,
        byte[] bytes, string visibility = "public", int revision = 0)
    {
        using var form = new MultipartFormDataContent();
        form.Add(new StringContent(id.ToString()), "Id");
        form.Add(new StringContent(source), "Source");
        form.Add(new StringContent(format), "Format");
        form.Add(new StringContent(visibility), "Visibility");
        form.Add(new StringContent(revision.ToString(System.Globalization.CultureInfo.InvariantCulture)), "ExpectedRevision");
        form.Add(new ByteArrayContent(bytes), "File", $"archive.{format}");
        using var response = await gm.PostAsync(FirstContactPanel.Route($"{campaign}/library/imports"), form);
        Assert.True(response.StatusCode == HttpStatusCode.Accepted, await response.Content.ReadAsStringAsync());
        return (await response.Content.ReadFromJsonAsync<LibraryJob>())!;
    }

    private static void WriteEntry(ZipArchive archive, string path, string value)
    {
        using var writer = new StreamWriter(archive.CreateEntry(path).Open(), new UTF8Encoding(false));
        writer.Write(value);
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

public sealed class GreatLibraryRecoveryTests(GreatLibraryFixture fixture) : IClassFixture<GreatLibraryFixture>
{
    [Fact]
    public async Task ANewWorkerResumesAnExpiredImportLeaseWithoutRecompilingTheFirstSection()
    {
        const string campaign = "library-worker-restart";
        const string first = "Pump Gallery is a location.";
        var id = Guid.NewGuid();
        await using (var interrupted = fixture.WithWebHostBuilder(_ => { }))
        {
            using var gm = await SignInAsync(interrupted);
            await GreatLibraryTests.CreateCampaignAsync(gm, campaign);
            await GreatLibraryTests.UploadAsync(gm, campaign, id, "archive",
                $"<h1>First record</h1><p>{first}</p><h2>Second record</h2><p>{GreatLibraryModel.Second}</p>");
            await fixture.Model.SecondStarted.Task.WaitAsync(TimeSpan.FromSeconds(20));
            var compiling = await GreatLibraryTests.UntilAsync(gm, campaign, id, job => job.Completed == 1);
            Assert.Equal("compiling", compiling.Status);
            await using var database = await interrupted.Services.GetRequiredService<IDbContextFactory<GaeDbContext>>().CreateDbContextAsync();
            Assert.Equal(1, await database.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE fc_import_job SET lease_until=clock_timestamp()
                WHERE campaign={campaign} AND id={id} AND status='compiling' AND completed=1
                """));
        }

        await using var restarted = fixture.WithWebHostBuilder(_ => { });
        using var resumed = await SignInAsync(restarted);
        var finished = await GreatLibraryTests.UntilAsync(resumed, campaign, id, job => job.Status == "complete");
        Assert.Equal(1, finished.Revision);
        Assert.Equal(2, finished.Completed);
        Assert.Equal(1, fixture.Model.CallsFor(first));
        Assert.Equal(2, fixture.Model.CallsFor(GreatLibraryModel.Second));
        var claims = await FirstContactPanel.GetAsync<ContactEntry[]>(resumed, $"{campaign}/library/claims");
        var entry = Assert.Single(claims);
        Assert.Equal("pending", entry.Decision);
        Assert.Equal(first, entry.Citation.Quote);
    }

    private static async Task<HttpClient> SignInAsync(WebApplicationFactory<Program> host)
    {
        var client = host.CreateClient();
        using var response = await client.PostAsJsonAsync("/api/dashboard/auth/login", new
        {
            username = GaeWebApplicationFactory.DefaultAdminUsername,
            password = GaeWebApplicationFactory.DefaultAdminPassword
        });
        response.EnsureSuccessStatusCode();
        FirstContactPanel.EnableWrites(client);
        return client;
    }
}

public sealed class GreatLibraryFixture : FirstContactFixture
{
    internal const string WikiRoot = "https://archive.example/wiki/Harbor";
    internal const string WikiChapter = "https://archive.example/wiki/Tide_Bell";
    internal const string WikiBell = "The tide bell is made of copper.";
    internal GreatLibraryModel Model { get; } = new();
    internal ScriptedWikiReader Wiki { get; } = new();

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
            services.RemoveAll<ILibraryWikiReader>();
            services.AddSingleton<ILibraryWikiReader>(Wiki);
        });
    }

    internal sealed class ScriptedWikiReader : ILibraryWikiReader
    {
        private int _fetches;
        internal int Fetches => Volatile.Read(ref _fetches);

        public Task<IReadOnlyList<LibraryWikiPage>> ReadAsync(string url, int pageLimit, CancellationToken ct)
        {
            ct.ThrowIfCancellationRequested();
            if (url != WikiRoot || pageLimit != 2)
                throw new InvalidOperationException("The library did not preserve the wiki import request.");
            Interlocked.Increment(ref _fetches);
            return Task.FromResult<IReadOnlyList<LibraryWikiPage>>([
                new(WikiRoot, "<article><h1>Harbor survey</h1><p>Pump Gallery is a location.</p></article>"),
                new(WikiChapter, $"<article><h1>Tide bell</h1><p>{WikiBell}</p></article>")]);
        }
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
    public string LibraryCompilerVersion { get; set; } = "original-corpus-script/1";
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

    public async Task<IReadOnlyList<ContactDraft>> ExtractLibraryAsync(string text, CancellationToken ct)
    {
        var drafts = await ExtractAsync(text, ct);
        return LibraryCompilerVersion != CompilerVersion && text == GreatLibraryFixture.WikiBell
            ? [..drafts, new ContactDraft("fact", "tide bell", "bell material", "copper", GreatLibraryFixture.WikiBell, false)]
            : drafts;
    }
}
