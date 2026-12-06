using System.IO.Compression;
using System.Net;
using System.Text;
using GAE.Engine.WorldForge;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace GAE.Engine.Tests;

public sealed class LibraryDocumentReaderTests
{
    [Fact]
    public void HtmlPreservesNestedSectionsAndOmitsPageFurniture()
    {
        const string html = """
            <nav>Site furniture</nav>
            <main><article>
              <h1>Rain Archive</h1><p>The <em>blue key</em> belongs to Sera.</p>
              <div><p>She keeps it in a dry box.</p></div>
              <h2>Hours</h2><p>The gate opens at dusk.</p>
              <script>Hidden script</script><p hidden>Hidden draft</p><footer>Page footer</footer>
            </article></main>
            """;

        var document = LibraryDocumentReader.Read("html", Encoding.UTF8.GetBytes(html), CancellationToken.None);

        Assert.Collection(document.Parts,
            part =>
            {
                Assert.Equal("Rain Archive", part.Locator!.Section);
                Assert.Equal("The blue key belongs to Sera.\n\nShe keeps it in a dry box.", part.Text);
            },
            part => { Assert.Equal("Rain Archive / Hours", part.Locator!.Section); Assert.Equal("The gate opens at dusk.", part.Text); });
    }

    [Fact]
    public void EpubFollowsSpineAndPreservesChapterAndArchiveEntry()
    {
        using var buffer = new MemoryStream();
        using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, leaveOpen: true))
        {
            Write(archive, "META-INF/container.xml", "<container><rootfiles><rootfile full-path='book/index.opf'/></rootfiles></container>");
            Write(archive, "book/index.opf", """
                <package><manifest>
                  <item id="second" href="chapters/2.xhtml" media-type="application/xhtml+xml"/>
                  <item id="first" href="chapters/1.xhtml" media-type="application/xhtml+xml"/>
                </manifest><spine><itemref idref="first"/><itemref idref="second"/></spine></package>
                """);
            Write(archive, "book/chapters/2.xhtml", "<h1>Winter</h1><p>The river freezes.</p>");
            Write(archive, "book/chapters/1.xhtml", "<h1>Autumn</h1><p>The river floods.</p>");
        }

        var document = LibraryDocumentReader.Read("epub", buffer.ToArray(), CancellationToken.None);

        Assert.Collection(document.Parts,
            part => { Assert.Equal("Autumn", part.Locator!.Chapter); Assert.Equal("book/chapters/1.xhtml", part.Locator.ArchiveEntry); },
            part => { Assert.Equal("Winter", part.Locator!.Chapter); Assert.Equal("book/chapters/2.xhtml", part.Locator.ArchiveEntry); });
    }

    [Fact]
    public void PdfRetainsPhysicalPageNumbersAndReportsMissingText()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        builder.AddPage(300, 300);
        builder.AddPage(300, 300).AddText("The cistern holds rainwater.", 12, new PdfPoint(24, 240), font);

        var document = LibraryDocumentReader.Read("pdf", builder.Build(), CancellationToken.None);

        var part = Assert.Single(document.Parts);
        Assert.Equal(2, part.Locator!.Page);
        Assert.Contains("The cistern holds rainwater.", part.Text);
        Assert.Contains("Run local OCR", document.Warning);
    }

    [Fact]
    public void PdfWithoutExtractableTextReturnsOcrInstructions()
    {
        var builder = new PdfDocumentBuilder();
        builder.AddPage(300, 300);

        var error = Assert.Throws<FirstContactException>(() =>
            LibraryDocumentReader.Read("pdf", builder.Build(), CancellationToken.None));

        Assert.Equal(422, error.Status);
        Assert.Contains("local OCR", error.Message);
    }

    [Theory]
    [InlineData("127.0.0.1")]
    [InlineData("10.1.2.3")]
    [InlineData("169.254.7.9")]
    [InlineData("::1")]
    [InlineData("::ffff:127.0.0.1")]
    public void RemoteImporterDoesNotConnectToNonpublicAddresses(string address)
        => Assert.False(LibraryWikiReader.IsPublicAddress(IPAddress.Parse(address)));

    private static void Write(ZipArchive archive, string path, string value)
    {
        using var writer = new StreamWriter(archive.CreateEntry(path).Open(), new UTF8Encoding(false));
        writer.Write(value);
    }
}
