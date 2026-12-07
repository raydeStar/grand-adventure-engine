using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private static void ValidateSidePassage(UnchartedProposal proposal, UnchartedSidePassageDraft passage)
    {
        if (proposal.Outcome is not ("location" or "sublocation" or "region") ||
            !Fits(passage.Name, 80) || TargetKey(passage.Name) is "" or "back" ||
            !Fits(passage.Destination, 90) || WorldKey(passage.Destination).Length == 0 ||
            WorldKey(passage.Destination) == WorldKey(proposal.Name) || !Fits(passage.Description, 600) ||
            !Fits(passage.Gatekeeper, 80) || !proposal.Entities.Any(entity =>
                entity.Kind is "feature" or "npc" or "creature" && WorldKey(entity.Name) == WorldKey(passage.Gatekeeper)))
            throw new FirstContactException(502, "The proposed side passage needs a distinct place and a local controller, resident, or creature.");

        if (passage.Discovery is { } discovery &&
            (EntityIssue(discovery) is not null || discovery.Kind is not ("object" or "feature") ||
             WorldKey(discovery.Name) == WorldKey(passage.Destination) || WorldKey(discovery.Name) == WorldKey(passage.Name) ||
             proposal.Entities.Any(entity => WorldKey(entity.Name) == WorldKey(discovery.Name))))
            throw new FirstContactException(502, "The side passage needs a distinct object or fixture in its destination.");
    }

    private async Task AddSidePassageAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign, string actor,
        WorldSnapshot origin, UnchartedPlace room, string entranceReturn, UnchartedSidePassageDraft passage, CancellationToken ct)
    {
        if (TargetKey(passage.Name) == TargetKey(entranceReturn))
            throw new FirstContactException(502, "The side passage would replace the return route.");

        var (id, name) = await AllocatePlaceNameAsync(c, tx, campaign, actor, origin, room.Id, passage.Destination, passage.Name, ct);
        var destination = new UnchartedPlace(id, room.Id, name, "sublocation", passage.Description, "generated",
            room.CanonContext, RequiresDiscovery: true);
        await InsertPlaceAsync(c, tx, campaign, destination, origin.Current.Owner, ct);
        if (passage.Discovery is { } discovery)
            await AddWorldEntitiesAsync(c, tx, campaign, destination.Id, [discovery], ct);
        var gate = WorldId(room.Id, WorldKey(passage.Gatekeeper));
        await AddWorldEdgeAsync(c, tx, campaign, room.Id, destination.Id, passage.Name, "control", gate, ct);
        await AddWorldEdgeAsync(c, tx, campaign, destination.Id, room.Id, $"Return to {room.Name}", "open", null, ct);
    }

    private static WorldEdge? RequestedSidePassage(WorldSnapshot scene, WorldIntent intent, UnchartedEntity npc)
    {
        if (intent.Dialogue is not { } topic || npc.Kind != "npc")
            return null;

        var prefix = topic.StartsWith("opening ", StringComparison.OrdinalIgnoreCase) ? "opening " : "open ";
        if (!topic.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
            return null;

        var requested = TargetKey(topic[prefix.Length..]);
        return scene.Edges.FirstOrDefault(edge => edge.GateKind == "npc" && edge.ControlId == npc.Id &&
            TargetKey(edge.Label) == requested);
    }

    private async Task<TurnEffect> NegotiateSidePassageAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        WorldSnapshot current, WorldEdge passage, UnchartedEntity npc, RpgCharacter member, CancellationToken ct)
    {
        if (!passage.Blocked)
            return new TurnEffect("observed", $"{passage.Label} is already open.", "An explorer checked an open passage.");

        var (check, rolls) = RollWorldCheck("negotiate", member);
        if (!check.Success)
            return new TurnEffect("blocked", $"{npc.Name} keeps {passage.Label} closed.", "A request for passage was declined.", check, rolls);

        await WriteAsync(c, tx, "UPDATE uc_entity SET active=true WHERE campaign=$1 AND id=$2", ct, campaign, npc.Id);
        await BumpPlaceAsync(c, tx, campaign, current.Current.Place.Id, ct);
        return new TurnEffect("encounter", $"{npc.Name} opens {passage.Label}. You can go through when ready.",
            $"{npc.Name} granted access to {passage.Label}.", check, rolls);
    }
}
