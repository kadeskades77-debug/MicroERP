using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MicroERP.Persistence.Migrations
{
    /// <summary>
    /// Adds the R1-L2F database-level hiring capacity protections:
    /// TR_TRG_JobApplications_HiringCapacity (core, prevents over-hiring
    /// regardless of writer) and TR_TRG_JobVacancies_OpeningsGuard
    /// (prevents reducing NumberOfOpenings below the current hired count).
    ///
    /// The Status value 5 in the trigger SQL must track
    /// MicroERP.Domin.Enums.ApplicationStatus.Hired (= 5); EF stores the
    /// enum as int (HasConversion&lt;int&gt;). If the enum value ever changes,
    /// both triggers must be altered in the same release.
    ///
    /// The trigger SQL constants are public so the concurrency-test
    /// fixture (which creates its throwaway database via EnsureCreated
    /// and therefore does not execute migrations) can install the exact
    /// same triggers on the isolated test database.
    ///
    /// This migration is SQL-only: the EF model is unchanged, so the
    /// model snapshot is intentionally not regenerated and future
    /// migrations will not diff or drop these manually defined triggers.
    ///
    /// Companion EF Core requirement: SQL Server forbids OUTPUT-without-INTO
    /// on tables with enabled DML triggers. EF Core 8.0.28 exposes no
    /// options-builder switch for this, so ApplicationDbContext.OnModelCreating
    /// sets the entity-level UseSqlOutputClause(false) annotation on
    /// JobApplication and JobVacancy (single point covering production,
    /// design-time, and test contexts), per
    /// https://aka.ms/efcore-docs-sqlserver-save-changes-and-output-clause.
    /// </summary>
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261011120000_AddHiringCapacityTriggers")]
    public partial class AddHiringCapacityTriggers : Migration
    {
        /// <summary>
        /// AFTER INSERT/UPDATE trigger on JobApplications. Validates, per
        /// affected vacancy, that the count of Hired (Status = 5),
        /// non-deleted (IsDeleted = 0) applications does not exceed
        /// JobVacancies.NumberOfOpenings. Vacancy rows are serialized with
        /// UPDLOCK, HOLDLOCK in ascending Id order; multi-row statements
        /// are validated as a set via inserted/deleted. THROW 50001 rolls
        /// back the entire surrounding transaction atomically.
        /// </summary>
        public const string HiringCapacityTriggerSql = @"
CREATE OR ALTER TRIGGER [dbo].[TR_TRG_JobApplications_HiringCapacity]
ON [dbo].[JobApplications]
AFTER INSERT, UPDATE
AS
BEGIN
    SET NOCOUNT ON;

    -- Cheap early-exit: statements that cannot affect the hired-count
    -- invariant (no Hired rows in inserted or deleted) do nothing.
    IF NOT EXISTS (SELECT 1 FROM inserted WHERE [Status] = 5 AND [IsDeleted] = 0)
       AND NOT EXISTS (SELECT 1 FROM deleted  WHERE [Status] = 5 AND [IsDeleted] = 0)
        RETURN;

    -- Affected vacancies: destinations of new/moved Hired rows plus
    -- sources of Hired rows that stopped being Hired (reversals and
    -- transfers free capacity there but must still be recounted under
    -- lock so concurrent writers observe a consistent serialized view).
    DECLARE @affected TABLE ([JobVacancyId] INT PRIMARY KEY);

    INSERT INTO @affected ([JobVacancyId])
    SELECT x.[JobVacancyId]
    FROM (
        SELECT [JobVacancyId] FROM inserted WHERE [Status] = 5 AND [IsDeleted] = 0
        UNION
        SELECT [JobVacancyId] FROM deleted  WHERE [Status] = 5 AND [IsDeleted] = 0
    ) AS x
    ORDER BY x.[JobVacancyId];

    -- Deterministic ascending order minimizes deadlock risk between
    -- multi-vacancy statements.
    DECLARE @vacancyId INT = (SELECT MIN([JobVacancyId]) FROM @affected);

    WHILE @vacancyId IS NOT NULL
    BEGIN
        DECLARE @numberOfOpenings INT;
        DECLARE @hiredCount INT;

        -- Per-vacancy serialization: UPDLOCK + HOLDLOCK on the vacancy
        -- row; the recount below therefore runs against data that cannot
        -- be concurrently modified by another capacity-affecting writer
        -- for this vacancy.
        SELECT TOP (1) @numberOfOpenings = [NumberOfOpenings]
        FROM [dbo].[JobVacancies] WITH (UPDLOCK, HOLDLOCK)
        WHERE [Id] = @vacancyId;

        -- Same hired-count semantics as the application-level C2 gate:
        -- Hired (5) and not soft-deleted.
        SET @hiredCount = (
            SELECT COUNT(*)
            FROM [dbo].[JobApplications]
            WHERE [JobVacancyId] = @vacancyId
              AND [Status] = 5
              AND [IsDeleted] = 0);

        IF @hiredCount > @numberOfOpenings
        BEGIN
            ;THROW 50001, 'Hiring capacity exceeded for one or more vacancies.', 1;
        END

        SET @vacancyId = (
            SELECT MIN([JobVacancyId])
            FROM @affected
            WHERE [JobVacancyId] > @vacancyId);
    END
END";

        /// <summary>
        /// AFTER UPDATE trigger on JobVacancies. Rejects any multi-row or
        /// single-row reduction that would leave a vacancy with fewer
        /// openings than its current Hired, non-deleted application count.
        /// Note: CREATE OR ALTER TRIGGER does not support the
        /// UPDATE OF column_list clause, so this is a plain AFTER UPDATE
        /// trigger; the cheap early-exit guard (only rows whose
        /// NumberOfOpenings decreased proceed) makes all other updates a
        /// sub-millisecond no-op. THROW 50002 rolls back the entire
        /// surrounding transaction atomically.
        /// </summary>
        public const string OpeningsGuardTriggerSql = @"
CREATE OR ALTER TRIGGER [dbo].[TR_TRG_JobVacancies_OpeningsGuard]
ON [dbo].[JobVacancies]
AFTER UPDATE
AS
BEGIN
    SET NOCOUNT ON;

    -- Cheap early-exit: only reductions of NumberOfOpenings are checked.
    IF NOT EXISTS (
        SELECT 1
        FROM inserted AS i
        INNER JOIN deleted AS d ON d.[Id] = i.[Id]
        WHERE i.[NumberOfOpenings] < d.[NumberOfOpenings])
        RETURN;

    DECLARE @affected TABLE ([Id] INT PRIMARY KEY);

    INSERT INTO @affected ([Id])
    SELECT i.[Id]
    FROM inserted AS i
    INNER JOIN deleted AS d ON d.[Id] = i.[Id]
    WHERE i.[NumberOfOpenings] < d.[NumberOfOpenings];

    DECLARE @vacancyId INT = (SELECT MIN([Id]) FROM @affected);

    WHILE @vacancyId IS NOT NULL
    BEGIN
        DECLARE @newOpenings INT;
        DECLARE @hiredCount INT;

        SELECT TOP (1) @newOpenings = i.[NumberOfOpenings]
        FROM inserted AS i
        WHERE i.[Id] = @vacancyId;

        SET @hiredCount = (
            SELECT COUNT(*)
            FROM [dbo].[JobApplications]
            WHERE [JobVacancyId] = @vacancyId
              AND [Status] = 5
              AND [IsDeleted] = 0);

        IF @hiredCount > @newOpenings
        BEGIN
            ;THROW 50002, 'Number of openings cannot be reduced below the current hired count.', 1;
        END

        SET @vacancyId = (SELECT MIN([Id]) FROM @affected WHERE [Id] > @vacancyId);
    END
END";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(HiringCapacityTriggerSql);
            migrationBuilder.Sql(OpeningsGuardTriggerSql);
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(
                "DROP TRIGGER IF EXISTS [dbo].[TR_TRG_JobApplications_HiringCapacity];");
            migrationBuilder.Sql(
                "DROP TRIGGER IF EXISTS [dbo].[TR_TRG_JobVacancies_OpeningsGuard];");
        }
    }
}
