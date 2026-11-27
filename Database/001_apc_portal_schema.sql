/*
    NHLS Article Processing Charge (APC) Funding Portal
    Suggested SQL Server schema  |  aligned to BRD v1.0 (11 November 2026)

    Database name for this environment: PublicationFeeFundingPortalQA
    Production database name, used later from that environment's secrets file: PublicationFeeFundingPortal
    The script creates the QA database when it is missing, then builds the apc schema inside it.

    What this script is
    - Tables for the catalogue in BRD section 8 (profile, article, journal, fee, declarations, attachments)
    - Workflow, finance, notifications, configuration and audit from sections 5 to 10
    - Seed data for roles, stable reporting stages, configurable statuses, and document types

    What stays in the Service project, not in SQL
    - Requested amount = APC minus waiver minus confirmed co-funding, then the cap (BR-005)
    - No one approves their own case or overrides their own conflict (BR-008)
    - Authority checks by amount, call, fund source and exception type (BR-009)
    - Which post-approval changes must be reapproved (BR-011)
    - Duplicate matches are flagged for a person to resolve, never auto-rejected (BR-006)

    What SQL enforces
    - A case number is unique once issued
    - A payment marked Paid must have date, amount, currency and a reference (BR-015)
    - One current version of each application section
    - Foreign keys so a decision, file or payment always belongs to a case

    Case number format to generate in the Service, inside a transaction on apc.CaseNumberCounter:
        APC-{year}-{5 digits}    example APC-2026-00042
*/
IF DB_ID(N'PublicationFeeFundingPortalQA') IS NULL
    CREATE DATABASE PublicationFeeFundingPortalQA;
GO

USE PublicationFeeFundingPortalQA;
GO

SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO

IF NOT EXISTS (SELECT 1 FROM sys.schemas WHERE name = N'apc')
    EXEC(N'CREATE SCHEMA apc');
GO

/* =============================================================================
   1. Security, people, organisation
   ============================================================================= */

CREATE TABLE apc.Role
(
    RoleId          int             NOT NULL IDENTITY(1, 1),
    Code            nvarchar(40)    NOT NULL,
    Name            nvarchar(120)   NOT NULL,
    Description     nvarchar(400)   NULL,
    IsActive        bit             NOT NULL CONSTRAINT DF_Role_IsActive DEFAULT (1),
    CONSTRAINT PK_Role PRIMARY KEY CLUSTERED (RoleId),
    CONSTRAINT UQ_Role_Code UNIQUE (Code)
);
GO

CREATE TABLE apc.AppUser
(
    UserId              int             NOT NULL IDENTITY(1, 1),
    /* Present for staff verified through POST /api/Auth/verify. Empty for an admin who has only signed in with Microsoft 365. */
    EmployeeNumber      nvarchar(30)    NULL,
    FullName            nvarchar(200)   NOT NULL,
    Email               nvarchar(256)   NULL,
    /* NICD user id, or the Microsoft Entra object id for an administrator. The portal does not store passwords. */
    ExternalSubjectId   nvarchar(200)   NULL,
    /* Verify = NICD employee check. Entra = Microsoft 365 administrator sign-in. */
    AuthProvider        nvarchar(20)    NOT NULL CONSTRAINT DF_AppUser_AuthProvider DEFAULT (N'Verify'),
    IsActive            bit             NOT NULL CONSTRAINT DF_AppUser_IsActive DEFAULT (1),
    CreatedAt           datetime2(0)    NOT NULL CONSTRAINT DF_AppUser_CreatedAt DEFAULT (SYSUTCDATETIME()),
    LastLoginAt         datetime2(0)    NULL,
    CONSTRAINT PK_AppUser PRIMARY KEY CLUSTERED (UserId),
    CONSTRAINT CK_AppUser_AuthProvider CHECK (AuthProvider IN (N'Verify', N'Entra'))
);
GO

CREATE UNIQUE INDEX UQ_AppUser_EmployeeNumber
    ON apc.AppUser (EmployeeNumber)
    WHERE EmployeeNumber IS NOT NULL;
GO

CREATE UNIQUE INDEX UQ_AppUser_ExternalSubject
    ON apc.AppUser (AuthProvider, ExternalSubjectId)
    WHERE ExternalSubjectId IS NOT NULL;
GO

CREATE INDEX IX_AppUser_Email ON apc.AppUser (Email);
GO

CREATE TABLE apc.UserRole
(
    UserRoleId          int             NOT NULL IDENTITY(1, 1),
    UserId              int             NOT NULL,
    RoleId              int             NOT NULL,
    AssignedAt          datetime2(0)    NOT NULL CONSTRAINT DF_UserRole_AssignedAt DEFAULT (SYSUTCDATETIME()),
    AssignedByUserId    int             NULL,
    ExpiresAt           datetime2(0)    NULL,
    IsActive            bit             NOT NULL CONSTRAINT DF_UserRole_IsActive DEFAULT (1),
    CONSTRAINT PK_UserRole PRIMARY KEY CLUSTERED (UserRoleId),
    CONSTRAINT FK_UserRole_User FOREIGN KEY (UserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT FK_UserRole_Role FOREIGN KEY (RoleId) REFERENCES apc.Role (RoleId),
    CONSTRAINT FK_UserRole_AssignedBy FOREIGN KEY (AssignedByUserId) REFERENCES apc.AppUser (UserId)
);
GO

CREATE UNIQUE INDEX UQ_UserRole_Active
    ON apc.UserRole (UserId, RoleId)
    WHERE IsActive = 1;
GO

/* Time-bound acting arrangements. Expired rows must not authorise a decision (FR-017). */
CREATE TABLE apc.Delegation
(
    DelegationId        int             NOT NULL IDENTITY(1, 1),
    FromUserId          int             NOT NULL,
    ToUserId            int             NOT NULL,
    RoleId              int             NOT NULL,
    StartsAt            datetime2(0)    NOT NULL,
    EndsAt              datetime2(0)    NOT NULL,
    Reason              nvarchar(500)   NOT NULL,
    CreatedByUserId     int             NOT NULL,
    CreatedAt           datetime2(0)    NOT NULL CONSTRAINT DF_Delegation_CreatedAt DEFAULT (SYSUTCDATETIME()),
    RevokedAt           datetime2(0)    NULL,
    RevokedByUserId     int             NULL,
    CONSTRAINT PK_Delegation PRIMARY KEY CLUSTERED (DelegationId),
    CONSTRAINT FK_Delegation_FromUser FOREIGN KEY (FromUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT FK_Delegation_ToUser FOREIGN KEY (ToUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT FK_Delegation_Role FOREIGN KEY (RoleId) REFERENCES apc.Role (RoleId),
    CONSTRAINT FK_Delegation_CreatedBy FOREIGN KEY (CreatedByUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT CK_Delegation_Window CHECK (EndsAt > StartsAt),
    CONSTRAINT CK_Delegation_NotSelf CHECK (FromUserId <> ToUserId)
);
GO

CREATE TABLE apc.BusinessUnit
(
    BusinessUnitId          int             NOT NULL IDENTITY(1, 1),
    Code                    nvarchar(40)    NOT NULL,
    Name                    nvarchar(200)   NOT NULL,
    ParentBusinessUnitId    int             NULL,
    /* NHLS, NICD, NIOH. Joint appointments stay NHLS staff with a separate eligibility flag. */
    InstituteCode           nvarchar(20)    NOT NULL,
    IsActive                bit             NOT NULL CONSTRAINT DF_BusinessUnit_IsActive DEFAULT (1),
    CONSTRAINT PK_BusinessUnit PRIMARY KEY CLUSTERED (BusinessUnitId),
    CONSTRAINT UQ_BusinessUnit_Code UNIQUE (Code),
    CONSTRAINT FK_BusinessUnit_Parent FOREIGN KEY (ParentBusinessUnitId) REFERENCES apc.BusinessUnit (BusinessUnitId)
);
GO

CREATE TABLE apc.Department
(
    DepartmentId        int             NOT NULL IDENTITY(1, 1),
    BusinessUnitId      int             NOT NULL,
    Code                nvarchar(40)    NOT NULL,
    Name                nvarchar(200)   NOT NULL,
    IsActive            bit             NOT NULL CONSTRAINT DF_Department_IsActive DEFAULT (1),
    CONSTRAINT PK_Department PRIMARY KEY CLUSTERED (DepartmentId),
    CONSTRAINT UQ_Department_Code UNIQUE (BusinessUnitId, Code),
    CONSTRAINT FK_Department_BusinessUnit FOREIGN KEY (BusinessUnitId) REFERENCES apc.BusinessUnit (BusinessUnitId)
);
GO

CREATE TABLE apc.Site
(
    SiteId              int             NOT NULL IDENTITY(1, 1),
    Code                nvarchar(40)    NOT NULL,
    Name                nvarchar(200)   NOT NULL,
    Province            nvarchar(80)    NOT NULL,
    IsActive            bit             NOT NULL CONSTRAINT DF_Site_IsActive DEFAULT (1),
    CONSTRAINT PK_Site PRIMARY KEY CLUSTERED (SiteId),
    CONSTRAINT UQ_Site_Code UNIQUE (Code)
);
GO

CREATE TABLE apc.Position
(
    PositionId          int             NOT NULL IDENTITY(1, 1),
    Code                nvarchar(40)    NOT NULL,
    Name                nvarchar(200)   NOT NULL,
    IsActive            bit             NOT NULL CONSTRAINT DF_Position_IsActive DEFAULT (1),
    CONSTRAINT PK_Position PRIMARY KEY CLUSTERED (PositionId),
    CONSTRAINT UQ_Position_Code UNIQUE (Code)
);
GO

/*
    Live employee profile (FR-002).
    HR may refresh this row. A submitted case keeps its own snapshot in apc.ApplicationApplicant,
    so a later HR change does not rewrite history. DiscrepancyNote is the applicant's report
    when the prepopulated value is wrong. The portal must not silently overwrite it.
*/
CREATE TABLE apc.EmployeeProfile
(
    EmployeeProfileId                   int             NOT NULL IDENTITY(1, 1),
    UserId                              int             NOT NULL,
    BusinessUnitId                      int             NULL,
    DepartmentId                        int             NULL,
    SiteId                              int             NULL,
    PositionId                          int             NULL,
    ManagerUserId                       int             NULL,
    Orcid                               nvarchar(19)    NULL,
    /* Staff, Trainee, JointAppointment */
    EmploymentCategory                  nvarchar(40)    NOT NULL,
    OtherInstitutionName                nvarchar(200)   NULL,
    /* Declined, Partial, NotApplicable. Required for joint appointees (BR-001). */
    OtherInstitutionFundingOutcome      nvarchar(40)    NULL,
    ProfileSource                       nvarchar(20)    NOT NULL CONSTRAINT DF_EmployeeProfile_Source DEFAULT (N'HR'),
    HrSyncedAt                          datetime2(0)    NULL,
    DiscrepancyNote                     nvarchar(1000)  NULL,
    UpdatedAt                           datetime2(0)    NOT NULL CONSTRAINT DF_EmployeeProfile_UpdatedAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_EmployeeProfile PRIMARY KEY CLUSTERED (EmployeeProfileId),
    CONSTRAINT UQ_EmployeeProfile_User UNIQUE (UserId),
    CONSTRAINT FK_EmployeeProfile_User FOREIGN KEY (UserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT FK_EmployeeProfile_BusinessUnit FOREIGN KEY (BusinessUnitId) REFERENCES apc.BusinessUnit (BusinessUnitId),
    CONSTRAINT FK_EmployeeProfile_Department FOREIGN KEY (DepartmentId) REFERENCES apc.Department (DepartmentId),
    CONSTRAINT FK_EmployeeProfile_Site FOREIGN KEY (SiteId) REFERENCES apc.Site (SiteId),
    CONSTRAINT FK_EmployeeProfile_Position FOREIGN KEY (PositionId) REFERENCES apc.Position (PositionId),
    CONSTRAINT FK_EmployeeProfile_Manager FOREIGN KEY (ManagerUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT CK_EmployeeProfile_Orcid CHECK (Orcid IS NULL OR Orcid LIKE N'[0-9][0-9][0-9][0-9]-[0-9][0-9][0-9][0-9]-[0-9][0-9][0-9][0-9]-[0-9][0-9][0-9][0-9X]')
);
GO

/* =============================================================================
   2. Configurable reference data and funding calls (FR-024)
   Lists are effective-dated so a policy change does not rewrite old cases.
   ============================================================================= */

CREATE TABLE apc.ReferenceList
(
    ReferenceListId     int             NOT NULL IDENTITY(1, 1),
    Code                nvarchar(60)    NOT NULL,
    Name                nvarchar(200)   NOT NULL,
    CONSTRAINT PK_ReferenceList PRIMARY KEY CLUSTERED (ReferenceListId),
    CONSTRAINT UQ_ReferenceList_Code UNIQUE (Code)
);
GO

CREATE TABLE apc.ReferenceValue
(
    ReferenceValueId    int             NOT NULL IDENTITY(1, 1),
    ReferenceListId     int             NOT NULL,
    Code                nvarchar(60)    NOT NULL,
    Name                nvarchar(200)   NOT NULL,
    SortOrder           int             NOT NULL,
    IsActive            bit             NOT NULL CONSTRAINT DF_ReferenceValue_IsActive DEFAULT (1),
    EffectiveFrom       datetime2(0)    NOT NULL CONSTRAINT DF_ReferenceValue_EffectiveFrom DEFAULT (SYSUTCDATETIME()),
    EffectiveTo         datetime2(0)    NULL,
    CONSTRAINT PK_ReferenceValue PRIMARY KEY CLUSTERED (ReferenceValueId),
    CONSTRAINT UQ_ReferenceValue_Code UNIQUE (ReferenceListId, Code),
    CONSTRAINT FK_ReferenceValue_List FOREIGN KEY (ReferenceListId) REFERENCES apc.ReferenceList (ReferenceListId)
);
GO

CREATE TABLE apc.Currency
(
    CurrencyCode        char(3)         NOT NULL,
    Name                nvarchar(80)    NOT NULL,
    IsActive            bit             NOT NULL CONSTRAINT DF_Currency_IsActive DEFAULT (1),
    CONSTRAINT PK_Currency PRIMARY KEY CLUSTERED (CurrencyCode)
);
GO

CREATE TABLE apc.CostCentre
(
    CostCentreId        int             NOT NULL IDENTITY(1, 1),
    Code                nvarchar(40)    NOT NULL,
    Name                nvarchar(200)   NOT NULL,
    FundCode            nvarchar(40)    NULL,
    IsActive            bit             NOT NULL CONSTRAINT DF_CostCentre_IsActive DEFAULT (1),
    CONSTRAINT PK_CostCentre PRIMARY KEY CLUSTERED (CostCentreId),
    CONSTRAINT UQ_CostCentre_Code UNIQUE (Code)
);
GO

CREATE TABLE apc.PublicHoliday
(
    HolidayDate         date            NOT NULL,
    Name                nvarchar(120)   NOT NULL,
    CONSTRAINT PK_PublicHoliday PRIMARY KEY CLUSTERED (HolidayDate)
);
GO

CREATE TABLE apc.FundingCall
(
    FundingCallId       int             NOT NULL IDENTITY(1, 1),
    Code                nvarchar(40)    NOT NULL,
    Name                nvarchar(200)   NOT NULL,
    OpensAt             datetime2(0)    NOT NULL,
    ClosesAt            datetime2(0)    NOT NULL,
    BudgetAmount        decimal(18, 2)  NULL,
    CurrencyCode        char(3)         NOT NULL,
    CriteriaSummary     nvarchar(max)   NULL,
    VersionNo           int             NOT NULL,
    IsPublished         bit             NOT NULL CONSTRAINT DF_FundingCall_IsPublished DEFAULT (0),
    EffectiveFrom       datetime2(0)    NOT NULL,
    EffectiveTo         datetime2(0)    NULL,
    CreatedByUserId     int             NOT NULL,
    CreatedAt           datetime2(0)    NOT NULL CONSTRAINT DF_FundingCall_CreatedAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_FundingCall PRIMARY KEY CLUSTERED (FundingCallId),
    CONSTRAINT UQ_FundingCall_CodeVersion UNIQUE (Code, VersionNo),
    CONSTRAINT FK_FundingCall_Currency FOREIGN KEY (CurrencyCode) REFERENCES apc.Currency (CurrencyCode),
    CONSTRAINT FK_FundingCall_CreatedBy FOREIGN KEY (CreatedByUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT CK_FundingCall_Window CHECK (ClosesAt > OpensAt)
);
GO

/* Full funding is considered for first or last author. Other positions are partial (BR-003). */
CREATE TABLE apc.FundingCap
(
    FundingCapId        int             NOT NULL IDENTITY(1, 1),
    FundingCallId       int             NOT NULL,
    /* First, Last, Other */
    AuthorPositionCode  nvarchar(20)    NOT NULL,
    MaxAmount           decimal(18, 2)  NOT NULL,
    CurrencyCode        char(3)         NOT NULL,
    EffectiveFrom       datetime2(0)    NOT NULL,
    EffectiveTo         datetime2(0)    NULL,
    CONSTRAINT PK_FundingCap PRIMARY KEY CLUSTERED (FundingCapId),
    CONSTRAINT FK_FundingCap_Call FOREIGN KEY (FundingCallId) REFERENCES apc.FundingCall (FundingCallId),
    CONSTRAINT FK_FundingCap_Currency FOREIGN KEY (CurrencyCode) REFERENCES apc.Currency (CurrencyCode),
    CONSTRAINT CK_FundingCap_Amount CHECK (MaxAmount >= 0)
);
GO

/* Who may approve, by amount band, call, fund source or exception type (BR-009). */
CREATE TABLE apc.ApprovalThreshold
(
    ApprovalThresholdId int             NOT NULL IDENTITY(1, 1),
    FundingCallId       int             NULL,
    MinAmount           decimal(18, 2)  NOT NULL,
    MaxAmount           decimal(18, 2)  NULL,
    RequiredRoleId      int             NOT NULL,
    SourceOfFunds       nvarchar(80)    NULL,
    ExceptionType       nvarchar(80)    NULL,
    EffectiveFrom       datetime2(0)    NOT NULL,
    EffectiveTo         datetime2(0)    NULL,
    CONSTRAINT PK_ApprovalThreshold PRIMARY KEY CLUSTERED (ApprovalThresholdId),
    CONSTRAINT FK_ApprovalThreshold_Call FOREIGN KEY (FundingCallId) REFERENCES apc.FundingCall (FundingCallId),
    CONSTRAINT FK_ApprovalThreshold_Role FOREIGN KEY (RequiredRoleId) REFERENCES apc.Role (RoleId),
    CONSTRAINT CK_ApprovalThreshold_Band CHECK (MaxAmount IS NULL OR MaxAmount >= MinAmount)
);
GO

/*
    Stable stages for dashboards and management reports.
    Status labels can change. Stage codes should not.
*/
CREATE TABLE apc.Stage
(
    StageId             int             NOT NULL IDENTITY(1, 1),
    Code                nvarchar(40)    NOT NULL,
    Name                nvarchar(120)   NOT NULL,
    SortOrder           int             NOT NULL,
    CONSTRAINT PK_Stage PRIMARY KEY CLUSTERED (StageId),
    CONSTRAINT UQ_Stage_Code UNIQUE (Code)
);
GO

CREATE TABLE apc.ApplicationStatus
(
    StatusId                int             NOT NULL IDENTITY(1, 1),
    Code                    nvarchar(60)    NOT NULL,
    Name                    nvarchar(120)   NOT NULL,
    StageId                 int             NOT NULL,
    IsTerminal              bit             NOT NULL,
    AllowsApplicantEdit     bit             NOT NULL,
    SortOrder               int             NOT NULL,
    IsActive                bit             NOT NULL CONSTRAINT DF_ApplicationStatus_IsActive DEFAULT (1),
    CONSTRAINT PK_ApplicationStatus PRIMARY KEY CLUSTERED (StatusId),
    CONSTRAINT UQ_ApplicationStatus_Code UNIQUE (Code),
    CONSTRAINT FK_ApplicationStatus_Stage FOREIGN KEY (StageId) REFERENCES apc.Stage (StageId)
);
GO

CREATE TABLE apc.SlaPolicy
(
    SlaPolicyId             int             NOT NULL IDENTITY(1, 1),
    FundingCallId           int             NULL,
    StatusId                int             NOT NULL,
    TargetWorkingDays       int             NOT NULL,
    ReminderAfterDays       int             NOT NULL,
    EscalateAfterDays       int             NOT NULL,
    EffectiveFrom           datetime2(0)    NOT NULL,
    EffectiveTo             datetime2(0)    NULL,
    CONSTRAINT PK_SlaPolicy PRIMARY KEY CLUSTERED (SlaPolicyId),
    CONSTRAINT FK_SlaPolicy_Call FOREIGN KEY (FundingCallId) REFERENCES apc.FundingCall (FundingCallId),
    CONSTRAINT FK_SlaPolicy_Status FOREIGN KEY (StatusId) REFERENCES apc.ApplicationStatus (StatusId),
    CONSTRAINT CK_SlaPolicy_Days CHECK (TargetWorkingDays > 0 AND ReminderAfterDays > 0 AND EscalateAfterDays > 0)
);
GO

CREATE TABLE apc.DocumentType
(
    DocumentTypeId      int             NOT NULL IDENTITY(1, 1),
    Code                nvarchar(60)    NOT NULL,
    Name                nvarchar(200)   NOT NULL,
    AllowedExtensions   nvarchar(100)   NOT NULL,
    MaxSizeMb           int             NOT NULL,
    IsActive            bit             NOT NULL CONSTRAINT DF_DocumentType_IsActive DEFAULT (1),
    CONSTRAINT PK_DocumentType PRIMARY KEY CLUSTERED (DocumentTypeId),
    CONSTRAINT UQ_DocumentType_Code UNIQUE (Code),
    CONSTRAINT CK_DocumentType_Size CHECK (MaxSizeMb > 0)
);
GO

CREATE TABLE apc.CallDocumentRequirement
(
    CallDocumentRequirementId   int             NOT NULL IDENTITY(1, 1),
    FundingCallId               int             NOT NULL,
    DocumentTypeId              int             NOT NULL,
    /* Always, BeforePayment, Conditional */
    RequiredWhen                nvarchar(40)    NOT NULL,
    SortOrder                   int             NOT NULL,
    CONSTRAINT PK_CallDocumentRequirement PRIMARY KEY CLUSTERED (CallDocumentRequirementId),
    CONSTRAINT FK_CallDocumentRequirement_Call FOREIGN KEY (FundingCallId) REFERENCES apc.FundingCall (FundingCallId),
    CONSTRAINT FK_CallDocumentRequirement_Type FOREIGN KEY (DocumentTypeId) REFERENCES apc.DocumentType (DocumentTypeId)
);
GO

CREATE TABLE apc.ChecklistTemplate
(
    ChecklistTemplateId int             NOT NULL IDENTITY(1, 1),
    FundingCallId       int             NOT NULL,
    Name                nvarchar(200)   NOT NULL,
    VersionNo           int             NOT NULL,
    EffectiveFrom       datetime2(0)    NOT NULL,
    EffectiveTo         datetime2(0)    NULL,
    CONSTRAINT PK_ChecklistTemplate PRIMARY KEY CLUSTERED (ChecklistTemplateId),
    CONSTRAINT UQ_ChecklistTemplate_Version UNIQUE (FundingCallId, VersionNo),
    CONSTRAINT FK_ChecklistTemplate_Call FOREIGN KEY (FundingCallId) REFERENCES apc.FundingCall (FundingCallId)
);
GO

CREATE TABLE apc.ChecklistTemplateItem
(
    ChecklistTemplateItemId int             NOT NULL IDENTITY(1, 1),
    ChecklistTemplateId     int             NOT NULL,
    Code                    nvarchar(60)    NOT NULL,
    Prompt                  nvarchar(500)   NOT NULL,
    SortOrder               int             NOT NULL,
    IsRequired              bit             NOT NULL CONSTRAINT DF_ChecklistTemplateItem_IsRequired DEFAULT (1),
    CONSTRAINT PK_ChecklistTemplateItem PRIMARY KEY CLUSTERED (ChecklistTemplateItemId),
    CONSTRAINT UQ_ChecklistTemplateItem_Code UNIQUE (ChecklistTemplateId, Code),
    CONSTRAINT FK_ChecklistTemplateItem_Template FOREIGN KEY (ChecklistTemplateId) REFERENCES apc.ChecklistTemplate (ChecklistTemplateId)
);
GO

CREATE TABLE apc.ReviewCriterion
(
    ReviewCriterionId   int             NOT NULL IDENTITY(1, 1),
    FundingCallId       int             NOT NULL,
    Code                nvarchar(60)    NOT NULL,
    Name                nvarchar(200)   NOT NULL,
    MaxScore            int             NOT NULL,
    SortOrder           int             NOT NULL,
    EffectiveFrom       datetime2(0)    NOT NULL,
    EffectiveTo         datetime2(0)    NULL,
    CONSTRAINT PK_ReviewCriterion PRIMARY KEY CLUSTERED (ReviewCriterionId),
    CONSTRAINT FK_ReviewCriterion_Call FOREIGN KEY (FundingCallId) REFERENCES apc.FundingCall (FundingCallId),
    CONSTRAINT CK_ReviewCriterion_MaxScore CHECK (MaxScore > 0)
);
GO

CREATE TABLE apc.LetterTemplate
(
    LetterTemplateId    int             NOT NULL IDENTITY(1, 1),
    /* Acknowledgement, Query, Approval, Decline, Closure */
    Code                nvarchar(40)    NOT NULL,
    Name                nvarchar(200)   NOT NULL,
    Subject             nvarchar(300)   NOT NULL,
    Body                nvarchar(max)   NOT NULL,
    VersionNo           int             NOT NULL,
    IsApproved          bit             NOT NULL CONSTRAINT DF_LetterTemplate_IsApproved DEFAULT (0),
    EffectiveFrom       datetime2(0)    NOT NULL,
    EffectiveTo         datetime2(0)    NULL,
    CreatedByUserId     int             NOT NULL,
    CreatedAt           datetime2(0)    NOT NULL CONSTRAINT DF_LetterTemplate_CreatedAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_LetterTemplate PRIMARY KEY CLUSTERED (LetterTemplateId),
    CONSTRAINT UQ_LetterTemplate_Version UNIQUE (Code, VersionNo),
    CONSTRAINT FK_LetterTemplate_CreatedBy FOREIGN KEY (CreatedByUserId) REFERENCES apc.AppUser (UserId)
);
GO

CREATE TABLE apc.PrivacyNotice
(
    PrivacyNoticeId     int             NOT NULL IDENTITY(1, 1),
    VersionNo           int             NOT NULL,
    Title               nvarchar(200)   NOT NULL,
    Body                nvarchar(max)   NOT NULL,
    EffectiveFrom       datetime2(0)    NOT NULL,
    EffectiveTo         datetime2(0)    NULL,
    CONSTRAINT PK_PrivacyNotice PRIMARY KEY CLUSTERED (PrivacyNoticeId),
    CONSTRAINT UQ_PrivacyNotice_Version UNIQUE (VersionNo)
);
GO

CREATE TABLE apc.RetentionClass
(
    RetentionClassId    int             NOT NULL IDENTITY(1, 1),
    Code                nvarchar(40)    NOT NULL,
    Name                nvarchar(200)   NOT NULL,
    RetainYears         int             NOT NULL,
    Notes               nvarchar(500)   NULL,
    CONSTRAINT PK_RetentionClass PRIMARY KEY CLUSTERED (RetentionClassId),
    CONSTRAINT UQ_RetentionClass_Code UNIQUE (Code),
    CONSTRAINT CK_RetentionClass_Years CHECK (RetainYears > 0)
);
GO

/* Material field changes that must go back through approval (BR-011). */
CREATE TABLE apc.ReapprovalRule
(
    ReapprovalRuleId    int             NOT NULL IDENTITY(1, 1),
    ChangeType          nvarchar(80)    NOT NULL,
    RequiresReapproval  bit             NOT NULL,
    RequiredRoleId      int             NULL,
    EffectiveFrom       datetime2(0)    NOT NULL,
    EffectiveTo         datetime2(0)    NULL,
    CONSTRAINT PK_ReapprovalRule PRIMARY KEY CLUSTERED (ReapprovalRuleId),
    CONSTRAINT FK_ReapprovalRule_Role FOREIGN KEY (RequiredRoleId) REFERENCES apc.Role (RoleId)
);
GO

CREATE TABLE apc.SystemSetting
(
    SystemSettingId     int             NOT NULL IDENTITY(1, 1),
    SettingKey          nvarchar(80)    NOT NULL,
    SettingValue        nvarchar(400)   NOT NULL,
    EffectiveFrom       datetime2(0)    NOT NULL,
    EffectiveTo         datetime2(0)    NULL,
    CONSTRAINT PK_SystemSetting PRIMARY KEY CLUSTERED (SystemSettingId)
);
GO

CREATE UNIQUE INDEX UQ_SystemSetting_Current
    ON apc.SystemSetting (SettingKey)
    WHERE EffectiveTo IS NULL;
GO

/* =============================================================================
   3. The case
   Section rows are versioned. IsCurrent = 1 is the row the workflow reads.
   A return-for-correction writes a new version and keeps the previous one (FR-007).
   ============================================================================= */

CREATE TABLE apc.CaseNumberCounter
(
    CalendarYear        int             NOT NULL,
    LastValue           int             NOT NULL,
    CONSTRAINT PK_CaseNumberCounter PRIMARY KEY CLUSTERED (CalendarYear),
    CONSTRAINT CK_CaseNumberCounter_Value CHECK (LastValue >= 0)
);
GO

CREATE TABLE apc.Application
(
    ApplicationId           int             NOT NULL IDENTITY(1, 1),
    CaseNumber              nvarchar(30)    NULL,
    FundingCallId           int             NOT NULL,
    ApplicantUserId         int             NOT NULL,
    StatusId                int             NOT NULL,
    QueueOwnerUserId        int             NULL,
    SubmittedAt             datetime2(0)    NULL,
    LastSavedAt             datetime2(0)    NOT NULL,
    RequestedAmount         decimal(18, 2)  NULL,
    ApprovedAmount          decimal(18, 2)  NULL,
    CurrencyCode            char(3)         NULL,
    WithdrawnAt             datetime2(0)    NULL,
    WithdrawalReason        nvarchar(500)   NULL,
    ClosedAt                datetime2(0)    NULL,
    CopiedFromApplicationId int             NULL,
    RetentionClassId        int             NULL,
    CreatedAt               datetime2(0)    NOT NULL CONSTRAINT DF_Application_CreatedAt DEFAULT (SYSUTCDATETIME()),
    CreatedByUserId         int             NOT NULL,
    ModifiedAt              datetime2(0)    NOT NULL CONSTRAINT DF_Application_ModifiedAt DEFAULT (SYSUTCDATETIME()),
    ModifiedByUserId        int             NOT NULL,
    RowVersion              rowversion      NOT NULL,
    CONSTRAINT PK_Application PRIMARY KEY CLUSTERED (ApplicationId),
    CONSTRAINT FK_Application_Call FOREIGN KEY (FundingCallId) REFERENCES apc.FundingCall (FundingCallId),
    CONSTRAINT FK_Application_Applicant FOREIGN KEY (ApplicantUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT FK_Application_Status FOREIGN KEY (StatusId) REFERENCES apc.ApplicationStatus (StatusId),
    CONSTRAINT FK_Application_Owner FOREIGN KEY (QueueOwnerUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT FK_Application_Currency FOREIGN KEY (CurrencyCode) REFERENCES apc.Currency (CurrencyCode),
    CONSTRAINT FK_Application_CopiedFrom FOREIGN KEY (CopiedFromApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_Application_Retention FOREIGN KEY (RetentionClassId) REFERENCES apc.RetentionClass (RetentionClassId),
    CONSTRAINT FK_Application_CreatedBy FOREIGN KEY (CreatedByUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT FK_Application_ModifiedBy FOREIGN KEY (ModifiedByUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT CK_Application_Amounts CHECK (
        (RequestedAmount IS NULL OR RequestedAmount >= 0)
        AND (ApprovedAmount IS NULL OR ApprovedAmount >= 0)
    )
);
GO

CREATE UNIQUE INDEX UQ_Application_CaseNumber
    ON apc.Application (CaseNumber)
    WHERE CaseNumber IS NOT NULL;
GO

CREATE INDEX IX_Application_Applicant_Status ON apc.Application (ApplicantUserId, StatusId);
CREATE INDEX IX_Application_Queue ON apc.Application (StatusId, QueueOwnerUserId, SubmittedAt);
GO

/* Frozen applicant section. One current row per case. */
CREATE TABLE apc.ApplicationApplicant
(
    ApplicationApplicantId          int             NOT NULL IDENTITY(1, 1),
    ApplicationId                   int             NOT NULL,
    VersionNo                       int             NOT NULL,
    IsCurrent                       bit             NOT NULL,
    EmployeeNumber                  nvarchar(30)    NOT NULL,
    FullName                        nvarchar(200)   NOT NULL,
    Email                           nvarchar(256)   NOT NULL,
    BusinessUnitId                  int             NULL,
    DepartmentId                    int             NULL,
    SiteId                          int             NULL,
    PositionId                      int             NULL,
    ManagerUserId                   int             NULL,
    Orcid                           nvarchar(19)    NULL,
    EmploymentCategory              nvarchar(40)    NOT NULL,
    OtherInstitutionName            nvarchar(200)   NULL,
    OtherInstitutionFundingOutcome  nvarchar(40)    NULL,
    DiscrepancyReported             nvarchar(1000)  NULL,
    SavedAt                         datetime2(0)    NOT NULL,
    SavedByUserId                   int             NOT NULL,
    CONSTRAINT PK_ApplicationApplicant PRIMARY KEY CLUSTERED (ApplicationApplicantId),
    CONSTRAINT UQ_ApplicationApplicant_Version UNIQUE (ApplicationId, VersionNo),
    CONSTRAINT FK_ApplicationApplicant_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_ApplicationApplicant_BusinessUnit FOREIGN KEY (BusinessUnitId) REFERENCES apc.BusinessUnit (BusinessUnitId),
    CONSTRAINT FK_ApplicationApplicant_Department FOREIGN KEY (DepartmentId) REFERENCES apc.Department (DepartmentId),
    CONSTRAINT FK_ApplicationApplicant_Site FOREIGN KEY (SiteId) REFERENCES apc.Site (SiteId),
    CONSTRAINT FK_ApplicationApplicant_Position FOREIGN KEY (PositionId) REFERENCES apc.Position (PositionId),
    CONSTRAINT FK_ApplicationApplicant_Manager FOREIGN KEY (ManagerUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT FK_ApplicationApplicant_SavedBy FOREIGN KEY (SavedByUserId) REFERENCES apc.AppUser (UserId)
);
GO

CREATE UNIQUE INDEX UQ_ApplicationApplicant_Current
    ON apc.ApplicationApplicant (ApplicationId)
    WHERE IsCurrent = 1;
GO

CREATE TABLE apc.ApplicationArticle
(
    ApplicationArticleId        int             NOT NULL IDENTITY(1, 1),
    ApplicationId               int             NOT NULL,
    VersionNo                   int             NOT NULL,
    IsCurrent                   bit             NOT NULL,
    ManuscriptTitle             nvarchar(500)   NOT NULL,
    /* Normalised title used only for duplicate comparison (BR-006). */
    ManuscriptTitleKey          nvarchar(500)   NOT NULL,
    PublicationTypeValueId      int             NULL,
    AbstractText                nvarchar(max)   NULL,
    ManuscriptDoi               nvarchar(200)   NULL,
    ManuscriptStatusValueId     int             NULL,
    AcceptanceDate              date            NULL,
    /* First, Last, Other */
    ApplicantAuthorPosition     nvarchar(20)    NULL,
    NhlsAffiliationWording      nvarchar(1000)  NULL,
    ResearchEthicsReference     nvarchar(200)   NULL,
    SavedAt                     datetime2(0)    NOT NULL,
    SavedByUserId               int             NOT NULL,
    CONSTRAINT PK_ApplicationArticle PRIMARY KEY CLUSTERED (ApplicationArticleId),
    CONSTRAINT UQ_ApplicationArticle_Version UNIQUE (ApplicationId, VersionNo),
    CONSTRAINT FK_ApplicationArticle_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_ApplicationArticle_PublicationType FOREIGN KEY (PublicationTypeValueId) REFERENCES apc.ReferenceValue (ReferenceValueId),
    CONSTRAINT FK_ApplicationArticle_ManuscriptStatus FOREIGN KEY (ManuscriptStatusValueId) REFERENCES apc.ReferenceValue (ReferenceValueId),
    CONSTRAINT FK_ApplicationArticle_SavedBy FOREIGN KEY (SavedByUserId) REFERENCES apc.AppUser (UserId)
);
GO

CREATE UNIQUE INDEX UQ_ApplicationArticle_Current
    ON apc.ApplicationArticle (ApplicationId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ApplicationArticle_Doi ON apc.ApplicationArticle (ManuscriptDoi) WHERE IsCurrent = 1 AND ManuscriptDoi IS NOT NULL;
CREATE INDEX IX_ApplicationArticle_TitleKey ON apc.ApplicationArticle (ManuscriptTitleKey) WHERE IsCurrent = 1;
GO

CREATE TABLE apc.Author
(
    AuthorId                int             NOT NULL IDENTITY(1, 1),
    ApplicationId           int             NOT NULL,
    VersionNo               int             NOT NULL,
    IsCurrent               bit             NOT NULL,
    SequenceNo              int             NOT NULL,
    FullName                nvarchar(200)   NOT NULL,
    Affiliation             nvarchar(300)   NULL,
    IsNhls                  bit             NOT NULL CONSTRAINT DF_Author_IsNhls DEFAULT (0),
    IsCorresponding         bit             NOT NULL CONSTRAINT DF_Author_IsCorresponding DEFAULT (0),
    Contribution            nvarchar(500)   NULL,
    Email                   nvarchar(256)   NULL,
    CONSTRAINT PK_Author PRIMARY KEY CLUSTERED (AuthorId),
    CONSTRAINT UQ_Author_Sequence UNIQUE (ApplicationId, VersionNo, SequenceNo),
    CONSTRAINT FK_Author_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT CK_Author_Sequence CHECK (SequenceNo > 0)
);
GO

CREATE INDEX IX_Author_Current ON apc.Author (ApplicationId, SequenceNo) WHERE IsCurrent = 1;
GO

/* Invitation-limited access for a co-author. Store the token hash, never the raw token. */
CREATE TABLE apc.CoAuthorInvite
(
    CoAuthorInviteId    int             NOT NULL IDENTITY(1, 1),
    ApplicationId       int             NOT NULL,
    AuthorId            int             NOT NULL,
    Email               nvarchar(256)   NOT NULL,
    TokenHash           nvarchar(128)   NOT NULL,
    ExpiresAt           datetime2(0)    NOT NULL,
    AcceptedAt          datetime2(0)    NULL,
    CreatedAt           datetime2(0)    NOT NULL CONSTRAINT DF_CoAuthorInvite_CreatedAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_CoAuthorInvite PRIMARY KEY CLUSTERED (CoAuthorInviteId),
    CONSTRAINT FK_CoAuthorInvite_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_CoAuthorInvite_Author FOREIGN KEY (AuthorId) REFERENCES apc.Author (AuthorId)
);
GO

CREATE TABLE apc.ApplicationJournal
(
    ApplicationJournalId    int             NOT NULL IDENTITY(1, 1),
    ApplicationId           int             NOT NULL,
    VersionNo               int             NOT NULL,
    IsCurrent               bit             NOT NULL,
    JournalName             nvarchar(300)   NOT NULL,
    PublisherName           nvarchar(300)   NOT NULL,
    Issn                    nvarchar(20)    NULL,
    Eissn                   nvarchar(20)    NULL,
    WebsiteUrl              nvarchar(500)   NULL,
    OpenAccessModelValueId  int             NULL,
    IndexingClaims          nvarchar(500)   NULL,
    WaiverRequested         bit             NOT NULL CONSTRAINT DF_ApplicationJournal_Waiver DEFAULT (0),
    WaiverDetails           nvarchar(1000)  NULL,
    /* Pending, Legitimate, Concern, Escalate, NotDhetAccredited, Predatory */
    ScreeningOutcome        nvarchar(40)    NOT NULL CONSTRAINT DF_ApplicationJournal_Screening DEFAULT (N'Pending'),
    IsDhetAccredited        bit             NULL,
    ScreeningEvidence       nvarchar(1000)  NULL,
    ScreenedByUserId        int             NULL,
    ScreenedAt              datetime2(0)    NULL,
    SavedAt                 datetime2(0)    NOT NULL,
    SavedByUserId           int             NOT NULL,
    CONSTRAINT PK_ApplicationJournal PRIMARY KEY CLUSTERED (ApplicationJournalId),
    CONSTRAINT UQ_ApplicationJournal_Version UNIQUE (ApplicationId, VersionNo),
    CONSTRAINT FK_ApplicationJournal_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_ApplicationJournal_OpenAccess FOREIGN KEY (OpenAccessModelValueId) REFERENCES apc.ReferenceValue (ReferenceValueId),
    CONSTRAINT FK_ApplicationJournal_ScreenedBy FOREIGN KEY (ScreenedByUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT FK_ApplicationJournal_SavedBy FOREIGN KEY (SavedByUserId) REFERENCES apc.AppUser (UserId)
);
GO

CREATE UNIQUE INDEX UQ_ApplicationJournal_Current
    ON apc.ApplicationJournal (ApplicationId)
    WHERE IsCurrent = 1;
GO

CREATE TABLE apc.ApplicationFee
(
    ApplicationFeeId            int             NOT NULL IDENTITY(1, 1),
    ApplicationId               int             NOT NULL,
    VersionNo                   int             NOT NULL,
    IsCurrent                   bit             NOT NULL,
    InvoiceNumber               nvarchar(80)    NULL,
    InvoiceDate                 date            NULL,
    ApcAmount                   decimal(18, 2)  NULL,
    CurrencyCode                char(3)         NULL,
    VatIncluded                 bit             NULL,
    VatAmount                   decimal(18, 2)  NULL,
    DiscountWaiverAmount        decimal(18, 2)  NOT NULL CONSTRAINT DF_ApplicationFee_Discount DEFAULT (0),
    ConfirmedCofundingAmount    decimal(18, 2)  NOT NULL CONSTRAINT DF_ApplicationFee_Cofunding DEFAULT (0),
    AmountRequested             decimal(18, 2)  NULL,
    ExchangeRate                decimal(18, 8)  NULL,
    ExchangeRateSource          nvarchar(120)   NULL,
    ExchangeRateDate            date            NULL,
    ZarEquivalent               decimal(18, 2)  NULL,
    CostCentreId                int             NULL,
    SavedAt                     datetime2(0)    NOT NULL,
    SavedByUserId               int             NOT NULL,
    CONSTRAINT PK_ApplicationFee PRIMARY KEY CLUSTERED (ApplicationFeeId),
    CONSTRAINT UQ_ApplicationFee_Version UNIQUE (ApplicationId, VersionNo),
    CONSTRAINT FK_ApplicationFee_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_ApplicationFee_Currency FOREIGN KEY (CurrencyCode) REFERENCES apc.Currency (CurrencyCode),
    CONSTRAINT FK_ApplicationFee_CostCentre FOREIGN KEY (CostCentreId) REFERENCES apc.CostCentre (CostCentreId),
    CONSTRAINT FK_ApplicationFee_SavedBy FOREIGN KEY (SavedByUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT CK_ApplicationFee_Amounts CHECK (
        (ApcAmount IS NULL OR ApcAmount >= 0)
        AND DiscountWaiverAmount >= 0
        AND ConfirmedCofundingAmount >= 0
        AND (AmountRequested IS NULL OR AmountRequested >= 0)
        AND (VatAmount IS NULL OR VatAmount >= 0)
        AND (ZarEquivalent IS NULL OR ZarEquivalent >= 0)
    )
);
GO

CREATE UNIQUE INDEX UQ_ApplicationFee_Current
    ON apc.ApplicationFee (ApplicationId)
    WHERE IsCurrent = 1;
GO

CREATE INDEX IX_ApplicationFee_Invoice
    ON apc.ApplicationFee (InvoiceNumber)
    WHERE IsCurrent = 1 AND InvoiceNumber IS NOT NULL;
GO

/* Every declared grant, donor, waiver and other source. Amount requested is calculated from these (BR-004). */
CREATE TABLE apc.CofundingSource
(
    CofundingSourceId   int             NOT NULL IDENTITY(1, 1),
    ApplicationId       int             NOT NULL,
    VersionNo           int             NOT NULL,
    IsCurrent           bit             NOT NULL,
    /* Grant, Donor, JointFaculty, Institutional, Waiver, Discount, Other */
    SourceType          nvarchar(40)    NOT NULL,
    SourceName          nvarchar(200)   NOT NULL,
    Amount              decimal(18, 2)  NOT NULL,
    CurrencyCode        char(3)         NOT NULL,
    IsConfirmed         bit             NOT NULL CONSTRAINT DF_CofundingSource_IsConfirmed DEFAULT (0),
    CONSTRAINT PK_CofundingSource PRIMARY KEY CLUSTERED (CofundingSourceId),
    CONSTRAINT FK_CofundingSource_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_CofundingSource_Currency FOREIGN KEY (CurrencyCode) REFERENCES apc.Currency (CurrencyCode),
    CONSTRAINT CK_CofundingSource_Amount CHECK (Amount >= 0)
);
GO

CREATE TABLE apc.Declaration
(
    DeclarationId                   int             NOT NULL IDENTITY(1, 1),
    ApplicationId                   int             NOT NULL,
    VersionNo                       int             NOT NULL,
    IsCurrent                       bit             NOT NULL,
    PrivacyNoticeId                 int             NOT NULL,
    AccuracyDeclared                bit             NOT NULL,
    OtherFundingDeclared            bit             NOT NULL,
    NoDuplicateDeclared             bit             NOT NULL,
    PublicationEthicsDeclared       bit             NOT NULL,
    PopiaAcknowledged               bit             NOT NULL,
    HasConflictOfInterest           bit             NOT NULL,
    ConflictDetails                 nvarchar(1000)  NULL,
    SignatureName                   nvarchar(200)   NOT NULL,
    SignedAt                        datetime2(0)    NOT NULL,
    IpAddress                       nvarchar(45)    NULL,
    CONSTRAINT PK_Declaration PRIMARY KEY CLUSTERED (DeclarationId),
    CONSTRAINT UQ_Declaration_Version UNIQUE (ApplicationId, VersionNo),
    CONSTRAINT FK_Declaration_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_Declaration_PrivacyNotice FOREIGN KEY (PrivacyNoticeId) REFERENCES apc.PrivacyNotice (PrivacyNoticeId)
);
GO

CREATE UNIQUE INDEX UQ_Declaration_Current
    ON apc.Declaration (ApplicationId)
    WHERE IsCurrent = 1;
GO

/* AAR reopens selected sections. The applicant can edit only those sections (FR-007). */
CREATE TABLE apc.SectionLock
(
    SectionLockId       int             NOT NULL IDENTITY(1, 1),
    ApplicationId       int             NOT NULL,
    /* Profile, Article, Authors, Journal, Fee, Declarations, Documents */
    SectionCode         nvarchar(40)    NOT NULL,
    IsOpenForApplicant  bit             NOT NULL,
    ReturnReason        nvarchar(1000)  NULL,
    DueAt               datetime2(0)    NULL,
    OpenedByUserId      int             NULL,
    OpenedAt            datetime2(0)    NULL,
    ClosedAt            datetime2(0)    NULL,
    CONSTRAINT PK_SectionLock PRIMARY KEY CLUSTERED (SectionLockId),
    CONSTRAINT UQ_SectionLock UNIQUE (ApplicationId, SectionCode),
    CONSTRAINT FK_SectionLock_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_SectionLock_OpenedBy FOREIGN KEY (OpenedByUserId) REFERENCES apc.AppUser (UserId)
);
GO

CREATE TABLE apc.Attachment
(
    AttachmentId        int             NOT NULL IDENTITY(1, 1),
    ApplicationId       int             NOT NULL,
    DocumentTypeId      int             NOT NULL,
    CurrentVersionNo    int             NOT NULL CONSTRAINT DF_Attachment_CurrentVersion DEFAULT (1),
    IsDeleted           bit             NOT NULL CONSTRAINT DF_Attachment_IsDeleted DEFAULT (0),
    CONSTRAINT PK_Attachment PRIMARY KEY CLUSTERED (AttachmentId),
    CONSTRAINT FK_Attachment_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_Attachment_DocumentType FOREIGN KEY (DocumentTypeId) REFERENCES apc.DocumentType (DocumentTypeId)
);
GO

/* File bytes live in storage. This table keeps the version trail (FR-008). */
CREATE TABLE apc.AttachmentVersion
(
    AttachmentVersionId int             NOT NULL IDENTITY(1, 1),
    AttachmentId        int             NOT NULL,
    VersionNo           int             NOT NULL,
    FileName            nvarchar(260)   NOT NULL,
    ContentType         nvarchar(120)   NOT NULL,
    SizeBytes           bigint          NOT NULL,
    StoragePath         nvarchar(500)   NOT NULL,
    Sha256              char(64)        NOT NULL,
    /* Pending, Clean, Rejected */
    ScanStatus          nvarchar(20)    NOT NULL CONSTRAINT DF_AttachmentVersion_ScanStatus DEFAULT (N'Pending'),
    ScanDetail          nvarchar(500)   NULL,
    UploadedByUserId    int             NOT NULL,
    UploadedAt          datetime2(0)    NOT NULL CONSTRAINT DF_AttachmentVersion_UploadedAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_AttachmentVersion PRIMARY KEY CLUSTERED (AttachmentVersionId),
    CONSTRAINT UQ_AttachmentVersion UNIQUE (AttachmentId, VersionNo),
    CONSTRAINT FK_AttachmentVersion_Attachment FOREIGN KEY (AttachmentId) REFERENCES apc.Attachment (AttachmentId),
    CONSTRAINT FK_AttachmentVersion_UploadedBy FOREIGN KEY (UploadedByUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT CK_AttachmentVersion_Size CHECK (SizeBytes > 0)
);
GO

/* Possible duplicate. Resolution is mandatory and recorded. Never a silent reject (BR-006). */
CREATE TABLE apc.DuplicateFlag
(
    DuplicateFlagId         int             NOT NULL IDENTITY(1, 1),
    ApplicationId           int             NOT NULL,
    MatchedApplicationId    int             NOT NULL,
    /* Title, Doi, Journal, Invoice, Applicant */
    MatchReason             nvarchar(40)    NOT NULL,
    /* Open, ConfirmedDuplicate, NotDuplicate */
    Status                  nvarchar(40)    NOT NULL CONSTRAINT DF_DuplicateFlag_Status DEFAULT (N'Open'),
    ResolutionNote          nvarchar(1000)  NULL,
    ResolvedByUserId        int             NULL,
    ResolvedAt              datetime2(0)    NULL,
    CreatedAt               datetime2(0)    NOT NULL CONSTRAINT DF_DuplicateFlag_CreatedAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_DuplicateFlag PRIMARY KEY CLUSTERED (DuplicateFlagId),
    CONSTRAINT FK_DuplicateFlag_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_DuplicateFlag_Matched FOREIGN KEY (MatchedApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_DuplicateFlag_ResolvedBy FOREIGN KEY (ResolvedByUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT CK_DuplicateFlag_NotSelf CHECK (ApplicationId <> MatchedApplicationId)
);
GO

/* =============================================================================
   4. Workflow: screening, endorsement, review, decision, exceptions
   ============================================================================= */

CREATE TABLE apc.StatusHistory
(
    StatusHistoryId     int             NOT NULL IDENTITY(1, 1),
    ApplicationId       int             NOT NULL,
    FromStatusId        int             NULL,
    ToStatusId          int             NOT NULL,
    ChangedByUserId     int             NOT NULL,
    ChangedAt           datetime2(0)    NOT NULL CONSTRAINT DF_StatusHistory_ChangedAt DEFAULT (SYSUTCDATETIME()),
    Comment             nvarchar(1000)  NULL,
    CONSTRAINT PK_StatusHistory PRIMARY KEY CLUSTERED (StatusHistoryId),
    CONSTRAINT FK_StatusHistory_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_StatusHistory_FromStatus FOREIGN KEY (FromStatusId) REFERENCES apc.ApplicationStatus (StatusId),
    CONSTRAINT FK_StatusHistory_ToStatus FOREIGN KEY (ToStatusId) REFERENCES apc.ApplicationStatus (StatusId),
    CONSTRAINT FK_StatusHistory_ChangedBy FOREIGN KEY (ChangedByUserId) REFERENCES apc.AppUser (UserId)
);
GO

CREATE INDEX IX_StatusHistory_Application ON apc.StatusHistory (ApplicationId, ChangedAt);
GO

/* Timer pauses only for an applicant action or one of these holds. */
CREATE TABLE apc.ApplicationHold
(
    ApplicationHoldId   int             NOT NULL IDENTITY(1, 1),
    ApplicationId       int             NOT NULL,
    Reason              nvarchar(500)   NOT NULL,
    StartedAt           datetime2(0)    NOT NULL,
    StartedByUserId     int             NOT NULL,
    EndedAt             datetime2(0)    NULL,
    EndedByUserId       int             NULL,
    CONSTRAINT PK_ApplicationHold PRIMARY KEY CLUSTERED (ApplicationHoldId),
    CONSTRAINT FK_ApplicationHold_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_ApplicationHold_StartedBy FOREIGN KEY (StartedByUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT FK_ApplicationHold_EndedBy FOREIGN KEY (EndedByUserId) REFERENCES apc.AppUser (UserId)
);
GO

CREATE TABLE apc.SlaTimer
(
    SlaTimerId          int             NOT NULL IDENTITY(1, 1),
    ApplicationId       int             NOT NULL,
    StatusId            int             NOT NULL,
    StartedAt           datetime2(0)    NOT NULL,
    DueAt               datetime2(0)    NOT NULL,
    PausedAt            datetime2(0)    NULL,
    PauseReason         nvarchar(200)   NULL,
    CompletedAt         datetime2(0)    NULL,
    CONSTRAINT PK_SlaTimer PRIMARY KEY CLUSTERED (SlaTimerId),
    CONSTRAINT FK_SlaTimer_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_SlaTimer_Status FOREIGN KEY (StatusId) REFERENCES apc.ApplicationStatus (StatusId)
);
GO

CREATE INDEX IX_SlaTimer_Open ON apc.SlaTimer (DueAt) WHERE CompletedAt IS NULL;
GO

/* Queue ownership history. Reassignment does not delete the previous row (FR-017). */
CREATE TABLE apc.Assignment
(
    AssignmentId        int             NOT NULL IDENTITY(1, 1),
    ApplicationId       int             NOT NULL,
    RoleId              int             NOT NULL,
    UserId              int             NOT NULL,
    AssignedAt          datetime2(0)    NOT NULL CONSTRAINT DF_Assignment_AssignedAt DEFAULT (SYSUTCDATETIME()),
    AssignedByUserId    int             NOT NULL,
    ReleasedAt          datetime2(0)    NULL,
    Reason              nvarchar(500)   NULL,
    CONSTRAINT PK_Assignment PRIMARY KEY CLUSTERED (AssignmentId),
    CONSTRAINT FK_Assignment_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_Assignment_Role FOREIGN KEY (RoleId) REFERENCES apc.Role (RoleId),
    CONSTRAINT FK_Assignment_User FOREIGN KEY (UserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT FK_Assignment_AssignedBy FOREIGN KEY (AssignedByUserId) REFERENCES apc.AppUser (UserId)
);
GO

CREATE TABLE apc.ScreeningResult
(
    ScreeningResultId           int             NOT NULL IDENTITY(1, 1),
    ApplicationId               int             NOT NULL,
    ChecklistTemplateItemId     int             NOT NULL,
    /* Pass, Fail, NotApplicable */
    Outcome                     nvarchar(20)    NOT NULL,
    Comment                     nvarchar(1000)  NULL,
    CompletedByUserId           int             NOT NULL,
    CompletedAt                 datetime2(0)    NOT NULL CONSTRAINT DF_ScreeningResult_CompletedAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_ScreeningResult PRIMARY KEY CLUSTERED (ScreeningResultId),
    CONSTRAINT UQ_ScreeningResult UNIQUE (ApplicationId, ChecklistTemplateItemId),
    CONSTRAINT FK_ScreeningResult_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_ScreeningResult_Item FOREIGN KEY (ChecklistTemplateItemId) REFERENCES apc.ChecklistTemplateItem (ChecklistTemplateItemId),
    CONSTRAINT FK_ScreeningResult_CompletedBy FOREIGN KEY (CompletedByUserId) REFERENCES apc.AppUser (UserId)
);
GO

CREATE TABLE apc.Endorsement
(
    EndorsementId       int             NOT NULL IDENTITY(1, 1),
    ApplicationId       int             NOT NULL,
    EndorserUserId      int             NOT NULL,
    /* Endorsed, NotEndorsed, Returned */
    Outcome             nvarchar(20)    NOT NULL,
    Comment             nvarchar(1000)  NULL,
    ActedAt             datetime2(0)    NOT NULL CONSTRAINT DF_Endorsement_ActedAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_Endorsement PRIMARY KEY CLUSTERED (EndorsementId),
    CONSTRAINT FK_Endorsement_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_Endorsement_Endorser FOREIGN KEY (EndorserUserId) REFERENCES apc.AppUser (UserId)
);
GO

CREATE TABLE apc.ReviewAssignment
(
    ReviewAssignmentId  int             NOT NULL IDENTITY(1, 1),
    ApplicationId       int             NOT NULL,
    ReviewerUserId      int             NOT NULL,
    AssignedByUserId    int             NOT NULL,
    AssignedAt          datetime2(0)    NOT NULL CONSTRAINT DF_ReviewAssignment_AssignedAt DEFAULT (SYSUTCDATETIME()),
    DueAt               datetime2(0)    NULL,
    /* Assigned, Conflicted, Submitted, Reassigned */
    State               nvarchar(20)    NOT NULL CONSTRAINT DF_ReviewAssignment_State DEFAULT (N'Assigned'),
    ReassignmentReason  nvarchar(500)   NULL,
    CONSTRAINT PK_ReviewAssignment PRIMARY KEY CLUSTERED (ReviewAssignmentId),
    CONSTRAINT FK_ReviewAssignment_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_ReviewAssignment_Reviewer FOREIGN KEY (ReviewerUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT FK_ReviewAssignment_AssignedBy FOREIGN KEY (AssignedByUserId) REFERENCES apc.AppUser (UserId)
);
GO

CREATE TABLE apc.ConflictDeclaration
(
    ConflictDeclarationId   int             NOT NULL IDENTITY(1, 1),
    ReviewAssignmentId      int             NOT NULL,
    HasConflict             bit             NOT NULL,
    Details                 nvarchar(1000)  NULL,
    DeclaredAt              datetime2(0)    NOT NULL CONSTRAINT DF_ConflictDeclaration_DeclaredAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_ConflictDeclaration PRIMARY KEY CLUSTERED (ConflictDeclarationId),
    CONSTRAINT UQ_ConflictDeclaration UNIQUE (ReviewAssignmentId),
    CONSTRAINT FK_ConflictDeclaration_Assignment FOREIGN KEY (ReviewAssignmentId) REFERENCES apc.ReviewAssignment (ReviewAssignmentId)
);
GO

CREATE TABLE apc.Review
(
    ReviewId                    int             NOT NULL IDENTITY(1, 1),
    ReviewAssignmentId          int             NOT NULL,
    /* RecommendApprove, RecommendPartial, RecommendDecline, RecommendDefer */
    Recommendation              nvarchar(40)    NOT NULL,
    ConfidentialComment         nvarchar(max)   NULL,
    ApplicantVisibleComment     nvarchar(max)   NULL,
    SubmittedAt                 datetime2(0)    NOT NULL CONSTRAINT DF_Review_SubmittedAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_Review PRIMARY KEY CLUSTERED (ReviewId),
    CONSTRAINT UQ_Review_Assignment UNIQUE (ReviewAssignmentId),
    CONSTRAINT FK_Review_Assignment FOREIGN KEY (ReviewAssignmentId) REFERENCES apc.ReviewAssignment (ReviewAssignmentId)
);
GO

CREATE TABLE apc.ReviewScore
(
    ReviewScoreId       int             NOT NULL IDENTITY(1, 1),
    ReviewId            int             NOT NULL,
    ReviewCriterionId   int             NOT NULL,
    Score               int             NOT NULL,
    Comment             nvarchar(1000)  NULL,
    CONSTRAINT PK_ReviewScore PRIMARY KEY CLUSTERED (ReviewScoreId),
    CONSTRAINT UQ_ReviewScore UNIQUE (ReviewId, ReviewCriterionId),
    CONSTRAINT FK_ReviewScore_Review FOREIGN KEY (ReviewId) REFERENCES apc.Review (ReviewId),
    CONSTRAINT FK_ReviewScore_Criterion FOREIGN KEY (ReviewCriterionId) REFERENCES apc.ReviewCriterion (ReviewCriterionId),
    CONSTRAINT CK_ReviewScore_Score CHECK (Score >= 0)
);
GO

CREATE TABLE apc.Decision
(
    DecisionId              int             NOT NULL IDENTITY(1, 1),
    ApplicationId           int             NOT NULL,
    DecisionByUserId        int             NOT NULL,
    /* Approved, PartiallyApproved, Declined, Deferred, ClarificationRequested */
    Outcome                 nvarchar(40)    NOT NULL,
    ApprovedAmount          decimal(18, 2)  NULL,
    CurrencyCode            char(3)         NULL,
    Conditions              nvarchar(max)   NULL,
    Rationale               nvarchar(max)   NOT NULL,
    ApprovalThresholdId     int             NULL,
    DelegationId            int             NULL,
    DecidedAt               datetime2(0)    NOT NULL CONSTRAINT DF_Decision_DecidedAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_Decision PRIMARY KEY CLUSTERED (DecisionId),
    CONSTRAINT FK_Decision_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_Decision_DecisionBy FOREIGN KEY (DecisionByUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT FK_Decision_Currency FOREIGN KEY (CurrencyCode) REFERENCES apc.Currency (CurrencyCode),
    CONSTRAINT FK_Decision_Threshold FOREIGN KEY (ApprovalThresholdId) REFERENCES apc.ApprovalThreshold (ApprovalThresholdId),
    CONSTRAINT FK_Decision_Delegation FOREIGN KEY (DelegationId) REFERENCES apc.Delegation (DelegationId)
);
GO

/* BR-008 (no self-approval, no overriding your own conflict) is enforced in the Service, not by a CHECK. */

CREATE TABLE apc.ExceptionRequest
(
    ExceptionRequestId  int             NOT NULL IDENTITY(1, 1),
    ApplicationId       int             NOT NULL,
    Category            nvarchar(80)    NOT NULL,
    Justification       nvarchar(max)   NOT NULL,
    RequestedByUserId   int             NOT NULL,
    RequestedAt         datetime2(0)    NOT NULL CONSTRAINT DF_ExceptionRequest_RequestedAt DEFAULT (SYSUTCDATETIME()),
    /* Pending, Approved, Declined */
    Decision            nvarchar(20)    NOT NULL CONSTRAINT DF_ExceptionRequest_Decision DEFAULT (N'Pending'),
    DecidedByUserId     int             NULL,
    DecidedAt           datetime2(0)    NULL,
    DecisionNote        nvarchar(max)   NULL,
    CONSTRAINT PK_ExceptionRequest PRIMARY KEY CLUSTERED (ExceptionRequestId),
    CONSTRAINT FK_ExceptionRequest_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_ExceptionRequest_RequestedBy FOREIGN KEY (RequestedByUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT FK_ExceptionRequest_DecidedBy FOREIGN KEY (DecidedByUserId) REFERENCES apc.AppUser (UserId)
);
GO

/* Messages on the case. IsConfidential = 1 is hidden from the applicant (FR-021). */
CREATE TABLE apc.CaseMessage
(
    CaseMessageId       int             NOT NULL IDENTITY(1, 1),
    ApplicationId       int             NOT NULL,
    AuthorUserId        int             NOT NULL,
    Body                nvarchar(max)   NOT NULL,
    IsConfidential      bit             NOT NULL CONSTRAINT DF_CaseMessage_IsConfidential DEFAULT (0),
    CreatedAt           datetime2(0)    NOT NULL CONSTRAINT DF_CaseMessage_CreatedAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_CaseMessage PRIMARY KEY CLUSTERED (CaseMessageId),
    CONSTRAINT FK_CaseMessage_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_CaseMessage_Author FOREIGN KEY (AuthorUserId) REFERENCES apc.AppUser (UserId)
);
GO

/* =============================================================================
   5. Finance and post-award
   Store a payee reference from the finance system. Do not store bank account numbers.
   ============================================================================= */

CREATE TABLE apc.FinanceVerification
(
    FinanceVerificationId   int             NOT NULL IDENTITY(1, 1),
    ApplicationId           int             NOT NULL,
    InvoiceVerified         bit             NOT NULL CONSTRAINT DF_FinanceVerification_InvoiceVerified DEFAULT (0),
    VendorPayeeReference    nvarchar(80)    NULL,
    PayableAmount           decimal(18, 2)  NULL,
    CurrencyCode            char(3)         NULL,
    CostCentreId            int             NULL,
    CommitmentReference     nvarchar(80)    NULL,
    CommitmentAmount        decimal(18, 2)  NULL,
    CommittedAt             datetime2(0)    NULL,
    Notes                   nvarchar(1000)  NULL,
    VerifiedByUserId        int             NULL,
    VerifiedAt              datetime2(0)    NULL,
    CONSTRAINT PK_FinanceVerification PRIMARY KEY CLUSTERED (FinanceVerificationId),
    CONSTRAINT UQ_FinanceVerification_Application UNIQUE (ApplicationId),
    CONSTRAINT FK_FinanceVerification_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_FinanceVerification_Currency FOREIGN KEY (CurrencyCode) REFERENCES apc.Currency (CurrencyCode),
    CONSTRAINT FK_FinanceVerification_CostCentre FOREIGN KEY (CostCentreId) REFERENCES apc.CostCentre (CostCentreId),
    CONSTRAINT FK_FinanceVerification_VerifiedBy FOREIGN KEY (VerifiedByUserId) REFERENCES apc.AppUser (UserId)
);
GO

CREATE TABLE apc.Payment
(
    PaymentId               int             NOT NULL IDENTITY(1, 1),
    ApplicationId           int             NOT NULL,
    /* Pending, InProcess, Paid, Failed, Recovered */
    Status                  nvarchar(20)    NOT NULL,
    Amount                  decimal(18, 2)  NULL,
    CurrencyCode            char(3)         NULL,
    PaidAt                  datetime2(0)    NULL,
    TransactionReference    nvarchar(80)    NULL,
    ProofAttachmentId       int             NULL,
    RecordedByUserId        int             NOT NULL,
    RecordedAt              datetime2(0)    NOT NULL CONSTRAINT DF_Payment_RecordedAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_Payment PRIMARY KEY CLUSTERED (PaymentId),
    CONSTRAINT FK_Payment_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_Payment_Currency FOREIGN KEY (CurrencyCode) REFERENCES apc.Currency (CurrencyCode),
    CONSTRAINT FK_Payment_Proof FOREIGN KEY (ProofAttachmentId) REFERENCES apc.Attachment (AttachmentId),
    CONSTRAINT FK_Payment_RecordedBy FOREIGN KEY (RecordedByUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT CK_Payment_PaidFields CHECK (
        Status <> N'Paid'
        OR (
            PaidAt IS NOT NULL
            AND Amount IS NOT NULL
            AND Amount >= 0
            AND CurrencyCode IS NOT NULL
            AND TransactionReference IS NOT NULL
            AND LEN(TransactionReference) > 0
        )
    )
);
GO

CREATE TABLE apc.PublicationEvidence
(
    PublicationEvidenceId       int             NOT NULL IDENTITY(1, 1),
    ApplicationId               int             NOT NULL,
    Doi                         nvarchar(200)   NULL,
    PublicationUrl              nvarchar(500)   NULL,
    Citation                    nvarchar(1000)  NULL,
    PublicationDate             date            NULL,
    AcknowledgementAttachmentId int             NULL,
    IsComplete                  bit             NOT NULL CONSTRAINT DF_PublicationEvidence_IsComplete DEFAULT (0),
    RecordedByUserId            int             NULL,
    RecordedAt                  datetime2(0)    NULL,
    CONSTRAINT PK_PublicationEvidence PRIMARY KEY CLUSTERED (PublicationEvidenceId),
    CONSTRAINT UQ_PublicationEvidence_Application UNIQUE (ApplicationId),
    CONSTRAINT FK_PublicationEvidence_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_PublicationEvidence_Attachment FOREIGN KEY (AcknowledgementAttachmentId) REFERENCES apc.Attachment (AttachmentId),
    CONSTRAINT FK_PublicationEvidence_RecordedBy FOREIGN KEY (RecordedByUserId) REFERENCES apc.AppUser (UserId)
);
GO

/* =============================================================================
   6. Letters, notifications, support, audit, retention
   ============================================================================= */

CREATE TABLE apc.GeneratedLetter
(
    GeneratedLetterId   int             NOT NULL IDENTITY(1, 1),
    ApplicationId       int             NOT NULL,
    LetterTemplateId    int             NOT NULL,
    VersionNo           int             NOT NULL,
    StoragePath         nvarchar(500)   NOT NULL,
    GeneratedByUserId   int             NOT NULL,
    GeneratedAt         datetime2(0)    NOT NULL CONSTRAINT DF_GeneratedLetter_GeneratedAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_GeneratedLetter PRIMARY KEY CLUSTERED (GeneratedLetterId),
    CONSTRAINT UQ_GeneratedLetter_Version UNIQUE (ApplicationId, LetterTemplateId, VersionNo),
    CONSTRAINT FK_GeneratedLetter_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_GeneratedLetter_Template FOREIGN KEY (LetterTemplateId) REFERENCES apc.LetterTemplate (LetterTemplateId),
    CONSTRAINT FK_GeneratedLetter_GeneratedBy FOREIGN KEY (GeneratedByUserId) REFERENCES apc.AppUser (UserId)
);
GO

CREATE TABLE apc.Notification
(
    NotificationId      bigint          NOT NULL IDENTITY(1, 1),
    ApplicationId       int             NULL,
    EventCode           nvarchar(80)    NOT NULL,
    RecipientUserId     int             NULL,
    RecipientEmail      nvarchar(256)   NULL,
    LetterTemplateId    int             NULL,
    /* Email, InPortal */
    Channel             nvarchar(20)    NOT NULL,
    Subject             nvarchar(300)   NOT NULL,
    Body                nvarchar(max)   NOT NULL,
    /* Queued, Sent, Failed */
    Status              nvarchar(20)    NOT NULL CONSTRAINT DF_Notification_Status DEFAULT (N'Queued'),
    RetryCount          int             NOT NULL CONSTRAINT DF_Notification_RetryCount DEFAULT (0),
    LastError           nvarchar(1000)  NULL,
    CreatedAt           datetime2(0)    NOT NULL CONSTRAINT DF_Notification_CreatedAt DEFAULT (SYSUTCDATETIME()),
    SentAt              datetime2(0)    NULL,
    CONSTRAINT PK_Notification PRIMARY KEY CLUSTERED (NotificationId),
    CONSTRAINT FK_Notification_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_Notification_Recipient FOREIGN KEY (RecipientUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT FK_Notification_Template FOREIGN KEY (LetterTemplateId) REFERENCES apc.LetterTemplate (LetterTemplateId)
);
GO

CREATE INDEX IX_Notification_Queue ON apc.Notification (Status, CreatedAt);
GO

CREATE TABLE apc.SupportRequest
(
    SupportRequestId    int             NOT NULL IDENTITY(1, 1),
    ApplicationId       int             NULL,
    RaisedByUserId      int             NOT NULL,
    Subject             nvarchar(200)   NOT NULL,
    Body                nvarchar(max)   NOT NULL,
    /* Open, InProgress, Closed */
    Status              nvarchar(20)    NOT NULL CONSTRAINT DF_SupportRequest_Status DEFAULT (N'Open'),
    CreatedAt           datetime2(0)    NOT NULL CONSTRAINT DF_SupportRequest_CreatedAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_SupportRequest PRIMARY KEY CLUSTERED (SupportRequestId),
    CONSTRAINT FK_SupportRequest_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_SupportRequest_RaisedBy FOREIGN KEY (RaisedByUserId) REFERENCES apc.AppUser (UserId)
);
GO

CREATE TABLE apc.SupportNote
(
    SupportNoteId       int             NOT NULL IDENTITY(1, 1),
    SupportRequestId    int             NOT NULL,
    AuthorUserId        int             NOT NULL,
    Note                nvarchar(max)   NOT NULL,
    IsConfidential      bit             NOT NULL CONSTRAINT DF_SupportNote_IsConfidential DEFAULT (1),
    CreatedAt           datetime2(0)    NOT NULL CONSTRAINT DF_SupportNote_CreatedAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_SupportNote PRIMARY KEY CLUSTERED (SupportNoteId),
    CONSTRAINT FK_SupportNote_Request FOREIGN KEY (SupportRequestId) REFERENCES apc.SupportRequest (SupportRequestId),
    CONSTRAINT FK_SupportNote_Author FOREIGN KEY (AuthorUserId) REFERENCES apc.AppUser (UserId)
);
GO

CREATE TABLE apc.AuditEvent
(
    AuditEventId        bigint          NOT NULL IDENTITY(1, 1),
    OccurredAt          datetime2(0)    NOT NULL CONSTRAINT DF_AuditEvent_OccurredAt DEFAULT (SYSUTCDATETIME()),
    UserId              int             NULL,
    /* Login, Logout, FieldChange, Submit, Withdraw, Upload, Download, Assignment, Decision, Export, ConfigChange, Integration */
    EventType           nvarchar(80)    NOT NULL,
    EntityName          nvarchar(80)    NOT NULL,
    EntityId            nvarchar(40)    NOT NULL,
    ApplicationId       int             NULL,
    IpAddress           nvarchar(45)    NULL,
    Summary             nvarchar(500)   NULL,
    CONSTRAINT PK_AuditEvent PRIMARY KEY CLUSTERED (AuditEventId),
    CONSTRAINT FK_AuditEvent_User FOREIGN KEY (UserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT FK_AuditEvent_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId)
);
GO

CREATE INDEX IX_AuditEvent_Application ON apc.AuditEvent (ApplicationId, OccurredAt);
CREATE INDEX IX_AuditEvent_Entity ON apc.AuditEvent (EntityName, EntityId, OccurredAt);
GO

CREATE TABLE apc.AuditFieldChange
(
    AuditFieldChangeId  bigint          NOT NULL IDENTITY(1, 1),
    AuditEventId        bigint          NOT NULL,
    FieldName           nvarchar(128)   NOT NULL,
    OldValue            nvarchar(max)   NULL,
    NewValue            nvarchar(max)   NULL,
    CONSTRAINT PK_AuditFieldChange PRIMARY KEY CLUSTERED (AuditFieldChangeId),
    CONSTRAINT FK_AuditFieldChange_Event FOREIGN KEY (AuditEventId) REFERENCES apc.AuditEvent (AuditEventId)
);
GO

CREATE TABLE apc.ExportLog
(
    ExportLogId         int             NOT NULL IDENTITY(1, 1),
    UserId              int             NOT NULL,
    ExportType          nvarchar(80)    NOT NULL,
    FilterJson          nvarchar(max)   NULL,
    RowCount            int             NOT NULL,
    OccurredAt          datetime2(0)    NOT NULL CONSTRAINT DF_ExportLog_OccurredAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_ExportLog PRIMARY KEY CLUSTERED (ExportLogId),
    CONSTRAINT FK_ExportLog_User FOREIGN KEY (UserId) REFERENCES apc.AppUser (UserId)
);
GO

CREATE TABLE apc.LegalHold
(
    LegalHoldId         int             NOT NULL IDENTITY(1, 1),
    ApplicationId       int             NOT NULL,
    Reason              nvarchar(500)   NOT NULL,
    PlacedByUserId      int             NOT NULL,
    PlacedAt            datetime2(0)    NOT NULL CONSTRAINT DF_LegalHold_PlacedAt DEFAULT (SYSUTCDATETIME()),
    ReleasedAt          datetime2(0)    NULL,
    ReleasedByUserId    int             NULL,
    CONSTRAINT PK_LegalHold PRIMARY KEY CLUSTERED (LegalHoldId),
    CONSTRAINT FK_LegalHold_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_LegalHold_PlacedBy FOREIGN KEY (PlacedByUserId) REFERENCES apc.AppUser (UserId),
    CONSTRAINT FK_LegalHold_ReleasedBy FOREIGN KEY (ReleasedByUserId) REFERENCES apc.AppUser (UserId)
);
GO

CREATE TABLE apc.DisposalLog
(
    DisposalLogId       int             NOT NULL IDENTITY(1, 1),
    ApplicationId       int             NOT NULL,
    RetentionClassId    int             NOT NULL,
    ApprovedByUserId    int             NOT NULL,
    DisposedAt          datetime2(0)    NOT NULL,
    Method              nvarchar(200)   NOT NULL,
    CONSTRAINT PK_DisposalLog PRIMARY KEY CLUSTERED (DisposalLogId),
    CONSTRAINT FK_DisposalLog_Application FOREIGN KEY (ApplicationId) REFERENCES apc.Application (ApplicationId),
    CONSTRAINT FK_DisposalLog_Retention FOREIGN KEY (RetentionClassId) REFERENCES apc.RetentionClass (RetentionClassId),
    CONSTRAINT FK_DisposalLog_ApprovedBy FOREIGN KEY (ApprovedByUserId) REFERENCES apc.AppUser (UserId)
);
GO

/* SSO, HR, email and finance calls. Store status and a short summary, not full payloads with personal data. */
CREATE TABLE apc.IntegrationLog
(
    IntegrationLogId    bigint          NOT NULL IDENTITY(1, 1),
    SystemName          nvarchar(40)    NOT NULL,
    Direction           nvarchar(10)    NOT NULL,
    CorrelationId       nvarchar(80)    NULL,
    Status              nvarchar(20)    NOT NULL,
    Summary             nvarchar(500)   NULL,
    OccurredAt          datetime2(0)    NOT NULL CONSTRAINT DF_IntegrationLog_OccurredAt DEFAULT (SYSUTCDATETIME()),
    CONSTRAINT PK_IntegrationLog PRIMARY KEY CLUSTERED (IntegrationLogId)
);
GO

/* =============================================================================
   7. Queue view for dashboards (FR-023)
   Age is calendar days. Working-day maths belongs in the Service, using apc.PublicHoliday.
   ============================================================================= */

CREATE VIEW apc.vw_ApplicationQueue
AS
SELECT
    a.ApplicationId,
    a.CaseNumber,
    a.ApplicantUserId,
    applicant.FullName AS ApplicantName,
    a.StatusId,
    st.Code AS StatusCode,
    st.Name AS StatusName,
    sg.Code AS StageCode,
    sg.Name AS StageName,
    a.QueueOwnerUserId,
    ownerUser.FullName AS QueueOwnerName,
    a.FundingCallId,
    a.RequestedAmount,
    a.ApprovedAmount,
    a.CurrencyCode,
    a.SubmittedAt,
    a.LastSavedAt,
    CASE
        WHEN a.SubmittedAt IS NULL THEN NULL
        ELSE DATEDIFF(DAY, a.SubmittedAt, SYSUTCDATETIME())
    END AS AgeDays,
    timer.DueAt,
    CASE
        WHEN timer.DueAt IS NULL OR timer.CompletedAt IS NOT NULL THEN NULL
        WHEN timer.DueAt >= SYSUTCDATETIME() THEN DATEDIFF(DAY, SYSUTCDATETIME(), timer.DueAt)
        ELSE 0
    END AS DaysRemaining,
    CASE
        WHEN timer.DueAt IS NULL OR timer.CompletedAt IS NOT NULL THEN 0
        WHEN timer.DueAt < SYSUTCDATETIME() THEN DATEDIFF(DAY, timer.DueAt, SYSUTCDATETIME())
        ELSE 0
    END AS OverdueDays
FROM apc.Application AS a
INNER JOIN apc.ApplicationStatus AS st ON st.StatusId = a.StatusId
INNER JOIN apc.Stage AS sg ON sg.StageId = st.StageId
INNER JOIN apc.AppUser AS applicant ON applicant.UserId = a.ApplicantUserId
LEFT JOIN apc.AppUser AS ownerUser ON ownerUser.UserId = a.QueueOwnerUserId
LEFT JOIN apc.SlaTimer AS timer
    ON timer.ApplicationId = a.ApplicationId
   AND timer.StatusId = a.StatusId
   AND timer.CompletedAt IS NULL;
GO

/* =============================================================================
   8. Seed data
   ============================================================================= */

SET IDENTITY_INSERT apc.Role ON;
INSERT INTO apc.Role (RoleId, Code, Name, Description) VALUES
(1, N'Applicant',           N'Applicant / NHLS researcher',     N'Create, submit, correct and track own applications.'),
(2, N'CoAuthor',            N'Co-author / collaborator',        N'Invitation-limited contribution confirmation.'),
(3, N'Hod',                 N'HOD / supervisor',                N'Endorse assigned applications where policy requires it.'),
(4, N'AarAdministrator',    N'AAR administrator',               N'Screen, query, route, configure calls and close records.'),
(5, N'ResearchManager',     N'Research manager',                N'Assess assigned applications and recommend.'),
(6, N'NationalManager',     N'National manager',                N'Approve, decline, defer or request clarification.'),
(7, N'FinanceOfficer',      N'Finance officer',                 N'Verify invoices, record commitment and payment.'),
(8, N'SystemAdministrator', N'System administrator',            N'Technical configuration and roles. No business decision rights.'),
(9, N'Auditor',             N'Auditor / read-only oversight',   N'Read-only, time-bound, logged access.');
SET IDENTITY_INSERT apc.Role OFF;
GO

SET IDENTITY_INSERT apc.Stage ON;
INSERT INTO apc.Stage (StageId, Code, Name, SortOrder) VALUES
(1, N'Draft',        N'Draft',            1),
(2, N'Screening',    N'Screening',        2),
(3, N'Endorsement',  N'Endorsement',      3),
(4, N'Review',       N'Review',           4),
(5, N'Decision',     N'Decision',         5),
(6, N'Finance',      N'Finance',          6),
(7, N'Payment',      N'Payment',          7),
(8, N'PostAward',    N'Post-award',       8),
(9, N'Closed',       N'Closed',           9),
(10, N'Withdrawn',   N'Withdrawn',        10);
SET IDENTITY_INSERT apc.Stage OFF;
GO

SET IDENTITY_INSERT apc.ApplicationStatus ON;
INSERT INTO apc.ApplicationStatus (StatusId, Code, Name, StageId, IsTerminal, AllowsApplicantEdit, SortOrder) VALUES
(1,  N'Draft',                              N'Draft',                              1,  0, 1, 1),
(2,  N'Submitted',                          N'Submitted',                          2,  0, 0, 2),
(3,  N'UnderAdministrativeScreening',       N'Under administrative screening',     2,  0, 0, 3),
(4,  N'ReturnedForCorrection',              N'Returned for correction',            2,  0, 1, 4),
(5,  N'Resubmitted',                        N'Resubmitted',                        2,  0, 0, 5),
(6,  N'AwaitingEndorsement',                N'Awaiting endorsement',               3,  0, 0, 6),
(7,  N'UnderReview',                        N'Under review',                       4,  0, 0, 7),
(8,  N'AwaitingDecision',                   N'Awaiting decision',                  5,  0, 0, 8),
(9,  N'Approved',                           N'Approved',                           5,  0, 0, 9),
(10, N'PartiallyApproved',                  N'Partially approved',                 5,  0, 0, 10),
(11, N'Declined',                           N'Declined',                           9,  1, 0, 11),
(12, N'Deferred',                           N'Deferred',                           5,  0, 0, 12),
(13, N'Withdrawn',                          N'Withdrawn',                          10, 1, 0, 13),
(14, N'FinanceVerification',                N'Finance verification',               6,  0, 0, 14),
(15, N'PaymentInProcess',                   N'Payment in process',                 7,  0, 0, 15),
(16, N'Paid',                               N'Paid',                               7,  0, 0, 16),
(17, N'AwaitingFinalPublicationEvidence',   N'Awaiting final publication evidence',8,  0, 1, 17),
(18, N'Closed',                             N'Closed',                             9,  1, 0, 18);
SET IDENTITY_INSERT apc.ApplicationStatus OFF;
GO

INSERT INTO apc.Currency (CurrencyCode, Name) VALUES
('ZAR', N'South African rand'),
('USD', N'US dollar'),
('EUR', N'Euro'),
('GBP', N'Pound sterling');
GO

SET IDENTITY_INSERT apc.DocumentType ON;
INSERT INTO apc.DocumentType (DocumentTypeId, Code, Name, AllowedExtensions, MaxSizeMb) VALUES
(1, N'ProofOfAcceptance',   N'Proof of acceptance',                 N'pdf',            15),
(2, N'PublisherInvoice',    N'Publisher invoice or quotation',      N'pdf',            15),
(3, N'Manuscript',          N'Manuscript or accepted version',      N'pdf,docx',       25),
(4, N'JournalEvidence',     N'Journal evidence',                    N'pdf',            15),
(5, N'HodEndorsement',      N'HOD endorsement',                     N'pdf',            15),
(6, N'FundingEvidence',     N'Other funding or waiver evidence',    N'pdf',            15),
(7, N'Additional',          N'Additional supporting document',      N'pdf,docx',       20),
(8, N'PaymentProof',        N'Proof of payment',                    N'pdf',            15),
(9, N'Acknowledgement',     N'Publication acknowledgement',         N'pdf',            15);
SET IDENTITY_INSERT apc.DocumentType OFF;
GO

INSERT INTO apc.ReferenceList (Code, Name) VALUES
(N'PublicationType',    N'Publication type'),
(N'ManuscriptStatus',   N'Manuscript status'),
(N'OpenAccessModel',    N'Open-access model'),
(N'IndexingClaim',      N'Indexing claim'),
(N'EmploymentCategory', N'Employment category'),
(N'ExceptionCategory',  N'Exception category');
GO

INSERT INTO apc.ReferenceValue (ReferenceListId, Code, Name, SortOrder)
SELECT l.ReferenceListId, v.Code, v.Name, v.SortOrder
FROM apc.ReferenceList AS l
INNER JOIN (VALUES
    (N'PublicationType',    N'OriginalArticle', N'Original article',              1),
    (N'PublicationType',    N'Review',          N'Review',                        2),
    (N'PublicationType',    N'ShortCommunication', N'Short communication',        3),
    (N'PublicationType',    N'Other',           N'Other',                         4),
    (N'ManuscriptStatus',   N'Planned',         N'Planned submission',            1),
    (N'ManuscriptStatus',   N'Submitted',       N'Submitted to journal',          2),
    (N'ManuscriptStatus',   N'Accepted',        N'Accepted',                      3),
    (N'ManuscriptStatus',   N'InPress',         N'In press',                      4),
    (N'OpenAccessModel',    N'Gold',            N'Gold',                          1),
    (N'OpenAccessModel',    N'Hybrid',          N'Hybrid',                        2),
    (N'OpenAccessModel',    N'Other',           N'Other',                         3),
    (N'IndexingClaim',      N'Doaj',            N'DOAJ',                          1),
    (N'IndexingClaim',      N'Scopus',          N'Scopus',                        2),
    (N'IndexingClaim',      N'WebOfScience',    N'Web of Science',                3),
    (N'IndexingClaim',      N'Pubmed',          N'PubMed',                        4),
    (N'EmploymentCategory', N'Staff',           N'NHLS staff',                    1),
    (N'EmploymentCategory', N'Trainee',         N'Trainee',                       2),
    (N'EmploymentCategory', N'JointAppointment',N'Joint appointment',             3),
    (N'ExceptionCategory',  N'Journal',         N'Journal exception',             1),
    (N'ExceptionCategory',  N'Cap',             N'Cap exception',                 2),
    (N'ExceptionCategory',  N'Eligibility',     N'Eligibility exception',         3),
    (N'ExceptionCategory',  N'Timing',          N'Timing exception',              4)
) AS v(ListCode, Code, Name, SortOrder) ON v.ListCode = l.Code;
GO

/* Confirm these dates against the official South African calendar before go-live. */
INSERT INTO apc.PublicHoliday (HolidayDate, Name) VALUES
('2026-01-01', N'New Year''s Day'),
('2026-03-21', N'Human Rights Day'),
('2026-04-03', N'Good Friday'),
('2026-04-06', N'Family Day'),
('2026-04-27', N'Freedom Day'),
('2026-05-01', N'Workers'' Day'),
('2026-06-16', N'Youth Day'),
('2026-08-09', N'National Women''s Day'),
('2026-09-24', N'Heritage Day'),
('2026-12-16', N'Day of Reconciliation'),
('2026-12-25', N'Christmas Day'),
('2026-12-26', N'Day of Goodwill');
GO

INSERT INTO apc.SystemSetting (SettingKey, SettingValue, EffectiveFrom) VALUES
(N'CaseNumberPrefix', N'APC', SYSUTCDATETIME()),
(N'MaxUploadMb',      N'25',  SYSUTCDATETIME());
GO

INSERT INTO apc.RetentionClass (Code, Name, RetainYears, Notes) VALUES
(N'FundingCase', N'APC funding case', 7, N'Placeholder. Replace the period once NHLS records, finance, legal and AAR have approved it.');
GO

/*
    Decision self-approval (BR-008) cannot be a cross-table CHECK in SQL Server.
    Enforce it in the Service on every approve, decline, defer and clarification action:

        decision user <> application.ApplicantUserId
        and the user has no unresolved conflict on that case
        and an active delegation, if used, has StartsAt <= now < EndsAt and RevokedAt is null
*/
