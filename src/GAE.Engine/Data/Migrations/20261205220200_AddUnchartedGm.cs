using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GAE.Engine.Data.Migrations;

/// <summary>Stores human GM handoff, review decisions, and consumed achievement eligibility.</summary>
[DbContext(typeof(GaeDbContext))]
[Migration("20261205220200_AddUnchartedGm")]
public sealed class AddUnchartedGm : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE uc_gm_control (
            campaign text PRIMARY KEY REFERENCES fc_campaign(id), paused boolean NOT NULL DEFAULT false,
            review_victories boolean NOT NULL DEFAULT false, directive text NOT NULL DEFAULT '', rendezvous text,
            FOREIGN KEY(campaign,rendezvous) REFERENCES uc_place(campaign,id));
        CREATE TABLE uc_gm_pause (
            campaign text, actor text, PRIMARY KEY(campaign,actor),
            FOREIGN KEY(campaign,actor) REFERENCES fc_member(campaign,actor));
        CREATE TABLE uc_gm_intervention (
            campaign text, id uuid, author text NOT NULL, intervention jsonb NOT NULL,
            status text NOT NULL DEFAULT 'pending' CHECK (status IN ('pending','applied','declined')),
            created timestamptz NOT NULL DEFAULT now(), resolved timestamptz, reviewer text,
            PRIMARY KEY(campaign,id), FOREIGN KEY(campaign) REFERENCES fc_campaign(id));
        CREATE TABLE uc_achievement (
            campaign text, actor text, key text, name text NOT NULL, awarded timestamptz NOT NULL DEFAULT now(),
            PRIMARY KEY(campaign,actor,key), FOREIGN KEY(campaign,actor) REFERENCES fc_member(campaign,actor));
        CREATE TABLE uc_narrative (
            campaign text, actor text, event_id uuid, audience text NOT NULL,
            place text NOT NULL, note jsonb NOT NULL, created timestamptz NOT NULL DEFAULT now(),
            PRIMARY KEY(campaign,actor,event_id),
            FOREIGN KEY(campaign,actor,event_id) REFERENCES uc_event(campaign,actor,id) ON DELETE CASCADE);
        CREATE INDEX uc_narrative_recent ON uc_narrative(campaign,audience,created DESC);
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE uc_narrative, uc_achievement, uc_gm_intervention, uc_gm_pause, uc_gm_control;
        """);
}
