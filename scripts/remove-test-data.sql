-- Removes the rows that Tests/PostgresPersistenceTests.cs left in a development database before the
-- integration tests got containers of their own. Run it through remove-test-data.sh.
--
-- A row only counts as test data when every field matches what the tests wrote, and a member or
-- competition that anything else refers to (results, training attendance, other participants) is
-- kept. Without -v apply=1 it only lists the rows and rolls back.

\set ON_ERROR_STOP on
\pset footer off
\if :{?apply}
\else
  \set apply 0
\endif

BEGIN;

-- The three members the tests added: identical names, birth dates and join date, no contact details.
CREATE TEMP TABLE test_members ON COMMIT DROP AS
SELECT m."Id", m."FirstName", m."LastName"
FROM "Members" m
WHERE (m."FirstName", m."LastName", m."DateOfBirth", coalesce(m."Personnummer", '')) IN (
        ('Fee', 'Conflict', DATE '1990-01-01', ''),
        ('Participant', 'Conflict', DATE '1991-01-01', ''),
        ('Anna', 'First', DATE '1990-01-01', '199001010017'))
  AND m."JoinDate" = DATE '2020-01-01'
  AND m."IsActive"
  AND m."Email" IS NULL AND m."Phone" IS NULL AND m."Address" IS NULL
  AND NOT EXISTS (SELECT 1 FROM "CompetitionResults" r WHERE r."MemberId" = m."Id")
  AND NOT EXISTS (SELECT 1 FROM "TrainingAttendances" t WHERE t."MemberId" = m."Id");

-- The competitions: a name the tests generate, their fixed details, and no one but test members in them.
CREATE TEMP TABLE test_competitions ON COMMIT DROP AS
SELECT c."Id", c."Name", c."Date"
FROM "Competitions" c
WHERE c."Name" ~ '^Competition-[0-9a-f]{32}$'
  AND c."Location" = 'Range' AND c."RoundType" = 'WA 18m' AND c."Type" = 'Indoor'
  AND c."Description" IS NULL
  AND NOT EXISTS (SELECT 1 FROM "CompetitionResults" r WHERE r."CompetitionId" = c."Id")
  AND NOT EXISTS (
        SELECT 1 FROM "CompetitionParticipants" p
        WHERE p."CompetitionId" = c."Id"
          AND (p."MemberId" IS NULL OR p."MemberId" NOT IN (SELECT "Id" FROM test_members)));

\echo
\echo 'Test members'
SELECT "FirstName" || ' ' || "LastName" AS member, count(*) AS rows
FROM test_members GROUP BY 1 ORDER BY 1;

\echo 'Test competitions'
SELECT "Date" AS date, "Name" AS name FROM test_competitions ORDER BY "Date", "Name";

\echo 'Rows to delete, including those removed with them'
SELECT 'Members' AS "table", count(*) AS rows FROM test_members
UNION ALL SELECT 'MembershipFees', count(*) FROM "MembershipFees" WHERE "MemberId" IN (SELECT "Id" FROM test_members)
UNION ALL SELECT 'Competitions', count(*) FROM test_competitions
UNION ALL SELECT 'CompetitionParticipants', count(*) FROM "CompetitionParticipants"
    WHERE "CompetitionId" IN (SELECT "Id" FROM test_competitions) OR "MemberId" IN (SELECT "Id" FROM test_members);

\echo 'Look-alikes that are kept, because some field differs or other data refers to them'
SELECT 'member' AS kind, m."FirstName" || ' ' || m."LastName" AS name, m."Id"::text AS id
FROM "Members" m
WHERE m."LastName" IN ('Conflict', 'First') AND m."Id" NOT IN (SELECT "Id" FROM test_members)
UNION ALL
SELECT 'competition', c."Name", c."Id"::text
FROM "Competitions" c
WHERE c."Name" LIKE 'Competition-%' AND c."Id" NOT IN (SELECT "Id" FROM test_competitions);

\if :apply
  -- Fees and participants go with them (ON DELETE CASCADE).
  DELETE FROM "Competitions" WHERE "Id" IN (SELECT "Id" FROM test_competitions);
  DELETE FROM "Members" WHERE "Id" IN (SELECT "Id" FROM test_members);
  COMMIT;
  \echo 'Deleted.'
\else
  ROLLBACK;
  \echo 'Nothing was deleted. Run with --apply to delete the rows above.'
\endif
