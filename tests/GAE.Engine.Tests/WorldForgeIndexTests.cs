using System.Text;
using GAE.Engine.WorldForge;

namespace GAE.Engine.Tests;

public sealed class WorldForgeIndexTests
{
    private const string Campaign = "lantern-weir";
    private static readonly WorldForgeSource Almanac =
        new(Campaign, "almanac", WorldForgeSourceFormat.Markdown, WorldForgeVisibility.Players);
    private static readonly WorldForgeSource KeeperNotes =
        new(Campaign, "keeper-notes", WorldForgeSourceFormat.PlainText);

    [Fact]
    public void RegistrationHashesOriginalTextAndIsIdempotent()
    {
        var index = new WorldForgeIndex();
        var source = KeeperNotes;

        var initial = index.Register(source, "abc");
        var retry = index.Register(source, "abc");

        Assert.Same(initial, retry);
        Assert.Equal(1, initial.Number);
        Assert.Equal("ba7816bf8f01cfea414140de5dae2223b00361a396177a9cb410ff61f20015ad", initial.Sha256);
        Assert.Same(initial, index.ReadRevision(Campaign, source.SourceId, 1));
        Assert.Null(index.ReadRevision(Campaign, source.SourceId, 2));
    }

    [Fact]
    public void SearchRanksOriginalMarkdownAndReturnsExactEvidence()
    {
        var index = new WorldForgeIndex();
        var original = ReadFixture("lantern-weir.md");
        var revision = index.Register(Almanac, original);

        var best = Assert.Single(index.Search(Campaign, "bronze sluice valve gallery GALLERY", limit: 1));

        Assert.Equal(4, best.MatchedTerms);
        Assert.StartsWith("A maintenance ladder", best.Text);
        Assert.Equal(revision.Sha256, best.Sha256);
        Assert.Equal(revision.Number, best.Revision);
        Assert.Equal(original.IndexOf("A maintenance ladder", StringComparison.Ordinal), best.StartOffset);
        Assert.Equal(original.Substring(best.StartOffset, best.Length), best.Text);
        Assert.Empty(index.Search(Campaign, "slu"));
        Assert.Empty(index.Search(Campaign, "?!"));
    }

    [Fact]
    public void SearchFiltersCampaignAndVisibilityBeforeRanking()
    {
        var index = new WorldForgeIndex();
        index.Register(Almanac, ReadFixture("lantern-weir.md"));
        index.Register(KeeperNotes, ReadFixture("keeper-notes.txt"));
        index.Register(Almanac with { CampaignId = "other-campaign" }, "Copper lamp by a different sluice valve.");

        const string query = "copper lamp sluice valve key";
        var playerHit = Assert.Single(index.Search(Campaign, query, limit: 1));
        var gmHit = Assert.Single(index.Search(Campaign, query, WorldForgeAudience.GameMaster, limit: 1));

        Assert.Equal(Almanac.SourceId, playerHit.SourceId);
        Assert.Equal(2, playerHit.MatchedTerms);
        Assert.DoesNotContain("copper lamp", playerHit.Text);
        Assert.Equal(KeeperNotes.SourceId, gmHit.SourceId);
        Assert.Equal(5, gmHit.MatchedTerms);
        Assert.Empty(index.Search(Campaign, "publish regardless"));
        Assert.Single(index.Search(Campaign, "publish regardless", WorldForgeAudience.GameMaster));
        Assert.Empty(index.Search("other-campaign", "sedge", WorldForgeAudience.GameMaster));
        Assert.Empty(index.Search("unknown", query, WorldForgeAudience.GameMaster));
    }

    [Fact]
    public void UpdatingOneSourcePreservesHistoryAndOtherIndexes()
    {
        var index = new WorldForgeIndex();
        var original = index.Register(Almanac, ReadFixture("lantern-weir.md"));
        var other = index.Register(KeeperNotes, ReadFixture("keeper-notes.txt"));

        var replacement = index.Register(Almanac, "The redesigned weir uses a brass spillway.", expectedRevision: 1);
        Assert.Throws<InvalidOperationException>(() => index.Register(Almanac, original.Text, expectedRevision: 1));

        Assert.Equal(2, replacement.Number);
        Assert.NotEqual(original.Sha256, replacement.Sha256);
        Assert.Equal(2, Assert.Single(index.Search(Campaign, "spillway")).Revision);
        Assert.Empty(index.Search(Campaign, "quay"));
        Assert.Same(original, index.ReadRevision(Campaign, Almanac.SourceId, 1));
        var otherHit = Assert.Single(index.Search(Campaign, "copper lamp", WorldForgeAudience.GameMaster));
        Assert.Equal(other.Number, otherHit.Revision);
        Assert.Equal(other.Sha256, otherHit.Sha256);
    }

    [Fact]
    public void ReclassifyingIdenticalTextCreatesARevisionAndRemovesPlayerHits()
    {
        var index = new WorldForgeIndex();
        var original = index.Register(Almanac, "Sedge tends the valve.");

        var restricted = index.Register(
            Almanac with { Visibility = WorldForgeVisibility.GameMasterOnly }, original.Text, original.Number);

        Assert.Equal(2, restricted.Number);
        Assert.Equal(original.Sha256, restricted.Sha256);
        Assert.Empty(index.Search(Campaign, "sedge"));
        Assert.Equal(2, Assert.Single(index.Search(Campaign, "sedge", WorldForgeAudience.GameMaster)).Revision);
        Assert.Throws<ArgumentOutOfRangeException>(() => index.Search(Campaign, "sedge", (WorldForgeAudience)42));
    }

    [Fact]
    public void CitationsUseOriginalOffsetsAcrossLineEndingsAndLongWords()
    {
        var index = new WorldForgeIndex();
        var text = "First line\r\ncontinues here.\r\n \t\r\n"
            + "flood " + new string('x', WorldForgeIndex.MaxSegmentLength - 7) + "🕯spillway\r\n"
            + "\nFinal paragraph.";
        index.Register(Almanac, text);

        var first = Assert.Single(index.Search(Campaign, "continues"));
        Assert.Equal("First line\r\ncontinues here.", first.Text);
        var longWord = Assert.Single(index.Search(Campaign, "flood"));
        var spillway = Assert.Single(index.Search(Campaign, "spillway"));
        var final = Assert.Single(index.Search(Campaign, "final"));

        Assert.Equal(WorldForgeIndex.MaxSegmentLength - 1, longWord.Length);
        Assert.StartsWith("🕯spillway", spillway.Text);
        Assert.Equal("Final paragraph.", final.Text);
        var strictUtf8 = new UTF8Encoding(false, true);
        Assert.All(new[] { first, longWord, spillway, final }, hit =>
        {
            Assert.Equal(text.Substring(hit.StartOffset, hit.Length), hit.Text);
            Assert.InRange(hit.Length, 1, WorldForgeIndex.MaxSegmentLength);
            Assert.NotEmpty(strictUtf8.GetBytes(hit.Text));
        });
    }

    [Fact]
    public void EqualScoresUseStableSourceAndOffsetOrder()
    {
        var index = new WorldForgeIndex();
        index.Register(Almanac with { SourceId = "z-last" }, "First valve.");
        index.Register(Almanac with { SourceId = "a-first" }, "Second valve.\n\nThird valve.");

        Assert.Collection(index.Search(Campaign, "valve"),
            first => Assert.Equal("Second valve.", first.Text),
            second => Assert.Equal("Third valve.", second.Text),
            third => Assert.Equal("First valve.", third.Text));
    }

    [Fact]
    public async Task ConcurrentDistinctEditsCannotOverwriteTheWinningRevision()
    {
        var index = new WorldForgeIndex();
        index.Register(Almanac, "Original valve.");
        using var start = new ManualResetEventSlim(false);
        var edits = new[] { "Silver valve.", "Brass valve." }.Select(text => Task.Run(() =>
        {
            start.Wait();
            return Record.Exception(() => index.Register(Almanac, text, expectedRevision: 1));
        })).ToArray();
        start.Set();

        var results = await Task.WhenAll(edits);

        Assert.Single(results, result => result is null);
        Assert.IsType<InvalidOperationException>(Assert.Single(results, result => result is not null));
        Assert.Equal(2, Assert.Single(index.Search(Campaign, "valve")).Revision);
        Assert.Null(index.ReadRevision(Campaign, Almanac.SourceId, 3));
    }

    private static string ReadFixture(string fileName)
        => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "WorldForge", fileName));
}
