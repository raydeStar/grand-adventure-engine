using System.Net;
using System.Text;
using GAE.Engine.WorldForge;

namespace GAE.Engine.Tests;

public sealed class LibraryWikiReaderTests
{
    private const string Host = "chronicle.example";
    private const string Root = "https://chronicle.example/wiki/Rain_Archive";
    private const string Chapter = "https://chronicle.example/wiki/Blue_Key";

    [Fact]
    public async Task CrawlFollowsAllowedArticlesWithinTheBudgetAndPreservesTheirUrls()
    {
        var transport = new WikiTransport(request => request.AbsolutePath switch
        {
            "/robots.txt" => Text("User-agent: *\nDisallow: /wiki/Closed_Stacks", "text/plain"),
            "/wiki/Rain_Archive" => Text("""
                <article><h1>Rain Archive</h1><p>Sera watches the archives.</p>
                <a href="/wiki/Closed_Stacks">Closed stacks</a>
                <a href="https://other.example/wiki/Blue_Key">Another chronicle</a>
                <a href="/wiki/Rain_Archive">Rain Archive</a>
                <a href="/wiki/Blue_Key">Blue key</a>
                <a href="/wiki/Dry_Box">Dry box</a></article>
                """),
            "/wiki/Blue_Key" => Text("<article><h1>Blue Key</h1><p>The key belongs to Sera.</p></article>"),
            _ => throw new InvalidOperationException($"Unexpected wiki request to {request}.")
        });
        using var reader = new LibraryWikiReader([Host, "other.example"], 2, 65536, 250, transport);

        var pages = await reader.ReadAsync(Root, 2, CancellationToken.None);
        var document = LibraryDocumentReader.ReadWiki(pages, CancellationToken.None);

        Assert.Equal([$"https://{Host}/robots.txt", Root, Chapter], transport.Requests);
        Assert.Equal([Root, Chapter], document.Parts.Select(part => part.Locator!.Url));
        Assert.Contains("The key belongs to Sera.", document.Parts[1].Text);
    }

    [Fact]
    public async Task EmptyDisallowEndsTheNamedCrawlerGroupBeforeTheWildcardGroup()
    {
        var transport = new WikiTransport(request => request.AbsolutePath == "/robots.txt"
            ? Text("User-agent: GAE-WorldForge\nDisallow:\nUser-agent: *\nDisallow: /wiki/", "text/plain")
            : Text("<article><p>Sera watches the archives.</p></article>"));
        using var reader = new LibraryWikiReader([Host], 1, 65536, 250, transport);

        Assert.Equal(Root, Assert.Single(await reader.ReadAsync(Root, 1, CancellationToken.None)).Url);
        Assert.Equal([$"https://{Host}/robots.txt", Root], transport.Requests);
    }

    [Fact]
    public async Task RejectedRootIsNeverRequested()
    {
        var transport = new WikiTransport(_ => Text("User-agent: *\nDisallow: /wiki/", "text/plain"));
        using var reader = new LibraryWikiReader([Host], 1, 65536, 250, transport);

        var error = await Assert.ThrowsAsync<FirstContactException>(() => reader.ReadAsync(Root, 1, CancellationToken.None));

        Assert.Equal(403, error.Status);
        Assert.Equal($"https://{Host}/robots.txt", Assert.Single(transport.Requests));
    }

    [Fact]
    public async Task CrawlEnforcesOneByteBudgetAcrossAllResponses()
    {
        var transport = new WikiTransport(request => request.AbsolutePath switch
        {
            "/robots.txt" => Text("User-agent: *\nDisallow:", "text/plain"),
            "/wiki/Rain_Archive" => Text($"<article><p>{new string('a', 33_000)}</p><a href='/wiki/Blue_Key'>Blue key</a></article>"),
            "/wiki/Blue_Key" => Text($"<article><p>{new string('b', 33_000)}</p></article>"),
            _ => throw new InvalidOperationException($"Unexpected wiki request to {request}.")
        });
        using var reader = new LibraryWikiReader([Host], 2, 65536, 250, transport);

        var error = await Assert.ThrowsAsync<FirstContactException>(() => reader.ReadAsync(Root, 2, CancellationToken.None));

        Assert.Equal(413, error.Status);
        Assert.Equal([$"https://{Host}/robots.txt", Root, Chapter], transport.Requests);
    }

    private static HttpResponseMessage Text(string body, string mediaType = "text/html") => new(HttpStatusCode.OK)
    {
        Content = new StringContent(body, Encoding.UTF8, mediaType)
    };

    private sealed class WikiTransport(Func<Uri, HttpResponseMessage> respond) : HttpMessageHandler
    {
        internal List<string> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var address = request.RequestUri!;
            Requests.Add(address.AbsoluteUri);
            return Task.FromResult(respond(address));
        }
    }
}
