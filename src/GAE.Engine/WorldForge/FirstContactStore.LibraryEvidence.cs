using System.Globalization;
using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private sealed record EvidenceQuery(string Query = "", int Limit = 100, bool ForPlay = true, string[]? Names = null,
        bool IncludeConstraints = false, string Source = "", int Skip = 0, string Mode = "lexical", bool SceneScope = false,
        string[]? Kinds = null, bool PublicOnly = false, string ClaimId = "");

    /// <summary>Searches the editorial archive and allows a chosen ranker to be compared on identical access rules.</summary>
    public async Task<IReadOnlyList<ContactEntry>> LibraryEntriesAsync(string campaign, string actor, bool gm, string query,
        string source, int skip, string mode, CancellationToken ct)
    {
        if (query.Length > 256 || source.Length > 64 || skip is < 0 or > 100_000 || mode is not ("lexical" or "fulltext"))
            throw Bad("Use a short query and a supported ranker.");
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        actor = Normalize(actor);
        if (gm)
            await RequireCampaignAsync(c, campaign, ct);
        else
            await RequireMemberAsync(c, null, campaign, actor, ct);
        return await EvidenceAsync(c, campaign, actor, gm, null, ct,
            new EvidenceQuery(query, 50, ForPlay: false, Source: source, Skip: skip, Mode: mode));
    }

    /// <summary>Approves, rejects, corrects or returns one claim to review with its original citation intact.</summary>
    public async Task ReviewLibraryClaimAsync(string campaign, string id, string reviewer, LibraryReview review, CancellationToken ct)
    {
        var reference = id.Split(':');
        if (reference.Length != 4 || !IdPattern().IsMatch(reference[0]) || !TryParseNumber(reference[1], out var revision) || revision < 1 ||
            !TryParseNumber(reference[2], out var offset) || !TryParseNumber(reference[3], out var ordinal) ||
            review.Decision is not ("pending" or "approved" or "rejected" or "corrected") || review.Note?.Length > 400 ||
            review.Decision == "corrected" && !Fits(review.Value, 180) || review.Decision != "corrected" && !string.IsNullOrEmpty(review.Value))
            throw Bad("Choose a valid claim and editorial decision.");
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await using var tx = await c.BeginTransactionAsync(ct);
        await LockCampaignAsync(c, tx, campaign, ct);
        var latest = await LatestAsync(c, tx, campaign, reference[0], ct) ?? throw Missing("Unknown source.");
        if (latest.Number != revision)
            throw Conflict("Review the current source revision.");
        var changed = await WriteAsync(c, tx, """
            UPDATE fc_claim SET decision=$6,corrected_value=NULLIF($7,''),review_note=NULLIF($8,''),reviewer=$9,reviewed=now()
            WHERE campaign=$1 AND source=$2 AND revision=$3 AND start_offset=$4 AND ordinal=$5
            """, ct, campaign, reference[0], revision, offset, ordinal, review.Decision, review.Value ?? "", review.Note ?? "", reviewer);
        if (changed == 0)
            throw Missing("Unknown claim.");
        await AdvanceCanonAsync(c, tx, campaign, ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Updates independent lore and rule precedence, and assigns the source's spoiler release point.</summary>
    public async Task SetLibraryAuthorityAsync(string campaign, string source, LibraryAuthority policy, CancellationToken ct)
    {
        if (policy.Setting is < 0 or > 100 || policy.Mechanics is < 0 or > 100 || policy.UnlockAt is < 0 or > 100_000)
            throw Bad("Choose priorities from 0 to 100 and a nonnegative release point.");
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await using var tx = await c.BeginTransactionAsync(ct);
        await LockCampaignAsync(c, tx, campaign, ct);
        var current = await LatestAsync(c, tx, campaign, source, ct) ?? throw Missing("Unknown source.");
        if (current.Authority is { } previous && previous.UnlockAt != policy.UnlockAt)
        {
            var clock = await SingleAsync(c, tx, "SELECT library_clock::text FROM fc_campaign WHERE id=$1",
                r => r.GetString(0), ct, campaign);
            if (policy.UnlockAt > int.Parse(clock!, CultureInfo.InvariantCulture))
                await RequireSafeVisibilityChangeAsync(c, tx, campaign, source, current, "restricted", ct);
        }
        await WriteAsync(c, tx, """
            UPDATE fc_source SET setting_priority=$3,mechanics_priority=$4,unlock_at=$5 WHERE campaign=$1 AND id=$2
            """, ct, campaign, source, policy.Setting, policy.Mechanics, policy.UnlockAt);
        await AdvanceCanonAsync(c, tx, campaign, ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Reads the release point used to filter future source material.</summary>
    public async Task<int> LibraryClockAsync(string campaign, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var value = await SingleAsync(Connection(db), null, "SELECT library_clock::text FROM fc_campaign WHERE id=$1",
            r => r.GetString(0), ct, campaign) ?? throw Missing("Unknown campaign.");
        return int.Parse(value, CultureInfo.InvariantCulture);
    }

    /// <summary>Advances the campaign's source release point and invalidates in-flight proposals based on an earlier timeline.</summary>
    public async Task SetLibraryClockAsync(string campaign, int point, CancellationToken ct)
    {
        if (point is < 0 or > 100_000)
            throw Bad("Choose a nonnegative release point up to 100,000.");
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await using var tx = await c.BeginTransactionAsync(ct);
        await LockCampaignAsync(c, tx, campaign, ct);
        var changed = await WriteAsync(c, tx, "UPDATE fc_campaign SET library_clock=$2 WHERE id=$1 AND library_clock<=$2", ct, campaign, point);
        if (changed == 0)
            throw Conflict("The campaign's release point can only advance. Already revealed information remains in play.");
        await AdvanceCanonAsync(c, tx, campaign, ct);
        await tx.CommitAsync(ct);
    }

    private static async Task RequireSafeVisibilityChangeAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        string source, ContactRevision? current, string newVisibility, CancellationToken ct)
    {
        if (current?.Visibility != "public" || newVisibility == "public")
            return;
        var used = await SingleAsync(c, tx, """
            SELECT id FROM fc_location WHERE campaign=$1 AND (scene->'sources') ? $2
            UNION ALL
            SELECT p.id FROM uc_place p WHERE p.campaign=$1 AND p.owner='' AND EXISTS (
                SELECT 1 FROM jsonb_array_elements(p.shape->'canonContext') AS a(citation)
                WHERE a.citation->>'sourceId'=$2)
            LIMIT 1
            """, r => r.GetString(0), ct, campaign, source);
        if (used is not null)
            throw Conflict("This source already grounds a shared location and cannot be hidden from the campaign timeline.");
    }

    private static Task<List<ContactEntry>> EvidenceAsync(NpgsqlConnection c, string campaign, string actor, bool gm,
        string? npc, CancellationToken ct, EvidenceQuery? selection = null)
    {
        selection ??= new EvidenceQuery();
        var terms = WorldForgeIndex.Tokenize(selection.Query).Take(20).ToArray();
        var names = selection.Names?.Select(Normalize).Distinct(StringComparer.Ordinal).ToArray() ?? [];
        return ReadAsync(c, null, """
            WITH scoped AS NOT MATERIALIZED (
              SELECT e.*, r.hash,r.original_hash,r.visibility, (e.revision=s.published OR e.decision IN ('approved','corrected')) AS released,
                COALESCE(e.corrected_value,e.canonical_value) AS value,
                CASE WHEN e.kind='rule' THEN s.mechanics_priority ELSE s.setting_priority END AS authority
              FROM fc_claim e JOIN fc_source s ON (s.campaign,s.id)=(e.campaign,e.source)
              JOIN fc_revision r ON (r.campaign,r.source,r.number)=(e.campaign,e.source,e.revision)
              JOIN fc_campaign campaign ON campaign.id=e.campaign
              WHERE e.campaign=$1
                AND e.revision=(CASE WHEN $3 OR r.per_claim THEN s.latest ELSE s.published END)
                AND ($3 OR (
                  s.unlock_at<=campaign.library_clock
                  AND (r.visibility='public' OR (r.visibility='restricted' AND EXISTS (
                    SELECT 1 FROM fc_grant g WHERE (g.campaign,g.source,g.kind,g.subject)=(s.campaign,s.id,'player',$2))
                    AND ($4='' OR EXISTS (SELECT 1 FROM fc_grant g WHERE (g.campaign,g.source,g.kind,g.subject)=(s.campaign,s.id,'npc',$4)))))
                  AND (e.decision IN ('approved','corrected') OR (NOT r.per_claim AND e.decision='pending'))
                  AND (NOT e.inference OR e.decision='corrected')))
            ), query AS (
              SELECT to_tsquery('simple',COALESCE(string_agg(quote_literal(term),' | '),'')) AS lexical,
                to_tsquery('english',COALESCE(string_agg(quote_literal(term),' | '),'')) AS stemmed FROM unnest($5::text[]) term
            ), aliases AS MATERIALIZED (
              SELECT DISTINCT lower(subject) AS name FROM scoped
              WHERE $6<>'' AND kind='alias' AND lower(value)=$6 AND decision<>'rejected'
            ), matched AS (
              SELECT e.*,
                3*(lower(e.subject)=$6 OR (e.kind='alias' AND lower(e.value)=$6))::int
                +2*(lower(e.subject) IN (SELECT name FROM aliases))::int
                + CASE WHEN $7 THEN ts_rank_cd(e.stemmed,q.stemmed) ELSE ts_rank(e.lexical,q.lexical) END AS score
              FROM scoped e CROSS JOIN query q
              WHERE ($8='' OR e.source=$8)
                AND ($17='' OR concat_ws(':',e.source,e.revision,e.start_offset,e.ordinal)=$17)
                AND (NOT $9 OR e.kind<>'rule')
                AND (cardinality($15::text[])=0 OR e.kind=ANY($15))
                AND (NOT $16 OR e.visibility='public')
                AND (cardinality($10::text[])=0 OR lower(e.subject)=ANY($10) OR lower(e.value)=ANY($10)
                     OR (NOT $12 AND e.kind='relationship' AND lower(e.value) IN (SELECT name FROM aliases))
                     OR (NOT $12 AND lower(e.subject) IN (SELECT name FROM aliases)) OR ($12 AND e.visibility='restricted'))
                AND (cardinality($5)=0 OR (CASE WHEN $7 THEN e.stemmed @@ q.stemmed ELSE e.lexical @@ q.lexical END)
                     OR lower(e.subject) IN (SELECT name FROM aliases) OR ($11 AND e.kind='constraint'))
            ), with_conflict AS (
              SELECT m.*, comparable.highest, comparable.conflict FROM matched m
              LEFT JOIN LATERAL (
                SELECT max(e.authority) AS highest,
                  bool_or(lower(e.value)<>lower(m.value) AND ($3 OR e.authority=m.authority)) AS conflict
                FROM scoped e WHERE (e.kind,lower(e.subject),lower(e.predicate))=(m.kind,lower(m.subject),lower(m.predicate))
                AND e.decision<>'rejected' AND (NOT e.inference OR e.decision='corrected')
              ) comparable ON m.kind IN ('fact','constraint','entity','event','culture','rule')
            ), selected AS (
              SELECT * FROM with_conflict
              WHERE $3 OR ((highest IS NULL OR authority>=highest) AND NOT COALESCE(conflict,false))
              ORDER BY ($11 AND kind='constraint') DESC,score DESC,authority DESC,source,revision,start_offset,ordinal
              LIMIT $13 OFFSET $14
            )
            SELECT e.source,e.revision,e.start_offset,e.ordinal,e.kind,e.subject,e.predicate,e.value,e.quote,e.inference,
              e.hash,e.visibility,e.released,COALESCE(e.conflict,false),e.decision,e.authority,e.canonical_value,
              s.body,s.locator,e.original_hash,CASE WHEN $3 THEN e.review_note ELSE NULL END
            FROM selected e JOIN fc_segment s USING(campaign,source,revision,start_offset)
            ORDER BY ($11 AND e.kind='constraint') DESC,e.score DESC,e.authority DESC,e.source,e.revision,e.start_offset,e.ordinal
            """, ReadIndexedClaim, ct, campaign, actor, gm, npc ?? "", terms, Normalize(selection.Query), selection.Mode == "fulltext",
            selection.Source, selection.ForPlay, names, selection.IncludeConstraints, selection.SceneScope,
            selection.Limit, selection.Skip, selection.Kinds ?? [], selection.PublicOnly, selection.ClaimId);
    }

    private static ContactEntry ReadIndexedClaim(NpgsqlDataReader r)
    {
        var source = r.GetString(0);
        var revision = r.GetInt32(1);
        var start = r.GetInt32(2);
        var ordinal = r.GetInt32(3);
        var quote = r.GetString(8);
        var status = r.GetString(14);
        var inference = r.GetBoolean(9) && status != "corrected";
        var body = r.GetString(17);
        return new ContactEntry($"{source}:{revision}:{start}:{ordinal}", r.GetString(4), r.GetString(5), r.GetString(6), r.GetString(7),
            new ContactCitation(source, revision, r.GetString(10), start + body.IndexOf(quote, StringComparison.Ordinal), quote.Length, quote,
                r.IsDBNull(18) ? null : ReadJson<LibraryLocator>(r.GetString(18)), ReadOptional(r, 19)),
            r.GetString(11), r.GetBoolean(12), inference, r.GetBoolean(13), status,
            status == "corrected" ? "gm" : inference ? "inferred" : "direct", r.GetInt32(15),
            status == "corrected" ? r.GetString(16) : null, ReadOptional(r, 20));
    }

    private static bool TryParseNumber(string input, out int number)
        => int.TryParse(input, NumberStyles.None, CultureInfo.InvariantCulture, out number);
}
