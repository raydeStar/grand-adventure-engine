using System.Text.Json;
using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private sealed record ShowSetup(int Revision, CampaignSystems Systems, int Phase, int Tick);

    /// <summary>Lists authorized prize templates from the selected world's pinned rules for the GM editor.</summary>
    public async Task<ShowCatalogItem[]> ShowCatalogAsync(string campaign, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await RequireCampaignAsync(c, campaign, ct);
        var snapshot = await GetRpgRulesAsync(c, null, campaign, ct);
        return snapshot.Templates.Select(t => new ShowCatalogItem(t.Id, t.Name, t.Value, t.RequiredLevel)).ToArray();
    }
    private static readonly string[] ShowSignals = ["discovery", "creative", "unusual", "mechanism", "social", "danger", "victory", "failure"];
    private static readonly string[] PrizeRarities = ["common", "uncommon", "rare", "epic", "legendary"];
    private static string ShowJson<T>(T value) => JsonSerializer.Serialize(value, Json);

    private static Task<ShowSetup?> ReadShowSetupAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string campaign, CancellationToken ct)
        => SingleAsync(c, tx, "SELECT revision,settings,phase,tick FROM uc_show_setup WHERE campaign=$1",
            r => new ShowSetup(r.GetInt32(0), ReadJson<CampaignSystems>(r.GetString(1)), r.GetInt32(2), r.GetInt32(3)), ct, campaign);

    /// <summary>Reads the GM policy with the revision needed for a concurrent edit.</summary>
    public async Task<ShowSettings> GetSystemsAsync(string campaign, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await RequireCampaignAsync(c, campaign, ct);
        var saved = await ReadShowSetupAsync(c, null, campaign, ct);
        return new ShowSettings(saved?.Revision ?? 0, saved?.Systems ?? new CampaignSystems());
    }

    /// <summary>Validates the configuration against the campaign's own catalog before exposing it to players.</summary>
    public async Task<ShowSettings> ConfigureSystemsAsync(string campaign, ShowSettings change, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await using var tx = await c.BeginTransactionAsync(ct);
        await LockCampaignAsync(c, tx, campaign, ct);
        var prior = await ReadShowSetupAsync(c, tx, campaign, ct);
        if ((prior?.Revision ?? 0) != change.Revision) throw Conflict("The setup changed. Reload before saving.");
        var s = change.Systems ?? throw Bad("Supply campaign settings.");
        var catalog = await GetRpgRulesAsync(c, tx, campaign, ct);
        ValidateShowPolicy(s, catalog);
        if (prior is { } p && p.Systems.Phases.Length > 0 && (p.Phase > 0 || p.Tick > 0) &&
            !p.Systems.Phases.Take(p.Phase + 1).Select(x => x.Id).SequenceEqual(s.Phases.Take(p.Phase + 1).Select(x => x.Id)))
            throw Conflict("Preserve the phases already played.");
        foreach (var place in s.SafePlaces.Concat(s.Phases.Select(x => x.Checkpoint)).Where(x => x.Length > 0).Distinct())
            if (place != RegionId && await UnchartedPlaceAsync(c, tx, campaign, place, "", ct) is not { Owner.Length: 0 })
                throw Bad("Choose a shared place for each safe area and checkpoint.");
        await WriteAsync(c, tx, """
            INSERT INTO uc_show_setup(campaign,revision,settings) VALUES($1,1,$2::jsonb)
            ON CONFLICT(campaign) DO UPDATE SET settings=excluded.settings,revision=uc_show_setup.revision+1
            """, ct, campaign, ShowJson(s));
        await tx.CommitAsync(ct);
        return new ShowSettings(change.Revision + 1, s);
    }

    private static void ValidateShowPolicy(CampaignSystems s, RpgRules catalog)
    {
        if (s.PlayProfile is not ("deployment" or "source-anchors") || s.RewardBudget is < 0 or > 1000 ||
            s.SummaryEvery is < 1 or > 100 || !Fits(s.Announcer, 60) || !Fits(s.AnnouncerVoice, 300) ||
            s.Advertisement is null || s.Advertisement.Length > 180 || s.Interests is null ||
            s.Interests.Any(x => !ShowSignals.Contains(x.Key) || x.Value is < -10 or > 10) ||
            s.SafePlaces is null || s.SafePlaces.Length > 32 || s.SafePlaces.Any(x => !Fits(x, 40)))
            throw Bad("Review the play profile, announcer, scoring weights, safe areas and reward budget.");
        CheckIds(s.Milestones, x => x.Id);
        CheckIds(s.Pools, x => x.Id);
        CheckIds(s.Patrons, x => x.Id);
        CheckIds(s.Phases, x => x.Id);
        foreach (var m in s.Milestones)
            if (!ShowSignals.Contains(m.Signal) || m.Thresholds is not { Length: > 0 and <= 16 } ||
                m.Thresholds.Any(n => n is < 1 or > 10000) || !m.Thresholds.SequenceEqual(m.Thresholds.Distinct().Order()) ||
                m.RepeatEvery is < 0 or > 1000 || m.Cooldown is < 0 or > 1000 || m.Gold is < 0 or > 100 ||
                !Fits(m.Title, 80) || !Fits(m.Description, 200))
                throw Bad("Each milestone needs a supported event, ordered thresholds and bounded rewards.");
        foreach (var pool in s.Pools)
        {
            if (!Fits(pool.Theme, 80) || !ShowSignals.Contains(pool.Signal) || pool.Every is < 1 or > 1000 ||
                pool.Table is not { Length: > 0 and <= 32 }) throw Bad("Check the pool theme, trigger and reward table.");
            foreach (var p in pool.Table)
                if (p is null || !PrizeRarities.Contains(p.Rarity) || p.Weight is < 1 or > 100 || p.Gold is < 0 or > 100 ||
                    p.Item is null || (p.Item.Length == 0 ? p.Gold == 0 : catalog.Templates.All(t => t.Id != p.Item)))
                    throw Bad("Each prize needs a rarity, positive weight and gold or an item from the selected rules.");
            if (pool.Table.Sum(p => p.Weight) > 1000) throw Bad("Keep total reward-table weight within the dice engine's 1,000 sides.");
        }
        foreach (var p in s.Patrons)
            if (!Fits(p.Name, 70) || !Fits(p.Personality, 180) || !Fits(p.Challenge, 180) || !ShowSignals.Contains(p.Interest) ||
                !ShowSignals.Contains(p.Condition) || p.Count is < 1 or > 50 || p.Window < p.Count || p.Window > 1000 ||
                p.Gold is < 0 or > 100 || p.MinimumPopularity is < 0 or > 1000 || p.SuccessStanding is < 0 or > 10 ||
                p.FailureStanding is < -10 or > 0)
                throw Bad("Check each sponsor's interests, active-play window, challenge and contract terms.");
        if (s.Progression && s.Phases.Length == 0) throw Bad("Add a phase before enabling progression.");
        foreach (var p in s.Phases)
            if (!Fits(p.Name, 80) || p.Deadline is < 0 or > 10000 || p.Checkpoint is null || p.Checkpoint.Length > 40 ||
                p.RequiredPlayers is < 0 or > 100 || p.RequiredPlayers > 0 && p.Checkpoint.Length == 0)
                throw Bad("Each phase needs a label and a valid shared checkpoint for any required group.");

        static void CheckIds<T>(T[]? values, Func<T, string> key)
        {
            if (values is null || values.Length > 32 || values.Any(x => x is null) ||
                values.Select(key).Distinct().Count() != values.Length) throw Bad("Use up to 32 uniquely named rules per system.");
            foreach (var value in values) ValidateId(key(value));
        }
    }

    /// <summary>Returns only the current member's rewards, contracts, audience response and approved broadcasts.</summary>
    public async Task<ShowPlayerView> GetShowPlayerAsync(string campaign, string actor, CancellationToken ct)
    {
        actor = Normalize(actor);
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await using var tx = await c.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        await RequireMemberAsync(c, tx, campaign, actor, ct);
        var setup = await ReadShowSetupAsync(c, tx, campaign, ct);
        if (setup is null) return new(false, false, 0, [], [], [], [], [], null);
        var s = setup.Systems;
        var account = await ReadShowAccountAsync(c, tx, campaign, actor, ct);
        var moments = s.Audience ? await ReadAsync(c, tx, """
            SELECT signal,count(*)::int,sum(points)::int FROM uc_show_moment WHERE campaign=$1 AND actor=$2
            GROUP BY signal ORDER BY sum(points) DESC,signal
            """, r => new ShowMoment(r.GetString(0), r.GetInt32(1), r.GetInt32(2)), ct, campaign, actor) : [];
        var awards = s.Achievements ? await ReadAsync(c, tx, """
            SELECT name,description,event_id FROM uc_achievement WHERE campaign=$1 AND actor=$2 AND event_id IS NOT NULL ORDER BY awarded DESC,key
            """, r => new ShowAward(r.GetString(0), r.GetString(1), r.GetGuid(2)), ct, campaign, actor) : [];
        var boxes = s.LootBoxes ? await ReadAsync(c, tx, """
            SELECT id,theme,reveal FROM uc_show_box WHERE campaign=$1 AND actor=$2 ORDER BY opening NULLS FIRST,id
            """, r => new ShowBox(r.GetGuid(0), r.GetString(1), r.IsDBNull(2) ? null : ReadJson<ShowReveal>(r.GetString(2))), ct, campaign, actor) : [];
        var offers = s.Sponsors ? await ReadShowOffersAsync(c, tx, campaign, actor, account.Beat, ct) : [];
        var notices = await ReadAsync(c, tx, """
            SELECT id,kind,title,body,owner='',COALESCE(event_id,clock_id) FROM uc_show_notice
            WHERE campaign=$1 AND ((owner='' AND $3) OR (owner=$2 AND kind=ANY($4))) ORDER BY created DESC,id LIMIT 40
            """, r => new ShowNotice(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetBoolean(4), r.GetGuid(5)),
            ct, campaign, actor, s.Broadcasts, new[] {s.Achievements ? "achievement" : "",s.Audience ? "highlight" : "",
                s.LootBoxes ? "box" : "",s.LootBoxes ? "reveal" : "",s.Sponsors ? "offer" : "",
                s.Sponsors ? "contract" : "",s.Sponsors ? "offer-decision" : "",s.Progression ? "check-in" : ""});
        var progress = s.Progression ? await ShowProgressAsync(c, tx, campaign, setup!, actor, ct) : null;
        return new ShowPlayerView(s.Achievements || s.LootBoxes || s.Audience || s.Sponsors || s.Broadcasts || s.Progression,
            s.Audience, s.Audience ? account.Popularity : 0, moments, awards, boxes, offers, notices, progress);
    }

    private sealed record ShowAccount(int Beat, int Popularity, int Spent);
    private static async Task<ShowAccount> ReadShowAccountAsync(NpgsqlConnection c, NpgsqlTransaction tx,
        string campaign, string actor, CancellationToken ct) => await SingleAsync(c, tx,
            "SELECT beat,popularity,spent FROM uc_show_player WHERE campaign=$1 AND actor=$2",
            r => new ShowAccount(r.GetInt32(0), r.GetInt32(1), r.GetInt32(2)), ct, campaign, actor) ?? new(0, 0, 0);
}
