using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.RegularExpressions;

namespace GAE.Engine.WorldForge;

/// <summary>Fetches public article HTML over an allowlisted, address-pinned connection with a bounded crawl.</summary>
public sealed class LibraryWikiReader : ILibraryWikiReader, IDisposable
{
    private const string Agent = "GAE-WorldForge";
    private readonly HashSet<string> _hosts;
    private readonly int _maxPages;
    private readonly int _maxBytes;
    private readonly TimeSpan _delay;
    private readonly HttpClient _http;

    /// <summary>Defines deployment budgets and permits only explicitly configured DNS hosts.</summary>
    public LibraryWikiReader(IEnumerable<string> hosts, int maxPages, int maxBytes, int minimumDelayMs)
        : this(hosts, maxPages, maxBytes, minimumDelayMs, null)
    {
    }

    internal LibraryWikiReader(IEnumerable<string> hosts, int maxPages, int maxBytes, int minimumDelayMs,
        HttpMessageHandler? transport)
    {
        _hosts = hosts.Select(host => host.Trim()).Where(host => Uri.CheckHostName(host) == UriHostNameType.Dns)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        _maxPages = Math.Clamp(maxPages, 1, 40);
        _maxBytes = Math.Clamp(maxBytes, 65536, LibraryDocumentReader.MaxUploadBytes);
        _delay = TimeSpan.FromMilliseconds(Math.Clamp(minimumDelayMs, 250, 3000));
        _http = new HttpClient(transport ?? new SocketsHttpHandler
        {
            AllowAutoRedirect = false, UseProxy = false, UseCookies = false, ConnectTimeout = TimeSpan.FromSeconds(6),
            PooledConnectionLifetime = TimeSpan.FromMinutes(2), ConnectCallback = ConnectPublicAsync,
            MaxConnectionsPerServer = 1, MaxResponseHeadersLength = 32
        }) { Timeout = Timeout.InfiniteTimeSpan };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd(Agent + "/1.0");
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<LibraryWikiPage>> ReadAsync(string url, int pageLimit, CancellationToken ct)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var root) || !Allowed(root) || !Article(root))
            throw new FirstContactException(400, "Use a public HTTPS article on an allowlisted wiki host.");
        if (pageLimit < 1 || pageLimit > _maxPages)
            throw new FirstContactException(400, $"This deployment allows up to {_maxPages} article requests per wiki import.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(110));
        try
        {
            return await CrawlAsync(root, pageLimit, deadline.Token);
        }
        catch (Exception exception) when (exception is HttpRequestException or IOException ||
            exception is OperationCanceledException && !ct.IsCancellationRequested)
        {
            throw new FirstContactException(422, "The wiki could not be reached safely within the import budget. Check access or upload an authorized export.");
        }
    }

    private async Task<IReadOnlyList<LibraryWikiPage>> CrawlAsync(Uri root, int pageLimit, CancellationToken ct)
    {
        var robotsAddress = new Uri(root, "/robots.txt");
        var robots = await GetAsync(robotsAddress, 512_000, robots: true, ct);
        var rules = ParseRobots(robots?.Text ?? "");
        if (!PermittedByRobots(root, rules))
            throw new FirstContactException(403, "The site's crawl policy disallows that article.");
        var pages = new List<LibraryWikiPage>();
        var pending = new Queue<Uri>();
        pending.Enqueue(root);
        var seen = new HashSet<string>(StringComparer.Ordinal) { root.AbsolutePath };
        var remainingBytes = _maxBytes - (robots?.Size ?? 0);
        while (pending.TryDequeue(out var next) && pages.Count < pageLimit)
        {
            await Task.Delay(_delay, ct);
            var page = await GetAsync(next, Math.Min(remainingBytes, 2 * 1024 * 1024), robots: false, ct)
                ?? throw new FirstContactException(422, "The wiki article is unavailable.");
            pages.Add(new LibraryWikiPage(next.AbsoluteUri, page.Text));
            remainingBytes -= page.Size;
            if (pages.Count >= pageLimit)
                break;
            foreach (var href in LibraryDocumentReader.ReadHtml(page.Text, new LibraryLocator(), ct).Links)
            {
                if (pending.Count >= pageLimit - pages.Count)
                    break;
                if (!Uri.TryCreate(next, href, out var link) || !Allowed(link) || link.IdnHost != root.IdnHost || !Article(link) ||
                    !PermittedByRobots(link, rules) || !seen.Add(link.AbsolutePath))
                    continue;
                pending.Enqueue(link);
            }
        }
        return pages;
    }

    private bool Allowed(Uri uri) => uri.Scheme == Uri.UriSchemeHttps && uri.IsDefaultPort && uri.UserInfo.Length == 0 &&
        uri.HostNameType == UriHostNameType.Dns && _hosts.Contains(uri.IdnHost) && uri.Query.Length == 0 && uri.Fragment.Length == 0;

    private static bool Article(Uri uri)
    {
        var path = Uri.UnescapeDataString(uri.AbsolutePath);
        return path.StartsWith("/wiki/", StringComparison.Ordinal) && path.Length is > 6 and <= 600 &&
            !path[6..].Contains(':') && !path.Any(char.IsControl);
    }

    private async Task<RemoteText?> GetAsync(Uri address, int byteLimit, bool robots, CancellationToken ct)
    {
        if (byteLimit <= 0)
            throw new FirstContactException(413, "The wiki import reached its configured size limit.");
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(TimeSpan.FromSeconds(12));
        using var response = await _http.GetAsync(address, HttpCompletionOption.ResponseHeadersRead, deadline.Token);
        if (robots && response.StatusCode is HttpStatusCode.NotFound or HttpStatusCode.Gone)
            return null;
        if (!response.IsSuccessStatusCode || response.Content.Headers.ContentEncoding.Count > 0)
            throw new FirstContactException(422, "The wiki refused access, redirected, or returned an unsupported response. Use its direct authorized article URL or upload an export.");
        var type = response.Content.Headers.ContentType?.MediaType;
        if (robots ? type is not (null or "text/plain") : type is not ("text/html" or "application/xhtml+xml"))
            throw new FirstContactException(422, "The wiki did not provide a supported text response.");
        if (response.Content.Headers.ContentLength > byteLimit)
            throw new FirstContactException(413, "A wiki response exceeds the configured import size limit.");
        await using var stream = await response.Content.ReadAsStreamAsync(deadline.Token);
        using var bytes = new MemoryStream();
        var buffer = new byte[16384];
        int read;
        while ((read = await stream.ReadAsync(buffer, deadline.Token)) != 0)
        {
            if (bytes.Length + read > byteLimit)
                throw new FirstContactException(413, "A wiki response exceeds the configured import size limit.");
            bytes.Write(buffer, 0, read);
        }
        return new RemoteText(Encoding.UTF8.GetString(bytes.GetBuffer(), 0, (int)bytes.Length), (int)bytes.Length);
    }

    private async ValueTask<Stream> ConnectPublicAsync(SocketsHttpConnectionContext context, CancellationToken ct)
    {
        var destination = context.DnsEndPoint;
        if (destination.Port != 443 || !_hosts.Contains(destination.Host))
            throw new HttpRequestException("Wiki endpoint rejected by policy.");
        var addresses = await Dns.GetHostAddressesAsync(destination.Host, AddressFamily.InterNetwork, ct);
        if (addresses.Length == 0 || addresses.Any(address => !IsPublicAddress(address)))
            throw new HttpRequestException("Wiki DNS response is outside public IPv4 space.");
        // TLS still validates the configured DNS host. The socket uses the verified address, without a second DNS lookup.
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
        try
        {
            await socket.ConnectAsync(new IPEndPoint(addresses[0], destination.Port), ct);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }

    internal static bool IsPublicAddress(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork)
            return false;
        var octets = address.GetAddressBytes();
        return octets[0] is > 0 and < 224 and not (10 or 127) &&
            !(octets[0] == 100 && octets[1] is >= 64 and <= 127) &&
            !(octets[0] == 169 && octets[1] == 254) && !(octets[0] == 172 && octets[1] is >= 16 and <= 31) &&
            !(octets[0] == 192 && (octets[1] is 168 || octets[1] == 0 && octets[2] is 0 or 2 || octets[1] == 88 && octets[2] == 99)) &&
            !(octets[0] == 198 && (octets[1] is 18 or 19 || octets[1] == 51 && octets[2] == 100)) &&
            !(octets[0] == 203 && octets[1] == 0 && octets[2] == 113);
    }

    internal sealed record RobotsRule(string Path, bool Allow);
    private sealed record RemoteText(string Text, int Size);

    internal static IReadOnlyList<RobotsRule> ParseRobots(string text)
    {
        var groups = new List<(List<string> Agents, List<RobotsRule> Rules)>();
        var current = (Agents: new List<string>(), Rules: new List<RobotsRule>());
        var hasRule = false;
        using var lines = new StringReader(text.TrimStart('\uFEFF'));
        while (lines.ReadLine() is { } raw)
        {
            var directive = raw.Split('#', 2)[0].Split(':', 2, StringSplitOptions.TrimEntries);
            if (directive.Length != 2)
                continue;
            var name = directive[0].ToLowerInvariant();
            if (name == "user-agent")
            {
                if (hasRule)
                {
                    groups.Add(current);
                    current = ([], []);
                    hasRule = false;
                }
                current.Agents.Add(directive[1]);
            }
            else if (current.Agents.Count > 0 && (name is "allow" or "disallow") &&
                (directive[1].Length == 0 || directive[1].StartsWith('/') && directive[1].Length <= 1500))
            {
                hasRule = true;
                if (directive[1].Length > 0)
                    current.Rules.Add(new RobotsRule(directive[1], name == "allow"));
            }
        }
        groups.Add(current);
        var exact = groups.Where(group => group.Agents.Contains(Agent, StringComparer.OrdinalIgnoreCase)).ToArray();
        return (exact.Length > 0 ? exact : groups.Where(group => group.Agents.Contains("*")).ToArray())
            .SelectMany(group => group.Rules).ToArray();
    }

    internal static bool PermittedByRobots(Uri address, IReadOnlyList<RobotsRule> rules)
    {
        var path = Uri.UnescapeDataString(address.AbsolutePath);
        var matching = rules.OrderByDescending(rule => rule.Path.Length).ThenByDescending(rule => rule.Allow);
        foreach (var rule in matching)
        {
            var pattern = Uri.UnescapeDataString(rule.Path.TrimEnd('$'));
            var prefix = "^" + string.Join(".*", pattern.Split('*').Select(Regex.Escape));
            if (rule.Path.EndsWith('$')) prefix += "$";
            if (Regex.IsMatch(path, prefix, RegexOptions.CultureInvariant | RegexOptions.NonBacktracking))
                return rule.Allow;
        }
        return true;
    }

    /// <summary>Releases the pinned remote transport when the application stops.</summary>
    public void Dispose() => _http.Dispose();
}
