using System.Text.Json;
using GAE.Core.Models;
using GAE.Core.Registry;
using GAE.Engine.Configuration;
using GAE.Engine.Data;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private sealed record RpgRules(string World, string Revision, GameRulesConfig Rules, ItemTemplate[] Templates);
    private sealed record CharacterLink(string Id, string[] Proficiencies);
    private sealed record RpgCharacter(PlayerEntity Row, PlayerCharacter Player, string[] Proficiencies, RpgRules Rules);

    /// <inheritdoc />
    public async Task<UnchartedSheet?> SheetAsync(string campaign, string actor, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var connection = Connection(db);
        actor = Normalize(actor);
        await RequireMemberAsync(connection, null, campaign, actor, ct);
        var character = await ReadRpgCharacterAsync(db, connection, null, campaign, actor, ct);
        return character is null ? null : ProjectRpgSheet(character) with
        {
            Achievements = await ReadAchievementsAsync(connection, campaign, actor, ct)
        };
    }

    /// <inheritdoc />
    public async Task<IReadOnlyList<UnchartedJournalEntry>> JournalAsync(string campaign, string actor, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var connection = Connection(db);
        actor = Normalize(actor);
        await RequireMemberAsync(connection, null, campaign, actor, ct);
        return await ReadAsync(connection, null, """
            SELECT e.created,p.shape->>'name',e.summary
            FROM uc_event e JOIN uc_place p ON (p.campaign,p.id)=(e.campaign,e.place)
            WHERE e.campaign=$1 AND (p.owner=$2 OR (p.owner='' AND EXISTS (
                SELECT 1 FROM uc_discovery d WHERE (d.campaign,d.actor,d.place)=(e.campaign,$2,e.place))))
            ORDER BY e.created DESC,e.id DESC LIMIT 40
            """, r => new UnchartedJournalEntry(r.GetFieldValue<DateTimeOffset>(0), r.GetString(1), r.GetString(2)),
            ct, campaign, actor);
    }

    /// <summary>Lists starting rules available for GM review and reads the campaign's current pin.</summary>
    public async Task<UnchartedRulesetSelection> GetRpgRulesetSelectionAsync(string campaign, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var connection = Connection(db);
        await RequireCampaignAsync(connection, campaign, ct);
        var existing = await ReadRpgRulesAsync(connection, null, campaign, ct);
        var locked = await StartedCharactersAsync(connection, null, campaign, ct);
        var worlds = await db.Worlds.AsNoTracking().Where(world => world.IsActive).OrderBy(world => world.Name).ThenBy(world => world.Id)
            .Select(world => new { world.Id, world.Name, world.Rules }).ToListAsync(ct);
        var choices = worlds.Select(world =>
        {
            var characterCreation = locked && existing is not null && world.Id == existing.World
                ? existing.Rules.CharacterCreation : world.Rules.CharacterCreation;
            return new UnchartedRulesetChoice(world.Id, world.Name, characterCreation.StartingGold, characterCreation.StartingItems);
        }).ToArray();
        return new UnchartedRulesetSelection(existing?.World ?? WorldDefaults.DefaultWorldId, existing?.Revision, locked, choices);
    }

    /// <summary>Pins an existing world's rules and item catalog before characters begin play.</summary>
    public async Task<UnchartedRulesetBinding> BindRpgRulesetAsync(string campaign, string worldId, CancellationToken ct)
    {
        if (!Fits(worldId, 100))
            throw Bad("Choose an existing rules world.");
        await using var db = await OpenAsync(ct);
        var connection = Connection(db);
        await using var tx = await connection.BeginTransactionAsync(ct);
        await LockCampaignAsync(connection, tx, campaign, ct);
        await db.Database.UseTransactionAsync(tx, ct);
        var world = await db.Worlds.AsNoTracking().SingleOrDefaultAsync(item => item.Id == worldId && item.IsActive, ct)
            ?? throw Missing("Unknown active rules world.");
        var snapshot = BuildRpgRules(world.Id, world.Rules);
        var existing = await ReadRpgRulesAsync(connection, tx, campaign, ct);
        if (existing?.Revision == snapshot.Revision)
            return new UnchartedRulesetBinding(existing.World, existing.Revision);
        if (await StartedCharactersAsync(connection, tx, campaign, ct))
            throw Conflict("Characters have already started on this rules revision.");
        await SaveRpgRulesAsync(connection, tx, campaign, snapshot, ct);
        await AdvanceCanonAsync(connection, tx, campaign, ct);
        await tx.CommitAsync(ct);
        return new UnchartedRulesetBinding(snapshot.World, snapshot.Revision);
    }

    private static async Task<bool> StartedCharactersAsync(NpgsqlConnection c, NpgsqlTransaction? tx,
        string campaign, CancellationToken ct) =>
        await SingleAsync(c, tx, "SELECT player_id FROM uc_character WHERE campaign=$1 LIMIT 1",
            reader => reader.GetString(0), ct, campaign) is not null;

    private RpgRules BuildRpgRules(string worldId, GameRulesConfig configuration)
    {
        var templates = registry.Items.GetAll()
            .Where(item => item.WorldIds.Contains(worldId, StringComparer.OrdinalIgnoreCase))
            .OrderBy(item => item.Id, StringComparer.Ordinal)
            .ToArray();
        var revision = WorldForgeIndex.HashText(JsonSerializer.Serialize(new { worldId, configuration, templates }, Json));
        return new RpgRules(worldId, revision, configuration, templates);
    }

    private async Task<RpgRules> GetRpgRulesAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string campaign, CancellationToken ct)
        => await ReadRpgRulesAsync(c, tx, campaign, ct) ?? BuildRpgRules(WorldDefaults.DefaultWorldId, rules);

    private static Task<RpgRules?> ReadRpgRulesAsync(NpgsqlConnection c, NpgsqlTransaction? tx, string campaign, CancellationToken ct)
        => SingleAsync(c, tx, "SELECT world,revision,rules,templates FROM uc_ruleset WHERE campaign=$1",
            r => new RpgRules(r.GetString(0), r.GetString(1), ReadJson<GameRulesConfig>(r.GetString(2)),
                ReadJson<ItemTemplate[]>(r.GetString(3))), ct, campaign);

    private static Task SaveRpgRulesAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign, RpgRules snapshot, CancellationToken ct)
        => WriteAsync(c, tx, """
            INSERT INTO uc_ruleset(campaign,world,revision,rules,templates) VALUES ($1,$2,$3,$4::jsonb,$5::jsonb)
            ON CONFLICT(campaign) DO UPDATE SET world=excluded.world,revision=excluded.revision,
                rules=excluded.rules,templates=excluded.templates
            """, ct, campaign, snapshot.World, snapshot.Revision, JsonSerializer.Serialize(snapshot.Rules, Json),
            JsonSerializer.Serialize(snapshot.Templates, Json));

    private static async Task<RpgCharacter?> ReadRpgCharacterAsync(GaeDbContext db, NpgsqlConnection c, NpgsqlTransaction? tx,
        string campaign, string actor, CancellationToken ct)
    {
        var link = await SingleAsync(c, tx, "SELECT player_id,proficiencies FROM uc_character WHERE campaign=$1 AND actor=$2",
            r => new CharacterLink(r.GetString(0), ReadJson<string[]>(r.GetString(1))), ct, campaign, actor);
        if (link is null)
            return null;
        var player = await db.Players.IgnoreQueryFilters().SingleOrDefaultAsync(row =>
            row.Id == link.Id && row.OwnerId == actor && row.GameMode == GameMode.Uncharted, ct)
            ?? throw Conflict("This campaign character cannot be resolved.");
        var pinned = await ReadRpgRulesAsync(c, tx, campaign, ct) ?? throw Conflict("The character's rules revision is missing.");
        return new RpgCharacter(player, player.ToDomain(), link.Proficiencies, pinned);
    }

    private async Task<RpgCharacter> EnsureRpgCharacterAsync(GaeDbContext db, NpgsqlConnection c, NpgsqlTransaction tx,
        string campaign, string actor, string place, UnchartedOriginDraft? origin, CancellationToken ct)
    {
        var existing = await ReadRpgCharacterAsync(db, c, tx, campaign, actor, ct);
        if (existing is not null)
            return existing;
        var snapshot = await ReadRpgRulesAsync(c, tx, campaign, ct);
        if (snapshot is null)
        {
            snapshot = BuildRpgRules(WorldDefaults.DefaultWorldId, rules);
            await SaveRpgRulesAsync(c, tx, campaign, snapshot, ct);
        }
        var options = snapshot.Rules;
        var attributes = options.CharacterCreation.StandardArray;
        var player = new PlayerCharacter
        {
            Id = "uc-" + WorldId(campaign, actor), OwnerId = actor, Name = origin?.Name ?? actor,
            Backstory = origin?.Background ?? "", CurrentRoomId = place, GameMode = GameMode.Uncharted,
            HomeWorldId = snapshot.World, ActiveWorldId = snapshot.World,
            Gold = Math.Max(0, options.CharacterCreation.StartingGold),
            Level = Math.Clamp(options.CharacterCreation.StartingLevel, 1, Math.Max(1, options.Leveling.MaxLevel)),
            Str = Attribute("str", 0), Dex = Attribute("dex", 1), Con = Attribute("con", 2),
            Int = Attribute("int", 3), Wis = Attribute("wis", 4), Cha = Attribute("cha", 5), Luck = Attribute("luck", 6)
        };
        player.Hp = player.MaxHp = StartingResource(options, "hp", 10, player.GetModifier("con", options.EffectiveBaseline));
        player.Mp = player.MaxMp = StartingResource(options, "mp", 6, player.GetModifier("int", options.EffectiveBaseline));
        var limits = OriginRules(snapshot);
        var allowed = limits.Items;
        var starters = origin is null ? allowed.Take(2) : origin.Possessions.Take(2);
        foreach (var itemName in starters.Where(value => allowed.Contains(value, StringComparer.OrdinalIgnoreCase)))
        {
            var template = PickItemTemplate(snapshot, itemName);
            if (template is not null && PermittedItem(template, player))
                player.Inventory.Add(InstantiateItem(template));
        }
        var proficiencies = (origin?.Proficiencies ?? []).Where(skill =>
            limits.Skills.Contains(skill, StringComparer.OrdinalIgnoreCase)).Take(1).ToArray();
        var row = PlayerEntity.FromDomain(player);
        db.Players.Add(row);
        await db.SaveChangesAsync(ct);
        await WriteAsync(c, tx, """
            INSERT INTO uc_character(campaign,actor,player_id,proficiencies) VALUES ($1,$2,$3,$4::jsonb)
            """, ct, campaign, actor, player.Id, JsonSerializer.Serialize(proficiencies, Json));
        return new RpgCharacter(row, player, proficiencies, snapshot);

        int Attribute(string key, int index)
        {
            var configured = options.Stats.GetValueOrDefault(key);
            var value = index < attributes.Length ? attributes[index] : options.CharacterCreation.FlatValue;
            return configured is null ? Math.Clamp(value, 1, 30) :
                Math.Clamp(value, Math.Max(1, configured.Min), Math.Max(Math.Max(1, configured.Min), configured.Max));
        }
    }

    private static int StartingResource(GameRulesConfig ruleset, string resource, int fallback, int modifier)
    {
        var configured = ruleset.Stats.GetValueOrDefault(resource);
        var lower = resource == "hp" ? 1 : 0;
        var max = Math.Max(lower, configured?.Max ?? 999);
        return Math.Clamp((configured?.Base ?? fallback) + modifier, lower, max);
    }

    private static ItemTemplate? PickItemTemplate(RpgRules snapshot, string name)
        => snapshot.Templates.FirstOrDefault(item =>
               item.Id.Equals(name, StringComparison.OrdinalIgnoreCase) || item.Name.Equals(name, StringComparison.OrdinalIgnoreCase))
           ?? (string.Equals(name, "Potion", StringComparison.OrdinalIgnoreCase)
               ? ItemTemplateSelection.ResolveGenericHealingPotion(snapshot.Templates)
               : null);

    private static bool PermittedItem(ItemTemplate item, PlayerCharacter character)
        => item.RequiredLevel <= character.Level && (item.RequiredClasses.Count == 0 ||
            item.RequiredClasses.Contains(character.Class, StringComparer.OrdinalIgnoreCase));

    private static InventoryItem InstantiateItem(ItemTemplate template)
    {
        var item = template.ToInventoryItem();
        item.Level = template.RequiredLevel;
        return item;
    }

    private static async Task SaveRpgCharacterAsync(GaeDbContext db, RpgCharacter character, string place, CancellationToken ct)
    {
        character.Player.CurrentRoomId = place;
        character.Player.LastActiveAt = DateTimeOffset.UtcNow;
        character.Row.UpdateFrom(character.Player);
        db.Entry(character.Row).Property(row => row.Inventory).IsModified = true;
        db.Entry(character.Row).Property(row => row.Equipment).IsModified = true;
        await db.SaveChangesAsync(ct);
    }

    private static UnchartedSheet ProjectRpgSheet(RpgCharacter member)
    {
        var character = member.Player;
        return new UnchartedSheet(character.Name, character.Backstory, member.Rules.Revision, character.Level,
            character.Xp, character.Gold, character.Hp, character.MaxHp, character.Mp, character.MaxMp,
            character.GetAttributeStats().ToDictionary(pair => pair.Name, pair => pair.Value),
            member.Proficiencies, character.Inventory, character.Equipment.AllEquipped().ToArray());
    }
}
