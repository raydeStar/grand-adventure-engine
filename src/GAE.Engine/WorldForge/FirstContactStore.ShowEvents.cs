using Npgsql;

namespace GAE.Engine.WorldForge;

public sealed partial class FirstContactStore
{
    private sealed record ShowSignal(string Kind, string Subject);
    private sealed record ShowHeadline(string Kind, string Title, string Body, string? AwardKey = null);

    // Each signal names the actual affected entity or place. Rewording the same stunt earns no new interest.
    private static IEnumerable<ShowSignal> ShowSignalsFor(WorldSnapshot before, WorldSnapshot after, WorldIntent intent,
        TurnEffect effect, bool freshProposal)
    {
        var target = MatchEntity(before, intent)?.Id ?? before.Current.Place.Id;
        if (effect.Outcome == "arrived" && effect.FirstVisit && after.Current.Place.Provenance != "campaign")
            yield return new("discovery", after.Current.Place.Id);
        if (effect.Outcome == "changed" && MatchEntity(before, intent) is { } fixture &&
            after.Scene.Entities.Any(e => e.Id == fixture.Id && e.Active != fixture.Active))
            yield return new("mechanism", target);
        if (effect.Outcome == "improvised" || intent.Kind == WorldIntentKind.Free && freshProposal &&
            effect.Outcome is "arrived" or "encounter" && (after.Scene.Version != before.Scene.Version || after.Current.Place.Id != before.Current.Place.Id))
            yield return new("creative", effect.Outcome == "arrived" ? after.Current.Place.Id : target);
        if (effect.Outcome == "improvised" || effect.Outcome == "encounter" &&
            (intent.Kind == WorldIntentKind.PresentClue || before.Edges.Any(edge => edge.Blocked &&
                after.Edges.Any(next => next.Key == edge.Key && !next.Blocked))))
            yield return new("unusual", target);
        if (intent.Kind == WorldIntentKind.Negotiate && effect.Outcome == "encounter" && effect.Check?.Success == true)
            yield return new("social", target);
        if (effect.Outcome is "combat" or "defeated" or "victory" or "retreated") yield return new("danger", target);
        if (effect.Outcome == "victory") yield return new("victory", target);
        if (effect.Check?.Success == false || effect.Outcome == "defeated") yield return new("failure", target);
    }

    // Runs after the receipt insert in its transaction. A rollback removes both the evidence and its consequences.
    private async Task<string[]> ProjectShowEventAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        string actor, ShowSetup setup, RpgCharacter member, UnchartedTurn turn, WorldSnapshot before, WorldSnapshot after,
        WorldIntent intent, TurnEffect effect, bool freshProposal, CancellationToken ct)
    {
        var s = setup.Systems;
        if (!(s.Achievements || s.LootBoxes || s.Sponsors || s.Audience || s.Broadcasts)) return [];
        var headlines = new List<ShowHeadline>();
        var signals = ShowSignalsFor(before, after, intent, effect, freshProposal).Distinct().ToArray();
        var account = await ReadShowAccountAsync(c, tx, campaign, actor, ct);
        var beat = account.Beat + 1;
        var fresh = new List<string>();
        var points = 0;
        foreach (var signal in signals)
        {
            var score = s.Audience ? s.Interests.GetValueOrDefault(signal.Kind) : 0;
            if (await WriteAsync(c, tx, """
                INSERT INTO uc_show_moment(campaign,actor,signal,subject,event_id,beat,points)
                VALUES($1,$2,$3,$4,$5,$6,$7) ON CONFLICT DO NOTHING
                """, ct, campaign, actor, signal.Kind, signal.Subject, turn.ActionId, beat, score) == 0) continue;
            points += score;
            fresh.Add(signal.Kind);
        }
        if (fresh.Count > 0)
        {
            await WriteAsync(c, tx, """
                INSERT INTO uc_show_player(campaign,actor,beat,popularity) VALUES($1,$2,1,$3)
                ON CONFLICT(campaign,actor) DO UPDATE SET beat=uc_show_player.beat+1,popularity=uc_show_player.popularity+$3
                """, ct, campaign, actor, points);
            foreach (var signal in fresh)
            {
                var count = (await ReadAsync(c, tx, "SELECT count(*)::int FROM uc_show_moment WHERE campaign=$1 AND actor=$2 AND signal=$3",
                    r => r.GetInt32(0), ct, campaign, actor, signal)).Single();
                if (s.Achievements)
                    foreach (var m in s.Milestones.Where(m => m.Signal == signal && IsShowMilestone(m, count)))
                    {
                        var key = $"show:{m.Id}:{count}";
                        var title = count == 1 ? m.Title : $"{m.Title} · {count}";
                        if (await WriteAsync(c, tx, """
                            INSERT INTO uc_achievement(campaign,actor,key,name,description,event_id,rule,beat)
                            SELECT $1,$2,$3,$4,$5,$6,$7,$8 WHERE NOT EXISTS
                              (SELECT 1 FROM uc_achievement WHERE campaign=$1 AND actor=$2 AND rule=$7 AND beat>$8-$9)
                            ON CONFLICT DO NOTHING
                            """, ct, campaign, actor, key, title, m.Description, turn.ActionId, m.Id, beat, m.Cooldown) == 0) continue;
                        var paid = await ReserveShowBudgetAsync(c, tx, campaign, actor, m.Gold, s.RewardBudget, ct);
                        if (paid) CreditShowGold(member, m.Gold);
                        headlines.Add(new("achievement", title, m.Description + (paid && m.Gold > 0 ? $" Awarded {m.Gold} gold." : ""), key));
                    }
                if (s.LootBoxes)
                    foreach (var pool in s.Pools.Where(p => p.Signal == signal && count % p.Every == 0))
                        if (await IssueShowBoxAsync(c, tx, campaign, actor, turn.ActionId, pool, member, s.RewardBudget, ct))
                            headlines.Add(new("box", pool.Theme, "A sealed prize is ready to open."));
            }
            if (s.Sponsors)
                headlines.AddRange(await AdvanceShowOffersAsync(c, tx, campaign, actor, setup, member, turn.ActionId, fresh, beat, account.Popularity + points, ct));
            if (s.Audience && points != 0)
                headlines.Add(new("highlight", "Audience reaction", $"{string.Join(", ", fresh)} · {points:+#;-#;0} popularity."));
        }
        if (effect.Reveal is { } reveal && effect.Outcome == "opened")
            headlines.Add(new("reveal", reveal.Theme, DescribePrize(reveal)));
        if (effect.Outcome is "accepted-offer" or "declined-offer" or "checked-in")
            headlines.Add(new(effect.Outcome == "checked-in" ? "check-in" : "offer-decision", "Campaign update", effect.Message));

        var shared = s.Broadcasts && before.Current.Owner.Length == 0 && after.Current.Owner.Length == 0;
        foreach (var h in headlines)
            await AddShowNoticeAsync(c, tx, campaign, actor, actor, turn.ActionId, h, s.AiFlavor && h.Kind is "achievement" or "reveal", ct);
        if (shared)
        {
            var captions = headlines.Select(h => h.Kind).Distinct().Select(kind => kind switch
            {
                "achievement" => "An explorer earned an achievement.",
                "box" => "A prize container was awarded.",
                "reveal" => "An explorer opened a sealed prize.",
                "offer" => "A sponsor extended an invitation.",
                "contract" => "A sponsor agreement reached a decision.",
                "highlight" => "The audience noticed a new moment.",
                _ => null
            }).OfType<string>().ToList();
            var publicSignals = fresh.Select(kind => kind switch
            {
                "creative" => "improvisation",
                "unusual" => "unconventional resolution",
                "social" => "conversation",
                "danger" => "brush with danger",
                "mechanism" => "working mechanism",
                "discovery" => "discovery",
                "victory" => "victory",
                _ => "setback"
            }).ToArray();
            if (publicSignals.Length > 0) captions.Add("On the highlight reel: " + string.Join(", ", publicSignals) + ".");
            if (fresh.Count > 0)
            {
                // Only shared, previously publishable notices contribute to a public recap.
                var publicCount = (await ReadAsync(c, tx, "SELECT count(*)::int FROM uc_show_notice WHERE campaign=$1 AND owner='' AND kind='broadcast'",
                    r => r.GetInt32(0), ct, campaign)).Single();
                if ((publicCount + 1) % s.SummaryEvery == 0)
                {
                    var previous = await ReadAsync(c, tx, """
                        SELECT edition FROM uc_show_notice WHERE campaign=$1 AND owner='' AND kind='broadcast'
                        ORDER BY created DESC,id LIMIT $2
                        """, r => r.IsDBNull(0) ? Array.Empty<string>() : ReadJson<string[]>(r.GetString(0)), ct, campaign, s.SummaryEvery - 1);
                    var recap = previous.SelectMany(x => x).Concat(publicSignals).GroupBy(x => x).OrderByDescending(g => g.Count())
                        .ThenBy(g => g.Key).Take(3).Select(g => $"{g.Key} ×{g.Count()}");
                    captions.Add($"Adventure summary: {publicCount + 1} public highlights recorded. Recent subjects: {string.Join(", ", recap)}.");
                    if (s.Advertisement.Length > 0) captions.Add("Sponsor break: " + s.Advertisement);
                }
            }
            if (captions.Count > 0)
            {
                var body = string.Join(" ", captions);
                await AddShowNoticeAsync(c, tx, campaign, "", actor, turn.ActionId, new("broadcast", s.Announcer, body), false, ct);
                await WriteAsync(c, tx, "UPDATE uc_show_notice SET edition=$4::jsonb WHERE campaign=$1 AND actor=$2 AND event_id=$3 AND owner=''",
                    ct, campaign, actor, turn.ActionId, ShowJson(publicSignals));
                await WriteAsync(c, tx, """
                    INSERT INTO uc_discord_delivery(campaign,actor,event_id,channel,body)
                    SELECT campaign,$2,$3,channel,$4 FROM uc_discord_channel WHERE campaign=$1 ON CONFLICT DO NOTHING
                    """, ct, campaign, actor, turn.ActionId, $"{s.Announcer}: {body}");
            }
        }
        return headlines.Where(h => h.Kind is "achievement" or "box" or "offer" or "contract" or "highlight")
            .Select(h => $"{h.Title}. {h.Body}").ToArray();
    }

    private static bool IsShowMilestone(ShowMilestone m, int count) => m.Thresholds.Contains(count) ||
        m.RepeatEvery > 0 && count > m.Thresholds[^1] && (count - m.Thresholds[^1]) % m.RepeatEvery == 0;

    private static Task<int> AddShowNoticeAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign, string owner,
        string actor, Guid evidence, ShowHeadline h, bool style, CancellationToken ct) => WriteAsync(c, tx, """
            INSERT INTO uc_show_notice(campaign,owner,actor,event_id,kind,title,body,award_key,copy_status)
            VALUES($1,$2,$3,$4,$5,$6,$7,NULLIF($8,''),$9)
            """, ct, campaign, owner, actor, evidence, h.Kind, h.Title, h.Body, h.AwardKey ?? "", style ? "pending" : "fixed");

    private static async Task<bool> ReserveShowBudgetAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign,
        string actor, int cost, int limit, CancellationToken ct) => cost == 0 || await WriteAsync(c, tx, """
            UPDATE uc_show_player SET spent=spent+$3 WHERE campaign=$1 AND actor=$2 AND spent+$3<=$4
            """, ct, campaign, actor, cost, limit) == 1;

    private static void CreditShowGold(RpgCharacter member, int amount)
        => member.Player.Gold = (int)Math.Min(int.MaxValue, (long)member.Player.Gold + amount);
}
