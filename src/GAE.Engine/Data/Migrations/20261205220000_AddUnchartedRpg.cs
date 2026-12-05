using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GAE.Engine.Data.Migrations;

/// <summary>Links expedition membership to standard character rows and a pinned world ruleset.</summary>
[DbContext(typeof(GaeDbContext))]
[Migration("20261205220000_AddUnchartedRpg")]
public sealed class AddUnchartedRpg : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE uc_ruleset (
            campaign text PRIMARY KEY REFERENCES fc_campaign(id), world text NOT NULL,
            revision text NOT NULL, rules jsonb NOT NULL, templates jsonb NOT NULL);
        CREATE TABLE uc_character (
            campaign text, actor text, player_id text NOT NULL UNIQUE REFERENCES players(id),
            proficiencies jsonb NOT NULL, PRIMARY KEY(campaign, actor),
            FOREIGN KEY(campaign, actor) REFERENCES fc_member(campaign, actor));
        CREATE TABLE uc_encounter (
            campaign text, entity text, hp int NOT NULL CHECK (hp>=0), max_hp int NOT NULL,
            engaged_actor text, PRIMARY KEY(campaign, entity),
            FOREIGN KEY(campaign, entity) REFERENCES uc_entity(campaign, id),
            FOREIGN KEY(campaign, engaged_actor) REFERENCES fc_member(campaign, actor));
        CREATE UNIQUE INDEX uc_encounter_engaged ON uc_encounter(campaign, engaged_actor) WHERE hp>0;
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE uc_encounter, uc_character, uc_ruleset;
        """);
}
