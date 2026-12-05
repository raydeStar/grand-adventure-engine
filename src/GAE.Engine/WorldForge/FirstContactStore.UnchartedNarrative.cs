using System.Text.Json;
using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private static Task<List<UnchartedNarrativeNote>> ReadNarrativeMemoryAsync(NpgsqlConnection c, string campaign,
        string actor, WorldSnapshot scene, bool privateDialogue, CancellationToken ct)
        => ReadAsync(c, null, """
            SELECT n.note FROM uc_narrative n
            WHERE n.campaign=$1 AND (
                n.audience='' AND (n.place=$3 OR EXISTS(
                    SELECT 1 FROM uc_discovery d WHERE (d.campaign,d.actor,d.place)=(n.campaign,$2,n.place)))
                OR n.audience=$2 AND ($4=$2 OR ($5 AND n.place=$3)))
            ORDER BY n.created DESC,n.event_id DESC LIMIT 6
            """, reader => ReadJson<UnchartedNarrativeNote>(reader.GetString(0)), ct, campaign, actor, scene.Current.Place.Id,
            scene.Current.Owner, privateDialogue);

    private static Task RememberOutcomeAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign, string actor,
        UnchartedTurn turn, WorldIntent intent, WorldProposal? proposal, WorldSnapshot before, WorldSnapshot after, TurnEffect effect,
        CancellationToken ct)
    {
        if (effect.Outcome is "observed" or "blocked" or "pending-review" || proposal is null && effect.Outcome is "nothing")
            return Task.CompletedTask;
        var draft = proposal?.Draft.Note;
        var meaningful = effect.Outcome is "arrived" or "encounter" or "victory" or "defeated" or "changed" or "obstacle";
        if (!meaningful && draft is null)
            return Task.CompletedTask;
        var note = new UnchartedNarrativeNote(Short(draft?.Concept), Short(draft?.Joke), Short(draft?.Motive),
            Short(effect.Summary), Short(draft?.Thread), Short(draft?.Device));
        var isPrivate = before.Current.Owner.Length > 0 || after.Current.Owner.Length > 0 || intent.Dialogue is not null;
        return WriteAsync(c, tx, """
            INSERT INTO uc_narrative(campaign,actor,event_id,place,audience,note) VALUES($1,$2,$3,$4,$5,$6::jsonb)
            """, ct, campaign, actor, turn.ActionId, after.Current.Place.Id, isPrivate ? actor : "",
            JsonSerializer.Serialize(note, Json));

        static string Short(string? value) => string.Concat((value ?? "").EnumerateRunes().Take(80).Select(rune => rune.ToString()));
    }
}
