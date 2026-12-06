using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private sealed record LibraryWork(string Campaign, LibraryImport Request, byte[]? Payload, string Hash, string? Compiler,
        string? Digest, Guid Lease);
    private sealed record LibrarySegment(int Offset, string Body, string Locator);
    private sealed record LibraryCompilation(string Layout, string Compiler);
    private sealed record LibraryReceipt(LibraryJob Job, string Visibility, int Expected, string Hash, int Limit);
    private const string JobFields = "id,source,format,status,completed,total,reused,COALESCE(error,warning),result_revision,updated";

    /// <summary>Queues an uploaded document or wiki request under a stable retry ID.</summary>
    public async Task<LibraryJob> QueueLibraryImportAsync(string campaign, LibraryImport request, byte[] payload, CancellationToken ct)
    {
        ValidateId(request.Source);
        var remote = request.Format == "wiki";
        if (request.Id == Guid.Empty || request.ExpectedRevision < 0 || request.Visibility is not ("public" or "restricted" or "gm") ||
            request.Format is not ("text" or "markdown" or "html" or "epub" or "pdf" or "wiki") ||
            (remote ? payload.Length != 0 || !Fits(request.Url, 1_000) || request.PageLimit is < 1 or > 40 :
                payload.Length == 0 || request.Url is not null || request.PageLimit != 1))
            throw Bad("Choose a valid source, format, access policy and upload or wiki URL.");
        if (payload.Length > LibraryDocumentReader.MaxUploadBytes)
            throw new FirstContactException(413, "Upload at most 24 MiB per document.");
        var hash = remote ? WorldForgeIndex.HashText(request.Url!) : Convert.ToHexStringLower(SHA256.HashData(payload));
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await using var tx = await c.BeginTransactionAsync(ct);
        await LockCampaignAsync(c, tx, campaign, ct);
        var existing = await SingleAsync(c, tx, $"SELECT {JobFields},visibility,expected_revision,original_hash,page_limit FROM fc_import_job WHERE campaign=$1 AND id=$2",
            r => new LibraryReceipt(ReadJob(r), r.GetString(10), r.GetInt32(11), r.GetString(12), r.GetInt32(13)),
            ct, campaign, request.Id);
        if (existing is not null)
        {
            if (existing.Job.Source != request.Source || existing.Job.Format != request.Format || existing.Visibility != request.Visibility ||
                existing.Expected != request.ExpectedRevision || existing.Hash != hash || existing.Limit != request.PageLimit)
                throw Conflict("That import ID already belongs to different source material.");
            return existing.Job;
        }
        var active = await SingleAsync(c, tx, """
            SELECT status FROM fc_import_job WHERE campaign=$1 AND source=$2 AND status IN ('queued','reading','compiling') LIMIT 1
            """, r => r.GetString(0), ct, campaign, request.Source);
        if (active is not null)
            throw Conflict("This source already has an active import. Wait for it or cancel it before queuing another.");
        var added = await SingleAsync(c, tx, $"""
            INSERT INTO fc_import_job(campaign,id,source,format,visibility,expected_revision,payload,original_hash,url,page_limit)
            VALUES($1,$2,$3,$4,$5,$6,NULLIF($7,''::bytea),$8,NULLIF($9,''),$10) RETURNING {JobFields}
            """, ReadJob, ct, campaign, request.Id, request.Source, request.Format, request.Visibility, request.ExpectedRevision,
            payload, hash, request.Url ?? "", request.PageLimit);
        await tx.CommitAsync(ct);
        return added!;
    }

    /// <summary>Returns recent imports for this campaign, including resumable work and repair instructions.</summary>
    public async Task<IReadOnlyList<LibraryJob>> LibraryJobsAsync(string campaign, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await RequireCampaignAsync(c, campaign, ct);
        return await ReadAsync(c, null, $"SELECT {JobFields} FROM fc_import_job WHERE campaign=$1 ORDER BY created DESC,id LIMIT 100", ReadJob, ct, campaign);
    }

    /// <summary>Cancels an import without publishing partial work or discarding its checkpoints.</summary>
    public async Task<LibraryJob> CancelLibraryJobAsync(string campaign, Guid id, CancellationToken ct)
        => await ChangeLibraryJobAsync(campaign, id, false, ct);

    /// <summary>Requeues a cancelled or failed import and keeps its completed segments.</summary>
    public async Task<LibraryJob> RetryLibraryJobAsync(string campaign, Guid id, CancellationToken ct)
        => await ChangeLibraryJobAsync(campaign, id, true, ct);

    private async Task<LibraryJob> ChangeLibraryJobAsync(string campaign, Guid id, bool retry, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await using var tx = await c.BeginTransactionAsync(ct);
        await LockCampaignAsync(c, tx, campaign, ct);
        var job = await SingleAsync(c, tx, $"SELECT {JobFields} FROM fc_import_job WHERE campaign=$1 AND id=$2 FOR UPDATE",
            ReadJob, ct, campaign, id) ?? throw Missing("Unknown library import.");
        if (retry && job.Status is "cancelled" or "failed")
        {
            if (await SingleAsync(c, tx, """
                SELECT status FROM fc_import_job WHERE campaign=$1 AND source=$2 AND id<>$3
                AND status IN ('queued','reading','compiling') LIMIT 1
                """, r => r.GetString(0), ct, campaign, job.Source, id) is not null)
                throw Conflict("Another import for this source is running.");
        }
        else if (retry || job.Status is "complete" or "cancelled")
            return job;
        var status = retry ? "queued" : "cancelled";
        var updated = await SingleAsync(c, tx, $"""
            UPDATE fc_import_job SET status=$3,lease=NULL,lease_until=NULL,error=NULL,updated=clock_timestamp()
            WHERE campaign=$1 AND id=$2 RETURNING {JobFields}
            """, ReadJob, ct, campaign, id, status);
        await tx.CommitAsync(ct);
        return updated!;
    }

    /// <summary>Claims one import in PostgreSQL and compiles it through crash-safe per-segment checkpoints.</summary>
    public async Task<bool> ProcessLibraryJobAsync(ILibraryWikiReader wiki, CancellationToken ct)
    {
        var job = await LeaseLibraryJobAsync(ct);
        if (job is null)
            return false;
        try
        {
            if (job.Compiler is not null && job.Compiler != model.LibraryCompilerVersion)
                await ResetLibraryCompilerAsync(job, ct);
            if (job.Digest is null)
            {
                var document = job.Request.Format == "wiki"
                    ? LibraryDocumentReader.ReadWiki(await wiki.ReadAsync(job.Request.Url!, job.Request.PageLimit, ct), ct)
                    : LibraryDocumentReader.Read(job.Request.Format, job.Payload!, ct);
                if (!await StageLibraryDocumentAsync(job, document, ct))
                    return true;
            }
            while (await NextLibrarySegmentAsync(job, ct) is { } segment)
            {
                var cached = await ReuseLibraryClaimsAsync(job, segment, ct);
                var claims = cached ?? JsonSerializer.Serialize((await model.ExtractLibraryAsync(segment.Body, ct))
                    .Where(draft => IsValidDraft(draft, segment.Body)).Distinct().Take(24).ToArray(), Json);
                if (!await SaveLibraryStepAsync(job, segment, claims, cached is not null, ct))
                    return true;
            }
            await CommitLibraryRevisionAsync(job, ct);
        }
        catch (FirstContactException error)
        {
            await FailLibraryJobAsync(job, error.Message, ct);
        }
        catch (Exception exception) when (exception is not (OperationCanceledException or OutOfMemoryException or NpgsqlException))
        {
            await FailLibraryJobAsync(job, "The import could not finish. Check the source and model configuration, then retry.", ct);
        }
        return true;
    }

    private async Task<LibraryWork?> LeaseLibraryJobAsync(CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var lease = Guid.NewGuid();
        return await SingleAsync(Connection(db), null, """
            WITH ready AS (
              SELECT campaign,id FROM fc_import_job WHERE status='queued'
              OR (status IN ('reading','compiling') AND lease_until<=clock_timestamp())
              ORDER BY created,id LIMIT 1 FOR UPDATE SKIP LOCKED)
            UPDATE fc_import_job j SET status=CASE WHEN j.digest IS NULL THEN 'reading' ELSE 'compiling' END,
                lease=$1,lease_until=clock_timestamp()+interval '3 minutes',updated=clock_timestamp()
            FROM ready WHERE (j.campaign,j.id)=(ready.campaign,ready.id)
            RETURNING j.campaign,j.id,j.source,j.format,j.visibility,j.expected_revision,j.url,j.page_limit,j.payload,
                j.original_hash,j.compiler,j.digest
            """, r => new LibraryWork(r.GetString(0), new LibraryImport(r.GetGuid(1), r.GetString(2), r.GetString(3), r.GetString(4),
                r.GetInt32(5), ReadOptional(r, 6), r.GetInt32(7)), r.IsDBNull(8) ? null : r.GetFieldValue<byte[]>(8),
                r.GetString(9), ReadOptional(r, 10), ReadOptional(r, 11), lease), ct, lease);
    }

    private async Task<bool> StageLibraryDocumentAsync(LibraryWork job, LibraryDocument document, CancellationToken ct)
    {
        var content = new StringBuilder();
        var segments = new List<LibrarySegment>();
        foreach (var part in document.Parts)
        {
            ct.ThrowIfCancellationRequested();
            if (content.Length > 0) content.Append("\n\n");
            var offset = content.Length;
            content.Append(part.Text);
            var locator = part.Locator is null ? "" : JsonSerializer.Serialize(part.Locator, Json);
            segments.AddRange(WorldForgeIndex.BuildSegments(part.Text).Select(segment =>
                new LibrarySegment(offset + segment.StartOffset, segment.Text, locator)));
        }
        if (segments.Count is < 1 or > 3000)
            throw new FirstContactException(413, "Split the source into documents with at most 3,000 sections per import.");
        var text = content.ToString();
        var digest = WorldForgeIndex.HashText(text + "\0" + string.Join('\n', segments.Select(segment => $"{segment.Offset}:{segment.Locator}")));
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await using var tx = await c.BeginTransactionAsync(ct);
        var active = await WriteAsync(c, tx, """
            UPDATE fc_import_job SET status='compiling',document=$4,digest=$5,warning=NULLIF($6,''),total=$7,compiler=$8,text_hash=$9,
                lease_until=clock_timestamp()+interval '3 minutes',updated=clock_timestamp()
            WHERE campaign=$1 AND id=$2 AND lease=$3
            """, ct, job.Campaign, job.Request.Id, job.Lease, text, digest, document.Warning ?? "", segments.Count, model.LibraryCompilerVersion,
            WorldForgeIndex.HashText(text));
        if (active == 0)
            return false;
        await WriteAsync(c, tx, """
            INSERT INTO fc_import_step(campaign,job,start_offset,body,locator)
            SELECT $1,$2,part.segment_offset,part.body,NULLIF(part.locator,'')::jsonb
            FROM unnest($3::int[],$4::text[],$5::text[]) AS part(segment_offset,body,locator)
            """, ct, job.Campaign, job.Request.Id, segments.Select(part => part.Offset).ToArray(), segments.Select(part => part.Body).ToArray(),
            segments.Select(part => part.Locator).ToArray());
        await tx.CommitAsync(ct);
        return true;
    }

    private async Task ResetLibraryCompilerAsync(LibraryWork job, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await using var tx = await c.BeginTransactionAsync(ct);
        if (await WriteAsync(c, tx, """
            UPDATE fc_import_job SET compiler=$4,completed=0,reused=0,updated=clock_timestamp()
            WHERE campaign=$1 AND id=$2 AND lease=$3
            """, ct, job.Campaign, job.Request.Id, job.Lease, model.LibraryCompilerVersion) > 0)
            await WriteAsync(c, tx, "UPDATE fc_import_step SET claims=NULL WHERE campaign=$1 AND job=$2", ct, job.Campaign, job.Request.Id);
        await tx.CommitAsync(ct);
    }

    private async Task<LibrarySegment?> NextLibrarySegmentAsync(LibraryWork job, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        return await SingleAsync(Connection(db), null, """
            SELECT s.start_offset,s.body FROM fc_import_step s JOIN fc_import_job j ON (j.campaign,j.id)=(s.campaign,s.job)
            WHERE j.campaign=$1 AND j.id=$2 AND j.lease=$3 AND s.claims IS NULL ORDER BY s.start_offset LIMIT 1
            """, r => new LibrarySegment(r.GetInt32(0), r.GetString(1), ""), ct, job.Campaign, job.Request.Id, job.Lease);
    }

    private async Task<string?> ReuseLibraryClaimsAsync(LibraryWork job, LibrarySegment segment, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        return await SingleAsync(Connection(db), null, """
            SELECT claims FROM (
                SELECT s.claims,0 AS priority,s.start_offset AS ordinal FROM fc_import_step s
                WHERE s.campaign=$1 AND s.job=$2 AND s.body=$3 AND s.claims IS NOT NULL
                UNION ALL
                SELECT s.claims,1 AS priority,-s.revision AS ordinal FROM fc_segment s
                JOIN fc_revision r USING(campaign,source) WHERE r.number=s.revision AND s.campaign=$1 AND s.source=$4
                AND md5(s.body)=md5($3) AND s.body=$3 AND r.compiler=$5 AND r.format=$6 AND r.visibility=$7
            ) match ORDER BY priority,ordinal LIMIT 1
            """, r => r.GetString(0), ct, job.Campaign, job.Request.Id, segment.Body, job.Request.Source, model.LibraryCompilerVersion,
            job.Request.Format, job.Request.Visibility);
    }

    private async Task<bool> SaveLibraryStepAsync(LibraryWork job, LibrarySegment segment, string claims, bool reused, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await using var tx = await c.BeginTransactionAsync(ct);
        var updated = await WriteAsync(c, tx, """
            UPDATE fc_import_job SET completed=completed+1,reused=reused+(CASE WHEN $4 THEN 1 ELSE 0 END),
                lease_until=clock_timestamp()+interval '3 minutes',updated=clock_timestamp()
            WHERE campaign=$1 AND id=$2 AND lease=$3
            """, ct, job.Campaign, job.Request.Id, job.Lease, reused);
        if (updated == 0)
            return false;
        await WriteAsync(c, tx, "UPDATE fc_import_step SET claims=$4::jsonb WHERE campaign=$1 AND job=$2 AND start_offset=$3",
            ct, job.Campaign, job.Request.Id, segment.Offset, claims);
        await tx.CommitAsync(ct);
        return true;
    }

    private async Task CommitLibraryRevisionAsync(LibraryWork job, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await using var tx = await c.BeginTransactionAsync(ct);
        await LockCampaignAsync(c, tx, job.Campaign, ct);
        var compilation = await SingleAsync(c, tx, """
            SELECT digest,compiler FROM fc_import_job WHERE campaign=$1 AND id=$2 AND lease=$3 AND completed=total AND total>0 FOR UPDATE
            """, r => new LibraryCompilation(r.GetString(0), r.GetString(1)), ct, job.Campaign, job.Request.Id, job.Lease);
        if (compilation is null)
            return;
        var source = job.Request.Source;
        var current = await LatestAsync(c, tx, job.Campaign, source, ct);
        var alreadyExists = current is { PerClaim: true } && current.Visibility == job.Request.Visibility &&
            current.Format == job.Request.Format && await SingleAsync(c, tx, """
                SELECT layout_hash FROM fc_revision WHERE campaign=$1 AND source=$2 AND number=$3 AND compiler=$4 AND layout_hash=$5
                """, r => r.GetString(0), ct, job.Campaign, source, current.Number, compilation.Compiler, compilation.Layout) is not null;
        var number = current?.Number ?? 0;
        if (!alreadyExists)
        {
            if (number != job.Request.ExpectedRevision)
                throw Conflict("The source changed while importing. Queue a new import against the current revision.");
            await RequireSafeVisibilityChangeAsync(c, tx, job.Campaign, source, current, job.Request.Visibility, ct);
            number++;
            await WriteAsync(c, tx, """
                INSERT INTO fc_source(campaign,id,latest,published) VALUES($1,$2,$3,0)
                ON CONFLICT(campaign,id) DO UPDATE SET latest=excluded.latest,published=0
                """, ct, job.Campaign, source, number);
            await WriteAsync(c, tx, """
                INSERT INTO fc_revision(campaign,source,number,hash,body,format,visibility,compiler,original_hash,per_claim,layout_hash)
                SELECT campaign,source,$3,text_hash,document,format,visibility,compiler,NULLIF($4,''),true,digest
                FROM fc_import_job WHERE campaign=$1 AND id=$2
                """, ct, job.Campaign, job.Request.Id, number, job.Request.Format == "wiki" ? "" : job.Hash);
            await WriteAsync(c, tx, """
                INSERT INTO fc_segment(campaign,source,revision,start_offset,body,claims,locator)
                SELECT campaign,$3,$4,start_offset,body,claims,locator FROM fc_import_step WHERE campaign=$1 AND job=$2
                """, ct, job.Campaign, job.Request.Id, source, number);
            if (current is { PerClaim: true } && current.Visibility == job.Request.Visibility)
                await CarryLibraryDecisionsAsync(c, tx, job.Campaign, source, number, current.Number, ct);
            await AdvanceCanonAsync(c, tx, job.Campaign, ct);
        }
        await WriteAsync(c, tx, "DELETE FROM fc_import_step WHERE campaign=$1 AND job=$2", ct, job.Campaign, job.Request.Id);
        await WriteAsync(c, tx, """
            UPDATE fc_import_job SET status='complete',result_revision=$3,payload=NULL,document=NULL,
                lease=NULL,lease_until=NULL,updated=clock_timestamp()
            WHERE campaign=$1 AND id=$2
            """, ct, job.Campaign, job.Request.Id, number);
        await tx.CommitAsync(ct);
    }

    private static Task<int> CarryLibraryDecisionsAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign, string source,
        int revision, int prior, CancellationToken ct)
        => WriteAsync(c, tx, """
            UPDATE fc_claim fresh SET decision=previous.decision,corrected_value=previous.corrected_value,
                review_note=previous.review_note,reviewer=previous.reviewer,reviewed=previous.reviewed
            FROM fc_segment new_segment CROSS JOIN LATERAL (
                SELECT old.* FROM fc_segment old_segment JOIN fc_claim old USING(campaign,source,revision,start_offset)
                WHERE old_segment.campaign=$1 AND old_segment.source=$2 AND old_segment.revision=$4
                AND old_segment.locator IS NOT DISTINCT FROM new_segment.locator
                AND md5(old_segment.body)=md5(new_segment.body) AND old_segment.body=new_segment.body AND old.decision<>'pending'
                AND (old_segment.start_offset=new_segment.start_offset OR (
                  NOT EXISTS (SELECT 1 FROM fc_segment duplicate WHERE duplicate.campaign=$1 AND duplicate.source=$2
                    AND duplicate.revision=$4 AND duplicate.body=old_segment.body AND duplicate.start_offset<>old_segment.start_offset)
                  AND NOT EXISTS (SELECT 1 FROM fc_segment duplicate WHERE duplicate.campaign=$1 AND duplicate.source=$2
                    AND duplicate.revision=$3 AND duplicate.body=new_segment.body AND duplicate.start_offset<>new_segment.start_offset)))
            ) previous
            WHERE (new_segment.campaign,new_segment.source,new_segment.revision,new_segment.start_offset)=
                (fresh.campaign,fresh.source,fresh.revision,fresh.start_offset)
            AND fresh.campaign=$1 AND fresh.source=$2 AND fresh.revision=$3
            AND (fresh.kind,fresh.subject,fresh.predicate,fresh.canonical_value,fresh.quote,fresh.inference)=
                (previous.kind,previous.subject,previous.predicate,previous.canonical_value,previous.quote,previous.inference)
            """, ct, campaign, source, revision, prior);

    private async Task FailLibraryJobAsync(LibraryWork job, string message, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        await WriteAsync(Connection(db), null, """
            UPDATE fc_import_job SET status='failed',error=$4,lease=NULL,lease_until=NULL,updated=clock_timestamp()
            WHERE campaign=$1 AND id=$2 AND lease=$3
            """, ct, job.Campaign, job.Request.Id, job.Lease, message);
    }

    private static LibraryJob ReadJob(NpgsqlDataReader r) => new(r.GetGuid(0), r.GetString(1), r.GetString(2), r.GetString(3),
        r.GetInt32(4), r.GetInt32(5), r.GetInt32(6), ReadOptional(r, 7), r.IsDBNull(8) ? null : r.GetInt32(8),
        r.GetFieldValue<DateTimeOffset>(9));

    private static string? ReadOptional(NpgsqlDataReader r, int ordinal) => r.IsDBNull(ordinal) ? null : r.GetString(ordinal);
}
