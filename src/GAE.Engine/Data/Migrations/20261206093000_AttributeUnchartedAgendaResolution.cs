using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GAE.Engine.Data.Migrations;

/// <summary>Remembers who fulfilled a resident's request while preserving earlier unattributed resolutions.</summary>
[DbContext(typeof(GaeDbContext))]
[Migration("20261206093000_AttributeUnchartedAgendaResolution")]
public sealed class AttributeUnchartedAgendaResolution : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE uc_agenda ADD COLUMN resolved_by text NULL CHECK(resolved_by IS NULL OR stage='resolved');
        """);

    protected override void Down(MigrationBuilder migrationBuilder)
        => migrationBuilder.Sql("ALTER TABLE uc_agenda DROP COLUMN resolved_by;");
}
