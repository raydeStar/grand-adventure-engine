using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GAE.Engine.Data.Migrations;

/// <summary>Adds campaign geography, materialized entities, and player discovery without changing authored worlds.</summary>
[DbContext(typeof(GaeDbContext))]
[Migration("20261205210000_AddUnchartedWorld")]
public sealed class AddUnchartedWorld : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE uc_profile (
            campaign text PRIMARY KEY REFERENCES fc_campaign(id), profile jsonb NOT NULL);
        CREATE TABLE uc_gm_fact (
            campaign text REFERENCES fc_campaign(id), id text, subject text NOT NULL, predicate text NOT NULL,
            value text NOT NULL, PRIMARY KEY (campaign, id));
        CREATE TABLE uc_place (
            campaign text REFERENCES fc_campaign(id), id text, parent text,
            owner text NOT NULL DEFAULT '', name_key text NOT NULL, shape jsonb NOT NULL,
            version int NOT NULL DEFAULT 1 CHECK (version > 0), PRIMARY KEY (campaign, id),
            FOREIGN KEY (campaign, parent) REFERENCES uc_place(campaign, id),
            CHECK (parent IS NULL OR parent <> id));
        CREATE UNIQUE INDEX uc_place_siblings ON uc_place (campaign, coalesce(parent, ''), owner, name_key);
        CREATE TABLE uc_entity (
            campaign text, id text, place text NOT NULL, name_key text NOT NULL, shape jsonb NOT NULL,
            active boolean NOT NULL DEFAULT false, PRIMARY KEY (campaign, id), UNIQUE (campaign, place, name_key),
            FOREIGN KEY (campaign, place) REFERENCES uc_place(campaign, id));
        CREATE TABLE uc_edge (
            campaign text, origin text, name_key text, label text NOT NULL,
            target text NOT NULL, access text NOT NULL CHECK (access IN ('open','climb','control')),
            control_id text, PRIMARY KEY (campaign, origin, name_key),
            FOREIGN KEY (campaign, origin) REFERENCES uc_place(campaign, id),
            FOREIGN KEY (campaign, target) REFERENCES uc_place(campaign, id),
            FOREIGN KEY (campaign, control_id) REFERENCES uc_entity(campaign, id),
            CHECK (origin <> target), CHECK ((access = 'control') = (control_id IS NOT NULL)));
        CREATE INDEX uc_edge_target ON uc_edge (campaign, target);
        CREATE TABLE uc_position (
            campaign text, actor text, place text NOT NULL, previous text,
            PRIMARY KEY (campaign, actor),
            FOREIGN KEY (campaign, actor) REFERENCES fc_member(campaign, actor),
            FOREIGN KEY (campaign, place) REFERENCES uc_place(campaign, id),
            FOREIGN KEY (campaign, previous) REFERENCES uc_place(campaign, id));
        CREATE TABLE uc_discovery (
            campaign text, actor text, place text, discovered timestamptz NOT NULL DEFAULT now(),
            PRIMARY KEY (campaign, actor, place),
            FOREIGN KEY (campaign, actor) REFERENCES fc_member(campaign, actor),
            FOREIGN KEY (campaign, place) REFERENCES uc_place(campaign, id));
        CREATE TABLE uc_event (
            campaign text, actor text, id uuid, place text NOT NULL, request jsonb NOT NULL, result jsonb NOT NULL,
            summary text NOT NULL, created timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY (campaign, actor, id),
            FOREIGN KEY (campaign, actor) REFERENCES fc_member(campaign, actor),
            FOREIGN KEY (campaign, place) REFERENCES uc_place(campaign, id));
        CREATE INDEX uc_event_scene ON uc_event (campaign, place, created DESC);
        CREATE TABLE uc_probe (
            campaign text, place text, intent text, outcome text NOT NULL, message text NOT NULL,
            PRIMARY KEY (campaign, place, intent),
            FOREIGN KEY (campaign, place) REFERENCES uc_place(campaign, id));
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE uc_probe, uc_event, uc_discovery, uc_position, uc_edge, uc_entity, uc_place, uc_gm_fact, uc_profile;
        """);
}
