using System.Text.Json;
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
        var origin = (await ReadOriginAsync(c, null, campaign, actor, null, ct))?.Origin;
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
        var receipt = await ReadOriginAsync(c, null, campaign, actor, request.RequestId, ct);
        if (receipt is not null)
            return ReplayOrigin(receipt, request);
        var prior = await ReadOriginAsync(c, null, campaign, actor, null, ct);
        await RequireOriginDraftAsync(c, null, campaign, actor, prior, request.ExpectedRevision, ct);
        var state = await UnchartedCampaignAsync(c, campaign, ct);
        var query = string.IsNullOrWhiteSpace(request.Description) ? state.Name : request.Description;
        var evidence = (await EvidenceAsync(c, campaign, "", false, null, ct,
                new EvidenceQuery(query, 16, IncludeConstraints: true)))
            .Where(entry => !entry.Inference && !entry.Contradiction)
            .OrderByDescending(entry => entry.Kind == "constraint").Take(15)
            .Select(entry => new ContactChoice(entry.Id, $"{entry.Subject} {entry.Predicate} {entry.Value}")).ToArray();
        var limits = OriginRules(await GetRpgRulesAsync(c, null, campaign, ct));
        var input = new UnchartedOriginInput(request.Mode, request.Description, state.Name, state.Voice,
            await PersonalityAsync(c, campaign, ct), limits, evidence, await GmFactsAsync(c, null, campaign, ct),
            await UnchartedTimelineAsync(c, campaign, ct), prior?.Origin.Draft, request.RequestId.ToString("N"));
        await db.Database.CloseConnectionAsync();
        var proposed = await uncharted.ProposeOriginAsync(input, ct);
        ValidateOrigin(proposed);
        var cleaned = LimitOrigin(proposed, limits);
        var preview = new UnchartedOrigin((prior?.Origin.Revision ?? 0) + 1, cleaned.Draft, cleaned.Declined, false, null);

        await db.Database.OpenConnectionAsync(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        var locked = await LockCampaignAsync(c, tx, campaign, ct);
        receipt = await ReadOriginAsync(c, tx, campaign, actor, request.RequestId, ct);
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
        var preview = await ReadOriginAsync(c, tx, campaign, actor, null, ct) ?? throw Missing("No origin has been previewed.");
        if (preview.Origin.Revision != revision)
            throw Conflict("Review the latest origin draft before accepting.");
        if (preview.Origin.Accepted)
            return preview.Origin;
        await RequireUnchartedRunningAsync(c, tx, campaign, actor, ct);
        await RequireOriginDraftAsync(c, tx, campaign, actor, preview, revision, ct);
        if (preview.Epoch != state.Epoch)
            throw Conflict("The setting changed after this preview. Revise it before accepting.");
        var cleaned = LimitOrigin(preview.Origin.Draft, OriginRules(await GetRpgRulesAsync(c, tx, campaign, ct)));
        if (cleaned.Declined.Count > 0)
            throw Conflict("Starting allowances changed. Preview the origin again.");

        var campaignName = await SingleAsync(c, tx, "SELECT name FROM fc_campaign WHERE id=$1",
            r => r.GetString(0), ct, campaign) ?? throw Missing("Unknown campaign.");
        await InsertPlaceAsync(c, tx, campaign, Region(campaignName), "", ct);
        var draft = preview.Origin.Draft;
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

    private static Task<OriginRecord?> ReadOriginAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string campaign,
        string actor, Guid? requestId, CancellationToken ct)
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
        return requestId is { } id
            ? SingleAsync(c, tx, head + " AND d.request_id=$3", Read, ct, campaign, actor, id)
            : SingleAsync(c, tx, head + " ORDER BY d.revision DESC LIMIT 1", Read, ct, campaign, actor);
    }

    private static UnchartedOrigin ReplayOrigin(OriginRecord record, UnchartedOriginRequest request)
        => request == record.Request ? record.Origin : throw Conflict("That preview ID already belongs to another request.");

    private static UnchartedOriginRules OriginRules(RpgRules snapshot)
    {
        var ruleset = snapshot.Rules;
        var level = Math.Clamp(ruleset.CharacterCreation.StartingLevel, 1, Math.Max(1, ruleset.Leveling.MaxLevel));
        var items = ruleset.CharacterCreation.StartingItems.Where(name =>
            PickItemTemplate(snapshot, name) is { } item && item.RequiredLevel <= level && item.RequiredClasses.Count == 0);
        return new UnchartedOriginRules(items.Distinct(StringComparer.OrdinalIgnoreCase).Take(32).ToArray(),
            ruleset.SkillChecks.StatMapping.Keys.Concat(ruleset.SkillChecks.SocialSkills.Keys)
                .Distinct(StringComparer.OrdinalIgnoreCase).Take(32).ToArray(), level);
    }

    private static (UnchartedOriginDraft Draft, IReadOnlyList<string> Declined) LimitOrigin(
        UnchartedOriginDraft proposed, UnchartedOriginRules limits)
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
            Possessions = Allow(proposed.Possessions, limits.Items, 2),
            Proficiencies = Allow(proposed.Proficiencies, limits.Skills, 1)
        };
        return (safe, declined);
    }

    private static void ValidateOrigin(UnchartedOriginDraft draft)
    {
        if (draft is null || !Fits(draft.Name, 60) || !Fits(draft.Background, 700) || !Fits(draft.StartingPlace, 90) ||
            WorldKey(draft.StartingPlace).Length == 0 || !Fits(draft.Circumstances, 400) || !Fits(draft.Hook, 180) ||
            draft.Possessions is null || draft.Possessions.Count > 12 || draft.Proficiencies is null || draft.Proficiencies.Count > 12)
            throw new FirstContactException(502, "The model did not provide a complete origin preview.");
        ValidateWorldProposal(new UnchartedProposal("encounter", "", draft.Circumstances, "open", "", draft.Entities),
            new WorldIntent(WorldIntentKind.Free, "origin"), []);
    }
}
