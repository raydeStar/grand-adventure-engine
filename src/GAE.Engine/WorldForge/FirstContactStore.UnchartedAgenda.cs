using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private static async Task<UnchartedScene> AttachAgendasAsync(NpgsqlConnection c, string campaign,
        UnchartedScene scene, CancellationToken ct)
    {
        var agendas = await ReadAsync(c, null, """
            SELECT n.shape->>'name', f.shape->>'name', a.goal, a.stage
            FROM uc_agenda a JOIN uc_entity n ON (n.campaign,n.id)=(a.campaign,a.npc)
            JOIN uc_entity f ON (f.campaign,f.id)=(a.campaign,a.fixture)
            WHERE a.campaign=$1 AND a.place=$2
            ORDER BY CASE a.stage WHEN 'urgent' THEN 0 WHEN 'open' THEN 1 ELSE 2 END,a.npc LIMIT 4
            """, r => new UnchartedAgenda(r.GetString(0), r.GetString(1), r.GetString(2), r.GetString(3)),
            ct, campaign, scene.Place.Id);
        return agendas.Count == 0 ? scene : scene with { Agendas = agendas };
    }

    private Task<string?> InsertAgendaAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign, string place,
        IReadOnlyList<UnchartedEntityDraft> arrivals, UnchartedAgendaDraft? agenda, CancellationToken ct)
    {
        if (!uncharted.AgendasEnabled || agenda is null || !Fits(agenda.Goal, 140) ||
            !Fits(agenda.Npc, 80) || !Fits(agenda.Fixture, 80))
            return Task.FromResult<string?>(null);

        var npc = arrivals.FirstOrDefault(entity => entity.Kind == "npc" && WorldKey(entity.Name) == WorldKey(agenda.Npc));
        var fixture = arrivals.FirstOrDefault(entity => entity.Kind == "feature" && WorldKey(entity.Name) == WorldKey(agenda.Fixture));
        if (npc is null || fixture is null)
            return Task.FromResult<string?>(null);

        return SingleAsync(c, tx, """
            INSERT INTO uc_agenda(campaign,place,npc,fixture,goal) VALUES($1,$2,$3,$4,$5)
            ON CONFLICT DO NOTHING RETURNING npc
            """, reader => reader.GetString(0), ct, campaign, place, WorldId(place, WorldKey(npc.Name)),
            WorldId(place, WorldKey(fixture.Name)), agenda.Goal.Trim());
    }

    private Task<TurnEffect> AdvanceAgendasAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        string actor, WorldSnapshot current, WorldIntent intent, TurnEffect effect, CancellationToken ct)
    {
        if (!uncharted.AgendasEnabled || intent.Kind is WorldIntentKind.Look or WorldIntentKind.Inspect ||
            effect.Outcome is "observed" or "pending-review")
            return Task.FromResult(effect);

        var activated = intent.Kind == WorldIntentKind.Activate && effect.Outcome == "changed" &&
            MatchEntity(current, intent) is { Kind: "feature", Active: false } feature ? feature.Id : "";
        return ApplyAgendaProgressAsync(c, tx, campaign, current.Current.Place.Id, activated, actor, effect, advanceClock: true, ct);
    }

    private static async Task<TurnEffect> ApplyAgendaProgressAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        string place, string activated, string resolvedBy, TurnEffect effect, bool advanceClock, CancellationToken ct)
    {
        var updates = await ReadAsync(c, tx, """
            WITH changed AS (
                UPDATE uc_agenda SET
                    remaining=CASE WHEN $4 THEN GREATEST(remaining-1,0) ELSE remaining END,
                    stage=CASE WHEN fixture=$3 THEN 'resolved' WHEN remaining<=1 THEN 'urgent' ELSE stage END,
                    resolved_by=CASE WHEN fixture=$3 THEN NULLIF($6,'') ELSE resolved_by END
                WHERE campaign=$1 AND place=$2 AND npc<>$5
                    AND (($4 AND stage='open') OR (stage<>'resolved' AND fixture=$3))
                RETURNING npc,fixture,stage
            )
            SELECT n.shape->>'name', f.shape->>'name', a.stage FROM changed a
            JOIN uc_entity n ON n.campaign=$1 AND n.id=a.npc
            JOIN uc_entity f ON f.campaign=$1 AND f.id=a.fixture
            WHERE a.stage<>'open' ORDER BY a.npc
            """, r => (Npc: r.GetString(0), Fixture: r.GetString(1), Resolved: r.GetString(2) == "resolved"),
            ct, campaign, place, activated, advanceClock, effect.NewAgendaNpc ?? "", resolvedBy);
        if (updates.Count == 0)
            return effect;
        if (effect.Outcome != "changed")
            await BumpPlaceAsync(c, tx, campaign, place, ct);
        var summary = string.Join(" ", updates.Select(update => update.Resolved
            ? $"{update.Npc}'s request to activate {update.Fixture} is fulfilled."
            : $"{update.Npc} is urgently waiting for {update.Fixture} to be activated."));
        return effect with { Message = $"{effect.Message} {summary}", Summary = $"{effect.Summary} {summary}" };
    }

    private static Task<string?> ReadFulfilledFixtureAsync(NpgsqlConnection c, string campaign, string npc, string actor,
        CancellationToken ct)
        => SingleAsync(c, null, """
            SELECT f.shape->>'name' FROM uc_agenda a JOIN uc_entity f ON (f.campaign,f.id)=(a.campaign,a.fixture)
            WHERE a.campaign=$1 AND a.npc=$2 AND a.stage='resolved' AND a.resolved_by=$3
            """, reader => reader.GetString(0), ct, campaign, npc, actor);
}
