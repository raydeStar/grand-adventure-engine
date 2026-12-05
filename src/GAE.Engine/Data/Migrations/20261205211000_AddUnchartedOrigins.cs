using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GAE.Engine.Data.Migrations;

/// <summary>Preserves preview revisions and binds a single accepted origin to its private starting place.</summary>
[DbContext(typeof(GaeDbContext))]
[Migration("20261205211000_AddUnchartedOrigins")]
public sealed class AddUnchartedOrigins : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        CREATE TABLE uc_origin_draft (
            campaign text, actor text, revision int, request_id uuid NOT NULL,
            request jsonb NOT NULL, draft jsonb NOT NULL, canon_epoch bigint NOT NULL,
            PRIMARY KEY (campaign, actor, revision), UNIQUE (campaign, actor, request_id),
            FOREIGN KEY (campaign, actor) REFERENCES fc_member(campaign, actor));
        CREATE TABLE uc_origin_accepted (
            campaign text, actor text, revision int NOT NULL, place text NOT NULL,
            accepted_at timestamptz NOT NULL DEFAULT clock_timestamp(),
            PRIMARY KEY (campaign, actor),
            FOREIGN KEY (campaign, actor, revision) REFERENCES uc_origin_draft(campaign, actor, revision),
            FOREIGN KEY (campaign, place) REFERENCES uc_place(campaign, id));
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE uc_origin_accepted, uc_origin_draft;
        """);
}
