using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    /// <summary>Collects active scenes, standard character state, unresolved reviews, and recent history for a GM.</summary>
    public async Task<UnchartedDossier> GetDossierAsync(string campaign, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await UnchartedCampaignAsync(c, campaign, ct);
        using var profile = uncharted.UsePlayProfile((await ReadShowSetupAsync(c, null, campaign, ct))?.Systems.PlayProfile);
        var actors = await ReadAsync(c, null, "SELECT actor FROM fc_member WHERE campaign=$1 ORDER BY actor LIMIT 200",
            reader => reader.GetString(0), ct, campaign);
        var paused = (await ReadAsync(c, null, "SELECT actor FROM uc_gm_pause WHERE campaign=$1",
            reader => reader.GetString(0), ct, campaign)).ToHashSet(StringComparer.Ordinal);
        var details = new List<UnchartedDossierPlayer>();
        foreach (var actor in actors)
        {
            var view = await UnchartedSnapshotAsync(c, null, campaign, actor, ct);
            var member = await ReadRpgCharacterAsync(db, c, null, campaign, actor, ct);
            var origin = (await ReadOriginAsync(c, null, campaign, actor, null, ct))?.Origin;
            var scene = uncharted.AgendasEnabled ? await AttachAgendasAsync(c, campaign, view.Scene, ct) : view.Scene;
            details.Add(new UnchartedDossierPlayer(actor, paused.Contains(actor), scene,
                member is null ? null : ProjectRpgSheet(member), origin?.Accepted == true ? origin : null));
        }
        var locations = await ReadAsync(c, null, """
            SELECT id,shape->>'name',shape->>'kind',parent FROM uc_place WHERE campaign=$1 AND owner=''
            ORDER BY shape->>'name',id LIMIT 200
            """, r => new UnchartedLandmark(r.GetString(0), r.GetString(1), r.GetString(2),
                r.IsDBNull(3) ? null : r.GetString(3)), ct, campaign);
        var reviews = await ReadAsync(c, null, """
            SELECT intervention,status,author,reviewer FROM uc_gm_intervention WHERE campaign=$1
            ORDER BY (status='pending') DESC,created DESC LIMIT 50
            """, ReadGmReview, ct, campaign);
        var history = await ReadAsync(c, null, """
            SELECT e.created,p.shape->>'name',e.summary FROM uc_event e JOIN uc_place p
            ON (p.campaign,p.id)=(e.campaign,e.place) WHERE e.campaign=$1 ORDER BY e.created DESC LIMIT 60
            """, r => new UnchartedJournalEntry(r.GetFieldValue<DateTimeOffset>(0), r.GetString(1), r.GetString(2)), ct, campaign);
        return new UnchartedDossier(await GmControlAsync(c, null, campaign, ct), details, locations, reviews, history);
    }

    /// <summary>Updates the private GM directive, campaign pause, and shared handoff checkpoint atomically.</summary>
    public async Task SaveGmControlAsync(string campaign, UnchartedGmControl change, CancellationToken ct)
    {
        if (change.Directive is null || change.Directive.Length > 1600)
            throw Bad("Use a private directive of at most 1,600 characters.");
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await using var tx = await c.BeginTransactionAsync(ct);
        await LockCampaignAsync(c, tx, campaign, ct);
        if (change.Rendezvous is not null &&
            await UnchartedPlaceAsync(c, tx, campaign, change.Rendezvous, "", ct) is not { Owner.Length: 0 })
            throw Bad("Choose a shared location for the rendezvous.");
        await WriteAsync(c, tx, """
            INSERT INTO uc_gm_control(campaign,paused,review_victories,directive,rendezvous) VALUES($1,$2,$3,$4,NULLIF($5,''))
            ON CONFLICT(campaign) DO UPDATE SET paused=excluded.paused,review_victories=excluded.review_victories,
                directive=excluded.directive,rendezvous=excluded.rendezvous
            """, ct, campaign, change.Paused, change.ReviewVictories, change.Directive, change.Rendezvous ?? "");
        await tx.CommitAsync(ct);
    }

    /// <summary>Pauses or resumes one actor without changing the campaign pause.</summary>
    public async Task SetGmPlayerPauseAsync(string campaign, string actor, bool paused, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        actor = Normalize(actor);
        await using var tx = await c.BeginTransactionAsync(ct);
        await LockCampaignAsync(c, tx, campaign, ct);
        await RequireMemberAsync(c, tx, campaign, actor, ct);
        if (paused)
            await WriteAsync(c, tx, "INSERT INTO uc_gm_pause(campaign,actor) VALUES($1,$2) ON CONFLICT DO NOTHING", ct, campaign, actor);
        else
            await WriteAsync(c, tx, "DELETE FROM uc_gm_pause WHERE campaign=$1 AND actor=$2", ct, campaign, actor);
        await tx.CommitAsync(ct);
    }

    /// <summary>Stages a specific feature or recovery change for an explicit GM decision.</summary>
    public async Task<UnchartedInterventionReview> StageGmInterventionAsync(string campaign, string author,
        UnchartedIntervention request, CancellationToken ct)
    {
        if (request.Id == Guid.Empty || request.Kind is not ("restore" or "feature") || !Fits(request.Place, 40) ||
            !Fits(request.Actor, 100) || request.Version < 0 || request.Kind == "feature" && !Fits(request.Target, 40))
            throw Bad("Choose a valid actor, scene version and intervention.");
        var intervention = request with { Actor = Normalize(request.Actor) };
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await using var tx = await c.BeginTransactionAsync(ct);
        await LockCampaignAsync(c, tx, campaign, ct);
        await RequireMemberAsync(c, tx, campaign, intervention.Actor, ct);
        var existing = await GmReviewAsync(c, tx, campaign, intervention.Id, ct);
        if (existing is not null)
            return existing.Intervention == intervention ? existing : throw Conflict("That review ID already belongs to another intervention.");
        await CheckReviewSceneAsync(c, tx, campaign, intervention, ct);
        await AddGmReviewAsync(c, tx, campaign, author, intervention, ct);
        await tx.CommitAsync(ct);
        return new UnchartedInterventionReview(intervention, "pending", author, null);
    }

    /// <summary>Applies or declines a reviewed operation once while verifying it still fits the current scene.</summary>
    public async Task<UnchartedInterventionReview> DecideGmInterventionAsync(string campaign, string reviewer, Guid id,
        bool approve, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await using var tx = await c.BeginTransactionAsync(ct);
        await LockCampaignAsync(c, tx, campaign, ct);
        var review = await GmReviewAsync(c, tx, campaign, id, ct) ?? throw Missing("Unknown intervention.");
        var disposition = approve ? "applied" : "declined";
        if (review.Status != "pending")
            return review.Status == disposition ? review : throw Conflict("This intervention already has a decision.");
        if (approve)
        {
            var setup = await ReadShowSetupAsync(c, tx, campaign, ct);
            using var profile = uncharted.UsePlayProfile(setup?.Systems.PlayProfile);
            var request = review.Intervention;
            var scene = await CheckReviewSceneAsync(c, tx, campaign, request, ct);
            await db.Database.UseTransactionAsync(tx, ct);
            var effect = await ApplyGmInterventionAsync(db, c, tx, campaign, scene, request, ct);
            await BumpPlaceAsync(c, tx, campaign, request.Place, ct);
            if (uncharted.AgendasEnabled && request is { Kind: "feature", Active: true } &&
                scene.Scene.Entities.Any(entity => entity.Id == request.Target && !entity.Active))
                effect = await ApplyAgendaProgressAsync(c, tx, campaign, request.Place, request.Target,
                    resolvedBy: "", effect, advanceClock: false, ct);
            var updated = await UnchartedSnapshotAsync(c, tx, campaign, request.Actor, ct);
            var turn = new UnchartedTurn(Guid.NewGuid(), request.Place, scene.Scene.Version, "GM intervention approved");
            var result = new UnchartedResult(effect.Outcome, effect.Message, request.Place, updated.Scene.Version, Rolls: effect.Rolls);
            await WriteAsync(c, tx, """
                INSERT INTO uc_event(campaign,actor,id,place,request,result,summary) VALUES($1,$2,$3,$4,$5::jsonb,$6::jsonb,$7)
                """, ct, campaign, request.Actor, turn.ActionId, request.Place, JsonSerializer.Serialize(turn, Json),
                JsonSerializer.Serialize(result, Json), effect.Summary);
            if (setup is null)
                await QueueDiscordAnnouncementAsync(c, tx, campaign, request.Actor, turn, scene, updated, effect, ct);
            else if (request.Kind == "victory" && await ReadRpgCharacterAsync(db,c,tx,campaign,request.Actor,ct) is { } winner)
            {
                var target = scene.Scene.Entities.FirstOrDefault(e => e.Id == request.Target)?.Name ?? request.Target;
                await ProjectShowEventAsync(c,tx,campaign,request.Actor,setup,winner,turn,scene,updated,
                    new(WorldIntentKind.Attack,target),effect,false,ct);
                await SaveRpgCharacterAsync(db,winner,request.Place,ct);
            }
        }
        await WriteAsync(c, tx, """
            UPDATE uc_gm_intervention SET status=$3,reviewer=$4,resolved=now() WHERE campaign=$1 AND id=$2
            """, ct, campaign, id, disposition, reviewer);
        await tx.CommitAsync(ct);
        return review with { Status = disposition, Reviewer = reviewer };
    }

    private async Task<TurnEffect> ApplyGmInterventionAsync(GAE.Engine.Data.GaeDbContext db, NpgsqlConnection c, NpgsqlTransaction tx,
        string campaign, WorldSnapshot scene, UnchartedIntervention request, CancellationToken ct)
    {
        if (request.Kind == "feature")
        {
            var entity = scene.Scene.Entities.FirstOrDefault(item => item.Id == request.Target && item.Kind == "feature")
                ?? throw Missing("The scene has no such feature.");
            if (scene.Legacy is not null && entity.Id == LegacyEntity(scene.Legacy, true).Id)
                await WriteAsync(c, tx, "UPDATE fc_location SET active=$3,version=version+1 WHERE campaign=$1 AND id=$2",
                    ct, campaign, request.Place, request.Active);
            else
                await WriteAsync(c, tx, "UPDATE uc_entity SET active=$3 WHERE campaign=$1 AND id=$2", ct, campaign, entity.Id, request.Active);
            return new TurnEffect("changed", $"The GM changed {entity.Name}.", $"The GM changed {entity.Name}.");
        }
        var member = await ReadRpgCharacterAsync(db, c, tx, campaign, request.Actor, ct) ?? throw Missing("The character has not started.");
        TurnEffect effect;
        if (request.Kind == "restore")
        {
            member.Player.Hp = member.Player.MaxHp;
            effect = new TurnEffect("restored", "The GM restored your health.", "The GM restored an explorer's health.");
        }
        else
        {
            var encounter = await ActiveEncounterAsync(c, tx, campaign, request.Actor, ct);
            if (encounter is null || encounter.EntityId != request.Target)
                throw Conflict("The encounter changed. Review the active fight.");
            await PersistEncounterAsync(c, tx, campaign, encounter with { Hp = 0, EngagedActor = null }, ct);
            var rolls = new List<UnchartedRoll>();
            var reward = RewardVictory(member, rolls);
            if (await ReadShowSetupAsync(c,tx,campaign,ct) is null &&
                await GrantAchievementAsync(c, tx, campaign, request.Actor, "first-victory", "Defeated in the Correct Procedure", ct))
                ApplyAchievementReward(member);
            effect = new TurnEffect("victory", $"The GM confirmed your victory. {reward}",
                "The GM confirmed an expedition victory.", Rolls: rolls);
        }
        await SaveRpgCharacterAsync(db, member, request.Place, ct);
        return effect;
    }

    private static async Task<WorldSnapshot> CheckReviewSceneAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        UnchartedIntervention request, CancellationToken ct)
    {
        var scene = await UnchartedSnapshotAsync(c, tx, campaign, request.Actor, ct);
        if (scene.Scene.Place.Id != request.Place || (request.Kind != "victory" && scene.Scene.Version != request.Version))
            throw Conflict("The intervention's scene has changed. Stage a new review.");
        return scene;
    }

    private static async Task RequireUnchartedRunningAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string campaign,
        string actor, CancellationToken ct)
    {
        var paused = await SingleAsync(c, tx, """
            SELECT 'paused' WHERE EXISTS(SELECT 1 FROM uc_gm_control WHERE campaign=$1 AND paused)
            OR EXISTS(SELECT 1 FROM uc_gm_pause WHERE campaign=$1 AND actor=$2)
            """, r => r.GetString(0), ct, campaign, actor);
        if (paused is not null)
            throw new FirstContactException(423, "The GM has paused play. You can still read your scene, sheet, and journal.");
    }

    private static async Task<UnchartedGmControl> GmControlAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string campaign,
        CancellationToken ct) => await SingleAsync(c, tx, """
            SELECT paused,review_victories,directive,rendezvous FROM uc_gm_control WHERE campaign=$1
            """, r => new UnchartedGmControl(r.GetBoolean(0), r.GetBoolean(1), r.GetString(2), r.IsDBNull(3) ? null : r.GetString(3)),
            ct, campaign) ?? new UnchartedGmControl(false, false, "", null);

    private static Task<UnchartedInterventionReview?> GmReviewAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        Guid id, CancellationToken ct) => SingleAsync(c, tx, """
            SELECT intervention,status,author,reviewer FROM uc_gm_intervention WHERE campaign=$1 AND id=$2
            """, ReadGmReview, ct, campaign, id);

    private static async Task<bool> PendingVictoryAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        string actor, CancellationToken ct) => await SingleAsync(c, tx, """
            SELECT 'pending' FROM uc_gm_intervention WHERE campaign=$1 AND status='pending'
            AND intervention->>'kind'='victory' AND intervention->>'actor'=$2 LIMIT 1
            """, reader => reader.GetString(0), ct, campaign, actor) is not null;

    private static UnchartedInterventionReview ReadGmReview(NpgsqlDataReader reader)
        => new(ReadJson<UnchartedIntervention>(reader.GetString(0)), reader.GetString(1), reader.GetString(2),
            reader.IsDBNull(3) ? null : reader.GetString(3));

    private static Task AddGmReviewAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign, string author,
        UnchartedIntervention intervention, CancellationToken ct) => WriteAsync(c, tx, """
            INSERT INTO uc_gm_intervention(campaign,id,author,intervention) VALUES($1,$2,$3,$4::jsonb)
            """, ct, campaign, intervention.Id, author, JsonSerializer.Serialize(intervention, Json));
}
