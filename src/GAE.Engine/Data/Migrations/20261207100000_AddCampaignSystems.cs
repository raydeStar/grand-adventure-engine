using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GAE.Engine.Data.Migrations;

/// <summary>Stores optional campaign policies and their consequences alongside the events that earned them.</summary>
[DbContext(typeof(GaeDbContext))]
[Migration("20261207100000_AddCampaignSystems")]
public sealed class AddCampaignSystems : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE uc_show_setup (
            campaign text PRIMARY KEY REFERENCES fc_campaign(id), revision integer NOT NULL,
            settings jsonb NOT NULL, phase integer NOT NULL DEFAULT 0, tick integer NOT NULL DEFAULT 0);
        CREATE TABLE uc_show_player (
            campaign text, actor text, beat integer NOT NULL DEFAULT 0, popularity integer NOT NULL DEFAULT 0,
            spent integer NOT NULL DEFAULT 0 CHECK(spent>=0), PRIMARY KEY(campaign,actor),
            FOREIGN KEY(campaign,actor) REFERENCES fc_member(campaign,actor));
        CREATE TABLE uc_show_moment (
            campaign text, actor text, signal text, subject text, event_id uuid NOT NULL, beat integer NOT NULL,
            points integer NOT NULL DEFAULT 0, PRIMARY KEY(campaign,actor,signal,subject),
            FOREIGN KEY(campaign,actor,event_id) REFERENCES uc_event(campaign,actor,id));
        ALTER TABLE uc_achievement ADD COLUMN event_id uuid, ADD COLUMN description text NOT NULL DEFAULT '',
            ADD COLUMN rule text, ADD COLUMN beat integer,
            ADD FOREIGN KEY(campaign,actor,event_id) REFERENCES uc_event(campaign,actor,id);
        CREATE TABLE uc_show_box (
            campaign text, actor text, id uuid DEFAULT gen_random_uuid(), event_id uuid NOT NULL, pool text NOT NULL,
            theme text NOT NULL, prize jsonb NOT NULL, opening uuid, reveal jsonb,
            PRIMARY KEY(campaign,actor,id), UNIQUE(campaign,actor,event_id,pool),
            FOREIGN KEY(campaign,actor,event_id) REFERENCES uc_event(campaign,actor,id),
            FOREIGN KEY(campaign,actor,opening) REFERENCES uc_event(campaign,actor,id) DEFERRABLE INITIALLY DEFERRED);
        CREATE TABLE uc_show_offer (
            campaign text, actor text, id uuid DEFAULT gen_random_uuid(), event_id uuid NOT NULL, sponsor text NOT NULL,
            phase integer NOT NULL, terms jsonb NOT NULL, status text NOT NULL DEFAULT 'offered',
            expires integer NOT NULL, progress integer NOT NULL DEFAULT 0, standing integer NOT NULL DEFAULT 0,
            PRIMARY KEY(campaign,actor,id), UNIQUE(campaign,actor,sponsor,phase),
            FOREIGN KEY(campaign,actor,event_id) REFERENCES uc_event(campaign,actor,id),
            CHECK(status IN ('offered','accepted','declined','fulfilled','failed','expired')));
        CREATE TABLE uc_show_checkin (
            campaign text, actor text, phase integer, place text, event_id uuid NOT NULL,
            PRIMARY KEY(campaign,actor,phase,place),
            FOREIGN KEY(campaign,actor,event_id) REFERENCES uc_event(campaign,actor,id) DEFERRABLE INITIALLY DEFERRED);
        CREATE TABLE uc_show_clock (
            campaign text REFERENCES fc_campaign(id), id uuid, request jsonb NOT NULL, result jsonb NOT NULL,
            PRIMARY KEY(campaign,id));
        CREATE TABLE uc_show_notice (
            id uuid PRIMARY KEY DEFAULT gen_random_uuid(), campaign text NOT NULL, owner text NOT NULL,
            actor text, event_id uuid, clock_id uuid, kind text NOT NULL, title text NOT NULL, body text NOT NULL,
            award_key text, edition jsonb, copy_status text NOT NULL DEFAULT 'fixed', lease uuid, lease_until timestamptz,
            attempts integer NOT NULL DEFAULT 0, created timestamptz NOT NULL DEFAULT clock_timestamp(),
            FOREIGN KEY(campaign,actor,event_id) REFERENCES uc_event(campaign,actor,id),
            FOREIGN KEY(campaign,clock_id) REFERENCES uc_show_clock(campaign,id),
            CHECK((actor IS NOT NULL AND event_id IS NOT NULL AND clock_id IS NULL) OR
                  (actor IS NULL AND event_id IS NULL AND clock_id IS NOT NULL)));
        CREATE INDEX uc_show_notice_feed ON uc_show_notice(campaign,owner,created DESC);
        CREATE INDEX uc_show_notice_copy ON uc_show_notice(created) WHERE copy_status='pending';
        ALTER TABLE uc_discord_delivery ADD COLUMN show_clock uuid, ADD COLUMN reveal jsonb,
            ADD FOREIGN KEY(campaign,show_clock) REFERENCES uc_show_clock(campaign,id),
            ADD UNIQUE(campaign,show_clock), DROP CONSTRAINT uc_discord_delivery_check,
            ADD CHECK ((source_message IS NULL AND sender IS NULL AND campaign IS NOT NULL AND
                      ((actor IS NOT NULL AND event_id IS NOT NULL AND show_clock IS NULL) OR
                       (actor IS NULL AND event_id IS NULL AND show_clock IS NOT NULL))) OR
                      (source_message IS NOT NULL AND sender IS NOT NULL AND campaign IS NULL AND
                       actor IS NULL AND event_id IS NULL AND show_clock IS NULL));
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DELETE FROM uc_discord_delivery WHERE show_clock IS NOT NULL;
        ALTER TABLE uc_discord_delivery DROP COLUMN show_clock, DROP COLUMN reveal,
            ADD CHECK ((source_message IS NULL AND sender IS NULL AND campaign IS NOT NULL AND actor IS NOT NULL AND event_id IS NOT NULL)
                   OR (source_message IS NOT NULL AND sender IS NOT NULL AND campaign IS NULL AND actor IS NULL AND event_id IS NULL));
        ALTER TABLE uc_achievement DROP COLUMN event_id, DROP COLUMN description, DROP COLUMN rule, DROP COLUMN beat;
        DROP TABLE uc_show_notice,uc_show_clock,uc_show_checkin,uc_show_offer,uc_show_box,uc_show_moment,uc_show_player,uc_show_setup;
        """);
}
