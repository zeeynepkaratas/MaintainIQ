SET XACT_ABORT ON;
SET QUOTED_IDENTIFIER ON;
GO
IF NOT EXISTS (SELECT 1 FROM dbo.SchemaVersion WHERE VersionNumber=6)
BEGIN
    BEGIN TRANSACTION;
    -- Repair only built-in rows with UTF-8-as-ANSI markers. Keep valid/custom names.
    UPDATE target SET Name=source.Name,UpdatedAt=SYSDATETIMEOFFSET()
    FROM dbo.FailureCause target
    INNER JOIN (VALUES
        (N'MECHANICAL',N'Mekanik arıza'),(N'ELECTRICAL',N'Elektrik arızası'),
        (N'ELECTRONIC',N'Elektronik arıza'),(N'HYDRAULIC',N'Hidrolik arıza'),
        (N'PNEUMATIC',N'Pnömatik arıza'),(N'OPERATOR',N'Operatör kaynaklı'),(N'OTHER',N'Diğer')
    ) source(Code,Name) ON source.Code=target.Code
    WHERE target.Name COLLATE Latin1_General_BIN2 LIKE N'%'+NCHAR(195)+N'%'
       OR target.Name COLLATE Latin1_General_BIN2 LIKE N'%'+NCHAR(196)+N'%'
       OR target.Name COLLATE Latin1_General_BIN2 LIKE N'%'+NCHAR(197)+N'%';
    INSERT dbo.SchemaVersion(VersionNumber,Description) VALUES(6,N'Repair built-in reference encoding');
    COMMIT;
END;
GO
