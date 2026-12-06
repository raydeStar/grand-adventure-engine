using System.IO.Compression;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using AngleSharp.Dom;
using AngleSharp.Html.Parser;
using UglyToad.PdfPig;
using UglyToad.PdfPig.DocumentLayoutAnalysis.TextExtractor;

namespace GAE.Engine.WorldForge;

internal static partial class LibraryDocumentReader
{
    internal const int MaxUploadBytes = 24 * 1024 * 1024;
    internal const int MaxTextLength = 2_000_000;
    internal const int MaxPages = 1_200;
    private const int MaxChapterBytes = 2 * 1024 * 1024;
    private const int MaxArchiveEntries = 4_000;
    private static readonly UTF8Encoding Utf8 = new(false, true);

    internal static LibraryDocument Read(string format, byte[] payload, CancellationToken ct)
    {
        try
        {
            return CheckSize(format switch
            {
                "text" or "markdown" => new([new LibraryPart(Decode(payload), null)]),
                "html" => new(ReadHtml(Decode(payload), new LibraryLocator(), ct).Parts),
                "epub" => ReadEpub(payload, ct),
                "pdf" => ReadPdf(payload, ct),
                _ => throw new FirstContactException(400, "Choose a supported library format.")
            });
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or FirstContactException or OutOfMemoryException))
        {
            throw new FirstContactException(422, "The document could not be read. Check its format and remove any password protection.");
        }
    }

    internal static LibraryDocument ReadWiki(IReadOnlyList<LibraryWikiPage> pages, CancellationToken ct)
        => CheckSize(new LibraryDocument(pages.SelectMany(page =>
            ReadHtml(page.Html, new LibraryLocator(Url: page.Url), ct).Parts).ToArray()));

    internal static (IReadOnlyList<LibraryPart> Parts, IReadOnlyList<string> Links) ReadHtml(string text,
        LibraryLocator locator, CancellationToken ct)
    {
        ct.ThrowIfCancellationRequested();
        var document = new HtmlParser().ParseDocument(text);
        var root = document.QuerySelector(".mw-parser-output, main article, article, main") ?? document.Body;
        if (root is null)
            return ([], []);
        foreach (var element in root.QuerySelectorAll("script, style, template, noscript, nav, footer, iframe, svg, form, .mw-editsection, .navbox, [hidden]"))
            element.Remove();
        var links = root.QuerySelectorAll("a[href]").Select(anchor => anchor.GetAttribute("href")!)
            .Distinct(StringComparer.Ordinal).Take(300).ToArray();
        var blocks = new List<LibraryPart>();
        var headings = new string?[6];
        var body = new StringBuilder();
        var current = locator;
        foreach (var node in root.ChildNodes)
            Append(node, 0);
        FinishSection();
        return (blocks, links);

        void FinishSection()
        {
            var content = BlockBoundary().Replace(body.ToString(), "\n\n").Trim();
            if (content.Length > 0)
                blocks.Add(new LibraryPart(content, current));
            body.Clear();
        }

        void Append(INode node, int depth)
        {
            ct.ThrowIfCancellationRequested();
            if (depth > 160)
                throw new FirstContactException(422, "The HTML contains deeply nested content. Export a simplified page and retry.");
            if (node is IText leaf)
            {
                body.Append(WhiteSpace().Replace(leaf.Data, " "));
                return;
            }
            if (node is not IElement element)
                return;
            var tag = element.LocalName;
            if (tag.Length == 2 && tag[0] == 'h' && tag[1] is >= '1' and <= '6')
            {
                FinishSection();
                var index = tag[1] - '1';
                var title = Clip(WhiteSpace().Replace(element.TextContent, " ").Trim(), 150);
                headings[index] = title;
                Array.Clear(headings, index + 1, headings.Length - index - 1);
                var section = string.Join(" / ", headings.OfType<string>());
                current = locator with { Section = Clip(section, 260) };
                return;
            }
            var block = tag is "p" or "li" or "blockquote" or "pre" or "div" or "section" or "tr" or "figcaption" or "dd" or "dt";
            if (block)
                body.Append("\n\n");
            if (tag is "br" or "td" or "th")
                body.Append(' ');
            foreach (var child in element.ChildNodes)
                Append(child, depth + 1);
            if (block)
                body.Append("\n\n");
        }
    }

    private static LibraryDocument ReadPdf(byte[] payload, CancellationToken ct)
    {
        using var pdf = PdfDocument.Open(payload);
        if (pdf.NumberOfPages > MaxPages)
            throw new FirstContactException(413, $"A library document can contain up to {MaxPages} pages.");
        var parts = new List<LibraryPart>();
        var empty = new List<int>();
        var length = 0;
        foreach (var page in pdf.GetPages())
        {
            ct.ThrowIfCancellationRequested();
            var body = ContentOrderTextExtractor.GetText(page).Replace("\0", "").Trim();
            if (string.IsNullOrWhiteSpace(body))
                empty.Add(page.Number);
            else
            {
                length += body.Length + 2;
                if (length > MaxTextLength)
                    throw new FirstContactException(413, "The extracted document is too large. Split it into separate sources.");
                parts.Add(new LibraryPart(body, new LibraryLocator(Page: page.Number)));
            }
        }
        if (parts.Count == 0)
            throw new FirstContactException(422, "The PDF has no extractable text. Run local OCR and upload the searchable PDF again.");
        return new LibraryDocument(parts, empty.Count == 0 ? null :
            $"{empty.Count} PDF page(s) had no extractable text, including {string.Join(", ", empty.Take(8))}. Run local OCR to include them.");
    }

    private static LibraryDocument ReadEpub(byte[] payload, CancellationToken ct)
    {
        using var stream = new MemoryStream(payload, writable: false);
        using var epub = new ZipArchive(stream, ZipArchiveMode.Read);
        if (epub.Entries.Count > MaxArchiveEntries)
            throw new FirstContactException(413, "The EPUB contains too many archive entries.");
        var container = ReadXml(epub, "META-INF/container.xml");
        var root = container.Descendants().First(item => item.Name.LocalName == "rootfile");
        var opfPath = ArchivePath("", (string?)root.Attribute("full-path") ?? throw new InvalidDataException());
        var opf = ReadXml(epub, opfPath);
        var manifest = opf.Descendants().Where(item => item.Name.LocalName == "manifest").Single().Elements()
            .Where(item => item.Name.LocalName == "item" && (string?)item.Attribute("media-type") is "application/xhtml+xml" or "text/html")
            .ToDictionary(item => (string)item.Attribute("id")!, item => (string)item.Attribute("href")!, StringComparer.Ordinal);
        var spine = opf.Descendants().Where(item => item.Name.LocalName == "spine").Single().Elements()
            .Where(item => item.Name.LocalName == "itemref" && (string?)item.Attribute("linear") != "no")
            .Select(item => (string)item.Attribute("idref")!).ToArray();
        if (spine.Length > MaxPages)
            throw new FirstContactException(413, "The EPUB contains too many reading sections.");
        var parts = new List<LibraryPart>();
        var sectionNumber = 0;
        var length = 0;
        var readBytes = 0L;
        var slash = opfPath.LastIndexOf('/');
        var folder = slash < 0 ? "" : opfPath[..(slash + 1)];
        foreach (var id in spine)
        {
            ct.ThrowIfCancellationRequested();
            if (!manifest.TryGetValue(id, out var reference))
                continue;
            var path = ArchivePath(folder, reference);
            var entry = GetEntry(epub, path);
            readBytes += entry.Length;
            if (readBytes > MaxUploadBytes * 2L)
                throw new FirstContactException(413, "The EPUB's reading content exceeds the uncompressed size limit.");
            sectionNumber++;
            var html = ReadChapter(entry);
            var content = ReadHtml(html, new LibraryLocator(Chapter: $"Chapter {sectionNumber}", ArchiveEntry: path), ct).Parts;
            var heading = content.Select(part => part.Locator?.Section?.Split(" / ", 2)[0]).FirstOrDefault(value => !string.IsNullOrEmpty(value));
            if (heading is not null)
                content = content.Select(part => part with { Locator = part.Locator! with { Chapter = heading } }).ToArray();
            length += content.Sum(part => part.Text.Length + 2);
            if (length > MaxTextLength)
                throw new FirstContactException(413, "The extracted document is too large. Split it into separate sources.");
            parts.AddRange(content);
        }
        return new LibraryDocument(parts);
    }

    private static string ReadChapter(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var output = new MemoryStream((int)entry.Length);
        var buffer = new byte[16_384];
        int count;
        while ((count = stream.Read(buffer)) > 0)
        {
            if (output.Length + count > MaxChapterBytes)
                throw new FirstContactException(413, "An EPUB reading section exceeds the size limit.");
            output.Write(buffer, 0, count);
        }
        return Decode(output.ToArray());
    }

    private static ZipArchiveEntry GetEntry(ZipArchive epub, string path)
    {
        var entry = epub.GetEntry(path) ?? throw new InvalidDataException();
        if (entry.Length > MaxChapterBytes)
            throw new FirstContactException(413, "An EPUB reading section exceeds the size limit.");
        return entry;
    }

    private static XDocument ReadXml(ZipArchive epub, string path)
    {
        using var stream = GetEntry(epub, path).Open();
        using var reader = XmlReader.Create(stream, new XmlReaderSettings
        {
            DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxChapterBytes
        });
        return XDocument.Load(reader);
    }

    private static string ArchivePath(string folder, string reference)
    {
        var decoded = Uri.UnescapeDataString(reference.Split('#', 2)[0]);
        if (decoded.StartsWith('/') || decoded.Contains('\\') || decoded.Contains(':') || decoded.Contains('?'))
            throw new InvalidDataException();
        var path = new List<string>();
        foreach (var component in (folder + decoded).Split('/', StringSplitOptions.RemoveEmptyEntries))
        {
            if (component == "..")
            {
                if (path.Count == 0) throw new InvalidDataException();
                path.RemoveAt(path.Count - 1);
            }
            else if (component != ".") path.Add(component);
        }
        return string.Join('/', path);
    }

    private static LibraryDocument CheckSize(LibraryDocument document)
    {
        if (document.Parts.Sum(part => (long)part.Text.Length + 2) > MaxTextLength)
            throw new FirstContactException(413, "The extracted document is too large. Split it into separate sources.");
        if (!document.Parts.Any(part => !string.IsNullOrWhiteSpace(part.Text)))
            throw new FirstContactException(422, "The document has no extractable text.");
        if (document.Parts.Any(part => part.Text.Contains('\0')))
            throw new FirstContactException(422, "The extracted text contains invalid characters.");
        return document;
    }

    private static string Decode(byte[] bytes) => Utf8.GetString(bytes).TrimStart('\uFEFF');
    private static string Clip(string text, int limit) => text.Length <= limit ? text : text[..limit];

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhiteSpace();

    [GeneratedRegex(@" *\n(?: *\n)+ *", RegexOptions.NonBacktracking)]
    private static partial Regex BlockBoundary();
}
