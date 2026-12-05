using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GAE.Engine.Data.Migrations;

/// <summary>Persists verified Discord membership, DM campaign selection and shared-event deliveries.</summary>
[DbContext(typeof(GaeDbContext))]
[Migration("20261205220100_AddUnchartedDiscord")]
public sealed class AddUnchartedDiscord : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE uc_discord_member (
            campaign text, actor text, discord_id text NOT NULL,
            PRIMARY KEY(campaign, discord_id), UNIQUE(campaign, actor),
            FOREIGN KEY(campaign, actor) REFERENCES fc_member(campaign, actor) ON DELETE CASCADE);
        CREATE TABLE uc_discord_session (
            discord_id text PRIMARY KEY, campaign text NOT NULL, last_message numeric(20,0) NOT NULL,
            FOREIGN KEY(campaign, discord_id) REFERENCES uc_discord_member(campaign, discord_id) ON DELETE CASCADE);
        CREATE TABLE uc_discord_channel (
            campaign text PRIMARY KEY REFERENCES fc_campaign(id), channel text NOT NULL UNIQUE);
        CREATE TABLE uc_discord_request (
            message_id numeric(20,0) PRIMARY KEY, discord_id text NOT NULL, campaign text NOT NULL, actor text NOT NULL);
        CREATE TABLE uc_discord_reply (message_id numeric(20,0) PRIMARY KEY, created timestamptz NOT NULL DEFAULT now());
        CREATE TABLE uc_discord_outbox (
            campaign text, actor text, event_id uuid, channel text NOT NULL, message text NOT NULL,
            created timestamptz NOT NULL DEFAULT now(), PRIMARY KEY(campaign, actor, event_id),
            FOREIGN KEY(campaign, actor, event_id) REFERENCES uc_event(campaign, actor, id) ON DELETE CASCADE);
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE uc_discord_outbox, uc_discord_reply, uc_discord_request, uc_discord_channel, uc_discord_session, uc_discord_member;
        """);
}
