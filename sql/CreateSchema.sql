IF OBJECT_ID(N'[__EFMigrationsHistory]') IS NULL
BEGIN
    CREATE TABLE [__EFMigrationsHistory] (
        [MigrationId] nvarchar(150) NOT NULL,
        [ProductVersion] nvarchar(32) NOT NULL,
        CONSTRAINT [PK___EFMigrationsHistory] PRIMARY KEY ([MigrationId])
    );
END;
GO

BEGIN TRANSACTION;
IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215162656_InitialCreate'
)
BEGIN
    CREATE TABLE [Measurements] (
        [MeasurementId] int NOT NULL IDENTITY,
        [DmcId] nvarchar(100) NOT NULL,
        [MachineNumber] nvarchar(50) NOT NULL,
        [PartsId] int NULL,
        [StartedAt] datetime2(0) NULL,
        [FinishedAt] datetime2(0) NULL,
        [ActualDurationSeconds] int NULL,
        [Status] nvarchar(20) NOT NULL,
        [RequiresReview] bit NOT NULL,
        [ReviewReason] nvarchar(1000) NULL,
        [CreatedAt] datetime2(3) NOT NULL,
        [UpdatedAt] datetime2(3) NOT NULL,
        CONSTRAINT [PK_Measurements] PRIMARY KEY ([MeasurementId]),
        CONSTRAINT [CK_Measurements_EndAfterStart] CHECK ([StartedAt] IS NULL OR [FinishedAt] IS NULL OR [FinishedAt] >= [StartedAt])
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215162656_InitialCreate'
)
BEGIN
    CREATE TABLE [MeasurementEvents] (
        [EventId] int NOT NULL IDENTITY,
        [MeasurementId] int NULL,
        [DmcId] nvarchar(100) NOT NULL,
        [MachineNumber] nvarchar(50) NOT NULL,
        [EventType] nvarchar(10) NOT NULL,
        [RawTime] time(0) NOT NULL,
        [ResolvedDateTime] datetime2(0) NULL,
        [DateResolutionMethod] nvarchar(30) NOT NULL,
        [DateReferenceTime] datetime2(3) NULL,
        [DateDeviationSeconds] int NULL,
        [DateIsReliable] bit NOT NULL,
        [SourceFileName] nvarchar(260) NOT NULL,
        [SourceFilePath] nvarchar(1000) NOT NULL,
        [FileFingerprint] nvarchar(64) NOT NULL,
        [DetectedAt] datetime2(3) NOT NULL,
        [ProcessedAt] datetime2(3) NOT NULL,
        [ProcessingStatus] nvarchar(20) NOT NULL,
        [Note] nvarchar(2000) NULL,
        CONSTRAINT [PK_MeasurementEvents] PRIMARY KEY ([EventId]),
        CONSTRAINT [FK_MeasurementEvents_Measurements_MeasurementId] FOREIGN KEY ([MeasurementId]) REFERENCES [Measurements] ([MeasurementId]) ON DELETE SET NULL
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215162656_InitialCreate'
)
BEGIN
    CREATE TABLE [FileProcessingLog] (
        [ProcessingId] int NOT NULL IDENTITY,
        [SourceFileName] nvarchar(260) NOT NULL,
        [SourceFilePath] nvarchar(1000) NOT NULL,
        [FileFingerprint] nvarchar(64) NOT NULL,
        [DetectedAt] datetime2(3) NOT NULL,
        [ProcessedAt] datetime2(3) NOT NULL,
        [Status] nvarchar(20) NOT NULL,
        [ErrorMessage] nvarchar(2000) NULL,
        [MeasurementEventId] int NULL,
        CONSTRAINT [PK_FileProcessingLog] PRIMARY KEY ([ProcessingId]),
        CONSTRAINT [FK_FileProcessingLog_MeasurementEvents_MeasurementEventId] FOREIGN KEY ([MeasurementEventId]) REFERENCES [MeasurementEvents] ([EventId]) ON DELETE SET NULL
    );
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215162656_InitialCreate'
)
BEGIN
    CREATE UNIQUE INDEX [IX_FileProcessingLog_FileFingerprint] ON [FileProcessingLog] ([FileFingerprint]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215162656_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_FileProcessingLog_MeasurementEventId] ON [FileProcessingLog] ([MeasurementEventId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215162656_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_MeasurementEvents_DmcId_MachineNumber_EventType_ResolvedDateTime] ON [MeasurementEvents] ([DmcId], [MachineNumber], [EventType], [ResolvedDateTime]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215162656_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_MeasurementEvents_MeasurementId] ON [MeasurementEvents] ([MeasurementId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215162656_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_MeasurementEvents_ProcessingStatus] ON [MeasurementEvents] ([ProcessingStatus]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215162656_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Measurements_DmcId_MachineNumber_FinishedAt] ON [Measurements] ([DmcId], [MachineNumber], [FinishedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215162656_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Measurements_DmcId_MachineNumber_StartedAt] ON [Measurements] ([DmcId], [MachineNumber], [StartedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215162656_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Measurements_PartsId] ON [Measurements] ([PartsId]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215162656_InitialCreate'
)
BEGIN
    CREATE INDEX [IX_Measurements_Status_StartedAt] ON [Measurements] ([Status], [StartedAt]);
END;

IF NOT EXISTS (
    SELECT * FROM [__EFMigrationsHistory]
    WHERE [MigrationId] = N'20261215162656_InitialCreate'
)
BEGIN
    INSERT INTO [__EFMigrationsHistory] ([MigrationId], [ProductVersion])
    VALUES (N'20261215162656_InitialCreate', N'10.0.16');
END;

COMMIT;
GO

