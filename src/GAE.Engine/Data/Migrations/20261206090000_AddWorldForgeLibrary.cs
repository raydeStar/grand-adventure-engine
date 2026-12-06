using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace GAE.Engine.Data.Migrations;

/// <summary>Adds resumable library jobs, indexed claims, editorial review, and source release policy to the First Contact archive.</summary>
[DbContext(typeof(GaeDbContext))]
[Migration("20261206090000_AddWorldForgeLibrary")]
public sealed class AddWorldForgeLibrary : Migration
{
    protected override void Up(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        ALTER TABLE fc_campaign ADD COLUMN library_clock int NOT NULL DEFAULT 0 CHECK (library_clock>=0);
        ALTER TABLE fc_source ADD COLUMN setting_priority int NOT NULL DEFAULT 0,
            ADD COLUMN mechanics_priority int NOT NULL DEFAULT 0, ADD COLUMN unlock_at int NOT NULL DEFAULT 0 CHECK (unlock_at>=0);
        ALTER TABLE fc_revision ADD COLUMN per_claim boolean NOT NULL DEFAULT false, ADD COLUMN original_hash text, ADD COLUMN layout_hash text;
        ALTER TABLE fc_segment ADD COLUMN locator jsonb;
        CREATE INDEX fc_segment_reuse ON fc_segment(campaign,source,md5(body));
        CREATE TABLE fc_claim (
            campaign text, source text, revision int, start_offset int, ordinal int,
            kind text NOT NULL, subject text NOT NULL, predicate text NOT NULL, canonical_value text NOT NULL,
            quote text NOT NULL, inference boolean NOT NULL,
            decision text NOT NULL DEFAULT 'pending' CHECK (decision IN ('pending','approved','rejected','corrected')),
            corrected_value text, review_note text, reviewer text, reviewed timestamptz,
            lexical tsvector GENERATED ALWAYS AS (to_tsvector('simple',subject || ' ' || predicate || ' ' || COALESCE(corrected_value,canonical_value))) STORED,
            stemmed tsvector GENERATED ALWAYS AS (to_tsvector('english',subject || ' ' || predicate || ' ' || COALESCE(corrected_value,canonical_value))) STORED,
            PRIMARY KEY(campaign,source,revision,start_offset,ordinal),
            FOREIGN KEY(campaign,source,revision,start_offset) REFERENCES fc_segment(campaign,source,revision,start_offset) ON DELETE CASCADE);
        CREATE INDEX fc_claim_lexical ON fc_claim USING gin(lexical);
        CREATE INDEX fc_claim_stemmed ON fc_claim USING gin(stemmed);
        CREATE INDEX fc_claim_subject ON fc_claim(campaign,lower(subject));
        CREATE INDEX fc_claim_value ON fc_claim(campaign,lower(COALESCE(corrected_value,canonical_value)));
        CREATE INDEX fc_claim_conflict ON fc_claim(campaign,kind,lower(subject),lower(predicate));
        CREATE FUNCTION fc_index_claims() RETURNS trigger LANGUAGE plpgsql AS $$
        BEGIN
            INSERT INTO fc_claim(campaign,source,revision,start_offset,ordinal,kind,subject,predicate,canonical_value,quote,inference)
            SELECT NEW.campaign,NEW.source,NEW.revision,NEW.start_offset,(i-1)::int,
                item->>'kind',item->>'subject',item->>'predicate',item->>'value',item->>'quote',(item->>'inference')::boolean
            FROM jsonb_array_elements(NEW.claims) WITH ORDINALITY AS x(item,i);
            RETURN NEW;
        END $$;
        CREATE TRIGGER fc_index_claims AFTER INSERT ON fc_segment FOR EACH ROW EXECUTE FUNCTION fc_index_claims();
        INSERT INTO fc_claim(campaign,source,revision,start_offset,ordinal,kind,subject,predicate,canonical_value,quote,inference)
        SELECT s.campaign,s.source,s.revision,s.start_offset,(i-1)::int,
            item->>'kind',item->>'subject',item->>'predicate',item->>'value',item->>'quote',(item->>'inference')::boolean
        FROM fc_segment s CROSS JOIN LATERAL jsonb_array_elements(s.claims) WITH ORDINALITY AS x(item,i);
        CREATE TABLE fc_import_job (
            campaign text REFERENCES fc_campaign(id), id uuid, source text NOT NULL, format text NOT NULL,
            visibility text NOT NULL, expected_revision int NOT NULL, payload bytea, original_hash text NOT NULL,
            url text, page_limit int NOT NULL,
            status text NOT NULL DEFAULT 'queued' CHECK (status IN ('queued','reading','compiling','failed','cancelled','complete')),
            compiler text, document text, digest text, text_hash text, warning text, error text, result_revision int,
            completed int NOT NULL DEFAULT 0, total int NOT NULL DEFAULT 0, reused int NOT NULL DEFAULT 0,
            lease uuid, lease_until timestamptz, created timestamptz NOT NULL DEFAULT now(), updated timestamptz NOT NULL DEFAULT now(),
            PRIMARY KEY(campaign,id));
        CREATE INDEX fc_import_ready ON fc_import_job(status,created) WHERE status IN ('queued','reading','compiling');
        CREATE TABLE fc_import_step (
            campaign text, job uuid, start_offset int, body text NOT NULL, locator jsonb, claims jsonb,
            PRIMARY KEY(campaign,job,start_offset),
            FOREIGN KEY(campaign,job) REFERENCES fc_import_job(campaign,id) ON DELETE CASCADE);
        """);

    protected override void Down(MigrationBuilder migrationBuilder) => migrationBuilder.Sql("""
        DROP TABLE fc_import_step,fc_import_job;
        DROP TRIGGER fc_index_claims ON fc_segment;
        DROP FUNCTION fc_index_claims();
        DROP TABLE fc_claim;
        DROP INDEX fc_segment_reuse;
        ALTER TABLE fc_segment DROP COLUMN locator;
        ALTER TABLE fc_revision DROP COLUMN original_hash, DROP COLUMN per_claim, DROP COLUMN layout_hash;
        ALTER TABLE fc_source DROP COLUMN setting_priority,DROP COLUMN mechanics_priority,DROP COLUMN unlock_at;
        ALTER TABLE fc_campaign DROP COLUMN library_clock;
        """);
}
