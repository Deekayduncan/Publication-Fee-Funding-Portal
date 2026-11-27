/*
    Updates an existing PublicationFeeFundingPortalQA database.
    Use this when 001_apc_portal_schema.sql has already been applied.
    Do not run 001 again.
*/
USE PublicationFeeFundingPortalQA;
GO

IF COL_LENGTH(N'apc.AppUser', N'AuthProvider') IS NULL
   AND EXISTS (
        SELECT 1
        FROM sys.key_constraints
        WHERE name = N'UQ_AppUser_EmployeeNumber'
          AND parent_object_id = OBJECT_ID(N'apc.AppUser'))
    ALTER TABLE apc.AppUser DROP CONSTRAINT UQ_AppUser_EmployeeNumber;
GO

ALTER TABLE apc.AppUser ALTER COLUMN EmployeeNumber nvarchar(30) NULL;
GO

ALTER TABLE apc.AppUser ALTER COLUMN Email nvarchar(256) NULL;
GO

IF COL_LENGTH(N'apc.AppUser', N'AuthProvider') IS NULL
    ALTER TABLE apc.AppUser
        ADD AuthProvider nvarchar(20) NOT NULL
            CONSTRAINT DF_AppUser_AuthProvider DEFAULT (N'Verify');
GO

IF NOT EXISTS (SELECT 1 FROM sys.check_constraints WHERE name = N'CK_AppUser_AuthProvider')
    ALTER TABLE apc.AppUser
        ADD CONSTRAINT CK_AppUser_AuthProvider CHECK (AuthProvider IN (N'Verify', N'Entra'));
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = N'UQ_AppUser_EmployeeNumber'
      AND object_id = OBJECT_ID(N'apc.AppUser'))
    CREATE UNIQUE INDEX UQ_AppUser_EmployeeNumber
        ON apc.AppUser (EmployeeNumber)
        WHERE EmployeeNumber IS NOT NULL;
GO

IF NOT EXISTS (
    SELECT 1
    FROM sys.indexes
    WHERE name = N'UQ_AppUser_ExternalSubject'
      AND object_id = OBJECT_ID(N'apc.AppUser'))
    CREATE UNIQUE INDEX UQ_AppUser_ExternalSubject
        ON apc.AppUser (AuthProvider, ExternalSubjectId)
        WHERE ExternalSubjectId IS NOT NULL;
GO
