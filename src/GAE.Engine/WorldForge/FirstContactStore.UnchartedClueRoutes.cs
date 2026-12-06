using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private sealed record ClueLink(string From, string To, string Passage);
    private sealed record ClueRoute(int Steps, string FirstPassage);

    private static async Task<List<UnchartedKnownResident>> ReachableClueResidentsAsync(NpgsqlConnection c, string campaign,
        string actor, PlaceRecord origin, CancellationToken ct, bool forArrival = false)
    {
        var routes = await ReadClueRoutesAsync(c, null, campaign, actor, origin, requireReturn: true, ct);
        if (forArrival)
            routes[origin.Place.Id] = new ClueRoute(0, "");
        // The new open passage adds two steps to the round trip.
        var destinations = routes.Where(route => !forArrival || route.Value.Steps <= 4).ToArray();
        if (destinations.Length == 0)
            return [];
        return await ReadAsync(c, null, """
            SELECT e.id,e.shape->>'name',p.shape->>'name',e.shape->>'description',route.steps,
                (SELECT count(*)::int FROM uc_clue_discovery seen JOIN uc_clue clue USING(campaign,artifact)
                 WHERE seen.campaign=e.campaign AND seen.actor=$2 AND clue.resident=e.id) AS prior_clues
            FROM unnest($4::text[],$5::int[]) AS route(place,steps)
            JOIN uc_place p ON p.campaign=$1 AND p.id=route.place AND p.owner=$3
            JOIN uc_discovery d ON (d.campaign,d.place,d.actor)=(p.campaign,p.id,$2)
            JOIN uc_entity e ON (e.campaign,e.place)=(p.campaign,p.id)
            WHERE e.shape->>'kind'='npc' AND p.shape->>'requiresDiscovery' IS DISTINCT FROM 'true'
            ORDER BY prior_clues,route.steps,e.id LIMIT 4
            """, r => new UnchartedKnownResident(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3), r.GetInt32(4), r.GetInt32(5)),
            ct, campaign, actor, origin.Owner, destinations.Select(route => route.Key).ToArray(),
            destinations.Select(route => route.Value.Steps).ToArray());
    }

    private static async Task<Dictionary<string, ClueRoute>> ReadClueRoutesAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string campaign,
        string actor, PlaceRecord origin, bool requireReturn, CancellationToken ct)
    {
        var links = await ReadAsync(c, tx, $"""
            WITH visited AS (
                SELECT p.id FROM uc_discovery d JOIN uc_place p ON (p.campaign,p.id)=(d.campaign,d.place)
                WHERE d.campaign=$1 AND d.actor=$2 AND p.owner=$3
            )
            SELECT e.origin,e.target,e.label FROM uc_edge e
            JOIN visited origin ON origin.id=e.origin JOIN visited destination ON destination.id=e.target
            LEFT JOIN uc_entity k ON (k.campaign,k.id)=(e.campaign,e.control_id)
            LEFT JOIN uc_encounter b ON (b.campaign,b.entity)=(k.campaign,k.id)
            WHERE e.campaign=$1 AND e.access<>'climb' AND NOT ({WorldEdgeBlocked})
            ORDER BY e.origin,e.name_key
            """, r => new ClueLink(r.GetString(0), r.GetString(1), r.GetString(2)), ct, campaign, actor, origin.Owner);
        var outward = TraceClueRoutes(links.ToLookup(link => link.From), origin.Place.Id);
        if (!requireReturn)
            return outward;

        var inward = TraceClueRoutes(links.Select(link => new ClueLink(link.To, link.From, link.Passage))
            .ToLookup(link => link.From), origin.Place.Id);
        return outward.Where(route => inward.ContainsKey(route.Key))
            .ToDictionary(route => route.Key, route => new ClueRoute(route.Value.Steps + inward[route.Key].Steps, route.Value.FirstPassage),
                StringComparer.Ordinal);
    }

    private static Dictionary<string, ClueRoute> TraceClueRoutes(ILookup<string, ClueLink> links, string start)
    {
        var pending = new Queue<string>();
        var found = new Dictionary<string, ClueRoute>(StringComparer.Ordinal) { [start] = new(0, "") };
        pending.Enqueue(start);
        while (pending.TryDequeue(out var place))
        {
            var current = found[place];
            foreach (var link in links[place])
            {
                var route = new ClueRoute(current.Steps + 1, current.Steps == 0 ? link.Passage : current.FirstPassage);
                if (found.TryAdd(link.To, route))
                    pending.Enqueue(link.To);
            }
        }
        found.Remove(start);
        return found;
    }
}
