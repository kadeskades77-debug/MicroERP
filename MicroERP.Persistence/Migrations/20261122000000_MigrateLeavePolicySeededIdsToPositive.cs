using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

#nullable disable

namespace MicroERP.Persistence.Migrations
{
    /// <summary>
    /// Moves the nine seeded LeavePolicies rows from their historical
    /// negative identity ids (-1..-9) to positive ids (1..9), so the
    /// seeder can switch to positive HasData ids without ever producing
    /// a negative primary key again.
    ///
    /// SQL Server forbids UPDATE on an identity column, so each row is
    /// moved by DELETE + INSERT under SET IDENTITY_INSERT. The whole
    /// operation runs inside the migration transaction; any failure rolls
    /// back and leaves the database untouched.
    ///
    /// Conflict handling (checked against the live schema before the
    /// change): rows already occupying a natural target id (possible only
    /// on databases where an admin hard-deleted a seeded policy and
    /// recreated it, letting the identity counter reuse 1..9) are left in
    /// place, and the moved row falls back to the next free id >= 10.
    /// Because SQL Server advances the identity counter to the highest
    /// explicitly inserted id under IDENTITY_INSERT, the counter ends at
    /// >= 9 afterwards, so API-created policies can no longer collide
    /// with the seed rows.
    ///
    /// Down() reverses only rows still sitting in the natural range 1..9;
    /// rows moved to a fallback id >= 10 (conflicted databases) are not
    /// moved back, which keeps Down() free of guesses about which
    /// positive row is the seed.
    ///
    /// Hand-written migration (no Designer file), following the
    /// AddHiringCapacityTriggers precedent: the EF model is unchanged by
    /// the move itself; the model snapshot was updated separately to the
    /// positive HasData ids.
    /// </summary>
    [DbContext(typeof(ApplicationDbContext))]
    [Migration("20261122000000_MigrateLeavePolicySeededIdsToPositive")]
    public partial class MigrateLeavePolicySeededIdsToPositive : Migration
    {
        /// <summary>
        /// Columns of LeavePolicies except the identity primary key; used
        /// as the staging row shape while moving a row to its new id.
        /// </summary>
        private const string StageTableSql = @"
DECLARE @Stage TABLE (
    [LeaveType] int NOT NULL,
    [DaysPerMonth] decimal(18,2) NOT NULL,
    [MaximumDaysPerYear] int NOT NULL,
    [AllowNegativeBalance] bit NOT NULL,
    [MaxNegativeDays] int NOT NULL,
    [MaximumDaysPerRequest] int NOT NULL,
    [RequiresBalance] bit NOT NULL,
    [IsActive] bit NOT NULL,
    [IsDeleted] bit NOT NULL,
    [CreatedBy] nvarchar(max) NULL,
    [CreatedOn] datetime2 NOT NULL,
    [ModifiedBy] nvarchar(max) NULL,
    [ModifiedOn] datetime2 NULL
);";

        private const string ColumnListSql = @"
    [LeaveType], [DaysPerMonth], [MaximumDaysPerYear],
    [AllowNegativeBalance], [MaxNegativeDays], [MaximumDaysPerRequest],
    [RequiresBalance], [IsActive], [IsDeleted],
    [CreatedBy], [CreatedOn], [ModifiedBy], [ModifiedOn]";

        /// <inheritdoc />
        protected override void Up(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(StageTableSql + @"
SET IDENTITY_INSERT [dbo].[LeavePolicies] ON;

-- Only the seeder ever produced negative ids (-1..-9); anything below
-- -9 means unexpected data, so refuse to move rather than guess.
IF EXISTS (SELECT 1 FROM [dbo].[LeavePolicies] WHERE [Id] < -9)
BEGIN
    ;THROW 50010, N'LeavePolicies contains a primary key below -9; refusing to migrate unexpected negative policy ids.', 1;
END

DECLARE @OldId int;
DECLARE @NewId int;

-- Id DESC processes -1, -2, ... -9 so natural targets are claimed in
-- order; a conflicting natural target falls back to the first free id
-- >= 10 (never another natural target, which are all <= 9).
DECLARE policy_cursor CURSOR LOCAL FAST_FORWARD FOR
    SELECT [Id] FROM [dbo].[LeavePolicies] WHERE [Id] < 0 ORDER BY [Id] DESC;

OPEN policy_cursor;
FETCH NEXT FROM policy_cursor INTO @OldId;

WHILE @@FETCH_STATUS = 0
BEGIN
    DELETE FROM @Stage;

    INSERT INTO @Stage (" + ColumnListSql + @")
    SELECT " + ColumnListSql + @"
    FROM [dbo].[LeavePolicies]
    WHERE [Id] = @OldId;

    SET @NewId = -@OldId;

    IF EXISTS (SELECT 1 FROM [dbo].[LeavePolicies] WHERE [Id] = @NewId)
    BEGIN
        SET @NewId = 10;
        WHILE EXISTS (SELECT 1 FROM [dbo].[LeavePolicies] WHERE [Id] = @NewId)
            SET @NewId = @NewId + 1;
    END

    -- DELETE first so the unique LeaveType index never sees two rows
    -- for the same type; the staging table preserves every column value.
    DELETE FROM [dbo].[LeavePolicies] WHERE [Id] = @OldId;

    INSERT INTO [dbo].[LeavePolicies] ([Id], " + ColumnListSql + @")
    SELECT @NewId, " + ColumnListSql + @"
    FROM @Stage;

    FETCH NEXT FROM policy_cursor INTO @OldId;
END

CLOSE policy_cursor;
DEALLOCATE policy_cursor;

SET IDENTITY_INSERT [dbo].[LeavePolicies] OFF;");
        }

        /// <inheritdoc />
        protected override void Down(MigrationBuilder migrationBuilder)
        {
            migrationBuilder.Sql(StageTableSql + @"
SET IDENTITY_INSERT [dbo].[LeavePolicies] ON;

DECLARE @OldId int;
DECLARE @NewId int;

-- Reverse only the natural range 1..9 (the seed rows on every database
-- that ran Up() without conflicts); fallback ids >= 10 stay put.
DECLARE policy_cursor CURSOR LOCAL FAST_FORWARD FOR
    SELECT [Id] FROM [dbo].[LeavePolicies]
    WHERE [Id] BETWEEN 1 AND 9 ORDER BY [Id] DESC;

OPEN policy_cursor;
FETCH NEXT FROM policy_cursor INTO @OldId;

WHILE @@FETCH_STATUS = 0
BEGIN
    DELETE FROM @Stage;

    INSERT INTO @Stage (" + ColumnListSql + @")
    SELECT " + ColumnListSql + @"
    FROM [dbo].[LeavePolicies]
    WHERE [Id] = @OldId;

    SET @NewId = -@OldId;

    DELETE FROM [dbo].[LeavePolicies] WHERE [Id] = @OldId;

    INSERT INTO [dbo].[LeavePolicies] ([Id], " + ColumnListSql + @")
    SELECT @NewId, " + ColumnListSql + @"
    FROM @Stage;

    FETCH NEXT FROM policy_cursor INTO @OldId;
END

CLOSE policy_cursor;
DEALLOCATE policy_cursor;

SET IDENTITY_INSERT [dbo].[LeavePolicies] OFF;");
        }
    }
}
