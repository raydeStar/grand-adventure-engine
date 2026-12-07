using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private const string RegionId = "expedition-region";
    private static readonly UnchartedPersonality DefaultPersonality = new(
        "Dry humor when the scene earns it.", "Strange developments should have a local cause.",
        "Show risks before demanding a choice.", "Move from a concrete observation to a decision.",
        "Reveal details that change what the players can do.", "Let players decline an opportunity.",
        "An occupied storeroom may offer conversation, concealment, or a dead end.");

    /// <inheritdoc />
    public async Task<UnchartedScene> InspectAsync(string campaign, string actor, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        actor = Normalize(actor);
        await RequireMemberAsync(c, null, campaign, actor, ct);
        using var profile = uncharted.UsePlayProfile((await ReadShowSetupAsync(c, null, campaign, ct))?.Systems.PlayProfile);
        var snapshot = await UnchartedSnapshotAsync(c, null, campaign, actor, ct);
        var nearby = snapshot.Current.Owner.Length > 0 ? [] : await ReadAsync(c, null, """
            SELECT p.name FROM uc_position o JOIN uc_character ch USING(campaign,actor)
            JOIN players p ON p.id=ch.player_id
            WHERE o.campaign=$1 AND o.place=$2 AND o.actor<>$3 ORDER BY p.name,o.actor LIMIT 25
            """, r => r.GetString(0), ct, campaign, snapshot.Current.Place.Id, actor);
        var checkpoint = await SingleAsync(c, null, """
            SELECT p.id,p.shape->>'name',p.shape->>'kind',p.parent FROM uc_gm_control g
            JOIN uc_place p ON (p.campaign,p.id)=(g.campaign,g.rendezvous)
            WHERE g.campaign=$1 AND p.owner=''
            """, r => new UnchartedLandmark(r.GetString(0), r.GetString(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3)),
            ct, campaign);
        var scene = uncharted.AgendasEnabled ? await AttachAgendasAsync(c, campaign, snapshot.Scene, ct) : snapshot.Scene;
        if (uncharted.ClueFollowUpsEnabled)
            scene = await AttachCluesAsync(c, campaign, actor, snapshot, scene, ct);
        return scene with { NearbyPlayers = nearby, Rendezvous = checkpoint };
    }

    /// <inheritdoc />
    public Task<IReadOnlyList<ContactEntry>> SearchKnowledgeAsync(
        string campaign, string actor, string query, CancellationToken ct)
        => EncyclopediaAsync(campaign, actor, false, query, null, ct);

    /// <summary>Changes instructions used for future proposals while preserving existing geography.</summary>
    public async Task SavePersonalityAsync(string campaign, UnchartedPersonality profile, CancellationToken ct)
    {
        if (new[] { profile.Humor, profile.Absurdity, profile.Danger, profile.Pacing, profile.Surprise,
                profile.Agency, profile.Examples }.Any(value => !Fits(value, 360)))
            throw Bad("Give each personality field between 1 and 360 characters.");
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await using var tx = await c.BeginTransactionAsync(ct);
        await LockCampaignAsync(c, tx, campaign, ct);
        await WriteAsync(c, tx, """
            INSERT INTO uc_profile(campaign,profile) VALUES ($1,$2::jsonb)
            ON CONFLICT (campaign) DO UPDATE SET profile=excluded.profile
            """, ct, campaign, JsonSerializer.Serialize(profile, Json));
        await AdvanceCanonAsync(c, tx, campaign, ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Reads the editable campaign personality for an authorized GM.</summary>
    public async Task<UnchartedPersonality> GetPersonalityAsync(string campaign, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await RequireCampaignAsync(c, campaign, ct);
        return await PersonalityAsync(c, campaign, ct);
    }

    /// <summary>Records a GM-authored world fact without rewriting source evidence.</summary>
    public async Task SaveUnchartedFactAsync(string campaign, UnchartedGmFact fact, CancellationToken ct)
    {
        ValidateId(fact.Id);
        if (!Fits(fact.Subject, 100) || !Fits(fact.Predicate, 60) || !Fits(fact.Value, 180))
            throw Bad("A world fact needs a subject, a property, and a value.");
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        var evidenceState = await UnchartedCampaignAsync(c, campaign, ct);
        var canon = await EvidenceAsync(c, campaign, "", false, null, ct, new EvidenceQuery(Names: [fact.Subject]));
        if (canon.Any(entry => !entry.Inference && entry.Kind is "fact" or "constraint" or "entity" &&
            WorldKey(entry.Subject) == WorldKey(fact.Subject) && WorldKey(entry.Predicate) == WorldKey(fact.Predicate) &&
            WorldKey(entry.Value) != WorldKey(fact.Value)))
            throw Conflict("The proposed GM fact conflicts with reviewed source evidence.");

        await using var tx = await c.BeginTransactionAsync(ct);
        var locked = await LockCampaignAsync(c, tx, campaign, ct);
        if (locked.Epoch != evidenceState.Epoch)
            throw Conflict("Setting evidence changed during review. Check the proposed fact again.");
        var facts = await GmFactsAsync(c, tx, campaign, ct);
        if (facts.Any(existing => existing.Id != fact.Id && WorldKey(existing.Subject) == WorldKey(fact.Subject) &&
            WorldKey(existing.Predicate) == WorldKey(fact.Predicate) && WorldKey(existing.Value) != WorldKey(fact.Value)))
            throw Conflict("Revise the existing GM fact before publishing a competing value.");
        await WriteAsync(c, tx, """
            INSERT INTO uc_gm_fact(campaign,id,subject,predicate,value) VALUES ($1,$2,$3,$4,$5)
            ON CONFLICT (campaign,id) DO UPDATE SET subject=excluded.subject,predicate=excluded.predicate,value=excluded.value
            """, ct, campaign, fact.Id, fact.Subject, fact.Predicate, fact.Value);
        await AdvanceCanonAsync(c, tx, campaign, ct);
        await tx.CommitAsync(ct);
    }

    private sealed record PlaceRecord(UnchartedPlace Place, string Owner, int Version);
    private sealed record WorldPosition(string PlaceId, string? PreviousId);
    private sealed record WorldEdge(
        string Key, string Label, string TargetId, string TargetName, string Access, string? ControlId, bool Blocked, bool Discovered,
        string? Gatekeeper = null, string? GateKind = null);
    private sealed record WorldSnapshot(PlaceRecord Current, WorldPosition? Position, ContactLocation? Legacy,
        IReadOnlyList<WorldEdge> Edges, UnchartedScene Scene);
    private sealed record WorldCampaign(string Name, string Voice, long Epoch);

    private static async Task<WorldCampaign> UnchartedCampaignAsync(NpgsqlConnection c, string campaign, CancellationToken ct)
        => await SingleAsync(c, null, "SELECT name,voice,canon_epoch FROM fc_campaign WHERE id=$1",
            r => new WorldCampaign(r.GetString(0), r.GetString(1), r.GetInt64(2)), ct, campaign) ?? throw Missing("Unknown campaign.");

    private static async Task<UnchartedPersonality> PersonalityAsync(NpgsqlConnection c, string campaign, CancellationToken ct)
        => await SingleAsync(c, null, "SELECT profile FROM uc_profile WHERE campaign=$1",
            r => ReadJson<UnchartedPersonality>(r.GetString(0)), ct, campaign) ?? DefaultPersonality;

    private static Task<List<UnchartedGmFact>> GmFactsAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string campaign, CancellationToken ct)
        => ReadAsync(c, tx, "SELECT id,subject,predicate,value FROM uc_gm_fact WHERE campaign=$1 ORDER BY id LIMIT 32",
            r => new UnchartedGmFact(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3)), ct, campaign);

    private static Task<List<string>> UnchartedTimelineAsync(NpgsqlConnection c, string campaign, CancellationToken ct)
        => ReadAsync(c, null, """
            SELECT e.summary FROM uc_event e JOIN uc_place p ON (p.campaign,p.id)=(e.campaign,e.place)
            WHERE e.campaign=$1 AND p.owner='' ORDER BY e.created DESC,e.id DESC LIMIT 8
            """, r => r.GetString(0), ct, campaign);

    private static Task<List<string>> EstablishedPlaceNamesAsync(NpgsqlConnection c, string campaign, string owner, string actor,
        CancellationToken ct)
        => ReadAsync(c, null, """
            SELECT p.shape->>'name' FROM uc_place p WHERE p.campaign=$1 AND (p.owner='' OR p.owner=$2)
                AND (p.shape->>'requiresDiscovery' IS DISTINCT FROM 'true' OR EXISTS
                    (SELECT 1 FROM uc_discovery d WHERE (d.campaign,d.actor,d.place)=(p.campaign,$3,p.id)))
            ORDER BY p.name_key LIMIT 48
            """, r => r.GetString(0), ct, campaign, owner, actor);

    private static UnchartedPlace Region(string name)
        => new(RegionId, null, name, "region", "The expedition starts here. Name a trail, passage, or feature to investigate.",
            "campaign", []);

    private static UnchartedPlace LegacyPlace(ContactLocation legacy) => new(legacy.Scene.Id, RegionId, legacy.Scene.Name,
        "location", legacy.Scene.Detail, "source-derived", legacy.Scene.Evidence);

    private static UnchartedEntity LegacyEntity(ContactLocation legacy, bool objectEntity)
        => objectEntity
            ? new(WorldId(legacy.Scene.Id, legacy.Scene.ObjectId), "feature", legacy.Scene.Object,
                "The original scene's shared fixture.", legacy.Active)
            : new(WorldId(legacy.Scene.Id, legacy.Scene.NpcId), "npc", legacy.Scene.Npc, "An inhabitant of the original scene.", false);

    private static async Task<WorldSnapshot> UnchartedSnapshotAsync(NpgsqlConnection c, NpgsqlTransaction? tx,
        string campaign, string actor, CancellationToken ct)
    {
        var position = await SingleAsync(c, tx, "SELECT place,previous FROM uc_position WHERE campaign=$1 AND actor=$2",
            r => new WorldPosition(r.GetString(0), r.IsDBNull(1) ? null : r.GetString(1)), ct, campaign, actor);
        ContactLocation? legacy = null;
        PlaceRecord? place = null;
        if (position is not null)
        {
            place = await UnchartedPlaceAsync(c, tx, campaign, position.PlaceId, actor, ct)
                ?? throw Conflict("This position cannot be resolved.");
            if (place.Place.Provenance == "source-derived")
                legacy = await LocationAsync(c, tx, campaign, position.PlaceId, ct);
        }
        else
        {
            legacy = await CurrentLocationAsync(c, campaign, actor, ct, tx);
            if (legacy is not null)
            {
                place = await UnchartedPlaceAsync(c, tx, campaign, legacy.Scene.Id, actor, ct)
                    ?? new PlaceRecord(LegacyPlace(legacy), "", 0);
            }
        }
        if (place is null)
        {
            place = await UnchartedPlaceAsync(c, tx, campaign, RegionId, actor, ct);
            if (place is null)
            {
                var name = await SingleAsync(c, tx, "SELECT name FROM fc_campaign WHERE id=$1",
                    r => r.GetString(0), ct, campaign) ?? throw Missing("Unknown campaign.");
                place = new PlaceRecord(Region(name), "", 0);
            }
        }

        var entities = await UnchartedEntitiesAsync(c, tx, campaign, place.Place.Id, ct);
        if (legacy is not null)
            entities.AddRange([LegacyEntity(legacy, false), LegacyEntity(legacy, true)]);
        var edges = await UnchartedEdgesAsync(c, tx, campaign, place.Place.Id, actor, ct);
        if (place.Version == 0 && legacy is not null)
            edges.Add(new WorldEdge("expedition trail", "Expedition trail", RegionId, "Expedition region", "open", null, false, true));
        var recent = await ReadAsync(c, tx, """
            SELECT summary FROM uc_event WHERE campaign=$1 AND place=$2 ORDER BY created DESC,id DESC LIMIT 8
            """, r => r.GetString(0), ct, campaign, place.Place.Id);
        var scene = new UnchartedScene(place.Place, place.Version + (legacy?.Version ?? 0), entities,
            edges.Select(edge => new UnchartedPassage(edge.Label, edge.Access, edge.Blocked,
                edge.Discovered ? edge.TargetId : null, edge.Discovered ? edge.TargetName : null,
                edge.Gatekeeper, edge.GateKind)).ToArray(), recent);
        return new WorldSnapshot(place, position, legacy, edges, scene);
    }

    private static Task<PlaceRecord?> UnchartedPlaceAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string campaign,
        string id, string actor, CancellationToken ct)
        => SingleAsync(c, tx, """
            SELECT shape,owner,version FROM uc_place WHERE campaign=$1 AND id=$2 AND (owner='' OR owner=$3)
            """, r => new PlaceRecord(ReadJson<UnchartedPlace>(r.GetString(0)), r.GetString(1), r.GetInt32(2)),
            ct, campaign, id, actor);

    private static Task<List<UnchartedEntity>> UnchartedEntitiesAsync(NpgsqlConnection c, NpgsqlTransaction? tx,
        string campaign, string id, CancellationToken ct)
        => ReadAsync(c, tx, """
            SELECT e.shape,e.active,b.hp,b.max_hp FROM uc_entity e
            LEFT JOIN uc_encounter b ON (b.campaign,b.entity)=(e.campaign,e.id)
            WHERE e.campaign=$1 AND e.place=$2 ORDER BY e.name_key
            """, r => ReadJson<UnchartedEntity>(r.GetString(0)) with
            {
                Active = r.GetBoolean(1), Hp = r.IsDBNull(2) ? null : r.GetInt32(2), MaxHp = r.IsDBNull(3) ? null : r.GetInt32(3)
            }, ct, campaign, id);

    private const string WorldEdgeBlocked = """
        e.access='control' AND CASE WHEN k.shape->>'kind'='creature' THEN b.hp IS DISTINCT FROM 0
            ELSE NOT COALESCE(k.active,false) END
        """;

    private static Task<List<WorldEdge>> UnchartedEdgesAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string campaign,
        string id, string actor, CancellationToken ct)
        => ReadAsync(c, tx, $"""
            SELECT e.name_key,e.label,e.target,p.shape->>'name',e.access,e.control_id,
                   ({WorldEdgeBlocked}),
                   EXISTS (SELECT 1 FROM uc_discovery d WHERE (d.campaign,d.actor,d.place)=(e.campaign,$3,e.target)),
                   CASE WHEN p.shape->>'requiresDiscovery'='true' AND p.parent=e.origin THEN k.shape->>'name' END,
                   CASE WHEN p.shape->>'requiresDiscovery'='true' AND p.parent=e.origin THEN k.shape->>'kind' END
            FROM uc_edge e JOIN uc_place p ON (p.campaign,p.id)=(e.campaign,e.target)
            LEFT JOIN uc_entity k ON (k.campaign,k.id)=(e.campaign,e.control_id)
            LEFT JOIN uc_encounter b ON (b.campaign,b.entity)=(k.campaign,k.id)
            WHERE e.campaign=$1 AND e.origin=$2 AND (p.owner='' OR p.owner=$3)
            ORDER BY e.name_key
            """, r => new WorldEdge(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4),
            r.IsDBNull(5) ? null : r.GetString(5), r.GetBoolean(6), r.GetBoolean(7),
            r.IsDBNull(8) ? null : r.GetString(8), r.IsDBNull(9) ? null : r.GetString(9)),
            ct, campaign, id, actor);

    private static Task<List<UnchartedLandmark>> LoopLandmarksAsync(NpgsqlConnection c, NpgsqlTransaction? tx,
        string campaign, string place, string actor, CancellationToken ct)
        => ReadAsync(c, tx, """
            SELECT DISTINCT p.id,p.shape->>'name' AS name,p.shape->>'kind',p.parent
            FROM uc_edge a JOIN uc_edge b ON (b.campaign,b.origin)=(a.campaign,a.target)
            JOIN uc_place mid ON (mid.campaign,mid.id)=(a.campaign,a.target) AND mid.owner=''
            JOIN uc_place p ON (p.campaign,p.id)=(b.campaign,b.target) AND p.owner=''
            WHERE a.campaign=$1 AND a.origin=$2 AND b.target<>$2 AND
              (p.shape->>'requiresDiscovery' IS DISTINCT FROM 'true' OR EXISTS
                (SELECT 1 FROM uc_discovery d WHERE (d.campaign,d.actor,d.place)=(p.campaign,$3,p.id))) AND
              NOT EXISTS (SELECT 1 FROM uc_edge direct WHERE (direct.campaign,direct.origin,direct.target)=(a.campaign,a.origin,b.target))
            ORDER BY name,p.id LIMIT 12
            """, r => new UnchartedLandmark(r.GetString(0), r.GetString(1), r.GetString(2),
            r.IsDBNull(3) ? null : r.GetString(3)), ct, campaign, place, actor);

    private static async Task<string> ContainingRegionAsync(NpgsqlConnection c, NpgsqlTransaction tx,
        string campaign, string origin, CancellationToken ct)
        => await SingleAsync(c, tx, """
            WITH RECURSIVE parents AS (
                SELECT id,parent,shape->>'kind' AS kind,0 AS depth FROM uc_place WHERE campaign=$1 AND id=$2
                UNION ALL
                SELECT p.id,p.parent,p.shape->>'kind',chain.depth+1
                FROM parents chain JOIN uc_place p ON p.campaign=$1 AND p.id=chain.parent
            )
            SELECT id FROM parents WHERE kind='region' ORDER BY depth LIMIT 1
            """, r => r.GetString(0), ct, campaign, origin) ?? RegionId;

    private static Task InsertPlaceAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        UnchartedPlace place, string owner, CancellationToken ct)
        => WriteAsync(c, tx, """
            INSERT INTO uc_place(campaign,id,parent,owner,name_key,shape)
            VALUES ($1,$2,NULLIF($3,''),$4,$5,$6::jsonb) ON CONFLICT (campaign,id) DO NOTHING
            """, ct, campaign, place.Id, place.ParentId ?? "", owner, PlaceNameKey(place),
            JsonSerializer.Serialize(place, Json));

    private static string PlaceNameKey(UnchartedPlace place)
        => place.Provenance == "source-derived" ? "source:" + place.Id : WorldKey(place.Name);

    private static async Task BootstrapUnchartedAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        string campaignName, string actor, WorldSnapshot snapshot, CancellationToken ct)
    {
        if (snapshot.Current.Version == 0)
        {
            await InsertPlaceAsync(c, tx, campaign, Region(campaignName), "", ct);
            if (snapshot.Current.Place.Id != RegionId)
            {
                await InsertPlaceAsync(c, tx, campaign, snapshot.Current.Place, "", ct);
                await AddWorldEdgeAsync(c, tx, campaign, snapshot.Current.Place.Id, RegionId, "Expedition trail", "open", null, ct);
                await AddWorldEdgeAsync(c, tx, campaign, RegionId, snapshot.Current.Place.Id,
                    "Trail to " + snapshot.Current.Place.Name, "open", null, ct);
            }
        }
        if (snapshot.Position is null)
            await ArriveUnchartedAsync(c, tx, campaign, actor, snapshot.Current.Place.Id, null, ct);
    }

    private static async Task<bool> ArriveUnchartedAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        string actor, string place, string? previous, CancellationToken ct)
    {
        await WriteAsync(c, tx, """
            INSERT INTO uc_position(campaign,actor,place,previous) VALUES ($1,$2,$3,NULLIF($4,''))
            ON CONFLICT (campaign,actor) DO UPDATE SET place=excluded.place,previous=excluded.previous
            """, ct, campaign, actor, place, previous ?? "");
        var discovered = await WriteAsync(c, tx, """
            INSERT INTO uc_discovery(campaign,actor,place) VALUES ($1,$2,$3) ON CONFLICT DO NOTHING
            """, ct, campaign, actor, place);
        return discovered == 1;
    }

    private static Task AddWorldEdgeAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign, string origin,
        string target, string label, string access, string? control, CancellationToken ct)
        => WriteAsync(c, tx, """
            INSERT INTO uc_edge(campaign,origin,name_key,label,target,access,control_id)
            VALUES ($1,$2,$3,$4,$5,$6,NULLIF($7,''))
            """, ct, campaign, origin, WorldKey(label), label, target, access, control ?? "");

    private static Task BumpPlaceAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign, string id, CancellationToken ct)
        => WriteAsync(c, tx, "UPDATE uc_place SET version=version+1 WHERE campaign=$1 AND id=$2", ct, campaign, id);

    private static string WorldId(string scope, string key) => WorldForgeIndex.HashText(scope + "\u001f" + key)[..24];

    private static string WorldKey(string value)
        => string.Join(' ', WorldWords().Matches(value.Normalize(NormalizationForm.FormKC).ToLowerInvariant())
            .Select(match => match.Value));

    [GeneratedRegex(@"[\p{L}\p{M}\p{N}]+")]
    private static partial Regex WorldWords();
}
