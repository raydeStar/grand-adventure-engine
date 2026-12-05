using System.Text.Json;
using System.Text.RegularExpressions;
using GAE.Core.Interfaces;
using GAE.Core.Registry;
using GAE.Engine.Configuration;
using GAE.Engine.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GAE.Engine.WorldForge;

/// <summary>Owns First Contact evidence and the concurrent shared scene in the existing PostgreSQL database.</summary>
public sealed partial class FirstContactStore(
    IDbContextFactory<GaeDbContext> factory, IFirstContactModel model, IUnchartedModel uncharted,
    IProbabilityEngine dice, GameRulesConfig rules, IContentRegistryService registry)
    : IUnchartedGameMaster
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Lists campaigns that the caller can administer or play.</summary>
    public async Task<IReadOnlyList<ContactCampaign>> CampaignsAsync(string actor, bool gm, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        return await ReadAsync(Connection(db), null, """
            SELECT id,name,voice FROM fc_campaign c WHERE $2 OR EXISTS
              (SELECT 1 FROM fc_member m WHERE m.campaign=c.id AND m.actor=$1) ORDER BY id
            """, r => new ContactCampaign(r.GetString(0), r.GetString(1), r.GetString(2)), ct, Normalize(actor), gm);
    }

    /// <summary>Creates an experimental campaign without any materialized locations.</summary>
    public async Task CreateAsync(ContactCampaign campaign, CancellationToken ct)
    {
        ValidateId(campaign.Id);
        if (!Fits(campaign.Name, 80) || !Fits(campaign.Voice, 120))
            throw Bad("Campaign name and voice must be present and within their length limits.");
        await using var db = await OpenAsync(ct);
        await WriteAsync(Connection(db), null, "INSERT INTO fc_campaign(id,name,voice) VALUES ($1,$2,$3) ON CONFLICT DO NOTHING",
            ct, campaign.Id, campaign.Name, campaign.Voice);
        var stored = await SingleAsync(Connection(db), null, "SELECT id,name,voice FROM fc_campaign WHERE id=$1",
            r => new ContactCampaign(r.GetString(0), r.GetString(1), r.GetString(2)), ct, campaign.Id);
        if (stored != campaign)
            throw Conflict("This campaign ID already belongs to a different setting.");
    }

    /// <summary>Enrols an authenticated dashboard identity as a campaign-specific player.</summary>
    public async Task AddMemberAsync(string campaign, string actor, CancellationToken ct)
    {
        if (!Fits(actor, 80))
            throw Bad("Specify a dashboard username.");
        await using var db = await OpenAsync(ct);
        var connection = Connection(db);
        await using var tx = await connection.BeginTransactionAsync(ct);
        await LockCampaignAsync(connection, tx, campaign, ct);
        await WriteAsync(connection, tx, "INSERT INTO fc_member(campaign,actor) VALUES ($1,$2) ON CONFLICT DO NOTHING",
            ct, campaign, Normalize(actor));
        await tx.CommitAsync(ct);
    }

    /// <summary>Imports and compiles only new segments, then commits the immutable revision and draft evidence together.</summary>
    public async Task<ContactRevision> ImportAsync(string campaign, ContactImport request, CancellationToken ct)
    {
        ValidateId(request.SourceId);
        if (!Fits(request.Text, 16_000) || request.ExpectedRevision < 0 ||
            request.Format is not ("markdown" or "text") || request.Visibility is not ("public" or "restricted" or "gm"))
            throw Bad("Provide text or Markdown up to 16,000 characters with valid access and revision settings.");

        var hash = WorldForgeIndex.HashText(request.Text);
        var compiler = model.CompilerVersion;
        await using var db = await OpenAsync(ct);
        var connection = Connection(db);
        await RequireCampaignAsync(connection, campaign, ct);
        var original = await LatestAsync(connection, null, campaign, request.SourceId, ct);
        if (SameRevision(original, request, hash))
            return original!;
        CheckExpected(original, request);

        var cache = await ReadAsync(connection, null, """
            SELECT DISTINCT ON (s.body) s.body,s.claims FROM fc_segment s
            JOIN fc_revision r ON (r.campaign,r.source,r.number)=(s.campaign,s.source,s.revision)
            WHERE s.campaign=$1 AND s.source=$2 AND r.compiler=$3 AND r.visibility=$4 AND r.format=$5
            ORDER BY s.body,s.revision DESC
            """, r => (Body: r.GetString(0), Claims: ReadJson<ContactDraft[]>(r.GetString(1))),
            ct, campaign, request.SourceId, compiler, request.Visibility, request.Format);
        await db.Database.CloseConnectionAsync();
        var compiled = cache.ToDictionary(item => item.Body, item => item.Claims, StringComparer.Ordinal);
        var segments = WorldForgeIndex.BuildSegments(request.Text);
        if (segments.Count > 32)
            throw Bad("Import at most 32 segments at once.");
        foreach (var segment in segments)
        {
            if (compiled.ContainsKey(segment.Text))
                continue;
            var drafts = await model.ExtractAsync(segment.Text, ct);
            compiled.Add(segment.Text, drafts.Where(draft => IsValidDraft(draft, segment.Text))
                .Distinct().Take(24).ToArray());
        }

        await db.Database.OpenConnectionAsync(ct);
        await using var tx = await connection.BeginTransactionAsync(ct);
        await LockCampaignAsync(connection, tx, campaign, ct);
        var current = await LatestAsync(connection, tx, campaign, request.SourceId, ct);
        if (SameRevision(current, request, hash))
            return current!;
        CheckExpected(current, request);
        if (current?.Visibility == "public" && request.Visibility != "public")
        {
            var used = await SingleAsync(connection, tx, """
                SELECT id FROM fc_location WHERE campaign=$1 AND (scene->'sources') ? $2
                UNION ALL
                SELECT p.id FROM uc_place p WHERE p.campaign=$1 AND p.owner='' AND EXISTS (
                    SELECT 1 FROM jsonb_array_elements(p.shape->'canonContext') AS a(citation)
                    WHERE a.citation->>'sourceId'=$2)
                LIMIT 1
                """, r => r.GetString(0), ct, campaign, request.SourceId);
            if (used is not null)
                throw Conflict("This public source grounds a shared location. Keep its access public for this campaign.");
        }

        var revision = (current?.Number ?? 0) + 1;
        var published = current?.Visibility == request.Visibility ? current.Published : 0;
        await WriteAsync(connection, tx, """
            INSERT INTO fc_source(campaign,id,latest,published) VALUES ($1,$2,$3,$4)
            ON CONFLICT (campaign,id) DO UPDATE SET latest=excluded.latest,published=excluded.published
            """, ct, campaign, request.SourceId, revision, published);
        await WriteAsync(connection, tx, """
            INSERT INTO fc_revision(campaign,source,number,hash,body,format,visibility,compiler)
            VALUES ($1,$2,$3,$4,$5,$6,$7,$8)
            """, ct, campaign, request.SourceId, revision, hash, request.Text, request.Format, request.Visibility, compiler);
        foreach (var segment in segments)
            await WriteAsync(connection, tx, """
                INSERT INTO fc_segment(campaign,source,revision,start_offset,body,claims) VALUES ($1,$2,$3,$4,$5,$6::jsonb)
                """, ct, campaign, request.SourceId, revision, segment.StartOffset, segment.Text,
                JsonSerializer.Serialize(compiled[segment.Text], Json));
        if (published != current?.Published && current is not null)
            await AdvanceCanonAsync(connection, tx, campaign, ct);
        await tx.CommitAsync(ct);
        return new ContactRevision(request.SourceId, revision, hash, request.Format, request.Visibility, published);
    }

    /// <summary>Lists current source revisions for human review.</summary>
    public async Task<IReadOnlyList<ContactRevision>> SourcesAsync(string campaign, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        return await ReadAsync(Connection(db), null, RevisionSql + " WHERE s.campaign=$1 ORDER BY s.id",
            ReadRevision, ct, campaign);
    }

    /// <summary>Publishes the reviewed revision and invalidates proposals compiled against older canon.</summary>
    public async Task PublishAsync(string campaign, string source, int revision, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var connection = Connection(db);
        await using var tx = await connection.BeginTransactionAsync(ct);
        await LockCampaignAsync(connection, tx, campaign, ct);
        var current = await LatestAsync(connection, tx, campaign, source, ct)
            ?? throw Missing("Unknown source.");
        if (current.Number != revision)
            throw Conflict("Review the latest revision before publishing it.");
        if (current.Published != revision)
        {
            await WriteAsync(connection, tx, "UPDATE fc_source SET published=$3 WHERE campaign=$1 AND id=$2",
                ct, campaign, source, revision);
            await AdvanceCanonAsync(connection, tx, campaign, ct);
        }
        await tx.CommitAsync(ct);
    }

    /// <summary>Grants or revokes one restricted source for a known campaign player or generated NPC.</summary>
    public async Task GrantAsync(string campaign, string source, string kind, string subject, bool granted, CancellationToken ct)
    {
        if (kind is not ("player" or "npc") || !Fits(subject, 100))
            throw Bad("Choose a player or NPC and supply their name.");
        await using var db = await OpenAsync(ct);
        var connection = Connection(db);
        await using var tx = await connection.BeginTransactionAsync(ct);
        await LockCampaignAsync(connection, tx, campaign, ct);
        var current = await LatestAsync(connection, tx, campaign, source, ct);
        if (current?.Visibility != "restricted")
            throw Missing("Grantable source not found.");
        var principal = Normalize(subject);
        if (kind == "player")
            await RequireMemberAsync(connection, tx, campaign, principal, ct);
        else if (await SingleAsync(connection, tx,
            """
            SELECT id FROM fc_location WHERE campaign=$1 AND scene->>'npcId'=$2
            UNION ALL SELECT id FROM uc_entity WHERE campaign=$1 AND id=$2 AND shape->>'kind'='npc' LIMIT 1
            """,
            r => r.GetString(0), ct, campaign, principal) is null)
            throw Missing("This NPC has not been generated.");
        var sql = granted
            ? "INSERT INTO fc_grant(campaign,source,kind,subject) VALUES ($1,$2,$3,$4) ON CONFLICT DO NOTHING"
            : "DELETE FROM fc_grant WHERE campaign=$1 AND source=$2 AND kind=$3 AND subject=$4";
        await WriteAsync(connection, tx, sql, ct, campaign, source, kind, principal);
        await AdvanceCanonAsync(connection, tx, campaign, ct);
        await tx.CommitAsync(ct);
    }

    /// <summary>Returns campaign evidence scoped to an authorized reader before any ranking or contradiction grouping.</summary>
    public async Task<IReadOnlyList<ContactEntry>> EncyclopediaAsync(
        string campaign, string actor, bool gm, string? query, string? npc, CancellationToken ct)
    {
        if (query?.Length > 256)
            throw Bad("Search must be at most 256 characters.");
        await using var db = await OpenAsync(ct);
        var connection = Connection(db);
        actor = Normalize(actor);
        if (!gm || npc is not null)
            await RequireMemberAsync(connection, null, campaign, actor, ct);
        else
            await RequireCampaignAsync(connection, campaign, ct);
        string? sceneName = null;
        if (npc is not null)
        {
            npc = Normalize(npc);
            var current = await CurrentLocationAsync(connection, campaign, actor, ct);
            if (current is null || Normalize(current.Scene.Npc) != npc)
                throw Missing("That NPC is not here.");
            sceneName = Normalize(current.Scene.Name);
        }
        var entries = await EvidenceAsync(connection, campaign, actor, gm && npc is null, npc, ct);
        if (npc is not null)
            entries = entries.Where(entry => entry.Visibility == "restricted" || Normalize(entry.Subject) == npc ||
                Normalize(entry.Value) == npc || Normalize(entry.Subject) == sceneName).ToList();
        if (!gm || npc is not null)
            entries = entries.Where(entry => !entry.Inference && !entry.Contradiction).ToList();
        var terms = WorldForgeIndex.Tokenize(query ?? "");
        return entries.Select(entry => (Entry: entry, Score: terms.Count(
                WorldForgeIndex.Tokenize($"{entry.Subject} {entry.Predicate} {entry.Value}").Contains)))
            .Where(item => terms.Count == 0 || item.Score > 0)
            .OrderByDescending(item => item.Score).ThenBy(item => item.Entry.Id, StringComparer.Ordinal)
            .Take(250).Select(item => item.Entry).ToArray();
    }

    private async Task<GaeDbContext> OpenAsync(CancellationToken ct)
    {
        var db = await factory.CreateDbContextAsync(ct);
        try
        {
            await db.Database.OpenConnectionAsync(ct);
            return db;
        }
        catch
        {
            await db.DisposeAsync();
            throw;
        }
    }

    private static NpgsqlConnection Connection(GaeDbContext db) => (NpgsqlConnection)db.Database.GetDbConnection();
    private const string RevisionSql = """
        SELECT s.id,r.number,r.hash,r.format,r.visibility,s.published
        FROM fc_source s JOIN fc_revision r ON (r.campaign,r.source,r.number)=(s.campaign,s.id,s.latest)
        """;
    private static ContactRevision ReadRevision(NpgsqlDataReader r)
        => new(r.GetString(0), r.GetInt32(1), r.GetString(2), r.GetString(3), r.GetString(4), r.GetInt32(5));
    private static Task<ContactRevision?> LatestAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string campaign, string source, CancellationToken ct)
        => SingleAsync(c, tx, RevisionSql + " WHERE s.campaign=$1 AND s.id=$2", ReadRevision, ct, campaign, source);
    private static bool SameRevision(ContactRevision? revision, ContactImport request, string hash)
        => revision is not null && revision.Hash == hash && revision.Format == request.Format &&
           revision.Visibility == request.Visibility;
    private static void CheckExpected(ContactRevision? revision, ContactImport request)
    {
        if ((revision?.Number ?? 0) != request.ExpectedRevision)
            throw Conflict("The source changed. Review its latest revision and try again.");
    }

    private static bool IsValidDraft(ContactDraft? draft, string text)
        => draft is not null && draft.Kind is "entity" or "alias" or "fact" or "relationship" or "constraint" &&
           Fits(draft.Subject, 100) && Fits(draft.Predicate, 60) && Fits(draft.Value, 180) && Fits(draft.Quote, 500) &&
           text.Contains(draft.Quote, StringComparison.Ordinal) &&
           (draft.Inference || (draft.Quote.Contains(draft.Subject, StringComparison.OrdinalIgnoreCase) &&
                                draft.Quote.Contains(draft.Value, StringComparison.OrdinalIgnoreCase)));

    private static async Task<List<ContactEntry>> EvidenceAsync(
        NpgsqlConnection c, string campaign, string actor, bool gm, string? npc, CancellationToken ct)
    {
        // Only eligible content reaches the application. Ranking cannot reveal secret rows or counts.
        var chunks = await ReadAsync(c, null, """
            SELECT s.source,s.revision,r.hash,s.start_offset,s.body,s.claims,r.visibility,(s.revision=f.published)
            FROM fc_source f
            JOIN fc_revision r ON (r.campaign,r.source,r.number)=(f.campaign,f.id,CASE WHEN $3 THEN f.latest ELSE f.published END)
            JOIN fc_segment s ON (s.campaign,s.source,s.revision)=(r.campaign,r.source,r.number)
            WHERE f.campaign=$1 AND ($3 OR r.visibility='public' OR
                (r.visibility='restricted' AND EXISTS (SELECT 1 FROM fc_grant g
                    WHERE (g.campaign,g.source,g.kind,g.subject)=(f.campaign,f.id,'player',$2))
                 AND ($4='' OR EXISTS (SELECT 1 FROM fc_grant g
                    WHERE (g.campaign,g.source,g.kind,g.subject)=(f.campaign,f.id,'npc',$4)))))
            ORDER BY s.source,s.start_offset
            """, r => (Source: r.GetString(0), Revision: r.GetInt32(1), Hash: r.GetString(2), Start: r.GetInt32(3),
                Text: r.GetString(4), Claims: ReadJson<ContactDraft[]>(r.GetString(5)),
                Visibility: r.GetString(6), Published: r.GetBoolean(7)), ct, campaign, actor, gm, npc ?? "");
        var entries = chunks.SelectMany(chunk => chunk.Claims.Select((draft, i) =>
        {
            var offset = chunk.Start + chunk.Text.IndexOf(draft.Quote, StringComparison.Ordinal);
            return new ContactEntry($"{chunk.Source}:{chunk.Revision}:{chunk.Start}:{i}", draft.Kind, draft.Subject,
                draft.Predicate, draft.Value, new ContactCitation(chunk.Source, chunk.Revision, chunk.Hash, offset,
                    draft.Quote.Length, draft.Quote), chunk.Visibility, chunk.Published, draft.Inference);
        })).ToList();
        var contradictions = entries.Where(entry => !entry.Inference && entry.Kind is "fact" or "constraint" or "entity")
            .GroupBy(FactKey).Where(group => group.Select(entry => Normalize(entry.Value)).Distinct().Count() > 1)
            .Select(group => group.Key).ToHashSet();
        return entries.Select(entry => entry with { Contradiction = contradictions.Contains(FactKey(entry)) }).ToList();
    }

    private static (string, string, string) FactKey(ContactEntry entry)
        => (entry.Kind, Normalize(entry.Subject), Normalize(entry.Predicate));
    private static string Normalize(string value) => value.Trim().ToLowerInvariant();
    private static bool Fits(string? value, int length)
        => !string.IsNullOrWhiteSpace(value) && value.Length <= length && !value.Contains('\0');
    private static T ReadJson<T>(string value)
        => JsonSerializer.Deserialize<T>(value, Json) ?? throw new JsonException("An archive record is incomplete.");

    [GeneratedRegex(@"\A[a-z0-9][a-z0-9-]{0,63}\z")]
    private static partial Regex IdPattern();
    private static void ValidateId(string id)
    {
        if (id is null || !IdPattern().IsMatch(id))
            throw Bad("Use a lowercase ID of up to 64 letters, digits, and hyphens.");
    }

    private static FirstContactException Missing(string message) => new(404, message);
    private static FirstContactException Conflict(string message) => new(409, message);
    private static FirstContactException Bad(string message) => new(400, message);

    private static async Task RequireCampaignAsync(NpgsqlConnection c, string campaign, CancellationToken ct)
    {
        if (await SingleAsync(c, null, "SELECT id FROM fc_campaign WHERE id=$1", r => r.GetString(0), ct, campaign) is null)
            throw Missing("Unknown campaign.");
    }

    private static async Task RequireMemberAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string campaign, string actor, CancellationToken ct)
    {
        if (await SingleAsync(c, tx, "SELECT actor FROM fc_member WHERE campaign=$1 AND actor=$2",
            r => r.GetString(0), ct, campaign, actor) is null)
            throw Missing("Unknown campaign.");
    }

    private sealed record CampaignState(string Voice, long Epoch);
    private static async Task<CampaignState> LockCampaignAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign, CancellationToken ct)
        => await SingleAsync(c, tx, "SELECT voice,canon_epoch FROM fc_campaign WHERE id=$1 FOR UPDATE",
            r => new CampaignState(r.GetString(0), r.GetInt64(1)), ct, campaign) ?? throw Missing("Unknown campaign.");
    private static Task AdvanceCanonAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign, CancellationToken ct)
        => WriteAsync(c, tx, "UPDATE fc_campaign SET canon_epoch=canon_epoch+1 WHERE id=$1", ct, campaign);

    private static NpgsqlCommand Command(NpgsqlConnection c, NpgsqlTransaction? tx, string sql, object[] args)
    {
        var command = new NpgsqlCommand(sql, c, tx);
        foreach (var arg in args)
            command.Parameters.Add(new NpgsqlParameter { Value = arg });
        return command;
    }

    private static async Task<int> WriteAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string sql,
        CancellationToken ct, params object[] args)
    {
        await using var command = Command(c, tx, sql, args);
        return await command.ExecuteNonQueryAsync(ct);
    }

    private static async Task<List<T>> ReadAsync<T>(NpgsqlConnection c, NpgsqlTransaction? tx, string sql,
        Func<NpgsqlDataReader, T> map, CancellationToken ct, params object[] args)
    {
        await using var command = Command(c, tx, sql, args);
        await using var reader = await command.ExecuteReaderAsync(ct);
        var rows = new List<T>();
        while (await reader.ReadAsync(ct))
            rows.Add(map(reader));
        return rows;
    }

    private static async Task<T?> SingleAsync<T>(NpgsqlConnection c, NpgsqlTransaction? tx, string sql,
        Func<NpgsqlDataReader, T> map, CancellationToken ct, params object[] args) where T : class
        => (await ReadAsync(c, tx, sql, map, ct, args)).SingleOrDefault();
}
