using System.Globalization;
using Npgsql;

namespace GAE.Engine.WorldForge;

/// <summary>Maps an authenticated Discord sender to a dashboard account's campaign membership.</summary>
public sealed record UnchartedDiscordMembership(string Campaign, string Actor);

/// <summary>Contains campaign-approved public text and its configured announcement channel.</summary>
public sealed record UnchartedDiscordAnnouncement(ulong Channel, string Message);

public sealed partial class FirstContactStore
{
    /// <summary>Links a Discord sender to an existing account membership after the GM verifies ownership.</summary>
    public async Task LinkDiscordAsync(string campaign, string actor, ulong discordId, CancellationToken ct)
    {
        if (discordId == 0)
            throw Bad("Enter a Discord user ID.");
        actor = Normalize(actor);
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await using var tx = await c.BeginTransactionAsync(ct);
        await LockCampaignAsync(c, tx, campaign, ct);
        await RequireMemberAsync(c, tx, campaign, actor, ct);
        var id = DiscordId(discordId);
        var assigned = await SingleAsync(c, tx, "SELECT actor FROM uc_discord_member WHERE campaign=$1 AND discord_id=$2",
            r => r.GetString(0), ct, campaign, id);
        if (assigned is not null && assigned != actor)
            throw Conflict("That Discord account already controls a different member in this campaign.");
        await WriteAsync(c, tx, "DELETE FROM uc_discord_member WHERE campaign=$1 AND actor=$2 AND discord_id<>$3", ct, campaign, actor, id);
        await WriteAsync(c, tx, "INSERT INTO uc_discord_member(campaign,actor,discord_id) VALUES($1,$2,$3) ON CONFLICT DO NOTHING",
            ct, campaign, actor, id);
        await tx.CommitAsync(ct);
    }

    /// <summary>Changes the campaign where this sender's future direct messages belong.</summary>
    public async Task<UnchartedDiscordMembership?> SelectDiscordCampaignAsync(ulong sender, ulong message, string campaign,
        CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        var id = DiscordId(sender);
        var actor = await SingleAsync(c, null, "SELECT actor FROM uc_discord_member WHERE campaign=$1 AND discord_id=$2",
            r => r.GetString(0), ct, campaign, id);
        if (actor is null)
            return null;
        var updated = await SingleAsync(c, null, """
            INSERT INTO uc_discord_session(discord_id,campaign,last_message)
            SELECT discord_id,campaign,$3 FROM uc_discord_member WHERE campaign=$1 AND discord_id=$2
            ON CONFLICT(discord_id) DO UPDATE SET campaign=excluded.campaign,last_message=excluded.last_message
            WHERE uc_discord_session.last_message<=excluded.last_message RETURNING campaign
            """, r => r.GetString(0), ct, campaign, id, (decimal)message);
        return updated is null ? null : new UnchartedDiscordMembership(updated, actor);
    }

    /// <summary>Resolves the selected campaign through the current membership instead of trusting text or a cached account.</summary>
    public async Task<UnchartedDiscordMembership?> ResolveDiscordMessageAsync(ulong sender, ulong message, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        var id = DiscordId(sender);
        await WriteAsync(c, null, """
            INSERT INTO uc_discord_request(message_id,discord_id,campaign,actor)
            SELECT $2,m.discord_id,m.campaign,m.actor FROM uc_discord_session s
            JOIN uc_discord_member m USING(campaign,discord_id) WHERE s.discord_id=$1 AND s.last_message<$2
            ON CONFLICT DO NOTHING
            """, ct, id, (decimal)message);
        return await SingleAsync(c, null, """
            SELECT r.campaign,r.actor FROM uc_discord_request r JOIN uc_discord_member m USING(campaign,actor,discord_id)
            WHERE r.discord_id=$1 AND r.message_id=$2
            """, r => new UnchartedDiscordMembership(r.GetString(0), r.GetString(1)), ct, id, (decimal)message);
    }

    /// <summary>Enables or disables a campaign's spoiler-free announcements.</summary>
    public async Task SetDiscordChannelAsync(string campaign, ulong channel, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        await using var tx = await c.BeginTransactionAsync(ct);
        await LockCampaignAsync(c, tx, campaign, ct);
        await WriteAsync(c, tx, "DELETE FROM uc_discord_outbox WHERE campaign=$1 AND channel<>$2", ct, campaign, DiscordId(channel));
        if (channel == 0)
            await WriteAsync(c, tx, "DELETE FROM uc_discord_channel WHERE campaign=$1", ct, campaign);
        else
        {
            var target = DiscordId(channel);
            if (await SingleAsync(c, tx, "SELECT campaign FROM uc_discord_channel WHERE channel=$1 AND campaign<>$2",
                    r => r.GetString(0), ct, target, campaign) is not null)
                throw Conflict("This channel is assigned to another expedition.");
            await WriteAsync(c, tx, """
                INSERT INTO uc_discord_channel(campaign,channel) VALUES($1,$2)
                ON CONFLICT(campaign) DO UPDATE SET channel=excluded.channel
                """, ct, campaign, target);
        }
        await tx.CommitAsync(ct);
    }

    /// <summary>Resolves the durable turn receipt for a provider message retried after its original scene changed.</summary>
    public async Task<UnchartedTurn?> ObservedDiscordTurnAsync(string campaign, string actor, Guid id, string text, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        actor = Normalize(actor);
        await RequireMemberAsync(c, null, campaign, actor, ct);
        var receipt = await UnchartedReceiptAsync(c, null, campaign, actor, id, ct);
        if (receipt is not null && receipt.Request.Text != text)
            throw Conflict("This Discord message already has an action receipt.");
        return receipt?.Request;
    }

    /// <summary>Resolves the original origin preview request on redelivery so the revision is stable.</summary>
    public async Task<UnchartedOriginRequest?> DiscordOriginRequestAsync(string campaign, string actor, Guid? id, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var c = Connection(db);
        actor = Normalize(actor);
        await RequireMemberAsync(c, null, campaign, actor, ct);
        return (await ReadOriginAsync(c, null, campaign, actor, id, ct))?.Request;
    }

    /// <summary>Claims one private reply to an incoming Discord message across concurrent deliveries.</summary>
    public async Task<bool> ClaimDiscordReplyAsync(ulong message, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        return await SingleAsync(Connection(db), null, """
            INSERT INTO uc_discord_reply(message_id) VALUES($1) ON CONFLICT DO NOTHING RETURNING 'claimed'
            """, r => r.GetString(0), ct, (decimal)message) is not null;
    }

    /// <summary>Claims and removes one public event for at-most-once delivery across server processes.</summary>
    public async Task<UnchartedDiscordAnnouncement?> ClaimDiscordAnnouncementAsync(CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        return await SingleAsync(Connection(db), null, """
            WITH next AS (
                SELECT o.campaign,o.actor,o.event_id FROM uc_discord_outbox o JOIN uc_discord_channel ch USING(campaign,channel)
                ORDER BY o.created,o.event_id LIMIT 1 FOR UPDATE OF o SKIP LOCKED)
            DELETE FROM uc_discord_outbox o USING next
            WHERE (o.campaign,o.actor,o.event_id)=(next.campaign,next.actor,next.event_id)
            RETURNING o.channel,o.message
            """, r => new UnchartedDiscordAnnouncement(ulong.Parse(r.GetString(0), CultureInfo.InvariantCulture), r.GetString(1)), ct);
    }

    private static string DiscordId(ulong id) => id.ToString(CultureInfo.InvariantCulture);

    private static Task QueueDiscordAnnouncementAsync(NpgsqlConnection c, NpgsqlTransaction tx, string campaign, string actor,
        UnchartedTurn turn, WorldSnapshot before, WorldSnapshot after, TurnEffect effect, CancellationToken ct)
    {
        if (before.Current.Owner.Length > 0 || after.Current.Owner.Length > 0)
            return Task.CompletedTask;
        var announcement = effect.Outcome switch
        {
            "victory" => "An expedition party won a fight in the shared world.",
            "changed" => "An explorer changed a shared environmental feature.",
            "arrived" when before.Scene.Version < after.Scene.Version || before.Edges.All(edge => edge.TargetId != after.Current.Place.Id)
                => "An explorer discovered a route in the shared world.",
            _ => null
        };
        return announcement is null ? Task.CompletedTask : WriteAsync(c, tx, """
            INSERT INTO uc_discord_outbox(campaign,actor,event_id,channel,message)
            SELECT campaign,$2,$3,channel,$4 FROM uc_discord_channel WHERE campaign=$1
            """, ct, campaign, actor, turn.ActionId, announcement);
    }
}
