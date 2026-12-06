using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    /// <summary>Returns the caller's committed scene and its latest shared state.</summary>
    public async Task<ContactLocation?> LookAsync(string campaign, string actor, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var connection = Connection(db);
        actor = Normalize(actor);
        await RequireMemberAsync(connection, null, campaign, actor, ct);
        return await CurrentLocationAsync(connection, campaign, actor, ct);
    }

    /// <summary>Resolves a named place or alias and materializes the first eligible proposal for the campaign.</summary>
    public async Task<ContactLocation> ExploreAsync(string campaign, string actor, string destination, CancellationToken ct)
    {
        if (!Fits(destination, 100))
            throw Bad("Name a destination from the campaign encyclopedia.");
        actor = Normalize(actor);
        await using var db = await OpenAsync(ct);
        var connection = Connection(db);
        await RequireMemberAsync(connection, null, campaign, actor, ct);
        var query = Normalize(destination);
        var directId = LocationId(query);
        if (await LocationAsync(connection, null, campaign, directId, ct) is not null)
            return await EnterAsync(connection, campaign, actor, directId, null, ct);

        var state = await SingleAsync(connection, null, "SELECT voice,canon_epoch FROM fc_campaign WHERE id=$1",
            r => new CampaignState(r.GetString(0), r.GetInt64(1)), ct, campaign) ?? throw Missing("Unknown campaign.");
        var all = await EvidenceAsync(connection, campaign, "", false, null, ct, new EvidenceQuery(query, Names: [query]));
        var aliases = all.Where(entry => entry.Kind == "alias" && Normalize(entry.Value) == query)
            .Select(entry => Normalize(entry.Subject)).ToHashSet(StringComparer.Ordinal);
        var matching = all.Where(entry => IsType(entry, "location") &&
            (Normalize(entry.Subject) == query || aliases.Contains(Normalize(entry.Subject))))
            .GroupBy(entry => Normalize(entry.Subject)).Select(group => group.First()).ToArray();
        if (matching.Length != 1)
            throw Missing("There is no unambiguous reviewed route by that name.");
        var location = matching[0];
        var locationId = LocationId(Normalize(location.Subject));
        if (await LocationAsync(connection, null, campaign, locationId, ct) is not null)
            return await EnterAsync(connection, campaign, actor, locationId, null, ct);

        all = await EvidenceAsync(connection, campaign, "", false, null, ct,
            new EvidenceQuery(Names: [location.Subject], Limit: 150));
        var atLocation = all.Where(entry => entry.Kind == "relationship" && Normalize(entry.Predicate) == "at" &&
            Normalize(entry.Value) == Normalize(location.Subject)).ToArray();
        var peopleAndThings = atLocation.Length == 0 ? [] : await EvidenceAsync(connection, campaign, "", false, null, ct,
            new EvidenceQuery(Names: atLocation.Select(entry => entry.Subject).Distinct().ToArray(), Limit: 150));
        var npcs = TypedOccupants(peopleAndThings, atLocation, "npc");
        var objects = TypedOccupants(peopleAndThings, atLocation, "object");
        var details = all.Where(entry => entry.Kind is "fact" or "constraint" &&
            Normalize(entry.Subject) == Normalize(location.Subject)).Take(12).ToArray();
        if (npcs.Length == 0 || objects.Length == 0 || details.Length == 0)
            throw Conflict("The reviewed setting needs a local NPC, object and detail before this place can be explored.");

        var input = new ContactSceneInput(location.Subject, state.Voice, Choices(npcs), Choices(objects), Choices(details));
        await db.Database.CloseConnectionAsync();
        var proposal = await model.GenerateAsync(input, ct);
        var npc = Pick(npcs, proposal.Npc);
        var item = Pick(objects, proposal.Object);
        var detail = Pick(details, proposal.Detail);
        if (proposal.Atmosphere is not ("quiet" or "misty" or "bustling" or "hushed" or "bright" or "tense"))
            throw new FirstContactException(502, "The location proposal chose an unsupported atmosphere.");
        var constraints = details.Where(entry => entry.Kind == "constraint").ToArray();
        var npcPlacement = atLocation.First(entry => Normalize(entry.Subject) == Normalize(npc.Subject));
        var objectPlacement = atLocation.First(entry => Normalize(entry.Subject) == Normalize(item.Subject));
        var evidence = new[] { location, npc, item, detail, npcPlacement, objectPlacement }.Concat(constraints)
            .Select(entry => entry.Citation).Distinct().ToArray();
        var scene = new ContactScene(locationId, location.Subject, proposal.Atmosphere, npc.Subject, Normalize(npc.Subject),
            item.Subject, Normalize(item.Subject), detail.Value, constraints.Select(entry => entry.Value).ToArray(), evidence,
            evidence.Select(citation => citation.SourceId).Distinct().ToArray());
        await db.Database.OpenConnectionAsync(ct);
        return await EnterAsync(connection, campaign, actor, locationId, (scene, state.Epoch), ct);
    }

    /// <summary>Applies a bounded object interaction for the player's observed location version.</summary>
    public async Task<ContactReceipt> ChangeAsync(string campaign, string actor, ContactMutation request, CancellationToken ct)
    {
        if (request.ActionId == Guid.Empty || request.ExpectedVersion < 1 ||
            !Fits(request.LocationId, 24) || !Fits(request.ObjectId, 100))
            throw Bad("The action needs an ID, an object and the observed scene version.");
        actor = Normalize(actor);
        await using var db = await OpenAsync(ct);
        var connection = Connection(db);
        await using var tx = await connection.BeginTransactionAsync(ct);
        await LockCampaignAsync(connection, tx, campaign, ct);
        await RequireMemberAsync(connection, tx, campaign, actor, ct);
        var previous = await SingleAsync(connection, tx, """
            SELECT location,object_id,expected,active,version FROM fc_action WHERE campaign=$1 AND actor=$2 AND id=$3
            """, r => new ActionRecord(r.GetString(0), r.GetString(1), r.GetInt32(2), r.GetBoolean(3), r.GetInt32(4)),
            ct, campaign, actor, request.ActionId);
        if (previous is not null)
        {
            if (previous.LocationId != request.LocationId || previous.ObjectId != request.ObjectId || previous.Expected != request.ExpectedVersion ||
                previous.Active != request.Active)
                throw Conflict("That action ID already belongs to a different change.");
            return new ContactReceipt(previous.Version, previous.Active);
        }
        var location = await CurrentLocationAsync(connection, campaign, actor, ct, tx)
            ?? throw Missing("Discover a location first.");
        if (location.Scene.Id != request.LocationId || location.Scene.ObjectId != request.ObjectId)
            throw Missing("That object is not here.");
        if (location.Version != request.ExpectedVersion)
            throw Conflict("Another player changed the location. Look again before acting.");
        var nextVersion = location.Version + 1;
        await WriteAsync(connection, tx, "UPDATE fc_location SET active=$3,version=$4 WHERE campaign=$1 AND id=$2",
            ct, campaign, location.Scene.Id, request.Active, nextVersion);
        await WriteAsync(connection, tx, """
            INSERT INTO fc_action(campaign,actor,id,location,object_id,expected,active,version)
            VALUES ($1,$2,$3,$4,$5,$6,$7,$8)
            """, ct, campaign, actor, request.ActionId, location.Scene.Id, request.ObjectId,
            request.ExpectedVersion, request.Active, nextVersion);
        await tx.CommitAsync(ct);
        return new ContactReceipt(nextVersion, request.Active);
    }

    private static async Task<ContactLocation> EnterAsync(NpgsqlConnection c, string campaign, string actor, string id,
        (ContactScene Scene, long Epoch)? proposed, CancellationToken ct)
    {
        await using var tx = await c.BeginTransactionAsync(ct);
        var canon = await LockCampaignAsync(c, tx, campaign, ct);
        await RequireMemberAsync(c, tx, campaign, actor, ct);
        var place = await LocationAsync(c, tx, campaign, id, ct);
        if (place is null)
        {
            if (proposed is null || proposed.Value.Epoch != canon.Epoch)
                throw Conflict("The reviewed setting changed during discovery. Explore again against the current canon.");
            var scene = proposed.Value.Scene;
            await WriteAsync(c, tx, "INSERT INTO fc_location(campaign,id,scene) VALUES ($1,$2,$3::jsonb)",
                ct, campaign, id, JsonSerializer.Serialize(scene, Json));
            place = new ContactLocation(scene, 1, false);
        }
        await WriteAsync(c, tx, "UPDATE fc_member SET location=$3 WHERE campaign=$1 AND actor=$2", ct, campaign, actor, id);
        await tx.CommitAsync(ct);
        return place;
    }

    private static ContactLocation ReadLocation(NpgsqlDataReader r)
        => new(ReadJson<ContactScene>(r.GetString(0)), r.GetInt32(1), r.GetBoolean(2));
    private static Task<ContactLocation?> LocationAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string campaign,
        string id, CancellationToken ct)
        => SingleAsync(c, tx, "SELECT scene,version,active FROM fc_location WHERE campaign=$1 AND id=$2",
            ReadLocation, ct, campaign, id);
    private static Task<ContactLocation?> CurrentLocationAsync(NpgsqlConnection c, string campaign, string actor,
        CancellationToken ct, NpgsqlTransaction? tx = null)
        => SingleAsync(c, tx, """
            SELECT l.scene,l.version,l.active FROM fc_member m
            JOIN fc_location l ON (l.campaign,l.id)=(m.campaign,m.location)
            WHERE m.campaign=$1 AND m.actor=$2
            """, ReadLocation, ct, campaign, actor);
    private static string LocationId(string name) => WorldForgeIndex.HashText(name)[..24];
    private static bool IsType(ContactEntry entry, string type)
        => entry.Kind == "entity" && Normalize(entry.Predicate) == "type" && Normalize(entry.Value) == type;
    private static ContactEntry[] TypedOccupants(IEnumerable<ContactEntry> all, ContactEntry[] atLocation, string type)
        => all.Where(entry => IsType(entry, type) &&
            atLocation.Any(relation => Normalize(relation.Subject) == Normalize(entry.Subject))).Take(12).ToArray();
    private static ContactChoice[] Choices(ContactEntry[] entries)
        => entries.Select(entry => new ContactChoice(entry.Id, $"{entry.Subject} {entry.Predicate} {entry.Value}")).ToArray();
    private static ContactEntry Pick(ContactEntry[] allowed, string id)
        => allowed.FirstOrDefault(entry => entry.Id == id)
           ?? throw new FirstContactException(502, "The location proposal referenced evidence outside its permitted choices.");
    private sealed record ActionRecord(string LocationId, string ObjectId, int Expected, bool Active, int Version);
}
