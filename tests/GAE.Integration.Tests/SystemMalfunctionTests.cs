using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using GAE.Discord;
using GAE.Engine.WorldForge;
using Microsoft.Extensions.DependencyInjection;
using Xunit.Abstractions;

namespace GAE.Integration.Tests;

public sealed class SystemMalfunctionTests(UnchartedFixture host, ITestOutputHelper log) : IClassFixture<UnchartedFixture>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);
    internal static string Fixture(string ext) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", "SystemMalfunction", "last-intermission." + ext));
    internal static CampaignSystems Policy() => JsonSerializer.Deserialize<CampaignSystems>(Fixture("json"), Json)!;
    private static string U(string c, string path) => $"{c}/uncharted/{path}";
    private static Task<T> Read<T>(HttpClient client, string c, string path) => FirstContactPanel.GetAsync<T>(client, U(c, path));
    private static Task<UnchartedResult> Submit(HttpClient client, string c, UnchartedTurn turn) => FirstContactPanel.PostAsync<UnchartedResult>(client, U(c, "turns"), turn);
    private static async Task<UnchartedTurn> Turn(HttpClient client, string c, string text)
    {
        var scene = await Read<UnchartedScene>(client, c, "scene");
        return new(Guid.NewGuid(), scene.Place.Id, scene.Version, text);
    }
    private async Task<UnchartedResult> Play(HttpClient client, string c, string text)
    {
        var result = await Submit(client, c, await Turn(client, c, text));
        log.WriteLine($"> {text}\n[{result.Outcome}] {result.Message}");
        return result;
    }
    internal static async Task Create(HttpClient gm, string campaign, params string[] actors)
    {
        using var created = await gm.PostAsJsonAsync(FirstContactPanel.Route("campaigns"),
            new ContactCampaign(campaign, "The Last Intermission", "An understudy forecasts rain from the wings."));
        created.EnsureSuccessStatusCode();
        foreach (var actor in actors) await FirstContactPanel.PutAsync(gm, $"{campaign}/members/{actor}");
    }
    private static async Task Set(HttpClient gm, string c, CampaignSystems policy)
    {
        var saved = await Read<ShowSettings>(gm, c, "systems/setup");
        await FirstContactPanel.PutAsync(gm, U(c, "systems/setup"), new ShowSettings(saved.Revision, policy));
    }
    private void ScriptShow()
    {
        host.Explorer.OriginSelector = input => new("Understudy " + input.Mode, "The curtain hired you as a weather double.",
            "Dressing booth " + input.Mode, "A private cue card rattles under the mirror.",
            "Try the paper thunder crank or go expedition trail.", ["Torch"], ["persuasion"],
            [new("feature","Paper Thunder Crank","A wheel with a sheet of rain paper."),
             new("npc","Dewey Lint","A union dresser holding an empty raincoat.")]);
        host.Explorer.ProposalSelector = input => input.Dialogue is not null ?
            new("encounter", "", "The dresser acknowledges your introduction.", "open", "", []) :
            new("location", "Gutter Stage " + input.Target, "A canvas gutter diverts rain into the footlights.", "open", "",
                [new("feature", "Curtain Winch", "Loop the curtain over the crank."), new("npc", "Aster Purl", "She takes drizzle seriously.")]);
    }
    private static async Task<UnchartedOrigin> Begin(HttpClient client, string c, string mode)
    {
        var preview = await FirstContactPanel.PostAsync<UnchartedOrigin>(client, U(c, "origin/preview"),
            new UnchartedOriginRequest(Guid.NewGuid(), 0, mode, mode == "described" ? "A double for the weather." : ""));
        await FirstContactPanel.PutAsync(client, U(c, $"origin/{preview.Revision}/accept"));
        return preview;
    }

    [Fact]
    public async Task ThreeOriginsToSharedStageSponsorsDiscordAndTabletopSurviveRestart()
    {
        const string c = "last-intermission-demo", actorB = "stage-second", actorC = "stage-third";
        using var gm = host.CreateAdminClient(); using var a = host.CreateUserClient();
        using var b = await host.CreateRegisteredClientAsync(actorB, FirstContactPanel.LocalTestPassword);
        using var third = await host.CreateRegisteredClientAsync(actorC, FirstContactPanel.LocalTestPassword);
        FirstContactPanel.EnableWrites(gm, a, b, third);
        await Create(gm, c, "user", actorB, actorC);
        ScriptShow();
        await FirstContactPanel.ImportAsync(gm, c, "playbill", Fixture("md"), "public");
        await FirstContactPanel.PutAsync(gm, $"{c}/sources/playbill/publish/1");
        await FirstContactPanel.PutAsync(gm, U(c, "ruleset/default-world"));
        await Set(gm, c, Policy());
        var origins = await Task.WhenAll(Begin(a, c, "described"), Begin(b, c, "random"), Begin(third, c, "high-chaos"));
        Assert.Equal(3, origins.Select(o => o.Draft.Name).Distinct().Count());
        var privateA = await Read<UnchartedScene>(a, c, "scene");
        Assert.NotEqual(privateA.Place.Id, (await Read<UnchartedScene>(b, c, "scene")).Place.Id);
        Assert.Empty(privateA.NearbyPlayers!);
        await FirstContactPanel.PutAsync(gm, U(c, "discord/members/user/71001"));
        await FirstContactPanel.PutAsync(gm, U(c, "discord/channel/71003"));
        var gateway = new Capture();
        async Task Dm(ulong id, string text, IServiceProvider? services = null)
        {
            using var scope = (services ?? host.Services).CreateScope();
            await scope.ServiceProvider.GetRequiredService<UnchartedDiscordDispatcher>().ReceiveAsync(new(id, 71001, 71002, true, text), gateway, default);
        }
        await Dm(701, "join " + c);
        var stunt = await Turn(a, c, "improvise a private umbrella waltz with Paper Thunder Crank");
        var twins = await Task.WhenAll(Submit(a, c, stunt), Submit(a, c, stunt));
        Assert.All(twins, r => Assert.Equal("improvised", r.Outcome));
        Assert.Equal(twins[0].Message, twins[1].Message);
        var earned = await Read<ShowPlayerView>(a, c, "systems");
        Assert.Equal(6, earned.Popularity);
        Assert.Single(earned.Achievements); var firstBox = Assert.Single(earned.Boxes); var offer = Assert.Single(earned.Offers);
        Assert.Empty((await Read<ShowPlayerView>(b, c, "systems")).Notices);
        Assert.DoesNotContain(gateway.Messages, m => m.Channel == 71003);
        using var theft = await b.PostAsJsonAsync(FirstContactPanel.Route(U(c, "turns")), await Turn(b, c, "open box " + firstBox.Id));
        Assert.Equal(HttpStatusCode.NotFound, theft.StatusCode);
        await Play(a, c, "look"); await Play(a, c, "improvise a different waltz with Paper Thunder Crank");
        Assert.Equal(earned.Popularity, (await Read<ShowPlayerView>(a, c, "systems")).Popularity);
        Assert.Equal("accepted-offer", (await Play(a, c, "accept offer " + offer.Id)).Outcome);
        var wallet = await Read<UnchartedSheet>(a, c, "sheet");
        await Play(a, c, "talk to Dewey Lint");
        var paid = await Read<ShowPlayerView>(a, c, "systems");
        Assert.Equal("fulfilled", Assert.Single(paid.Offers).Status); Assert.Equal(2, paid.Offers[0].Standing);
        Assert.Equal(wallet.Gold + offer.Gold, (await Read<UnchartedSheet>(a, c, "sheet")).Gold);
        await Dm(702, "open box " + firstBox.Id);
        await Dm(702, "open box " + firstBox.Id);
        var award = Assert.Single(gateway.Messages, m => m.Reveal is not null);
        Assert.Equal((ulong)71002, award.Channel); Assert.Contains(UnchartedDiscordDispatcher.DeliveryEmbed(award).Fields, f => f.Name == "Inventory");
        var opened = Assert.Single((await Read<ShowPlayerView>(a, c, "systems")).Boxes).Reveal!;
        Assert.Equal("Torch", opened.Item);
        Assert.Equal(wallet.Inventory.Count + 1, (await Read<UnchartedSheet>(a, c, "sheet")).Inventory.Count);
        await Task.WhenAll(Play(a, c, "go expedition trail"), Play(b, c, "go expedition trail"));
        Assert.Equal("blocked", (await Play(b, c, "attack creature")).Outcome);
        var shared = await Play(a, c, "follow rehearsal aisle");
        Assert.Equal(shared.SceneId, (await Play(b, c, "follow rehearsal aisle")).SceneId);
        Assert.Contains(origins[1].Draft.Name, (await Read<UnchartedScene>(a, c, "scene")).NearbyPlayers!);
        await Play(a, c, "improvise a rain solo with Curtain Winch");
        Assert.True((await Read<UnchartedScene>(b, c, "scene")).Entities.Single(x => x.Kind == "feature").Active);
        var second = (await Read<ShowPlayerView>(a, c, "systems")).Boxes.Single(x => x.Reveal is null);
        var beforeOpen = await Read<UnchartedSheet>(a, c, "sheet");
        var race = await Turn(a, c, "open box " + second.Id);
        var twoOpens = await Task.WhenAll(Submit(a, c, race), Submit(a, c, race with { ActionId = Guid.NewGuid() }));
        Assert.Single(twoOpens, x => x.Outcome == "opened");
        Assert.Equal(twoOpens[0].Reveal, twoOpens[1].Reveal);
        Assert.Equal(beforeOpen.Inventory.Count + 1, (await Read<UnchartedSheet>(a, c, "sheet")).Inventory.Count);
        await Dm(703, "backstage");
        Assert.Contains(gateway.Messages, m => m.Channel == 71003 && m.Body.Contains("explorer", StringComparison.OrdinalIgnoreCase));
        Assert.All(gateway.Messages.Where(m => m.Channel == 71003), m =>
        {
            Assert.Null(m.Reveal); Assert.DoesNotContain("umbrella", m.Body); Assert.DoesNotContain("Curtain Winch", m.Body);
            Assert.DoesNotContain("Understudy described", m.Body); Assert.DoesNotContain("Dressing booth", m.Body);
        });
        Assert.Contains((await Read<ShowPlayerView>(b, c, "systems")).Notices, n => n.Shared && n.Body.Contains("Sponsor break"));
        Assert.NotEqual((await Read<ShowPlayerView>(a, c, "systems")).Popularity, (await Read<ShowPlayerView>(b, c, "systems")).Popularity);
        var timer = await Read<ShowProgress>(gm, c, "systems/progression");
        var handoff = new ShowClockCommand(Guid.NewGuid(), timer.Revision, "handoff");
        using var early = await gm.PostAsJsonAsync(FirstContactPanel.Route(U(c, "systems/progression")), handoff);
        Assert.Equal(HttpStatusCode.Conflict, early.StatusCode);
        await Task.WhenAll(Play(a, c, "back"), Play(b, c, "back"));
        await Task.WhenAll(Play(a, c, "check in"), Play(b, c, "check in"));
        var paused = await FirstContactPanel.PostAsync<ShowProgress>(gm, U(c, "systems/progression"), handoff);
        Assert.True(paused.Paused); Assert.Equal(2, paused.Gathered);
        Assert.Equal(paused, await FirstContactPanel.PostAsync<ShowProgress>(gm, U(c, "systems/progression"), handoff));
        using var stop = await a.PostAsJsonAsync(FirstContactPanel.Route(U(c, "turns")), await Turn(a, c, "look"));
        Assert.Equal(423, (int)stop.StatusCode);
        var dossier = await Read<UnchartedDossier>(gm, c, "gm/dossier");
        Assert.Equal(3, dossier.Players.Count); Assert.True(dossier.Control.Paused);
        var resume = await FirstContactPanel.PostAsync<ShowProgress>(gm, U(c, "systems/progression"), new ShowClockCommand(Guid.NewGuid(), paused.Revision, "resume"));
        var tick = await FirstContactPanel.PostAsync<ShowProgress>(gm, U(c, "systems/progression"), new ShowClockCommand(Guid.NewGuid(), resume.Revision, "advance", 4));
        Assert.Equal(4, tick.Tick);
        var next = await FirstContactPanel.PostAsync<ShowProgress>(gm, U(c, "systems/progression"), new ShowClockCommand(Guid.NewGuid(), tick.Revision, "next"));
        Assert.Equal("The matinee", next.Phase); Assert.Equal(0, next.Tick);
        var state = await Read<ShowPlayerView>(a, c, "systems");
        using var restarted = host.WithWebHostBuilder(_ => { });
        using var restored = restarted.CreateClient();
        (await restored.PostAsJsonAsync("/api/dashboard/auth/login", new
        {
            username = GaeWebApplicationFactory.DefaultUserUsername,
            password = GaeWebApplicationFactory.DefaultUserPassword
        })).EnsureSuccessStatusCode();
        FirstContactPanel.EnableWrites(restored);
        Assert.Equal(state.Boxes.ToArray(), (await Read<ShowPlayerView>(restored, c, "systems")).Boxes.ToArray());
        Assert.Equal(state.Offers.ToArray(), (await Read<ShowPlayerView>(restored, c, "systems")).Offers.ToArray());
        Assert.Equal(opened.Receipt, (await Play(restored, c, "open box " + firstBox.Id)).Reveal!.Receipt);
        await Dm(702, "open box " + firstBox.Id, restarted.Services);
        Assert.Single(gateway.Messages, m => m.Reveal is not null);
        Assert.Equal(next.Phase, (await Read<ShowPlayerView>(restored, c, "systems")).Progress!.Phase);
        log.WriteLine("All three origins retained their privacy. Two performers returned, checked in, paused, resumed and entered the matinee.");
    }

    [Fact]
    public async Task BudgetCooldownExpiryAndDisabledSystemsFollowCommittedDistinctTargets()
    {
        const string c = "intermission-limits";
        using var gm = host.CreateAdminClient(); using var a = host.CreateUserClient();
        using var visitor = await host.CreateRegisteredClientAsync("limits-observer", FirstContactPanel.LocalTestPassword);
        FirstContactPanel.EnableWrites(gm, a, visitor);
        await Create(gm, c, "user");
        ScriptShow();
        var example = Policy();
        var patron = example.Patrons[0] with { Count = 1, Window = 2, Gold = 5 };
        var policy = example with
        {
            AiFlavor = false,
            RewardBudget = 7,
            Progression = false,
            Audience = false,
            Broadcasts = false,
            Milestones = [example.Milestones[0] with { Thresholds = [1, 2], RepeatEvery = 1, Cooldown = 3, Gold = 2 }],
            Pools = [example.Pools[0] with { Table = [new("common", 1, "torch_1", 0)] }],
            Patrons = [patron,patron with {Id="coat-two",Name="Coat Two",Gold=1},patron with {Id="coat-three",Name="Coat Three",Gold=1},
                patron with {Id="coat-four",Name="Coat Four",Gold=1}]
        };
        await Set(gm, c, policy);
        await Begin(a, c, "random");
        var initial = await Read<UnchartedSheet>(a, c, "sheet");
        await Play(a, c, "improvise a thunder cue with Paper Thunder Crank");
        var one = await Read<ShowPlayerView>(a, c, "systems");
        Assert.Equal(0, one.Popularity); Assert.Empty(one.Interests); Assert.Null(one.Progress); Assert.DoesNotContain(one.Notices, n => n.Shared);
        var expensive = one.Offers.Single(o => o.Sponsor == patron.Name);
        Assert.Equal("blocked", (await Play(a, c, "accept offer " + expensive.Id)).Outcome);
        var accepted = one.Offers.Single(o => o.Sponsor == "Coat Two");
        var declined = one.Offers.Single(o => o.Sponsor == "Coat Three");
        await Play(a, c, "accept offer " + accepted.Id);
        await Play(a, c, "decline offer " + declined.Id);
        await Play(a, c, "look"); await Play(a, c, "look");
        Assert.Equal(2, (await Read<ShowPlayerView>(a, c, "systems")).Offers.Single(o => o.Id == accepted.Id).RemainingBeats);
        await Play(a, c, "go expedition trail");
        await Play(a, c, "follow studio aisle");
        await Play(a, c, "improvise a drumroll with Curtain Winch");
        var two = await Read<ShowPlayerView>(a, c, "systems");
        Assert.Single(two.Achievements); // The second creative event arrived during cooldown.
        Assert.Equal("failed", two.Offers.Single(o => o.Id == accepted.Id).Status);
        Assert.Equal(-1, two.Offers.Single(o => o.Id == accepted.Id).Standing);
        Assert.Equal("declined", two.Offers.Single(o => o.Id == declined.Id).Status);
        Assert.Contains(two.Offers, o => o.Status == "expired");
        await Play(a, c, "follow costume passage");
        await Play(a, c, "improvise an encore with Curtain Winch");
        var three = await Read<ShowPlayerView>(a, c, "systems");
        Assert.Equal(2, three.Achievements.Count); // Count three is a recurring threshold.
        foreach (var box in three.Boxes) await Play(a, c, "open box " + box.Id);
        var sheet = await Read<UnchartedSheet>(a, c, "sheet");
        var cost = (sheet.Gold - initial.Gold) + (sheet.Inventory.Count - initial.Inventory.Count) * 2;
        Assert.InRange(cost, 1, policy.RewardBudget);
        Assert.DoesNotContain((await Read<ShowPlayerView>(a, c, "systems")).Notices, n => n.Shared);
        var saved = await Read<ShowSettings>(gm, c, "systems/setup");
        async Task Status(HttpClient user, HttpStatusCode expected, string path, ShowSettings settings)
        {
            using var res = await user.PutAsJsonAsync(FirstContactPanel.Route(U(c, path)), settings);
            Assert.Equal(expected, res.StatusCode);
        }
        await Status(a, HttpStatusCode.Forbidden, "systems/setup", saved);
        await Status(gm, HttpStatusCode.Conflict, "systems/setup", saved with { Revision = 0 });
        await Status(gm, HttpStatusCode.BadRequest, "systems/setup", saved with
        {
            Systems = policy with
            {
                Pools = [
            policy.Pools[0] with {Table=[new("common",1,"invented-items",0)]}]
            }
        });
        await Status(gm, HttpStatusCode.BadRequest, "systems/setup", saved with { Systems = policy with { Interests = new() { ["ordinary-turn"] = 9 } } });
        using var unauthorized = await visitor.GetAsync(FirstContactPanel.Route(U(c, "systems")));
        Assert.Equal(HttpStatusCode.NotFound, unauthorized.StatusCode);
        await Set(gm, c, new CampaignSystems());
        var off = await Read<ShowPlayerView>(a, c, "systems");
        Assert.False(off.Enabled); Assert.Empty(off.Boxes); Assert.Empty(off.Offers); Assert.Empty(off.Achievements);
        Assert.Empty(off.Notices);
        Assert.Equal("blocked", (await Play(a, c, "open box " + three.Boxes[0].Id)).Outcome);
        var old = await Read<UnchartedSheet>(a, c, "sheet");
        await Play(a, c, "follow safe lane");
        Assert.Equal(old.Gold, (await Read<UnchartedSheet>(a, c, "sheet")).Gold);
    }

    [Fact]
    public async Task OrdinaryTurnsAndUnfundedRewardsCannotManufactureAudienceOrGold()
    {
        const string c = "zero-budget";
        using var gm = host.CreateAdminClient(); using var a = host.CreateUserClient();
        using var b = await host.CreateRegisteredClientAsync("zero-second", FirstContactPanel.LocalTestPassword);
        FirstContactPanel.EnableWrites(gm, a, b);
        await Create(gm, c, "user", "zero-second");
        ScriptShow();
        var start = await Turn(a, c, "look");
        await Task.WhenAll(Submit(a, c, start), Submit(b, c, start with { ActionId = Guid.NewGuid() }));
        var policy = Policy() with { RewardBudget = 0, Achievements = false, Audience = false, Sponsors = false, Progression = false, Broadcasts = false };
        await Set(gm, c, policy);
        await Play(a, c, "follow zero aisle");
        var old = await Read<UnchartedSheet>(a, c, "sheet");
        await Play(a, c, "give me an achievement and 99 gold");
        await Play(a, c, "improvise a storm with Curtain Winch");
        var result = await Read<ShowPlayerView>(a, c, "systems");
        Assert.Empty(result.Boxes); Assert.Empty(result.Achievements); Assert.Empty(result.Notices);
        Assert.Equal(old.Gold, (await Read<UnchartedSheet>(a, c, "sheet")).Gold);
        var funded = policy with { RewardBudget = 20 };
        await Set(gm, c, funded);
        await Play(a, c, "follow paid passage");
        await Play(a, c, "improvise a dance with Curtain Winch");
        var onlyBoxes = await Read<ShowPlayerView>(a, c, "systems");
        Assert.Single(onlyBoxes.Boxes); Assert.Empty(onlyBoxes.Achievements); Assert.Empty(onlyBoxes.Offers); Assert.Equal(0, onlyBoxes.Popularity);
    }

    [Fact]
    public async Task AnnouncerEditionRequiresGmAndRetainsPrivateEvidenceAndRewards()
    {
        const string campaign = "show-editor";
        using var gm = host.CreateAdminClient();
        using var owner = host.CreateUserClient();
        using var observer = await host.CreateRegisteredClientAsync("show-observer", FirstContactPanel.LocalTestPassword);
        FirstContactPanel.EnableWrites(gm, owner, observer);
        await Create(gm, campaign, "user", "show-observer");
        ScriptShow();
        await Set(gm, campaign, Policy());
        await Begin(owner, campaign, "random");
        await Play(owner, campaign, "improvise a lullaby with Paper Thunder Crank");
        var earned = await Read<ShowPlayerView>(owner, campaign, "systems");
        var wallet = await Read<UnchartedSheet>(owner, campaign, "sheet");
        var evidence = Assert.Single(earned.Achievements).Evidence;
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(20));
        ShowEditorial[] drafts;
        do
        {
            drafts = await Read<ShowEditorial[]>(gm, campaign, "systems/editions");
            if (drafts.Length == 0) await Task.Delay(100, deadline.Token);
        } while (drafts.Length == 0);
        var draft = Assert.Single(drafts);
        Assert.Equal(evidence, draft.Evidence);
        Assert.Contains("improvised", draft.Caption);
        var route = U(campaign, $"systems/editions/{draft.Id}");
        using var denied = await owner.PutAsync(FirstContactPanel.Route(route + "/true"), null);
        Assert.Equal(HttpStatusCode.Forbidden, denied.StatusCode);
        await FirstContactPanel.PutAsync(gm, route + "/true");
        await FirstContactPanel.PutAsync(gm, route + "/true");
        using var changed = await gm.PutAsync(FirstContactPanel.Route(route + "/false"), null);
        Assert.Equal(HttpStatusCode.Conflict, changed.StatusCode);
        var published = await Read<ShowPlayerView>(owner, campaign, "systems");
        var award = Assert.Single(published.Achievements);
        Assert.Equal(draft.Title, award.Title);
        Assert.Contains(draft.Description, award.Description);
        Assert.Equal(evidence, award.Evidence);
        Assert.Equal(earned.Popularity, published.Popularity);
        Assert.Equal(earned.Boxes.ToArray(), published.Boxes.ToArray());
        Assert.Equal(wallet.Gold, (await Read<UnchartedSheet>(owner, campaign, "sheet")).Gold);
        Assert.Empty((await Read<ShowPlayerView>(observer, campaign, "systems")).Notices);
        Assert.Empty(await Read<ShowEditorial[]>(gm, campaign, "systems/editions"));
    }

    internal sealed class Capture : IUnchartedDiscordGateway
    {
        internal readonly List<UnchartedDiscordDelivery> Messages = [];
        public Task<ulong> EnsureSentAsync(UnchartedDiscordDelivery delivery, CancellationToken ct)
        {
            if (Messages.All(m => m.Id != delivery.Id)) Messages.Add(delivery);
            return Task.FromResult((ulong)Messages.FindIndex(m => m.Id == delivery.Id) + 1);
        }
    }
}
