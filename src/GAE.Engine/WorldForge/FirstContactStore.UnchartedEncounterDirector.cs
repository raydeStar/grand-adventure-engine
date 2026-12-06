using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private static readonly HashSet<string> PhysicalRoutes = new(StringComparer.Ordinal)
    {
        "aisle", "bridge", "channel", "corridor", "door", "duct", "footpath", "hatch", "lane", "ledge",
        "passage", "path", "ramp", "route", "shaft", "shoreline", "siding", "stair", "stairs", "threshold",
        "track", "trail", "tunnel", "walkway"
    };

    private static readonly HashSet<string> ExplicitObjectives = new(StringComparer.Ordinal)
    {
        "ask", "attack", "avoid", "carrying", "collect", "deliver", "escape", "find", "guard", "keeper",
        "merchant", "meet", "recover", "repair", "rescue", "search", "talk", "unlock", "use", "where",
        "while", "with", "without"
    };

    private static readonly HashSet<string> ExplicitRouteConditions = new(StringComparer.Ordinal)
    {
        "barred", "blocked", "closed", "locked", "sealed", "shut"
    };

    private async Task<UnchartedEncounterFocus?> ChooseEncounterFocusAsync(NpgsqlConnection c, string campaign,
        string actor, string owner, WorldIntent intent, CancellationToken ct)
    {
        var palette = uncharted.EncounterPalette;
        if (palette.Count == 0 || intent.Kind is not (WorldIntentKind.Travel or WorldIntentKind.Follow))
            return null;
        var terms = WorldKey(intent.Target).Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (!terms.Any(PhysicalRoutes.Contains) || terms.Any(ExplicitObjectives.Contains))
            return null;

        var options = palette.Distinct(StringComparer.Ordinal).Select(kind => kind switch
        {
            "resident" => new UnchartedEncounterFocus(kind, "npc"),
            "mechanism" => new UnchartedEncounterFocus(kind, "feature"),
            "discovery" => new UnchartedEncounterFocus(kind, "object"),
            "hazard" => new UnchartedEncounterFocus(kind, "creature"),
            "quiet" => new UnchartedEncounterFocus(kind, null),
            _ => null
        }).OfType<UnchartedEncounterFocus>().ToArray();
        if (options.Length == 0)
            return null;

        var recent = await ReadAsync(c, null, """
            SELECT p.shape->>'encounterFocus'
            FROM uc_discovery d JOIN uc_place p ON (p.campaign,p.id)=(d.campaign,d.place)
            WHERE d.campaign=$1 AND d.actor=$2 AND p.owner=$3
                AND p.shape->>'encounterFocus' IS NOT NULL
            ORDER BY d.discovered DESC,d.place LIMIT 12
            """, reader => reader.GetString(0), ct, campaign, actor, owner);
        var selected = options.OrderBy(option => recent.Count(focus => focus == option.Kind))
            .ThenByDescending(option => recent.IndexOf(option.Kind))
            .First();
        return uncharted.EncounterConsequencesEnabled && !terms.Any(ExplicitRouteConditions.Contains)
            ? selected with { PreferResolution = true } : selected;
    }

    private static string? DeliveredEncounterFocus(UnchartedEncounterFocus? focus, UnchartedProposal draft, string access)
    {
        if (focus is null || focus.Kind is "hazard" or "quiet" && access != "open")
            return null;
        if (focus.EntityKind is null)
            return draft.Entities.Count == 0 ? focus.Kind : null;
        return draft.Entities.Count > 0 && draft.Entities.All(entity => entity.Kind == focus.EntityKind)
            ? focus.Kind
            : null;
    }
}
