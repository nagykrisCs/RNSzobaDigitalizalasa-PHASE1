/* =====================================================================================================
   ZEISS CALYPSO measurements – new table (phase 1)          DRAFT – to review with the database owner

   Stores the automatic measurement start (T3) and end (T4) written by CALYPSO.
   The existing registration table (T1 registered, T2 checked in, operator OK) is NOT changed.
   Link: DMC code.

   Why an own Id as primary key (and not the DMC):
   the same part (DMC) can be measured more than once, so the DMC is not unique in this table.
   The columns are the same as in the prototype's local file (data/measurements.json).
   ===================================================================================================== */

CREATE TABLE dbo.CalypsoMeasurement
(
    Id             INT IDENTITY(1,1) NOT NULL CONSTRAINT PK_CalypsoMeasurement PRIMARY KEY,
    DmcCode        NVARCHAR(100)     NOT NULL,
    MachineNumber  NVARCHAR(50)      NOT NULL,
    StartedAt      DATETIME2(0)      NULL,      -- T3: measurement start ({DMC}start.txt)
    FinishedAt     DATETIME2(0)      NULL,      -- T4: measurement end   ({DMC}end.txt)
    Status         NVARCHAR(30)      NOT NULL,  -- Running | Completed | EndWithoutStart | StartWithoutEnd
    StartFile      NVARCHAR(260)     NULL,      -- source file names, for tracing problems
    EndFile        NVARCHAR(260)     NULL,
    CreatedAt      DATETIME2(3)      NOT NULL CONSTRAINT DF_CalypsoMeasurement_CreatedAt DEFAULT SYSDATETIME(),
    UpdatedAt      DATETIME2(3)      NOT NULL CONSTRAINT DF_CalypsoMeasurement_UpdatedAt DEFAULT SYSDATETIME(),

    CONSTRAINT CK_CalypsoMeasurement_Order  CHECK (StartedAt IS NULL OR FinishedAt IS NULL OR FinishedAt >= StartedAt),
    CONSTRAINT CK_CalypsoMeasurement_Status CHECK (Status IN (N'Running', N'Completed', N'EndWithoutStart', N'StartWithoutEnd'))
);

-- Joins to the registration data and lookups go by DMC (not unique).
CREATE INDEX IX_CalypsoMeasurement_Dmc ON dbo.CalypsoMeasurement (DmcCode, MachineNumber, StartedAt);
GO

/* -----------------------------------------------------------------------------------------------------
   EXAMPLE view: all four timestamps + the operator's OK side by side.
   Replace dbo.ExistingRegistration and its column names with the real existing table.
   If a DMC can be registered more than once, the join needs an extra rule (e.g. the registration
   whose check-in is the latest one before the measurement start) – to be agreed.
   ----------------------------------------------------------------------------------------------------- */
/*
CREATE VIEW dbo.MeasurementTimeline AS
SELECT
    r.DmcCode,
    m.MachineNumber,
    r.RegisteredAt                                   AS T1_Registered,
    r.CheckedInAt                                    AS T2_CheckedIn,
    m.StartedAt                                      AS T3_MeasurementStart,
    m.FinishedAt                                     AS T4_MeasurementEnd,
    r.OperatorOkAt                                   AS OperatorOk,
    DATEDIFF(SECOND, m.StartedAt, m.FinishedAt)      AS MeasurementSeconds,      -- T4 - T3
    DATEDIFF(SECOND, r.CheckedInAt, m.StartedAt)     AS WaitingInRoomSeconds,    -- T3 - T2
    DATEDIFF(SECOND, m.FinishedAt, r.OperatorOkAt)   AS OperatorDelaySeconds     -- OK - T4
FROM dbo.CalypsoMeasurement AS m
JOIN dbo.ExistingRegistration AS r ON r.DmcCode = m.DmcCode;
*/
