SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
GO
IF NOT EXISTS (SELECT 1 FROM dbo.SchemaVersion WHERE VersionNumber=5)
BEGIN
    BEGIN TRANSACTION;
    ALTER TABLE dbo.MaintenancePlan ADD RecordedOperatingHours decimal(18,2) NOT NULL
        CONSTRAINT DF_MaintenancePlan_OperatingHours DEFAULT 0,
        NextDueOperatingHours decimal(18,2) NULL;
    ALTER TABLE dbo.MaintenancePlan DROP CONSTRAINT CK_MaintenancePlan_Period;
    ALTER TABLE dbo.MaintenancePlan ADD CONSTRAINT CK_MaintenancePlan_Period
        CHECK (PeriodValue>0 AND PeriodUnit BETWEEN 1 AND 5);
    EXEC(N'ALTER TABLE dbo.MaintenancePlan ADD CONSTRAINT CK_MaintenancePlan_OperatingHours
        CHECK (RecordedOperatingHours>=0 AND
            ((PeriodUnit=5 AND NextDueOperatingHours IS NOT NULL AND NextDueOperatingHours>0)
            OR (PeriodUnit<>5 AND NextDueOperatingHours IS NULL)))');
    INSERT dbo.SchemaVersion(VersionNumber,Description) VALUES(5,N'Working-hour maintenance plan counters');
    COMMIT;
END;
GO
