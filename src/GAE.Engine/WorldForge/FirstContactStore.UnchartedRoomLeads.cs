namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private static UnchartedEntity? ArrivalLead(WorldSnapshot scene)
    {
        if (scene.Current.Place.ArrivalLeadEntityId is { } id)
            return scene.Scene.Entities.FirstOrDefault(entity => entity.Id == id && entity.Hp != 0);

        var kind = scene.Current.Place.EncounterFocus switch
        {
            "resident" => "npc",
            "mechanism" => "feature",
            "discovery" => "object",
            "hazard" => "creature",
            _ => null
        };
        var possible = scene.Scene.Entities.Where(entity => entity.Kind == kind && entity.Hp != 0).Take(2).ToArray();
        return possible.Length == 1 ? possible[0] : null;
    }

    private static UnchartedRoomLead? RoomLeadFor(WorldSnapshot scene, WorldIntent intent, UnchartedEntity? anchor)
    {
        if (anchor is null || intent.Kind is not (WorldIntentKind.Observe or WorldIntentKind.Inquire or WorldIntentKind.Search))
            return null;

        var target = $" {WorldKey(intent.Target)} ";
        if (!target.Contains($" {WorldKey(anchor.Name)} ", StringComparison.Ordinal) && scene.Scene.Entities.Any(entity =>
            entity.Id != anchor.Id && target.Contains($" {WorldKey(entity.Name)} ", StringComparison.Ordinal)))
            return null;

        var passage = scene.Edges.FirstOrDefault(edge => edge.ControlId == anchor.Id);
        var context = passage is null ? anchor.Description :
            $"{anchor.Description} {passage.Label} is currently {(passage.Blocked ? "shut" : "open")}.";
        var command = (anchor.Kind, passage) switch
        {
            (_, { Blocked: false } open) => $"go {open.Label}",
            ("feature", _) when !anchor.Active => $"activate {anchor.Name}",
            ("npc", { Blocked: true } shut) => $"negotiate with {anchor.Name} about opening {shut.Label}",
            ("npc", _) => $"ask {anchor.Name} about {scene.Current.Place.Name}",
            _ => $"inspect {anchor.Name}"
        };
        var suggested = ParseWorldIntent(command, localExploration: false, clueFollowUps: false);
        if (suggested.Kind == WorldIntentKind.Travel ? MatchEdge(scene, suggested) != passage : MatchEntity(scene, suggested)?.Id != anchor.Id)
            command = $"inspect {anchor.Name}";
        return new UnchartedRoomLead(anchor.Id, anchor.Name, command, context);
    }
}
