using System.Globalization;

namespace GAE.Engine.WorldForge;

/// <summary>Identifies one leased message chunk and the intended Discord destination.</summary>
public sealed record UnchartedDiscordDelivery(Guid Id, Guid Lease, ulong Channel, ulong? Sender, string Body, int Attempt, ShowReveal? Reveal = null);

public sealed partial class FirstContactStore
{
    /// <summary>Detects already-materialized replies before running the incoming command again.</summary>
    public async Task<bool> HasDiscordReplyAsync(ulong message, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        return await SingleAsync(Connection(db), null, "SELECT 'queued' FROM uc_discord_reply WHERE message_id=$1",
            r => r.GetString(0), ct, (decimal)message) is not null;
    }

    /// <summary>Persists the reply receipt and its ordered chunks in one database statement.</summary>
    public async Task QueueDiscordReplyAsync(ulong message, ulong channel, ulong sender, string[] parts, CancellationToken ct, ShowReveal? reveal = null)
    {
        await using var db = await OpenAsync(ct);
        await WriteAsync(Connection(db), null, """
            WITH receipt AS (
                INSERT INTO uc_discord_reply(message_id) VALUES($1)
                ON CONFLICT DO NOTHING RETURNING message_id)
            INSERT INTO uc_discord_delivery(source_message,part,channel,sender,body,reveal)
            SELECT receipt.message_id,(chunks.ordinality-1)::integer,$2,$3,chunks.body,
                CASE WHEN chunks.ordinality=1 THEN NULLIF($5,'')::jsonb END
            FROM receipt CROSS JOIN unnest($4::text[]) WITH ORDINALITY AS chunks(body,ordinality)
            """, ct, (decimal)message, DiscordId(channel), DiscordId(sender), parts, reveal is null ? "" : ShowJson(reveal));
    }

    /// <summary>Leases one due notification and fences concurrent delivery without deleting the message.</summary>
    public async Task<UnchartedDiscordDelivery?> LeaseDiscordDeliveryAsync(CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        var lease = Guid.NewGuid();
        return await SingleAsync(Connection(db), null, """
            WITH ready AS (
                SELECT d.id FROM uc_discord_delivery d
                WHERE d.delivered_at IS NULL AND d.next_attempt<=clock_timestamp()
                AND (d.lease_until IS NULL OR d.lease_until<=clock_timestamp())
                AND (d.campaign IS NULL OR EXISTS (
                    SELECT 1 FROM uc_discord_channel ch LEFT JOIN uc_show_setup s USING(campaign)
                    WHERE (ch.campaign,ch.channel)=(d.campaign,d.channel)
                      AND COALESCE((s.settings->>'broadcasts')::boolean,true)))
                AND (d.source_message IS NULL OR NOT EXISTS (
                    SELECT 1 FROM uc_discord_delivery earlier WHERE earlier.source_message=d.source_message
                    AND earlier.part<d.part AND earlier.delivered_at IS NULL))
                ORDER BY d.next_attempt,d.created,d.part,d.id LIMIT 1 FOR UPDATE SKIP LOCKED)
            UPDATE uc_discord_delivery d SET lease=$1,lease_until=clock_timestamp()+interval '2 minutes',attempts=attempts+1
            FROM ready WHERE d.id=ready.id
            RETURNING d.id,d.channel,d.sender,d.body,d.attempts,d.reveal
            """, r => new UnchartedDiscordDelivery(r.GetGuid(0), lease, ulong.Parse(r.GetString(1), CultureInfo.InvariantCulture),
                r.IsDBNull(2) ? null : ulong.Parse(r.GetString(2), CultureInfo.InvariantCulture), r.GetString(3), r.GetInt32(4),
                r.IsDBNull(5) ? null : ReadJson<ShowReveal>(r.GetString(5))), ct, lease);
    }

    /// <summary>Confirms the provider receipt and discards the stored copy of the sent body.</summary>
    public async Task AcknowledgeDiscordDeliveryAsync(UnchartedDiscordDelivery delivery, ulong providerMessage, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        await WriteAsync(Connection(db), null, """
            UPDATE uc_discord_delivery SET delivered_at=clock_timestamp(),provider_message=$3,
                lease=NULL,lease_until=NULL,last_error=NULL,body='',reveal=NULL
            WHERE id=$1 AND lease=$2
            """, ct, delivery.Id, delivery.Lease, DiscordId(providerMessage));
    }

    /// <summary>Releases a failed delivery for bounded exponential backoff under the same delivery ID.</summary>
    public async Task RetryDiscordDeliveryAsync(UnchartedDiscordDelivery delivery, string errorType, CancellationToken ct)
    {
        await using var db = await OpenAsync(ct);
        await WriteAsync(Connection(db), null, """
            UPDATE uc_discord_delivery SET lease=NULL,lease_until=NULL,last_error=$3,
                next_attempt=clock_timestamp()+make_interval(secs=>LEAST(900, 3*(1<<LEAST(attempts-1,9))))
            WHERE id=$1 AND lease=$2
            """, ct, delivery.Id, delivery.Lease, errorType);
    }
}
