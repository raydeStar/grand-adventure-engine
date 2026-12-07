using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;
using GAE.Engine.WorldForge;
using Microsoft.Extensions.Logging;

namespace GAE.Discord;

/// <summary>Captures immutable Discord-provided identity and channel facts for private play.</summary>
public sealed record UnchartedDiscordMessage(ulong Id, ulong Sender, ulong Channel, bool IsDirect, string Text);

/// <summary>Separates the Discord gateway from persistence and gameplay so delivery can be tested locally.</summary>
public interface IUnchartedDiscordGateway
{
    /// <summary>Returns the provider receipt for a message, reconciling a prior attempt before resending.</summary>
    Task<ulong> EnsureSentAsync(UnchartedDiscordDelivery delivery, CancellationToken ct);
}

/// <summary>Routes Discord direct messages through the same campaign and character APIs as the dashboard.</summary>
public sealed class UnchartedDiscordDispatcher(FirstContactStore store, IUnchartedGameMaster game,
    ILogger<UnchartedDiscordDispatcher> logger)
{
    private const string Help = "`join <campaign>` chooses a campaign the GM linked to you.\n" +
        "`origin described <idea>`, `origin random`, `origin high-chaos`, `reroll`, `accept <revision>` start a private adventure.\n" +
        "`sheet`, `inventory`, `map`, and `journal` summarize your progress. Speak naturally to act. " +
        "Try `look`, `go through <passage>`, `talk to <name>`, `attack <creature>`, `equip <item>`, or `use <item>`. " +
        "`backstage` shows enabled rewards, agreements and the group checkpoint.";

    private sealed record DiscordResponse(string Text, ShowReveal? Reveal = null)
    {
        public static implicit operator DiscordResponse(string value) => new(value);
    }

    /// <summary>Handles a private message and queues one durable reply per Discord message ID.</summary>
    public async Task<bool> ReceiveAsync(UnchartedDiscordMessage message, IUnchartedDiscordGateway gateway, CancellationToken ct)
    {
        if (!message.IsDirect || message.Sender == 0 || message.Id == 0 || message.Channel == 0)
            return false;
        var text = message.Text.Trim();
        if (text.Length == 0)
            return true;
        if (text.StartsWith("!expedition ", StringComparison.OrdinalIgnoreCase))
            text = text[12..].Trim();
        else if (text.Equals("!expedition", StringComparison.OrdinalIgnoreCase))
            text = "help";

        if (!await store.HasDiscordReplyAsync(message.Id, ct))
        {
            DiscordResponse response;
            try
            {
                response = await RespondAsync(message, text, ct);
            }
            catch (FirstContactException error)
            {
                response = error.Status switch
                {
                    403 or 404 => "That expedition or action is unavailable to this account.",
                    502 => "The next scene is still taking shape. Try your action again in a new message.",
                    _ => error.Message
                };
            }
            await store.QueueDiscordReplyAsync(message.Id, message.Channel, message.Sender, SplitReply(response.Text), ct, response.Reveal);
        }
        await DeliverAsync(gateway, ct);
        return true;
    }

    /// <summary>Delivers due private replies and curated shared events without replaying their commands.</summary>
    public async Task DeliverAsync(IUnchartedDiscordGateway gateway, CancellationToken ct)
    {
        for (var count = 0; count < 20; count++)
        {
            var delivery = await store.LeaseDiscordDeliveryAsync(ct);
            if (delivery is null)
                return;

            ulong receipt;
            using var attempt = CancellationTokenSource.CreateLinkedTokenSource(ct);
            attempt.CancelAfter(TimeSpan.FromSeconds(30));
            try
            {
                receipt = await gateway.EnsureSentAsync(delivery, attempt.Token);
            }
            catch (Exception error) when (!ct.IsCancellationRequested && error is not OutOfMemoryException)
            {
                var errorType = error.GetType().Name;
                await store.RetryDiscordDeliveryAsync(delivery, errorType, ct);
                logger.LogWarning("Discord delivery {Delivery} attempt {Attempt} encountered {ErrorType}; the mailroom will try again.",
                    delivery.Id, delivery.Attempt, errorType);
                continue;
            }
            await store.AcknowledgeDiscordDeliveryAsync(delivery, receipt, ct);
        }
    }

    private async Task<DiscordResponse> RespondAsync(UnchartedDiscordMessage message, string text, CancellationToken ct)
    {
        var parts = text.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var command = parts.FirstOrDefault()?.ToLowerInvariant();
        var arguments = parts.Length == 2 ? parts[1] : "";
        if (command is "help" or null)
            return Help;
        if (command == "join")
        {
            if (arguments.Length is < 1 or > 60)
                return "Use `join <campaign>` with the campaign ID your GM provided.";
            var selected = await store.SelectDiscordCampaignAsync(message.Sender, message.Id, arguments, ct);
            return selected is null ? "That expedition is unavailable to this account." : "Expedition selected. Use `origin` to review your character's start, or `map` to see where you stand.";
        }
        var link = await store.ResolveDiscordMessageAsync(message.Sender, message.Id, ct);
        if (link is null)
            return "Ask the GM to link your Discord account, then use `join <campaign>`.";
        var (campaign, actor) = link;
        switch (command)
        {
            case "origin":
            case "reroll":
            case "accept" when !arguments.StartsWith("offer ",StringComparison.OrdinalIgnoreCase):
                return await RespondToOriginAsync(message.Id, campaign, actor, command, arguments, ct);
            case "backstage":
                return RenderBackstage(await store.GetShowPlayerAsync(campaign,actor,ct));
            case "sheet":
            case "inventory":
                var sheet = await game.SheetAsync(campaign, actor, ct);
                return sheet is null ? "Accept an origin before opening your character sheet." : RenderSheet(sheet, command == "inventory");
            case "map":
                return RenderScene(await game.InspectAsync(campaign, actor, ct));
            case "journal":
                var journal = await game.JournalAsync(campaign, actor, ct);
                return journal.Count == 0 ? "Your journal is empty." : string.Join('\n', journal.Take(12).Select(entry => $"{entry.Place} · {entry.Event}"));
        }

        var origin = await store.GetOriginAsync(campaign, actor, ct);
        if (origin.CanPreview)
            return "Start with `origin described <idea>`, `origin random`, or `origin high-chaos`.";
        var id = ActionId(message.Id);
        var turn = await store.ObservedDiscordTurnAsync(campaign, actor, id, text, ct);
        if (turn is null)
        {
            var scene = await game.InspectAsync(campaign, actor, ct);
            turn = new UnchartedTurn(id, scene.Place.Id, scene.Version, text);
        }
        UnchartedResult result;
        try
        {
            result = await game.PlayAsync(campaign, actor, turn, ct);
        }
        catch (FirstContactException error) when (error.Status == 409)
        {
            var receipt = await store.ObservedDiscordTurnAsync(campaign, actor, id, text, ct);
            if (receipt is null)
                return "The scene changed while you acted. Use `map`, then send the action again if it still fits.";
            result = await game.PlayAsync(campaign, actor, receipt, ct);
        }
        var trace = result.Rolls ?? [];
        return new DiscordResponse(trace.Count == 0 ? result.Message : result.Message + "\n" + string.Join('\n', trace.Select(RenderRoll)),result.Reveal);
    }

    private static string RenderBackstage(ShowPlayerView view)
    {
        if (!view.Enabled) return "This campaign has no optional systems enabled.";
        var lines=new List<string>();
        if (view.Audience) lines.Add($"Popularity {view.Popularity}. " + string.Join(", ",view.Interests.Select(i=>$"{i.Signal} {i.Points:+#;-#;0}")));
        lines.AddRange(view.Achievements.Select(a=>$"{a.Title} · {a.Description}"));
        lines.AddRange(view.Boxes.Where(b=>b.Reveal is null).Select(b=>$"{b.Theme} · `open box {b.Id}`"));
        foreach (var o in view.Offers)
            lines.Add($"{o.Sponsor} · {o.Personality}\n{o.Challenge} ({o.Progress}/{o.Required} {o.Condition}, {o.Gold} gold, {o.RemainingBeats} active beats left). {o.Status}." +
                (o.Status=="offered" ? $" `accept offer {o.Id}` or `decline offer {o.Id}`." : ""));
        if (view.Progress is { } p) lines.Add($"{p.Phase} · tick {p.Tick} · {p.Checkpoint ?? "checkpoint undiscovered"} · {p.Gathered}/{p.RequiredPlayers} ready. Use `check in` at the checkpoint.");
        lines.AddRange(view.Notices.Take(4).Select(n=>$"{n.Title} · {n.Body}"));
        return lines.Count==0 ? "The studio has posted no rewards or agreements yet." : string.Join('\n',lines);
    }

    /// <summary>Renders a private loot receipt as an embed and retains the delivery marker used after a reconnect.</summary>
    public static global::Discord.Embed DeliveryEmbed(UnchartedDiscordDelivery delivery)
    {
        var embed=new global::Discord.EmbedBuilder().WithFooter($"GAE delivery {delivery.Id:N}");
        if (delivery.Sender is not null && delivery.Reveal is { } r)
        {
            embed.WithTitle(r.Theme).WithDescription($"{r.Rarity} prize").AddField("Opening receipt",r.Receipt.ToString());
            if (r.Item is not null) embed.AddField("Inventory",r.Item,true);
            if (r.Gold>0) embed.AddField("Gold",r.Gold,true);
        }
        return embed.Build();
    }

    private async Task<string> RespondToOriginAsync(ulong messageId, string campaign, string actor, string command,
        string arguments, CancellationToken ct)
    {
        if (command == "accept")
        {
            if (!int.TryParse(arguments, out var revision) || revision < 1)
                return "Use `accept <revision>` with the number on your preview.";
            var accepted = await store.AcceptOriginAsync(campaign, actor, revision, ct);
            return $"{accepted.Draft.Name}, your adventure begins.\n" + RenderScene(await game.InspectAsync(campaign, actor, ct));
        }

        var state = await store.GetOriginAsync(campaign, actor, ct);
        if (command == "origin" && arguments.Length == 0)
            return state.Origin is null ? "Start with `origin described <idea>`, `origin random`, or `origin high-chaos`." : RenderOrigin(state.Origin);

        var id = ActionId(messageId);
        var request = await store.DiscordOriginRequestAsync(campaign, actor, id, ct);
        if (request is null)
        {
            var split = arguments.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            var previous = command == "reroll" ? await store.DiscordOriginRequestAsync(campaign, actor, null, ct) : null;
            var mode = command == "reroll" ? previous?.Mode ?? "random" : split.FirstOrDefault()?.ToLowerInvariant();
            var description = split.Length > 1 ? split[1] : "";
            if (previous is not null)
                description = previous.Description;
            request = new UnchartedOriginRequest(id, state.Origin?.Revision ?? 0, mode ?? "", description);
        }
        try
        {
            return RenderOrigin(await store.PreviewOriginAsync(campaign, actor, request, ct));
        }
        catch (FirstContactException error) when (error.Status == 409)
        {
            var receipt = await store.DiscordOriginRequestAsync(campaign, actor, id, ct);
            if (receipt is null)
                throw;
            return RenderOrigin(await store.PreviewOriginAsync(campaign, actor, receipt, ct));
        }
    }

    private static Guid ActionId(ulong message)
    {
        Span<byte> id = stackalloc byte[8];
        BinaryPrimitives.WriteUInt64BigEndian(id, message);
        return new Guid(SHA256.HashData(id).AsSpan(0, 16));
    }

    private static string RenderOrigin(UnchartedOrigin origin)
    {
        var draft = origin.Draft;
        return $"{draft.Name} · origin {origin.Revision}\n{draft.Background}\n{draft.StartingPlace}: {draft.Circumstances}\n" +
            $"Possessions: {RenderList(draft.Possessions)}\nProficiencies: {RenderList(draft.Proficiencies)}\n{draft.Hook}\n" +
            (origin.Accepted ? "Origin accepted." : $"Use `accept {origin.Revision}`, `reroll`, or describe a revised origin.");
    }

    private static string RenderSheet(UnchartedSheet sheet, bool inventory)
    {
        var items = $"Carried: {RenderList(sheet.Inventory.GroupBy(item => item.Name).Select(group => $"{group.Key} ×{group.Sum(item => item.Quantity)}"))}\n" +
            $"Equipped: {RenderList(sheet.Equipped.Select(item => item.Name).Distinct())}";
        return inventory ? items : $"{sheet.Name} · level {sheet.Level} · XP {sheet.Xp}\n" +
            $"Health {sheet.Hp}/{sheet.MaxHp} · Magic {sheet.Mp}/{sheet.MaxMp} · Gold {sheet.Gold}\n" +
            $"{string.Join(" · ", sheet.Attributes.Select(stat => $"{stat.Key.ToUpperInvariant()} {stat.Value}"))}\n" +
            $"Proficiencies: {RenderList(sheet.Proficiencies)}\n" + items;
    }

    private static string RenderScene(UnchartedScene scene)
        => $"{scene.Place.Name}\n{scene.Place.Description}\n" +
            $"Nearby: {RenderList(scene.Entities.GroupBy(entity => entity.Name).Select(group => group.Key + (group.First().Hp == 0 ? " (defeated)" : "")))}\n" +
            $"Passages: {RenderList(scene.Passages.Select(RenderPassage))}" +
            (scene.Agendas is { Count: > 0 } agendas ? "\n" + string.Join('\n', agendas.Select(agenda => agenda.Stage == "resolved"
                ? $"Completed · {agenda.Npc} requested activation of {agenda.Fixture}."
                : $"{(agenda.Stage == "urgent" ? "Urgent" : "Open")} · {agenda.Npc}: {agenda.Goal} Try `activate {agenda.Fixture}`.")) : "") +
            (scene.FollowUps is { Count: > 0 } clues ? "\n" + string.Join('\n', clues.Select(RenderFollowUp)) : "") +
            (scene.NearbyPlayers is { Count: > 0 } actors ? $"\nFellow explorers: {RenderList(actors.GroupBy(name => name).Select(group =>
                group.Count() == 1 ? group.Key : $"{group.Key} ×{group.Count()}"))}" : "") +
            (scene.Rendezvous is { } rendezvous ? $"\nGM rendezvous: {rendezvous.Name}" : "");

    private static string RenderPassage(UnchartedPassage passage) => (passage.Blocked, passage.GateKind) switch
    {
        (false, _) => passage.Name,
        (true, "feature") => $"{passage.Name} (closed, activate {passage.Gatekeeper})",
        (true, "npc") => $"{passage.Name} (closed, negotiate with {passage.Gatekeeper} about opening {passage.Name})",
        (true, "creature") => $"{passage.Name} (blocked by {passage.Gatekeeper})",
        _ => passage.Name + " (closed)"
    };

    private static string RenderFollowUp(UnchartedFollowUp clue) => (clue.Here, clue.NextPassage) switch
    {
        (true, _) => $"{clue.Artifact} · try `{clue.Command}`.",
        (false, { } passage) => $"{clue.Artifact} · {clue.Resident} in {clue.Place}. Try `go {passage}`.",
        _ => $"{clue.Artifact} · {clue.Resident} in {clue.Place}."
    };

    private static string RenderRoll(UnchartedRoll roll)
        => $"{roll.Purpose}: [{string.Join(", ", roll.Dice)}] {roll.Modifier:+#;-#;+0} = {roll.Total}" +
            (roll.Target is { } target ? $" against {target}" : "");

    private static string RenderList(IEnumerable<string> values) => string.Join(", ", values.DefaultIfEmpty("—"));

    private static string[] SplitReply(string text)
    {
        var parts = new List<string>();
        var chunk = new StringBuilder();
        foreach (var rune in text.EnumerateRunes())
        {
            if (chunk.Length + rune.Utf16SequenceLength > 1900)
            {
                parts.Add(chunk.ToString());
                chunk.Clear();
            }
            chunk.Append(rune.ToString());
        }
        if (chunk.Length > 0)
            parts.Add(chunk.ToString());
        return parts.ToArray();
    }
}
