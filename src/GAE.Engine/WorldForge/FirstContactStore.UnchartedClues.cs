using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private sealed record KnownClue(string Id, string Artifact, string Origin, string Resident, string PlaceId,
        string Place, string Interpretation, bool Confirmed)
    {
        public string Command => $"show {ClueSubject(Artifact, Origin, Resident)}";
    }

    private static string ClueSubject(string artifact, string origin, string resident) => $"{artifact} from {origin} to {resident}";

    private Task<List<UnchartedKnownResident>> KnownClueResidentsAsync(NpgsqlConnection c, string campaign,
        string actor, PlaceRecord origin, CancellationToken ct)
        => uncharted.RouteAwareCluesEnabled ? ReachableClueResidentsAsync(c, campaign, actor, origin, ct) : ReadAsync(c, null, """
            SELECT e.id,e.shape->>'name',p.shape->>'name',e.shape->>'description'
            FROM uc_discovery d JOIN uc_place p ON (p.campaign,p.id)=(d.campaign,d.place)
            JOIN uc_entity e ON (e.campaign,e.place)=(p.campaign,p.id)
            WHERE d.campaign=$1 AND d.actor=$2 AND p.id<>$3 AND p.owner=$4
                AND e.shape->>'kind'='npc' AND p.shape->>'requiresDiscovery' IS DISTINCT FROM 'true'
            ORDER BY d.discovered DESC,e.id LIMIT 4
            """, r => new UnchartedKnownResident(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3)),
            ct, campaign, actor, origin.Place.Id, origin.Owner);

    private static UnchartedKnownResident ValidateClue(UnchartedProposal draft, UnchartedClueDraft clue,
        IReadOnlyList<UnchartedKnownResident>? residents, bool forArrival)
    {
        var known = residents?.FirstOrDefault(resident => resident.Id == clue.ResidentId);
        var validOutcome = forArrival ? draft.Outcome is "location" or "sublocation" or "region" : draft.Outcome == "encounter";
        if (!validOutcome || !Fits(clue.Artifact, 80) || !Fits(clue.Interpretation, 260) ||
            known is null ||
            !draft.Entities.Any(entity => entity.Kind == "object" && WorldKey(entity.Name) == WorldKey(clue.Artifact)))
            throw new FirstContactException(502, "The clue needs one discovered object and an eligible resident.");
        return known;
    }

    private static async Task<string?> RecordClueAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        string actor, PlaceRecord origin, UnchartedClueDraft clue, UnchartedKnownResident resident, CancellationToken ct,
        bool forArrival = false)
    {
        var artifact = WorldId(origin.Place.Id, WorldKey(clue.Artifact));
        var routeAware = resident.RoundTripSteps is not null;
        var returnablePlaces = routeAware
            ? (await ReadClueRoutesAsync(c, tx, campaign, actor, origin, requireReturn: true, ct))
                .Where(route => !forArrival || route.Value.Steps <= 6).Select(route => route.Key).ToArray()
            : [];
        var inserted = await WriteAsync(c, tx, """
            INSERT INTO uc_clue(campaign,artifact,resident,interpretation,subject_key,qualified_key)
            SELECT d.campaign,$5,e.id,$6,$7,$8 FROM uc_entity e JOIN uc_place p ON (p.campaign,p.id)=(e.campaign,e.place)
            JOIN uc_discovery d ON (d.campaign,d.place)=(p.campaign,p.id)
            WHERE d.campaign=$1 AND d.actor=$2 AND p.owner=$3 AND e.id=$4 AND e.shape->>'kind'='npc'
                AND (NOT $9 OR p.id=ANY($10))
            """, ct, campaign, actor, origin.Owner, resident.Id, artifact, clue.Interpretation.Trim(),
            TargetKey($"{clue.Artifact} to {resident.Name}"), TargetKey(ClueSubject(clue.Artifact, origin.Place.Name, resident.Name)),
            routeAware, returnablePlaces);
        if (inserted == 0 && routeAware)
            return null;
        if (inserted != 1)
            throw Conflict("The clue's resident is no longer available to this explorer.");
        if (forArrival)
            return null;
        return await DiscoverClueAsync(c, tx, campaign, actor, origin, artifact, ct)
            ?? throw Conflict("The clue is no longer available to this explorer.");
    }

    private static async Task<string?> DiscoverClueAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        string actor, PlaceRecord origin, string artifact, CancellationToken ct)
    {
        var hint = await SingleAsync(c, tx, """
            SELECT res.shape->>'name',destination.shape->>'name'
            FROM uc_clue f JOIN uc_entity clue ON (clue.campaign,clue.id)=(f.campaign,f.artifact)
            JOIN uc_entity res ON (res.campaign,res.id)=(f.campaign,f.resident)
            JOIN uc_place destination ON (destination.campaign,destination.id)=(res.campaign,res.place)
            JOIN uc_discovery d ON (d.campaign,d.place)=(destination.campaign,destination.id)
            WHERE f.campaign=$1 AND clue.place=$3 AND f.artifact=$4 AND destination.owner=$5 AND d.actor=$2
            """, r => $"{r.GetString(0)} in {r.GetString(1)} may be able to interpret it.",
            ct, campaign, actor, origin.Place.Id, artifact, origin.Owner);
        if (hint is null)
            return null;

        await WriteAsync(c, tx, """
            INSERT INTO uc_clue_discovery(campaign,actor,artifact) VALUES($1,$2,$3) ON CONFLICT DO NOTHING
            """, ct, campaign, actor, artifact);
        return hint;
    }

    private static Task<List<KnownClue>> ReadCluesAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string campaign,
        string actor, string owner, string current, string target, int limit, CancellationToken ct)
        => ReadAsync(c, tx, """
            SELECT f.artifact,clue.shape->>'name',origin.shape->>'name',res.shape->>'name',destination.id,
                   destination.shape->>'name',f.interpretation,f.confirmed
            FROM uc_clue_discovery d JOIN uc_clue f USING(campaign,artifact)
            JOIN uc_entity clue ON (clue.campaign,clue.id)=(f.campaign,f.artifact)
            JOIN uc_entity res ON (res.campaign,res.id)=(f.campaign,f.resident)
            JOIN uc_place origin ON (origin.campaign,origin.id)=(clue.campaign,clue.place)
            JOIN uc_place destination ON (destination.campaign,destination.id)=(res.campaign,res.place)
            WHERE d.campaign=$1 AND d.actor=$2 AND origin.owner=$3 AND destination.owner=$3
                AND ($5='' OR destination.id=$4 AND (f.subject_key=$5 OR f.qualified_key=$5))
            ORDER BY f.confirmed,destination.id<>$4,clue.name_key,origin.id LIMIT $6
            """, r => new KnownClue(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetString(4),
                r.GetString(5), r.GetString(6), r.GetBoolean(7)), ct, campaign, actor, owner, current, target, limit);

    private async Task<UnchartedScene> AttachCluesAsync(NpgsqlConnection c, string campaign, string actor,
        WorldSnapshot snapshot, UnchartedScene scene, CancellationToken ct)
    {
        var clues = await ReadCluesAsync(c, null, campaign, actor, snapshot.Current.Owner, scene.Place.Id, "", 6, ct);
        var routes = uncharted.RouteAwareCluesEnabled && clues.Any(clue => !clue.Confirmed && clue.PlaceId != scene.Place.Id)
            ? await ReadClueRoutesAsync(c, null, campaign, actor, snapshot.Current, requireReturn: false, ct) : null;
        var followUps = clues.Select(clue => new UnchartedFollowUp(clue.Artifact, clue.Resident, clue.Place, clue.Command,
                clue.PlaceId == scene.Place.Id, clue.Confirmed, clue.Confirmed ? null : routes?.GetValueOrDefault(clue.PlaceId)?.FirstPassage)).ToArray();
        return followUps.Length == 0 ? scene : scene with { FollowUps = followUps };
    }

    private static async Task<TurnEffect> PresentClueAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        string actor, WorldSnapshot current, string target, CancellationToken ct)
    {
        var candidates = target.Length == 0 ? [] : await ReadCluesAsync(c, tx, campaign, actor, current.Current.Owner,
            current.Scene.Place.Id, target, 2, ct);
        if (candidates.Count != 1)
            return new TurnEffect("blocked", "Choose a clue you found and its resident in this scene.", "An explorer tried to follow up on a clue.");

        var clue = candidates[0];
        var answer = $"{clue.Resident} examines {clue.Artifact}. {clue.Interpretation}";
        if (clue.Confirmed)
            return new TurnEffect("observed", answer, "An explorer checked an earlier interpretation.");

        await WriteAsync(c, tx, "UPDATE uc_clue SET confirmed=true WHERE campaign=$1 AND artifact=$2", ct, campaign, clue.Id);
        await BumpPlaceAsync(c, tx, campaign, current.Scene.Place.Id, ct);
        return new TurnEffect("encounter", answer, $"{clue.Resident} corroborated an explorer's clue.");
    }
}
