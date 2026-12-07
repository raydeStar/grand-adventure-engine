using System.Text.Json;
using GAE.Core.Registry;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private sealed record OriginRecord(UnchartedOriginRequest Request, UnchartedOrigin Origin, long Epoch);

    /// <summary>Returns the caller's latest validated preview or their committed origin.</summary>
    public async Task<UnchartedOriginStatus> GetOriginAsync(string campaign, string actor, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        actor = Normalize(actor);
        await RequireMemberAsync(c, null, campaign, actor, ct);
        var origin = (await ReadOriginAsync(c, null, campaign, actor, null, ct, resolveGear: true))?.Origin;
        var started = await SingleAsync(c, null, "SELECT place FROM uc_position WHERE campaign=$1 AND actor=$2",
            r => r.GetString(0), ct, campaign, actor) is not null;
        return new UnchartedOriginStatus(origin, !started && origin?.Accepted != true);
    }

    /// <summary>Generates a private revision using campaign context and engine-owned starting allowances.</summary>
    public async Task<UnchartedOrigin> PreviewOriginAsync(string campaign, string actor, UnchartedOriginRequest request,
        CancellationToken ct)
    {
        if (request.RequestId == Guid.Empty || request.ExpectedRevision < 0 ||
            request.Mode is not ("described" or "random" or "high-chaos") || request.Description.Length > 500 ||
            request.Mode == "described" && !Fits(request.Description, 500))
            throw Bad("Choose an origin mode and describe a custom origin in up to 500 characters.");
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        actor = Normalize(actor);
        await RequireMemberAsync(c, null, campaign, actor, ct);
        var receipt = await ReadOriginAsync(c, null, campaign, actor, request.RequestId, ct, resolveGear: true);
        if (receipt is not null)
            return ReplayOrigin(receipt, request);
        var prior = await ReadOriginAsync(c, null, campaign, actor, null, ct, resolveGear: true);
        await RequireOriginDraftAsync(c, null, campaign, actor, prior, request.ExpectedRevision, ct);
        var state = await UnchartedCampaignAsync(c, campaign, ct);
        var query = string.IsNullOrWhiteSpace(request.Description) ? state.Name : request.Description;
        var evidence = (await EvidenceAsync(c, campaign, "", false, null, ct,
                new EvidenceQuery(query, 16, IncludeConstraints: true)))
            .Where(entry => !entry.Inference && !entry.Contradiction)
            .OrderByDescending(entry => entry.Kind == "constraint").Take(15)
            .Select(entry => new ContactChoice(entry.Id, $"{entry.Subject} {entry.Predicate} {entry.Value}")).ToArray();
        var snapshot = await GetRpgRulesAsync(c, null, campaign, ct);
        var limits = OriginRules(snapshot);
        var input = new UnchartedOriginInput(request.Mode, request.Description, state.Name, state.Voice,
            await PersonalityAsync(c, campaign, ct), limits, evidence, await GmFactsAsync(c, null, campaign, ct),
            await UnchartedTimelineAsync(c, campaign, ct), prior?.Origin.Draft, request.RequestId.ToString("N"));
        await db.Database.CloseConnectionAsync();
        var proposed = await ProposeValidatedOriginAsync(input, ct);
        var cleaned = LimitOrigin(proposed, limits, snapshot);
        var preview = new UnchartedOrigin((prior?.Origin.Revision ?? 0) + 1, cleaned.Draft, cleaned.Declined, false, null);

        await db.Database.OpenConnectionAsync(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        var locked = await LockCampaignAsync(c, tx, campaign, ct);
        receipt = await ReadOriginAsync(c, tx, campaign, actor, request.RequestId, ct, resolveGear: true);
        if (receipt is not null)
            return ReplayOrigin(receipt, request);
        prior = await ReadOriginAsync(c, tx, campaign, actor, null, ct);
        await RequireOriginDraftAsync(c, tx, campaign, actor, prior, request.ExpectedRevision, ct);
        if (locked.Epoch != state.Epoch)
            throw Conflict("Campaign guidance changed during generation. Preview the origin again.");
        await WriteAsync(c, tx, """
            INSERT INTO uc_origin_draft(campaign,actor,revision,request_id,request,draft,canon_epoch)
            VALUES ($1,$2,$3,$4,$5::jsonb,$6::jsonb,$7)
            """, ct, campaign, actor, preview.Revision, request.RequestId, JsonSerializer.Serialize(request, Json),
            JsonSerializer.Serialize(preview, Json), state.Epoch);
        await tx.CommitAsync(ct);
        return preview;
    }

    /// <summary>Commits the latest preview exactly once and places the actor in their private introduction.</summary>
    public async Task<UnchartedOrigin> AcceptOriginAsync(string campaign, string actor, int revision, CancellationToken ct)
    {
        if (revision < 1)
            throw Bad("Preview an origin before accepting it.");
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        actor = Normalize(actor);
        await using var tx = await c.BeginTransactionAsync(ct);
        var state = await LockCampaignAsync(c, tx, campaign, ct);
        await RequireMemberAsync(c, tx, campaign, actor, ct);
        var preview = await ReadOriginAsync(c, tx, campaign, actor, null, ct, resolveGear: true) ?? throw Missing("No origin has been previewed.");
        if (preview.Origin.Revision != revision)
            throw Conflict("Review the latest origin draft before accepting.");
        if (preview.Origin.Accepted)
            return preview.Origin;
        await RequireUnchartedRunningAsync(c, tx, campaign, actor, ct);
        await RequireOriginDraftAsync(c, tx, campaign, actor, preview, revision, ct);
        if (preview.Epoch != state.Epoch)
            throw Conflict("The setting changed after this preview. Revise it before accepting.");
        var snapshot = await GetRpgRulesAsync(c, tx, campaign, ct);
        var cleaned = LimitOrigin(preview.Origin.Draft, OriginRules(snapshot), snapshot);
        if (cleaned.Declined.Count > 0)
            throw Conflict("Starting allowances changed. Preview the origin again.");

        var campaignName = await SingleAsync(c, tx, "SELECT name FROM fc_campaign WHERE id=$1",
            r => r.GetString(0), ct, campaign) ?? throw Missing("Unknown campaign.");
        await InsertPlaceAsync(c, tx, campaign, Region(campaignName), "", ct);
        var draft = cleaned.Draft;
        var place = new UnchartedPlace(WorldId("origin", actor), RegionId, draft.StartingPlace, "sublocation",
            draft.Circumstances + " " + draft.Hook, "generated-origin", []);
        await InsertPlaceAsync(c, tx, campaign, place, actor, ct);
        await AddWorldEntitiesAsync(c, tx, campaign, place.Id, draft.Entities, ct);
        await AddWorldEdgeAsync(c, tx, campaign, place.Id, RegionId, "Expedition trail", "open", null, ct);
        await ArriveUnchartedAsync(c, tx, campaign, actor, place.Id, null, ct);
        await WriteAsync(c, tx, "INSERT INTO uc_origin_accepted(campaign,actor,revision,place) VALUES ($1,$2,$3,$4)",
            ct, campaign, actor, revision, place.Id);
        await db.Database.UseTransactionAsync(tx, ct);
        await EnsureRpgCharacterAsync(db, c, tx, campaign, actor, place.Id, draft, ct);
        await tx.CommitAsync(ct);
        return preview.Origin with { Accepted = true, StartingPlaceId = place.Id };
    }

    private static async Task RequireOriginDraftAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string campaign,
        string actor, OriginRecord? prior, int expected, CancellationToken ct)
    {
        if (prior?.Origin.Accepted == true || await SingleAsync(c, tx,
            "SELECT place FROM uc_position WHERE campaign=$1 AND actor=$2", r => r.GetString(0), ct, campaign, actor) is not null)
            throw Conflict("This expedition has already begun.");
        if ((prior?.Origin.Revision ?? 0) != expected)
            throw Conflict("The origin draft changed. Review the current preview.");
    }

    private async Task<OriginRecord?> ReadOriginAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string campaign,
        string actor, Guid? requestId, CancellationToken ct, bool resolveGear = false)
    {
        const string head = """
            SELECT d.request,d.draft,d.canon_epoch,a.place
            FROM uc_origin_draft d LEFT JOIN uc_origin_accepted a
              ON (a.campaign,a.actor,a.revision)=(d.campaign,d.actor,d.revision)
            WHERE d.campaign=$1 AND d.actor=$2
            """;
        static OriginRecord Read(NpgsqlDataReader r)
        {
            var preview = ReadJson<UnchartedOrigin>(r.GetString(1));
            if (!r.IsDBNull(3))
                preview = preview with { Accepted = true, StartingPlaceId = r.GetString(3) };
            return new OriginRecord(ReadJson<UnchartedOriginRequest>(r.GetString(0)), preview, r.GetInt64(2));
        }
        var record = requestId is { } id
            ? await SingleAsync(c, tx, head + " AND d.request_id=$3", Read, ct, campaign, actor, id)
            : await SingleAsync(c, tx, head + " ORDER BY d.revision DESC LIMIT 1", Read, ct, campaign, actor);
        if (!resolveGear || record is null || record.Origin.Draft.Possessions.Count == 0)
            return record;
        var ruleset = await GetRpgRulesAsync(c, tx, campaign, ct);
        var draft = record.Origin.Draft;
        var items = draft.Possessions.Select(name => OriginItemName(ruleset, name)).ToArray();
        return record with { Origin = record.Origin with { Draft = draft with { Possessions = items } } };
    }

    private static UnchartedOrigin ReplayOrigin(OriginRecord record, UnchartedOriginRequest request)
        => request == record.Request ? record.Origin : throw Conflict("That preview ID already belongs to another request.");

    private static UnchartedOriginRules OriginRules(RpgRules snapshot)
    {
        var ruleset = snapshot.Rules;
        var level = Math.Clamp(ruleset.CharacterCreation.StartingLevel, 1, Math.Max(1, ruleset.Leveling.MaxLevel));
        var items = StartingTemplates(snapshot, level).Select(item => item.Name);
        return new UnchartedOriginRules(items.Distinct(StringComparer.OrdinalIgnoreCase).Take(32).ToArray(),
            ruleset.SkillChecks.StatMapping.Keys.Concat(ruleset.SkillChecks.SocialSkills.Keys)
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(32).ToArray(), level);
    }

    private static (UnchartedOriginDraft Draft, IReadOnlyList<string> Declined) LimitOrigin(
        UnchartedOriginDraft proposed, UnchartedOriginRules limits, RpgRules snapshot)
    {
        var declined = new List<string>();
        string[] Allow(IEnumerable<string> requested, IReadOnlyList<string> permitted, int max)
        {
            var allowed = new List<string>();
            foreach (var item in requested.Where(item => Fits(item, 80)))
            {
                var match = permitted.FirstOrDefault(choice => choice.Equals(item.Trim(), StringComparison.OrdinalIgnoreCase));
                if (match is null || allowed.Count == max || allowed.Contains(match, StringComparer.OrdinalIgnoreCase))
                    declined.Add(item);
                else
                    allowed.Add(match);
            }
            return [.. allowed];
        }
        var safe = proposed with {
            Possessions = Allow(proposed.Possessions.Select(name => OriginItemName(snapshot, name)), limits.Items, 2),
            Proficiencies = Allow(proposed.Proficiencies, limits.Skills, 1)
        };
        return (safe, declined);
    }

    // Earlier drafts used ruleset labels such as "Potion". Resolve only aliases the GM actually allowed.
    private static string OriginItemName(RpgRules snapshot, string name)
    {
        if (string.IsNullOrWhiteSpace(name)) return "";
        name = name.Trim();
        return snapshot.Rules.CharacterCreation.StartingItems.Contains(name, StringComparer.OrdinalIgnoreCase)
            ? PickItemTemplate(snapshot, name)?.Name ?? name : name;
    }

    private static IEnumerable<ItemTemplate> StartingTemplates(RpgRules snapshot, int level)
        => snapshot.Rules.CharacterCreation.StartingItems.Select(name => PickItemTemplate(snapshot, name))
            .OfType<ItemTemplate>().Where(item => item.RequiredLevel <= level && item.RequiredClasses.Count == 0);

    // Repair one invalid draft before creating a preview receipt or touching campaign state.
    private async Task<UnchartedOriginDraft> ProposeValidatedOriginAsync(UnchartedOriginInput input, CancellationToken ct)
    {
        var proposed = await uncharted.ProposeOriginAsync(input, ct);
        try
        {
            ValidateOrigin(proposed);
            return proposed;
        }
        catch (FirstContactException error) when (error.Status == 502)
        {
            proposed = await uncharted.ProposeOriginAsync(input with { Correction = error.Message }, ct);
        }
        try
        {
            ValidateOrigin(proposed);
            return proposed;
        }
        catch (FirstContactException error) when (error.Status == 502)
        {
            throw new FirstContactException(502, "The narrator couldn't complete a valid origin. Preview again to try a new draft.");
        }
    }

    private static void ValidateOrigin(UnchartedOriginDraft draft)
    {
        if (draft is null)
            throw new FirstContactException(502, "Return a complete origin object.");
        CheckText(draft.Name, "name", 60);
        CheckText(draft.Background, "background", 700);
        CheckText(draft.StartingPlace, "startingPlace", 90);
        CheckText(draft.Circumstances, "circumstances", 400);
        CheckText(draft.Hook, "hook", 180);
        if (WorldKey(draft.StartingPlace).Length == 0)
            throw new FirstContactException(502, "Give startingPlace a recognizable name.");
        if (draft.Possessions is null || draft.Possessions.Count > 12 || draft.Proficiencies is null || draft.Proficiencies.Count > 12)
            throw new FirstContactException(502, "Include a possessions array and a proficiencies array within the limits.");
        ValidateWorldProposal(new UnchartedProposal("encounter", "", draft.Circumstances, "open", "", draft.Entities),
            new WorldIntent(WorldIntentKind.Free, "origin"), [], actorName: draft.Name);

        static void CheckText(string? value, string field, int max)
        {
            if (!Fits(value, max))
                throw new FirstContactException(502, $"Give {field} non-blank text of at most {max} characters.");
        }
    }
}
