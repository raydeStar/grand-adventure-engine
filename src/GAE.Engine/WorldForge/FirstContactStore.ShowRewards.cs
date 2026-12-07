using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private async Task<bool> IssueShowBoxAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        string actor, Guid evidence, ShowPool pool, RpgCharacter member, int limit, CancellationToken ct)
    {
        var remaining = limit - (await ReadShowAccountAsync(c, tx, campaign, actor, ct)).Spent;
        var eligible = new List<(ShowPrize Prize, int Cost)>();
        foreach (var prize in pool.Table)
        {
            var template = member.Rules.Templates.FirstOrDefault(t => t.Id == prize.Item);
            if (prize.Item.Length > 0 && (template is null || !PermittedItem(template, member.Player))) continue;
            var cost = (long)prize.Gold + (template is null ? 0 : Math.Max(1, template.Value));
            if (cost <= remaining) eligible.Add((prize, (int)cost));
        }
        if (eligible.Count == 0) return false;
        var total = eligible.Sum(p => p.Prize.Weight);
        var ticket = eligible.Count == 1 ? 1 : dice.Roll($"1d{total}", "Sealed prize table").Total;
        if (ticket < 1 || ticket > total) throw new InvalidOperationException("The prize roll fell outside its table.");
        foreach (var (prize, cost) in eligible)
        {
            ticket -= prize.Weight;
            if (ticket > 0) continue;
            if (!await ReserveShowBudgetAsync(c, tx, campaign, actor, cost, limit, ct)) return false;
            await WriteAsync(c, tx, """
                INSERT INTO uc_show_box(campaign,actor,event_id,pool,theme,prize) VALUES($1,$2,$3,$4,$5,$6::jsonb)
                """, ct, campaign, actor, evidence, pool.Id, pool.Theme, ShowJson(prize));
            return true;
        }
        throw new InvalidOperationException("No reward matched the validated draw.");
    }

    private static string DescribePrize(ShowReveal reveal)
        => $"{reveal.Rarity} · {string.Join(" and ", new[] { reveal.Item, reveal.Gold > 0 ? $"{reveal.Gold} gold" : null }.OfType<string>())}.";

    private static async Task<TurnEffect> OpenShowBoxAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        string actor, Guid id, Guid receipt, RpgCharacter member, CancellationToken ct)
    {
        var box = await SingleAsync(c, tx, "SELECT theme,prize,reveal FROM uc_show_box WHERE campaign=$1 AND actor=$2 AND id=$3",
            r => new
            {
                Theme = r.GetString(0),
                Prize = ReadJson<ShowPrize>(r.GetString(1)),
                Reveal = r.IsDBNull(2) ? null : ReadJson<ShowReveal>(r.GetString(2))
            }, ct, campaign, actor, id)
            ?? throw Missing("That prize is unavailable.");
        if (box.Reveal is { } already)
            return new("observed", $"Already opened. {DescribePrize(already)}", "An explorer checked their prize receipt.", Reveal: already);
        var template = member.Rules.Templates.FirstOrDefault(t => t.Id == box.Prize.Item);
        if (box.Prize.Item.Length > 0 && (template is null || !PermittedItem(template, member.Player)))
            throw Conflict("The character does not meet the pinned requirements for this prize.");
        if (template is not null) member.Player.Inventory.Add(InstantiateItem(template));
        CreditShowGold(member, box.Prize.Gold);
        var reveal = new ShowReveal(box.Theme, box.Prize.Rarity, template?.Name, box.Prize.Gold, receipt);
        await WriteAsync(c, tx, "UPDATE uc_show_box SET opening=$4,reveal=$5::jsonb WHERE campaign=$1 AND actor=$2 AND id=$3",
            ct, campaign, actor, id, receipt, ShowJson(reveal));
        return new("opened", $"{box.Theme} opens. {DescribePrize(reveal)}", "An explorer opened a prize.", Reveal: reveal);
    }

    private static async Task<List<ShowOffer>> ReadShowOffersAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        string actor, int beat, CancellationToken ct) => await ReadAsync(c, tx, """
            SELECT id,terms,progress,expires,status,sum(standing) OVER(PARTITION BY sponsor)::int FROM uc_show_offer
            WHERE campaign=$1 AND actor=$2 ORDER BY phase DESC,sponsor
            """, r =>
            {
                var p = ReadJson<ShowSponsor>(r.GetString(1));
                return new ShowOffer(r.GetGuid(0), p.Name, p.Personality, p.Challenge, p.Condition, p.Count, r.GetInt32(2),
                    Math.Max(0, r.GetInt32(3) - beat), p.Gold, r.GetString(4), r.GetInt32(5));
            }, ct, campaign, actor);

    private static async Task<List<ShowHeadline>> AdvanceShowOffersAsync(NpgsqlConnection c, NpgsqlTransaction tx,
        string campaign, string actor, ShowSetup setup, RpgCharacter member, Guid evidence, List<string> signals, int beat, int popularity, CancellationToken ct)
    {
        var outcomes = new List<ShowHeadline>();
        var open = await ReadAsync(c, tx, """
            SELECT id,terms,status,expires,progress FROM uc_show_offer
            WHERE campaign=$1 AND actor=$2 AND status IN ('offered','accepted') ORDER BY sponsor
            """, r => new
        {
            Id = r.GetGuid(0),
            Terms = ReadJson<ShowSponsor>(r.GetString(1)),
            Status = r.GetString(2),
            Expires = r.GetInt32(3),
            Progress = r.GetInt32(4)
        }, ct, campaign, actor);
        foreach (var offer in open)
        {
            var terms = offer.Terms;
            var progress = offer.Progress;
            var status = offer.Status;
            var standing = 0;
            if (status == "accepted" && signals.Contains(terms.Condition) && beat <= offer.Expires) progress++;
            if (progress >= terms.Count && status == "accepted")
            {
                status = "fulfilled";
                standing = terms.SuccessStanding;
                CreditShowGold(member, terms.Gold);
            }
            else if (beat >= offer.Expires)
            {
                status = status == "accepted" ? "failed" : "expired";
                if (status == "failed")
                {
                    standing = terms.FailureStanding;
                    await WriteAsync(c, tx, "UPDATE uc_show_player SET spent=spent-$3 WHERE campaign=$1 AND actor=$2",
                        ct, campaign, actor, terms.Gold);
                }
            }
            if (progress == offer.Progress && status == offer.Status) continue;
            await WriteAsync(c, tx, "UPDATE uc_show_offer SET progress=$4,status=$5,standing=$6 WHERE campaign=$1 AND actor=$2 AND id=$3",
                ct, campaign, actor, offer.Id, progress, status, standing);
            if (status != offer.Status)
                outcomes.Add(new("contract", terms.Name, status == "fulfilled" ? $"Agreement fulfilled. Paid {terms.Gold} gold." : $"Agreement {status}."));
        }
        foreach (var patron in setup.Systems.Patrons.Where(p => signals.Contains(p.Interest) &&
            (p.MinimumPopularity == 0 || setup.Systems.Audience && popularity >= p.MinimumPopularity)))
        {
            if (await WriteAsync(c, tx, """
                INSERT INTO uc_show_offer(campaign,actor,event_id,sponsor,phase,terms,expires)
                VALUES($1,$2,$3,$4,$5,$6::jsonb,$7) ON CONFLICT DO NOTHING
                """, ct, campaign, actor, evidence, patron.Id, setup.Phase, ShowJson(patron), beat + patron.Window) > 0)
                outcomes.Add(new("offer", patron.Name, patron.Challenge));
        }
        return outcomes;
    }

    private static async Task<TurnEffect> DecideShowOfferAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        string actor, Guid id, bool accept, int limit, CancellationToken ct)
    {
        var offer = await SingleAsync(c, tx, "SELECT terms,status FROM uc_show_offer WHERE campaign=$1 AND actor=$2 AND id=$3",
            r => new { Terms = ReadJson<ShowSponsor>(r.GetString(0)), Status = r.GetString(1) }, ct, campaign, actor, id)
            ?? throw Missing("That invitation is unavailable.");
        if (offer.Status != "offered") return new("observed", $"This invitation is {offer.Status}.", "An explorer checked an invitation.");
        if (accept && !await ReserveShowBudgetAsync(c, tx, campaign, actor, offer.Terms.Gold, limit, ct))
            return RpgBlocked("The sponsor cannot fund that agreement within the remaining reward budget.");
        var status = accept ? "accepted" : "declined";
        await WriteAsync(c, tx, "UPDATE uc_show_offer SET status=$4 WHERE campaign=$1 AND actor=$2 AND id=$3", ct, campaign, actor, id, status);
        return new(status + "-offer", $"{offer.Terms.Name}: invitation {status}.", "An explorer answered a sponsor.");
    }
}
