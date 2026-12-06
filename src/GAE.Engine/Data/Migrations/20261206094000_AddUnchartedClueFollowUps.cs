using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GAE.Engine.Data.Migrations;

/// <summary>Preserves physical clues, their confirmed interpretations, and individual discoveries.</summary>
[DbContext(typeof(GaeDbContext))]
[Migration("20261206094000_AddUnchartedClueFollowUps")]
public sealed class AddUnchartedClueFollowUps : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE uc_clue (
            campaign text, artifact text, resident text NOT NULL, interpretation text NOT NULL,
            subject_key text NOT NULL, qualified_key text NOT NULL,
            confirmed boolean NOT NULL DEFAULT false,
            PRIMARY KEY (campaign,artifact),
            FOREIGN KEY (campaign,artifact) REFERENCES uc_entity(campaign,id),
            FOREIGN KEY (campaign,resident) REFERENCES uc_entity(campaign,id));
        CREATE TABLE uc_clue_discovery (
            campaign text, actor text, artifact text,
            PRIMARY KEY (campaign,actor,artifact),
            FOREIGN KEY (campaign,actor) REFERENCES fc_member(campaign,actor),
            FOREIGN KEY (campaign,artifact) REFERENCES uc_clue(campaign,artifact));
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE uc_clue_discovery;
        DROP TABLE uc_clue;
        """);
}
