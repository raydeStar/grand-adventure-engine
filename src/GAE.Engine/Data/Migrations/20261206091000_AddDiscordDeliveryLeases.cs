using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GAE.Engine.Data.Migrations;

/// <summary>Keeps Discord replies and announcements available until the transport confirms delivery.</summary>
[DbContext(typeof(GaeDbContext))]
[Migration("20261206091000_AddDiscordDeliveryLeases")]
public sealed class AddDiscordDeliveryLeases : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE uc_discord_delivery (
            id uuid PRIMARY KEY DEFAULT gen_random_uuid(),
            source_message numeric(20,0) REFERENCES uc_discord_reply(message_id),
            part integer NOT NULL DEFAULT 0 CHECK(part>=0),
            sender text,
            campaign text, actor text, event_id uuid,
            channel text NOT NULL, body text NOT NULL,
            attempts integer NOT NULL DEFAULT 0 CHECK(attempts>=0),
            next_attempt timestamptz NOT NULL DEFAULT now(),
            lease uuid, lease_until timestamptz, delivered_at timestamptz, provider_message text,
            last_error text, created timestamptz NOT NULL DEFAULT now(),
            UNIQUE(source_message,part), UNIQUE(campaign,actor,event_id),
            FOREIGN KEY(campaign,actor,event_id) REFERENCES uc_event(campaign,actor,id) ON DELETE CASCADE,
            CHECK ((source_message IS NULL AND sender IS NULL AND campaign IS NOT NULL AND actor IS NOT NULL AND event_id IS NOT NULL) OR
                   (source_message IS NOT NULL AND sender IS NOT NULL AND campaign IS NULL AND actor IS NULL AND event_id IS NULL)));
        CREATE INDEX uc_discord_delivery_ready ON uc_discord_delivery(next_attempt,created) WHERE delivered_at IS NULL;
        INSERT INTO uc_discord_delivery(campaign,actor,event_id,channel,body,created)
        SELECT campaign,actor,event_id,channel,message,created FROM uc_discord_outbox;
        DELETE FROM uc_discord_outbox;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        INSERT INTO uc_discord_outbox(campaign,actor,event_id,channel,message,created)
        SELECT campaign,actor,event_id,channel,body,created FROM uc_discord_delivery
        WHERE campaign IS NOT NULL AND delivered_at IS NULL
        ON CONFLICT DO NOTHING;
        DROP TABLE uc_discord_delivery;
        """);
}
