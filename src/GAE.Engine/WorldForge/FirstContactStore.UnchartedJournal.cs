using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    // Store the basis for rereading a spoken fact alongside its receipt, outside the gameplay response.
    private sealed record JournalDisclosure(long? Epoch, string? Speaker = null, string? Source = null,
        string? ClaimId = null, string? Value = null);

    /// <inheritdoc />
    public async Task<IReadOnlyList<UnchartedJournalEntry>> JournalAsync(string campaign, string actor, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var connection = Connection(db);
        actor = Normalize(actor);
        await RequireMemberAsync(connection, null, campaign, actor, ct);
        var rows = await ReadAsync(connection, null, """
            SELECT e.created,p.shape->>'name',e.summary,
                CASE WHEN e.actor=$2 THEN e.id END, CASE WHEN e.actor=$2 THEN e.request->>'text' END,
                CASE WHEN e.actor=$2 THEN e.result END, CASE WHEN e.actor=$2 THEN e.result->'journalDisclosure' END,
                campaign.canon_epoch
            FROM uc_event e JOIN uc_place p ON (p.campaign,p.id)=(e.campaign,e.place)
            JOIN fc_campaign campaign ON campaign.id=e.campaign
            WHERE e.campaign=$1 AND (p.owner=$2 OR (p.owner='' AND EXISTS (
                SELECT 1 FROM uc_discovery d WHERE (d.campaign,d.actor,d.place)=(e.campaign,$2,e.place))))
            ORDER BY e.created DESC,e.id DESC LIMIT 40
            """, r => (Entry: new UnchartedJournalEntry(r.GetFieldValue<DateTimeOffset>(0), r.GetString(1), r.GetString(2),
                r.IsDBNull(3) ? null : r.GetGuid(3), ReadOptional(r, 4), r.IsDBNull(5) ? null : ReadJson<UnchartedResult>(r.GetString(5))),
                Disclosure: r.IsDBNull(6) ? null : ReadJson<JournalDisclosure>(r.GetString(6)), Epoch: r.GetInt64(7)), ct, campaign, actor);

        var journal = new List<UnchartedJournalEntry>(rows.Count);
        var permissions = new Dictionary<JournalDisclosure, bool>();
        foreach (var (entry, disclosure, epoch) in rows)
        {
            var visible = entry;
            if (entry.Turn is { } turn && !await CanRereadAsync(disclosure, epoch, entry.Event))
                visible = entry with { Turn = turn with { Message = entry.Event, RoomAction = null } };
            journal.Add(visible);
        }
        return journal;

        async Task<bool> CanRereadAsync(JournalDisclosure? disclosure, long epoch, string summary)
        {
            // Successful conversations from older servers have no provenance for reauthorizing the original words.
            if (disclosure is null)
                return !summary.StartsWith("An explorer spoke with ", StringComparison.Ordinal);
            if (disclosure.Epoch is null || disclosure.Epoch == epoch)
                return true;
            if (disclosure.ClaimId is null || disclosure.Source is null || disclosure.Speaker is null)
                return false;
            if (!permissions.TryGetValue(disclosure, out var allowed))
            {
                var claims = await EvidenceAsync(connection, campaign, actor, false, disclosure.Speaker, ct,
                    new EvidenceQuery(Limit: 1, Source: disclosure.Source, ClaimId: disclosure.ClaimId));
                allowed = claims.Any(claim => claim.Value == disclosure.Value);
                permissions.Add(disclosure, allowed);
            }
            return allowed;
        }
    }
}
