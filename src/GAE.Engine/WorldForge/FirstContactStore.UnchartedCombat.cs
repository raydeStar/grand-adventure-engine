using System.Text.RegularExpressions;
using GAE.Core.Models;
using GAE.Engine.Configuration;
using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private sealed record RpgEncounter(string EntityId, int Hp, int MaxHp, string? EngagedActor);

    private static Task<RpgEncounter?> ActiveEncounterAsync(NpgsqlConnection c, NpgsqlTransaction? tx,
        string campaign, string actor, CancellationToken ct)
        => SingleAsync(c, tx, """
            SELECT entity,hp,max_hp,engaged_actor FROM uc_encounter WHERE campaign=$1 AND engaged_actor=$2 AND hp>0
            """, ReadRpgEncounter, ct, campaign, actor);

    private static RpgEncounter ReadRpgEncounter(NpgsqlDataReader reader)
        => new(reader.GetString(0), reader.GetInt32(1), reader.GetInt32(2), reader.IsDBNull(3) ? null : reader.GetString(3));

    private async Task<TurnEffect?> ResolveRpgActionAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        string actor, WorldSnapshot scene, WorldIntent intent, RpgCharacter member, Guid turnId, CancellationToken ct)
    {
        if (intent.Kind is WorldIntentKind.Look or WorldIntentKind.Inspect)
            return null;
        var player = member.Player;
        var engaged = await ActiveEncounterAsync(c, tx, campaign, actor, ct);
        if (engaged is not null && await PendingVictoryAsync(c, tx, campaign, actor, ct))
            return RpgBlocked("The GM is reviewing the outcome of this fight.");
        if (player.Hp == 0 && intent.Kind != WorldIntentKind.Recover)
            return RpgBlocked("You are down. Use ‘recover’ to get back on your feet.");
        if (engaged is not null && intent.Kind is not (WorldIntentKind.Attack or WorldIntentKind.Use or WorldIntentKind.Flee))
            return RpgBlocked("You’re still under attack. Strike, use a recovery item, or flee.");

        var place = scene.Current.Place.Id;
        switch (intent.Kind)
        {
            case WorldIntentKind.Attack:
                return await ResolveAttackAsync(c, tx, campaign, actor, scene, intent, member, engaged, turnId, ct);
            case WorldIntentKind.Flee:
                if (engaged is null)
                    return RpgBlocked("There’s no fight to flee. Choose a passage to leave.");
                var retreat = scene.Edges.FirstOrDefault(edge => !edge.Blocked && edge.Access == "open" &&
                    edge.TargetId == scene.Position?.PreviousId) ?? scene.Edges.FirstOrDefault(edge => !edge.Blocked &&
                    edge.Access == "open" && edge.Discovered);
                if (retreat is null)
                    return RpgBlocked("You can’t find an open escape route you know.");
                await PersistEncounterAsync(c, tx, campaign, engaged with { EngagedActor = null }, ct);
                await BumpPlaceAsync(c, tx, campaign, place, ct);
                await ArriveUnchartedAsync(c, tx, campaign, actor, retreat.TargetId, place, ct);
                return new TurnEffect("retreated", $"You reach {retreat.TargetName} and break away from the fight.",
                    "An explorer broke away from a fight.");
            case WorldIntentKind.Recover:
                if (player.Hp > 0)
                    return RpgBlocked("You are already on your feet.");
                player.Hp = 1;
                return new TurnEffect("recovered", "You get back on your feet with one point of health.", "An explorer recovered.");
            case WorldIntentKind.Equip:
            case WorldIntentKind.Unequip:
                return ChangeGear(player, intent);
            case WorldIntentKind.Use:
                var result = UseRecoveryItem(player, intent);
                if (engaged is null || result.Outcome != "used")
                    return result;
                var rolls = new List<UnchartedRoll>(result.Rolls ?? []);
                var attacker = scene.Scene.Entities.First(entity => entity.Id == engaged.EntityId);
                var response = EnemyTurn(member, attacker.Name, rolls);
                if (player.Hp == 0)
                    await PersistEncounterAsync(c, tx, campaign, engaged with { EngagedActor = null }, ct);
                return result with { Outcome = player.Hp == 0 ? "defeated" : result.Outcome, Message = result.Message + " " + response, Rolls = rolls };
            default:
                return null;
        }
    }

    private async Task<TurnEffect> ResolveAttackAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        string actor, WorldSnapshot scene, WorldIntent intent, RpgCharacter member, RpgEncounter? engaged, Guid turnId, CancellationToken ct)
    {
        var entity = MatchEntity(scene, intent);
        if (entity is not { Kind: "creature" })
            return RpgBlocked("Choose a nearby creature to fight.");
        if (engaged is not null && engaged.EntityId != entity.Id)
            return RpgBlocked("The creature facing you still has your attention.");
        var existing = await SingleAsync(c, tx, """
            SELECT entity,hp,max_hp,engaged_actor FROM uc_encounter WHERE campaign=$1 AND entity=$2
            """, ReadRpgEncounter, ct, campaign, entity.Id);
        if (existing is { Hp: 0 })
            return RpgBlocked($"{entity.Name} has already been defeated.");
        if (existing?.EngagedActor is not null && existing.EngagedActor != actor)
            return RpgBlocked($"{entity.Name} is already fighting another explorer.");

        var player = member.Player;
        var ruleset = member.Rules.Rules;
        const int opponentHealth = 8;
        var encounter = existing ?? new RpgEncounter(entity.Id, opponentHealth, opponentHealth, actor);
        var weapon = player.Equipment.Weapon;
        var stat = string.IsNullOrEmpty(weapon?.DamageStat) ? ruleset.Combat.MeleeStat : weapon.DamageStat;
        var modifier = player.GetModifier(stat, ruleset.EffectiveBaseline);
        var proficiency = ruleset.Combat.ProficiencyBaseBonus + player.Level / Math.Max(1, ruleset.Combat.ProficiencyScaleLevel);
        var rolls = new List<UnchartedRoll>();
        var damage = AttackDamage(ruleset.Combat, modifier + proficiency, modifier, ruleset.Combat.BaseDefense,
            weapon?.DamageDice ?? "1d4", "Your", rolls);
        var hp = Math.Max(0, encounter.Hp - damage);
        var description = damage == 0 ? $"Your attack misses {entity.Name}." : $"You deal {damage} damage to {entity.Name}.";
        TurnEffect effect;
        if (hp == 0 && (await GmControlAsync(c, tx, campaign, ct)).ReviewVictories)
        {
            var request = new UnchartedIntervention(turnId, "victory", actor, scene.Current.Place.Id,
                scene.Scene.Version, entity.Id, false);
            await PersistEncounterAsync(c, tx, campaign, encounter with { EngagedActor = actor }, ct);
            await AddGmReviewAsync(c, tx, campaign, "game-master", request, ct);
            await BumpPlaceAsync(c, tx, campaign, scene.Current.Place.Id, ct);
            return new TurnEffect("pending-review", "Your blow could end the fight. The outcome awaits the GM's decision.",
                "A fight awaits a GM decision.", Rolls: rolls);
        }
        if (hp == 0)
        {
            var reward = RewardVictory(member, rolls);
            effect = new TurnEffect("victory", $"{description} {entity.Name} falls. {reward}", $"{entity.Name} was defeated.", Rolls: rolls);
        }
        else
        {
            var reply = EnemyTurn(member, entity.Name, rolls);
            effect = new TurnEffect(player.Hp == 0 ? "defeated" : "combat", $"{description} {reply}",
                $"An explorer fought {entity.Name}.", Rolls: rolls);
        }
        await PersistEncounterAsync(c, tx, campaign, encounter with
        {
            Hp = hp, EngagedActor = hp == 0 || player.Hp == 0 ? null : actor
        }, ct);
        await BumpPlaceAsync(c, tx, campaign, scene.Current.Place.Id, ct);
        return effect;
    }

    private string EnemyTurn(RpgCharacter member, string name, List<UnchartedRoll> rolls)
    {
        var player = member.Player;
        var ruleset = member.Rules.Rules;
        var defense = ruleset.Combat.BaseDefense + player.GetModifier("dex", ruleset.EffectiveBaseline) + player.Equipment.TotalArmorValue();
        var damage = AttackDamage(ruleset.Combat, 1, 0, defense, "1d4", "Enemy", rolls);
        player.Hp = Math.Max(0, player.Hp - damage);
        return player.Hp == 0 ? $"{name} strikes for {damage}. You fall unconscious." : damage > 0
            ? $"{name} strikes for {damage}. You have {player.Hp}/{player.MaxHp} health."
            : $"{name} swings and misses.";
    }

    private int AttackDamage(CombatConfig combat, int hitModifier, int damageModifier, int defense, string expression,
        string side, List<UnchartedRoll> log)
    {
        var attack = dice.RollAttack(hitModifier);
        if (attack.IndividualRolls.FirstOrDefault() is > 0 and var face)
        {
            attack.IsFumble = face <= combat.FumbleThreshold;
            attack.IsCritical = face >= combat.CriticalThreshold;
        }
        var tier = ProbabilityEngine.DetermineOutcome(attack, defense);
        var hit = tier is RollOutcome.Hit or RollOutcome.GlancingHit or RollOutcome.CriticalHit;
        log.Add(RecordRoll(attack, defense, hit, side + " attack"));
        if (!hit)
            return 0;
        var damage = dice.RollDamage(expression, damageModifier);
        log.Add(RecordRoll(damage, null, true, side + " damage"));
        var applied = tier switch
        {
            RollOutcome.CriticalHit => damage.Total * Math.Clamp(combat.CriticalMultiplier, 1, 5),
            RollOutcome.GlancingHit => damage.Total / 2,
            _ => damage.Total
        };
        return Math.Max(1, applied);
    }

    private string RewardVictory(RpgCharacter member, List<UnchartedRoll> rolls)
    {
        var player = member.Player;
        var ruleset = member.Rules.Rules;
        var threshold = Math.Max(1, ruleset.Leveling.BaseXpPerLevel);
        var xp = Math.Max(1, threshold / 4);
        player.Xp = (int)Math.Min(int.MaxValue, (long)player.Xp + xp);
        var text = $"You gain {xp} experience.";
        if (player.Level < ruleset.Leveling.MaxLevel && player.Xp >= (long)threshold * player.Level)
        {
            player.Xp -= threshold * player.Level;
            player.Level++;
            text += $" You reach level {player.Level}.";
        }
        var loot = dice.Roll("1d100", "Creature loot");
        var target = 101 - (int)(Math.Clamp(ruleset.Loot.EnemyDropChance, 0, 1) * 100);
        var dropped = loot.Total >= target;
        rolls.Add(RecordRoll(loot, target, dropped));
        if (!dropped)
            return text;
        var reward = member.Rules.Templates.Where(item => item.Rarity.Equals("common", StringComparison.OrdinalIgnoreCase)
            && PermittedItem(item, player) && InventoryItem.IsEquippableType(item.Type) &&
            !player.Inventory.Concat(player.Equipment.AllEquipped()).Any(owned => owned.Name == item.Name))
            .OrderBy(item => item.RequiredLevel).ThenBy(item => item.Value).ThenBy(item => item.Id, StringComparer.Ordinal).FirstOrDefault();
        if (reward is null)
            return text;
        player.Inventory.Add(InstantiateItem(reward));
        return $"{text} You recover {reward.Name}.";
    }

    private static TurnEffect ChangeGear(PlayerCharacter player, WorldIntent intent)
    {
        var equip = intent.Kind == WorldIntentKind.Equip;
        var items = equip ? player.Inventory : player.Equipment.AllEquipped();
        var item = OwnedItem(items, intent);
        if (item is null)
            return RpgBlocked(equip ? "That gear is missing from your inventory." : "You aren’t wearing that gear.");
        if (equip)
        {
            var unit = item.Quantity == 1 ? item : CopyOneItem(item);
            if (item.Level > player.Level || player.Equipment.Equip(unit, out var displaced) is null)
                return RpgBlocked("You can’t equip that item.");
            ConsumeOne(player, item);
            player.Inventory.AddRange(displaced);
        }
        else if (player.Equipment.Unequip(item))
            player.Inventory.Add(item);
        return new TurnEffect(equip ? "equipped" : "unequipped", $"You {(equip ? "equip" : "put away")} {item.Name}.",
            "An explorer adjusted their gear.");
    }

    private TurnEffect UseRecoveryItem(PlayerCharacter player, WorldIntent intent)
    {
        var item = OwnedItem(player.Inventory, intent);
        if (item is not { IsConsumable: true, Effect: not null })
            return RpgBlocked("Choose a consumable you carry.");
        var m = Regex.Match(item.Effect, @"^\s*(?<kind>heals?|restores?|mana)(?:\s*:\s*|\s+)(?<amount>[0-9]+d[0-9]+(?:[+-][0-9]+)?|[0-9]+)\s*(?<resource>hp|mp)?\s*$",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, TimeSpan.FromMilliseconds(100));
        if (!m.Success)
            return RpgBlocked($"{item.Name} has no applicable recovery effect.");
        var mp = m.Groups["resource"].Value.Equals("mp", StringComparison.OrdinalIgnoreCase) ||
            m.Groups["kind"].Value.Equals("mana", StringComparison.OrdinalIgnoreCase);
        var old = mp ? player.Mp : player.Hp;
        var max = mp ? player.MaxMp : player.MaxHp;
        if (old >= max)
            return RpgBlocked($"Your {(mp ? "magic" : "health")} is already full.");
        var roll = dice.Roll(m.Groups["amount"].Value, "Recover resource");
        var restored = Math.Clamp(roll.Total, 0, max - old);
        if (mp) player.Mp += restored;
        else player.Hp += restored;
        ConsumeOne(player, item);
        return new TurnEffect("used", $"You use {item.Name} and recover {restored} {(mp ? "magic" : "health")}.",
            "An explorer used a recovery item.", Rolls: [RecordRoll(roll, null, restored > 0)]);
    }

    private static InventoryItem? OwnedItem(IEnumerable<InventoryItem> items, WorldIntent intent)
        => items.FirstOrDefault(item => item.Quantity > 0 && TargetKey(item.Name) == intent.Key)
            ?? (intent.Key == "potion" ? items.FirstOrDefault(item => item.Quantity > 0 && item.Type == ItemType.Potion) : null);

    private static InventoryItem CopyOneItem(InventoryItem item)
    {
        var unit = ReadJson<InventoryItem>(System.Text.Json.JsonSerializer.Serialize(item, Json));
        unit.Quantity = 1;
        unit.Id = Guid.NewGuid().ToString();
        return unit;
    }

    private static void ConsumeOne(PlayerCharacter player, InventoryItem item)
    {
        if (item.Quantity > 1) item.Quantity--;
        else player.Inventory.Remove(item);
    }

    private static TurnEffect RpgBlocked(string reason) => new("blocked", reason, "An explorer reconsidered their next move.");

    private static UnchartedRoll RecordRoll(DiceRoll roll, int? target, bool success, string? purpose = null)
        => new(purpose ?? roll.Purpose, roll.Expression, roll.IndividualRolls, roll.Modifier, roll.Total, target, success);

    private static Task PersistEncounterAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign, RpgEncounter state,
        CancellationToken ct)
        => WriteAsync(c, tx, """
            INSERT INTO uc_encounter(campaign,entity,hp,max_hp,engaged_actor) VALUES ($1,$2,$3,$4,NULLIF($5,''))
            ON CONFLICT(campaign,entity) DO UPDATE SET hp=excluded.hp,engaged_actor=excluded.engaged_actor
            """, ct, campaign, state.EntityId, state.Hp, state.MaxHp, state.EngagedActor ?? "");
}
