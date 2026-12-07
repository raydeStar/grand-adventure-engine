using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private static bool SafeShowPlace(ShowSetup setup, string place) => setup.Systems.Progression &&
        (setup.Systems.SafePlaces.Contains(place) || setup.Systems.Phases[setup.Phase].Checkpoint == place);

    private static async Task<ShowProgress> ShowProgressAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        ShowSetup setup, string? actor, CancellationToken ct)
    {
        var phase = setup.Systems.Phases[setup.Phase];
        var control = await GmControlAsync(c, tx, campaign, ct);
        var count = (await ReadAsync(c, tx, """
            SELECT count(*)::int FROM uc_show_checkin i JOIN uc_position p USING(campaign,actor,place)
            WHERE i.campaign=$1 AND i.phase=$2 AND i.place=$3
            """, r => r.GetInt32(0), ct, campaign, setup.Phase, phase.Checkpoint)).Single();
        var location = actor is null ? null : await SingleAsync(c, tx, "SELECT place FROM uc_position WHERE campaign=$1 AND actor=$2",
            r => r.GetString(0), ct, campaign, actor);
        var checkpoint = await SingleAsync(c, tx, """
            SELECT shape->>'name' FROM uc_place p WHERE p.campaign=$1 AND p.id=$2 AND p.owner='' AND
              ($3='' OR p.id=$4 OR EXISTS(SELECT 1 FROM uc_discovery d WHERE (d.campaign,d.actor,d.place)=(p.campaign,$3,p.id)))
            """, r => r.GetString(0), ct, campaign, phase.Checkpoint, actor ?? "", RegionId);
        return new(setup.Revision, phase.Name, setup.Tick, phase.Deadline, checkpoint, phase.RequiredPlayers,
            actor is null || checkpoint is not null ? count : 0, control.Paused, location is not null && SafeShowPlace(setup, location));
    }

    /// <summary>Reads progression and the verified attendance count for the tabletop GM.</summary>
    public async Task<ShowProgress?> GetShowProgressAsync(string campaign, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await using var tx = await c.BeginTransactionAsync(System.Data.IsolationLevel.RepeatableRead, ct);
        await RequireCampaignAsync(c, campaign, ct);
        var setup = await ReadShowSetupAsync(c, tx, campaign, ct);
        return setup?.Systems.Progression == true ? await ShowProgressAsync(c, tx, campaign, setup, null, ct) : null;
    }

    /// <summary>Records a GM clock, phase or handoff decision with a replayable receipt. Time advances only by this command.</summary>
    public async Task<ShowProgress> ChangeShowClockAsync(string campaign, ShowClockCommand change, CancellationToken ct)
    {
        if (change.Id == Guid.Empty || change.Action is not ("advance" or "next" or "pause" or "resume" or "handoff") ||
            change.Ticks is < 1 or > 10000) throw Bad("Choose a clock action and a positive tick count.");
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await using var tx = await c.BeginTransactionAsync(ct);
        await LockCampaignAsync(c, tx, campaign, ct);
        var prior = await SingleAsync(c, tx, "SELECT request,result FROM uc_show_clock WHERE campaign=$1 AND id=$2",
            r => new { Request = ReadJson<ShowClockCommand>(r.GetString(0)), Result = ReadJson<ShowProgress>(r.GetString(1)) }, ct, campaign, change.Id);
        if (prior is not null) return prior.Request == change ? prior.Result : throw Conflict("That clock receipt belongs to another decision.");
        var setup = await ReadShowSetupAsync(c, tx, campaign, ct);
        if (setup?.Systems.Progression != true) throw Bad("Enable campaign progression first.");
        if (setup.Revision != change.Revision) throw Conflict("The phase or settings changed. Reload current progression.");
        var before = await ShowProgressAsync(c, tx, campaign, setup, null, ct);
        if (before.Paused && change.Action is "advance" or "next") throw Conflict("Resume before advancing in-world time.");
        if (change.Action is "next" or "handoff" && before.Gathered < before.RequiredPlayers)
            throw Conflict("The required group has not checked in at the checkpoint.");
        var next = setup.Phase;
        var tick = setup.Tick;
        switch (change.Action)
        {
            case "advance":
                if (tick > 1000000 - change.Ticks) throw Bad("The clock has reached its configured range.");
                tick += change.Ticks;
                break;
            case "next":
                if (++next >= setup.Systems.Phases.Length) throw Conflict("The campaign is already in its last phase.");
                tick = 0;
                break;
            default:
                await WriteAsync(c, tx, """
                    INSERT INTO uc_gm_control(campaign,paused) VALUES($1,$2)
                    ON CONFLICT(campaign) DO UPDATE SET paused=excluded.paused
                    """, ct, campaign, change.Action != "resume");
                break;
        }
        await WriteAsync(c, tx, "UPDATE uc_show_setup SET revision=revision+1,phase=$2,tick=$3 WHERE campaign=$1", ct, campaign, next, tick);
        var result = await ShowProgressAsync(c, tx, campaign, setup with { Phase = next, Tick = tick, Revision = setup.Revision + 1 }, null, ct);
        await WriteAsync(c, tx, "INSERT INTO uc_show_clock(campaign,id,request,result) VALUES($1,$2,$3::jsonb,$4::jsonb)",
            ct, campaign, change.Id, ShowJson(change), ShowJson(result));
        if (setup.Systems.Broadcasts)
        {
            var body = change.Action switch
            {
                "advance" when before.Deadline > 0 && before.Tick < before.Deadline && tick >= before.Deadline => $"The in-world deadline for {result.Phase} has arrived.",
                "advance" => $"The {result.Phase} clock reached tick {tick}.",
                "next" => $"The next phase has begun: {result.Phase}.",
                "handoff" => "The group has checked in. Play has passed to the tabletop GM.",
                "pause" => "The GM paused the adventure.",
                _ => "The GM resumed the adventure."
            };
            await WriteAsync(c, tx, """
                INSERT INTO uc_show_notice(campaign,owner,clock_id,kind,title,body) VALUES($1,'',$2,'event',$3,$4)
                """, ct, campaign, change.Id, setup.Systems.Announcer, body);
            await WriteAsync(c, tx, """
                INSERT INTO uc_discord_delivery(campaign,show_clock,channel,body)
                SELECT campaign,$2,channel,$3 FROM uc_discord_channel WHERE campaign=$1
                """, ct, campaign, change.Id, $"{setup.Systems.Announcer}: {body}");
        }
        await tx.CommitAsync(ct);
        return result;
    }

    private static WorldIntent? ParseShowCommand(string raw, ShowSetup? setup)
    {
        if (setup is null) return null;
        var text = raw.Trim().TrimEnd('.');
        if (text.Equals("check in", StringComparison.OrdinalIgnoreCase)) return new(WorldIntentKind.CheckIn, "");
        foreach (var (prefix, kind) in ShowVerbs)
            if (text.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)) return new(kind, text[prefix.Length..].Trim());
        if (text.StartsWith("improvise ", StringComparison.OrdinalIgnoreCase))
        {
            var split = text.LastIndexOf(" with ", StringComparison.OrdinalIgnoreCase);
            if (split > 10) return new(WorldIntentKind.Improvise, text[(split + 6)..].Trim(), text[10..split].Trim());
        }
        return null;
    }

    private static readonly (string Prefix, WorldIntentKind Kind)[] ShowVerbs = [
        ("open box ",WorldIntentKind.OpenBox),("accept offer ",WorldIntentKind.AcceptOffer),("decline offer ",WorldIntentKind.DeclineOffer)];

    private async Task<TurnEffect?> ShowActionAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign, string actor,
        ShowSetup setup, WorldSnapshot scene, WorldIntent intent, RpgCharacter member, Guid receipt, CancellationToken ct)
    {
        var s = setup.Systems;
        switch (intent.Kind)
        {
            case WorldIntentKind.OpenBox when s.LootBoxes && Guid.TryParse(intent.Target, out var box):
                return await OpenShowBoxAsync(c, tx, campaign, actor, box, receipt, member, ct);
            case WorldIntentKind.AcceptOffer or WorldIntentKind.DeclineOffer when s.Sponsors && Guid.TryParse(intent.Target, out var offer):
                return await DecideShowOfferAsync(c, tx, campaign, actor, offer, intent.Kind == WorldIntentKind.AcceptOffer, s.RewardBudget, ct);
            case WorldIntentKind.CheckIn when s.Progression:
                var phase = s.Phases[setup.Phase];
                if (scene.Current.Owner.Length > 0 || phase.Checkpoint != scene.Current.Place.Id)
                    return RpgBlocked("Travel to this phase's shared checkpoint before checking in.");
                var added = await WriteAsync(c, tx, """
                    INSERT INTO uc_show_checkin(campaign,actor,phase,place,event_id) VALUES($1,$2,$3,$4,$5) ON CONFLICT DO NOTHING
                    """, ct, campaign, actor, setup.Phase, phase.Checkpoint, receipt);
                return added == 0 ? new("observed", "You are already checked in.", "An explorer checked their attendance.") :
                    new("checked-in", $"You checked in at {scene.Current.Place.Name}.", "An explorer checked in at the checkpoint.");
            case WorldIntentKind.Improvise when s.Achievements || s.LootBoxes || s.Audience || s.Sponsors || s.Broadcasts:
                if (MatchEntity(scene, intent) is not { Kind: "feature", Active: false } fixture)
                    return RpgBlocked("Choose an inactive feature here for your improvisation.");
                var (check, rolls) = RollWorldCheck("improvise", member);
                if (!check.Success) return new("blocked", $"Your attempt leaves {fixture.Name} idle.", "An improvised approach fell short.", check, rolls);
                var changed = await InteractWorldEntityAsync(c, tx, campaign, scene, new(WorldIntentKind.Activate, fixture.Name), fixture, member, null, ct);
                return changed with { Outcome = "improvised", Message = $"You improvise {intent.Dialogue}. {changed.Message}", Check = check, Rolls = rolls };
            case WorldIntentKind.OpenBox or WorldIntentKind.AcceptOffer or WorldIntentKind.DeclineOffer or WorldIntentKind.CheckIn:
                return RpgBlocked("That campaign action is unavailable. Check the current systems panel.");
            default: return null;
        }
    }
}
