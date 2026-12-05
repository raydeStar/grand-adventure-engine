using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private static async Task<string?> AwardForTurnAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        string actor, RpgCharacter member, WorldSnapshot before, WorldSnapshot after, TurnEffect effect, string? proposedTitle, CancellationToken ct)
    {
        var (key, title) = effect.Outcome switch
        {
            "victory" => ("first-victory", "Defeated in the Correct Procedure"),
            "arrived" when !before.Edges.Any(edge => edge.TargetId == after.Scene.Place.Id)
                => ("first-route", "A Map Is a List of Suspicions"),
            "changed" => ("first-switch", "In Charge of a Small Click"),
            _ => ("", "")
        };
        if (proposedTitle is { } suggestion && Fits(suggestion, 60) &&
            suggestion.All(character => char.IsLetterOrDigit(character) || character is ' ' or '-' or '\''))
            title = suggestion.Trim();
        if (key.Length == 0 || !await GrantAchievementAsync(c, tx, campaign, actor, key, title, ct))
            return null;
        ApplyAchievementReward(member);
        return title;
    }

    private static async Task<bool> GrantAchievementAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign, string actor,
        string key, string title, CancellationToken ct) => await SingleAsync(c, tx, """
            INSERT INTO uc_achievement(campaign,actor,key,name) VALUES($1,$2,$3,$4)
            ON CONFLICT DO NOTHING RETURNING key
            """, reader => reader.GetString(0), ct, campaign, actor, key, title) is not null;

    private static void ApplyAchievementReward(RpgCharacter member)
    {
        var budget = Math.Clamp(member.Rules.Rules.CharacterCreation.StartingGold, 0, 2);
        member.Player.Gold = (int)Math.Min(int.MaxValue, (long)member.Player.Gold + budget);
    }

    private static Task<List<string>> ReadAchievementsAsync(NpgsqlConnection c, string campaign, string actor, CancellationToken ct)
        => ReadAsync(c, null, "SELECT name FROM uc_achievement WHERE campaign=$1 AND actor=$2 ORDER BY awarded,key",
            reader => reader.GetString(0), ct, campaign, actor);
}
