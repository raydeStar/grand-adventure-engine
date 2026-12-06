using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GAE.Engine.Data.Migrations;

/// <summary>Persists objectives against stable resident and fixture identities.</summary>
[DbContext(typeof(GaeDbContext))]
[Migration("20261206092000_AddUnchartedAgenda")]
public sealed class AddUnchartedAgenda : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE uc_agenda (
            campaign text NOT NULL, place text NOT NULL, npc text NOT NULL, fixture text NOT NULL,
            goal text NOT NULL CHECK(char_length(goal) BETWEEN 1 AND 140),
            stage text NOT NULL DEFAULT 'open' CHECK(stage IN ('open','urgent','resolved')),
            remaining integer NOT NULL DEFAULT 3 CHECK(remaining BETWEEN 0 AND 3),
            created timestamptz NOT NULL DEFAULT transaction_timestamp(),
            PRIMARY KEY(campaign,npc), UNIQUE(campaign,fixture),
            FOREIGN KEY(campaign,place) REFERENCES uc_place(campaign,id) ON DELETE CASCADE,
            FOREIGN KEY(campaign,npc) REFERENCES uc_entity(campaign,id) ON DELETE CASCADE,
            FOREIGN KEY(campaign,fixture) REFERENCES uc_entity(campaign,id) ON DELETE CASCADE,
            CHECK(npc<>fixture));
        CREATE INDEX uc_agenda_place_idx ON uc_agenda(campaign,place);
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("DROP TABLE uc_agenda;");
}
