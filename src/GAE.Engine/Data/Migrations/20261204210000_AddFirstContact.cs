using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GAE.Engine.Data.Migrations;

/// <summary>Creates isolated campaign and evidence tables for the experimental First Contact route.</summary>
[DbContext(typeof(GaeDbContext))]
[Migration("20261204210000_AddFirstContact")]
public sealed class AddFirstContact : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE fc_campaign (
            id text PRIMARY KEY, name text NOT NULL, voice text NOT NULL, canon_epoch bigint NOT NULL DEFAULT 0);
        CREATE TABLE fc_member (
            campaign text REFERENCES fc_campaign(id), actor text, location text NOT NULL DEFAULT '',
            PRIMARY KEY (campaign, actor));
        CREATE TABLE fc_source (
            campaign text REFERENCES fc_campaign(id), id text, latest int NOT NULL, published int NOT NULL DEFAULT 0,
            PRIMARY KEY (campaign, id));
        CREATE TABLE fc_revision (
            campaign text, source text, number int, hash text NOT NULL, body text NOT NULL,
            format text NOT NULL, visibility text NOT NULL CHECK (visibility IN ('public','restricted','gm')),
            compiler text NOT NULL, PRIMARY KEY (campaign, source, number),
            FOREIGN KEY (campaign, source) REFERENCES fc_source(campaign, id));
        CREATE TABLE fc_segment (
            campaign text, source text, revision int, start_offset int, body text NOT NULL, claims jsonb NOT NULL,
            PRIMARY KEY (campaign, source, revision, start_offset),
            FOREIGN KEY (campaign, source, revision) REFERENCES fc_revision(campaign, source, number));
        CREATE TABLE fc_grant (
            campaign text, source text, kind text CHECK (kind IN ('player','npc')), subject text,
            PRIMARY KEY (campaign, source, kind, subject),
            FOREIGN KEY (campaign, source) REFERENCES fc_source(campaign, id));
        CREATE TABLE fc_location (
            campaign text REFERENCES fc_campaign(id), id text, scene jsonb NOT NULL,
            version int NOT NULL DEFAULT 1, active boolean NOT NULL DEFAULT false,
            PRIMARY KEY (campaign, id));
        CREATE TABLE fc_action (
            campaign text, actor text, id uuid, location text NOT NULL, object_id text NOT NULL,
            expected int NOT NULL, active boolean NOT NULL, version int NOT NULL,
            PRIMARY KEY (campaign, actor, id),
            FOREIGN KEY (campaign, actor) REFERENCES fc_member(campaign, actor),
            FOREIGN KEY (campaign, location) REFERENCES fc_location(campaign, id));
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE fc_action, fc_location, fc_grant, fc_segment, fc_revision, fc_source, fc_member, fc_campaign;
        """);
}
