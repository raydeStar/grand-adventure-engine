using Microsoft.EntityFrameworkCore;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private sealed record ShowEdition(string Caption, string Description, ShowCopy Copy, string Decision, string Reviewer = "");

    /// <summary>Shows a GM the proposed original wording beside the factual caption from its committed event.</summary>
    public async Task<IReadOnlyList<ShowEditorial>> AnnouncerDraftsAsync(string campaign, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await RequireCampaignAsync(c, campaign, ct);
        return await ReadAsync(c, null, """
            SELECT id,event_id,kind,edition FROM uc_show_notice WHERE campaign=$1 AND edition->>'decision'='pending'
            ORDER BY created,id LIMIT 80
            """, r =>
        {
            var e = ReadJson<ShowEdition>(r.GetString(3));
            return new ShowEditorial(r.GetGuid(0), r.GetGuid(1), r.GetString(2), e.Caption,
                e.Copy.ProposedTitle!, e.Copy.ProposedAside!, e.Decision);
        }, ct, campaign);
    }

    /// <summary>Approves private display copy for one evidenced reward without changing any mechanics or public message.</summary>
    public async Task ReviewAnnouncerAsync(string campaign, Guid id, bool approve, string gm, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await using var tx = await c.BeginTransactionAsync(ct);
        await LockCampaignAsync(c, tx, campaign, ct);
        var e = await SingleAsync(c, tx, "SELECT edition FROM uc_show_notice WHERE campaign=$1 AND id=$2 AND owner<>'' AND edition IS NOT NULL FOR UPDATE",
            r => ReadJson<ShowEdition>(r.GetString(0)), ct, campaign, id) ?? throw Missing("Unknown announcer draft.");
        var decision = approve ? "approved" : "declined";
        if (e.Decision == decision) return;
        if (e.Decision != "pending") throw Conflict("The wording already has a decision.");
        await WriteAsync(c, tx, """
            WITH reviewed AS (
                UPDATE uc_show_notice SET edition=$3::jsonb,title=CASE WHEN $4 THEN $5 ELSE title END,
                    body=CASE WHEN $4 THEN $6 ELSE body END WHERE campaign=$1 AND id=$2 RETURNING actor,award_key,title,body)
            UPDATE uc_achievement a SET name=r.title,description=r.body FROM reviewed r
            WHERE a.campaign=$1 AND (a.actor,a.key)=(r.actor,r.award_key)
            """, ct, campaign, id, ShowJson(e with { Decision = decision, Reviewer = gm }), approve, e.Copy.ProposedTitle!,
            e.Description + " " + e.Copy.ProposedAside);
        await tx.CommitAsync(ct);
    }
    /// <summary>Styles one committed private award or reveal outside the turn transaction with a fenced, restartable lease.</summary>
    public async Task<bool> ProcessAnnouncerAsync(CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        var lease = Guid.NewGuid();
        var job = await SingleAsync(c, null, """
            WITH ready AS (
              SELECT n.id,s.settings->>'announcerVoice' AS voice FROM uc_show_notice n JOIN uc_show_setup s USING(campaign)
              WHERE n.copy_status='pending' AND (s.settings->>'aiFlavor')::boolean AND n.owner<>''
                AND (n.lease_until IS NULL OR n.lease_until<clock_timestamp())
                AND ((n.kind='achievement' AND (s.settings->>'achievements')::boolean) OR
                     (n.kind='reveal' AND (s.settings->>'lootBoxes')::boolean))
              ORDER BY n.created LIMIT 1 FOR UPDATE OF n SKIP LOCKED)
            UPDATE uc_show_notice n SET lease=$1,lease_until=clock_timestamp()+interval '4 minutes',attempts=attempts+1
            FROM ready WHERE n.id=ready.id RETURNING n.id,n.kind,n.title,n.body,ready.voice
            """, r => new { Id = r.GetGuid(0), Kind = r.GetString(1), Title = r.GetString(2), Body = r.GetString(3), Voice = r.GetString(4) }, ct, lease);
        if (job is null) return false;
        await db.Database.CloseConnectionAsync();
        ShowCopy? copy = null;
        try
        {
            copy = await uncharted.WriteShowCopyAsync(new(job.Voice, job.Kind, job.Title + ". " + job.Body), ct);
        }
        catch (Exception error) when (!ct.IsCancellationRequested && error is not OutOfMemoryException)
        {
            // The original caption stays readable throughout a provider outage.
        }
        await db.Database.OpenConnectionAsync(ct);
        await using var tx = await c.BeginTransactionAsync(ct);
        if (copy?.Valid == true)
        {
            var styled = job.Body + " " + copy.Aside;
            await WriteAsync(c, tx, """
                WITH styled AS (
                  UPDATE uc_show_notice SET title=$3,body=$4,edition=$5::jsonb,copy_status='styled',lease=NULL,lease_until=NULL
                  WHERE id=$1 AND lease=$2 RETURNING campaign,actor,award_key)
                UPDATE uc_achievement a SET name=$3,description=$4 FROM styled s
                WHERE (a.campaign,a.actor,a.key)=(s.campaign,s.actor,s.award_key)
                """, ct, job.Id, lease, copy.Title, styled, ShowJson(new ShowEdition(job.Title + ". " + job.Body, job.Body, copy,
                    Fits(copy.ProposedTitle, 65) && Fits(copy.ProposedAside, 180) ? "pending" : "fixed")));
        }
        else
            await WriteAsync(c, tx, """
                UPDATE uc_show_notice SET copy_status=CASE WHEN attempts>=3 THEN 'fixed' ELSE 'pending' END,
                  lease=NULL,lease_until=clock_timestamp()+interval '10 seconds' WHERE id=$1 AND lease=$2
                """, ct, job.Id, lease);
        await tx.CommitAsync(ct);
        return true;
    }
}
