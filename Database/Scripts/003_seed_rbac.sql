/*
Optional reset for an intentional full reseed; this removes all existing rules:
DELETE FROM dbo.WorkflowPermissions;
DELETE FROM dbo.FieldPermissions;

This seed reconciles the TeamMate workflow and field matrix rows it owns. Existing unrelated role grants are retained.
Action.Rejected is a workflow decision label, not a persisted ActionStatus value;
the service records the return-to-Open outcome while preserving the rejection reason.
EffectivenessRating and User.Role are policy field names, not columns in 001_schema.
EffectivenessRating defaults to no view or edit for roles other than GRA and Reviewer.
*/
SET NOCOUNT ON;
SET XACT_ABORT ON;

BEGIN TRY
    BEGIN TRANSACTION;

    DECLARE @Roles TABLE (Name NVARCHAR(100) NOT NULL PRIMARY KEY);
    INSERT INTO @Roles (Name)
    VALUES (N'GRA'), (N'LeadAuditor'), (N'AssuranceCoordinator'), (N'Auditee'),
           (N'ActionParty'), (N'Reviewer'), (N'Sponsor'), (N'SuperAdmin');

    IF EXISTS (
        SELECT 1
        FROM @Roles AS expected
        WHERE NOT EXISTS (SELECT 1 FROM dbo.Roles AS actual WHERE actual.Name = expected.Name)
    )
        THROW 51000, 'RBAC seed requires all eight roles from 001_schema.sql.', 1;

    DECLARE @WorkflowRules TABLE (
        RoleName NVARCHAR(100) NOT NULL,
        EntityType NVARCHAR(100) NOT NULL,
        CurrentStatus NVARCHAR(100) NOT NULL,
        TargetStatus NVARCHAR(100) NOT NULL,
        CanView BIT NOT NULL,
        CanEdit BIT NOT NULL,
        CanApprove BIT NOT NULL,
        CanReopen BIT NOT NULL,
        CanDelete BIT NOT NULL,
        PRIMARY KEY (RoleName, EntityType, CurrentStatus, TargetStatus)
    );

    INSERT INTO @WorkflowRules
        (RoleName, EntityType, CurrentStatus, TargetStatus, CanView, CanEdit, CanApprove, CanReopen, CanDelete)
    VALUES
        (N'ActionParty', N'Action', N'Open', N'Submitted', 1, 1, 0, 0, 0),
        (N'Auditee', N'Action', N'Open', N'Submitted', 1, 0, 0, 0, 0),
        (N'Auditee', N'Action', N'Submitted', N'Approved', 1, 0, 1, 0, 0),
        (N'Auditee', N'Action', N'Submitted', N'Rejected', 1, 0, 1, 0, 0),
        (N'Auditee', N'Action', N'Approved', N'Closed', 1, 0, 1, 0, 0),
        (N'Reviewer', N'Action', N'Closed', N'Reopened', 1, 0, 0, 1, 0),
        (N'GRA', N'Action', N'Closed', N'Reopened', 1, 0, 0, 1, 0),
        (N'ActionParty', N'Action', N'Reopened', N'Submitted', 1, 1, 0, 0, 0),
        (N'LeadAuditor', N'Assessment', N'Planned', N'Started', 1, 1, 0, 0, 0),
        (N'AssuranceCoordinator', N'Assessment', N'Planned', N'Started', 1, 1, 0, 0, 0),
        (N'LeadAuditor', N'Assessment', N'Started', N'DraftReport', 1, 1, 0, 0, 0),
        (N'AssuranceCoordinator', N'Assessment', N'Started', N'DraftReport', 1, 1, 0, 0, 0),
        (N'LeadAuditor', N'Assessment', N'DraftReport', N'Completed', 1, 1, 0, 0, 0),
        (N'AssuranceCoordinator', N'Assessment', N'DraftReport', N'Completed', 1, 1, 0, 0, 0),
        (N'LeadAuditor', N'Assessment', N'Planned', N'Deferred', 1, 1, 0, 0, 0),
        (N'LeadAuditor', N'Assessment', N'Planned', N'Cancelled', 1, 1, 0, 0, 0),
        (N'AssuranceCoordinator', N'Assessment', N'Planned', N'Deferred', 1, 1, 0, 0, 0),
        (N'AssuranceCoordinator', N'Assessment', N'Planned', N'Cancelled', 1, 1, 0, 0, 0);

    -- The listed Assessment/Action transitions are the complete seeded workflow policy.
    -- Clear prior seeded or manually added transitions for these entities so stale grants
    -- cannot continue authorizing a transition omitted by the governing document.
    DELETE FROM dbo.WorkflowPermissions
    WHERE EntityType IN (N'Assessment', N'Action')
      AND RoleId IN (SELECT Id FROM dbo.Roles WHERE Name IN
          (N'GRA', N'LeadAuditor', N'AssuranceCoordinator', N'Auditee',
           N'ActionParty', N'Reviewer', N'Sponsor', N'SuperAdmin'));

    MERGE dbo.WorkflowPermissions WITH (HOLDLOCK) AS target
    USING (
        SELECT role.Id AS RoleId, wr.EntityType, wr.CurrentStatus, wr.TargetStatus,
               wr.CanView, wr.CanEdit, wr.CanApprove, wr.CanReopen, wr.CanDelete
        FROM @WorkflowRules AS wr
        INNER JOIN dbo.Roles AS role ON role.Name = wr.RoleName
    ) AS source
    ON target.RoleId = source.RoleId
       AND target.EntityType = source.EntityType
       AND target.CurrentStatus = source.CurrentStatus
       AND target.TargetStatus = source.TargetStatus
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (RoleId, EntityType, CurrentStatus, TargetStatus, CanView, CanEdit, CanApprove, CanReopen, CanDelete)
        VALUES (source.RoleId, source.EntityType, source.CurrentStatus, source.TargetStatus,
                source.CanView, source.CanEdit, source.CanApprove, source.CanReopen, source.CanDelete);

    -- Field matrix columns follow AP, AU, LA, AC, GRA, RE, GM/SP in the governing document.
    -- Some policy names (for example GMId and target-date change counters) are not yet
    -- represented as persisted RAAMS properties; retaining them here preserves traceability
    -- but does not by itself create a corresponding API field or workflow.
    -- E=editable; V=visible; L=limited; N=no access. The current boolean schema
    -- represents L as visible/non-editable. Role-specific limited interactions
    -- that are explicitly described (notably AP/AU ActionTaken) are encoded as E.
    DECLARE @FieldMatrix TABLE (
        EntityType NVARCHAR(100) NOT NULL,
        FieldName NVARCHAR(128) NOT NULL,
        AP NCHAR(1) NOT NULL, AU NCHAR(1) NOT NULL, LA NCHAR(1) NOT NULL,
        AC NCHAR(1) NOT NULL, GRA NCHAR(1) NOT NULL, RE NCHAR(1) NOT NULL,
        GM_SP NCHAR(1) NOT NULL,
        PRIMARY KEY (EntityType, FieldName)
    );
    INSERT INTO @FieldMatrix (EntityType, FieldName, AP, AU, LA, AC, GRA, RE, GM_SP)
    VALUES
        (N'Assessment', N'AssessmentId', N'N', N'N', N'E', N'L', N'L', N'L', N'L'),
        (N'Assessment', N'ReferenceNumber', N'N', N'N', N'E', N'L', N'L', N'L', N'L'),
        (N'Assessment', N'Name', N'N', N'E', N'E', N'L', N'N', N'L', N'L'),
        (N'Assessment', N'Scope', N'N', N'E', N'E', N'L', N'N', N'L', N'L'),
        (N'Assessment', N'Function', N'N', N'E', N'L', N'E', N'L', N'N', N'L'),
        (N'Assessment', N'LineOfDefence', N'N', N'E', N'L', N'E', N'L', N'N', N'L'),
        (N'Assessment', N'Quarter', N'N', N'E', N'E', N'E', N'L', N'N', N'N'),
        (N'Assessment', N'Year', N'N', N'E', N'E', N'E', N'L', N'N', N'N'),
        (N'Assessment', N'LeadAuditorId', N'N', N'L', N'L', N'E', N'L', N'L', N'N'),
        (N'Assessment', N'CoordinatorId', N'N', N'N', N'L', N'L', N'E', N'L', N'L'),
        (N'Assessment', N'Status', N'N', N'E', N'E', N'E', N'L', N'N', N'L'),
        (N'Assessment', N'CompletionDate', N'N', N'N', N'L', N'L', N'E', N'L', N'L'),
        (N'Assessment', N'CancellationReason', N'N', N'E', N'E', N'E', N'L', N'N', N'N'),
        (N'Assessment', N'Opinion', N'N', N'N', N'E', N'L', N'L', N'L', N'L'),
        (N'Action', N'AssessmentId', N'L', N'L', N'N', N'L', N'E', N'L', N'L'),
        (N'Action', N'AssessmentName', N'L', N'L', N'N', N'L', N'L', N'L', N'L'),
        (N'Action', N'GMId', N'L', N'L', N'N', N'E', N'L', N'L', N'L'),
        (N'Action', N'AssuranceCoordinatorId', N'L', N'L', N'N', N'L', N'E', N'L', N'L'),
        (N'Action', N'LineOfDefence', N'L', N'L', N'N', N'L', N'L', N'L', N'L'),
        (N'Action', N'Severity', N'L', N'L', N'E', N'L', N'N', N'L', N'L'),
        (N'Action', N'FindingShortDescription', N'L', N'L', N'N', N'L', N'E', N'L', N'L'),
        (N'Action', N'FindingNote', N'L', N'L', N'N', N'L', N'E', N'L', N'L'),
        (N'Action', N'ReferenceNumber', N'L', N'L', N'N', N'L', N'E', N'L', N'L'),
        (N'Action', N'ActionPartyId', N'L', N'L', N'N', N'E', N'L', N'L', N'L'),
        (N'Action', N'AuditeeId', N'L', N'L', N'N', N'E', N'L', N'L', N'L'),
        (N'Action', N'ActionDescription', N'L', N'L', N'N', N'L', N'E', N'L', N'L'),
        (N'Action', N'ActionRequired', N'L', N'L', N'N', N'L', N'E', N'L', N'L'),
        (N'Action', N'Reportable', N'L', N'L', N'E', N'L', N'N', N'L', N'L'),
        (N'Action', N'TargetDate', N'L', N'L', N'N', N'L', N'E', N'L', N'L'),
        (N'Action', N'ActionTaken', N'E', N'E', N'N', N'E', N'E', N'L', N'N'),
        (N'Action', N'Status', N'L', N'E', N'E', N'E', N'N', N'L', N'L'),
        (N'Action', N'ClosedDate', N'L', N'L', N'N', N'L', N'E', N'L', N'L'),
        (N'Action', N'PreviousTargetDate', N'L', N'L', N'N', N'L', N'L', N'L', N'L'),
        (N'Action', N'Aging', N'L', N'L', N'N', N'L', N'L', N'L', N'L'),
        (N'Action', N'NumberOfTargetDateChanges', N'L', N'L', N'N', N'L', N'L', N'L', N'L');

    DECLARE @FieldRules TABLE (
        RoleName NVARCHAR(100) NOT NULL,
        EntityType NVARCHAR(100) NOT NULL,
        FieldName NVARCHAR(128) NOT NULL,
        CanView BIT NOT NULL,
        CanEdit BIT NOT NULL,
        PRIMARY KEY (RoleName, EntityType, FieldName)
    );
    INSERT INTO @FieldRules (RoleName, EntityType, FieldName, CanView, CanEdit)
    SELECT roleAccess.RoleName, matrix.EntityType, matrix.FieldName,
           CASE WHEN roleAccess.AccessCode IN (N'E', N'V', N'L') THEN 1 ELSE 0 END,
           CASE WHEN roleAccess.AccessCode = N'E' THEN 1 ELSE 0 END
    FROM @FieldMatrix AS matrix
    CROSS APPLY (VALUES
        (N'ActionParty', matrix.AP), (N'Auditee', matrix.AU),
        (N'LeadAuditor', matrix.LA), (N'AssuranceCoordinator', matrix.AC),
        (N'GRA', matrix.GRA), (N'Reviewer', matrix.RE), (N'Sponsor', matrix.GM_SP)
    ) AS roleAccess (RoleName, AccessCode);

    -- Remove stale Assessment/Action field grants outside the complete TeamMate matrix,
    -- including any legacy SuperAdmin business-field grants.
    DELETE permission
    FROM dbo.FieldPermissions AS permission
    INNER JOIN dbo.Roles AS role ON role.Id = permission.RoleId
    WHERE permission.EntityType IN (N'Assessment', N'Action')
      AND role.Name IN (N'ActionParty', N'Auditee', N'LeadAuditor', N'AssuranceCoordinator',
                        N'GRA', N'Reviewer', N'Sponsor', N'SuperAdmin')
      AND NOT EXISTS
      (
          SELECT 1
          FROM @FieldRules AS rule
          WHERE rule.RoleName = role.Name
            AND rule.EntityType = permission.EntityType
            AND rule.FieldName = permission.FieldName
      );

    MERGE dbo.FieldPermissions WITH (HOLDLOCK) AS target
    USING (
        SELECT role.Id AS RoleId, rule.EntityType, rule.FieldName, rule.CanView, rule.CanEdit
        FROM @FieldRules AS rule
        INNER JOIN dbo.Roles AS role ON role.Name = rule.RoleName
    ) AS source
    ON target.RoleId = source.RoleId
       AND target.EntityType = source.EntityType
       AND target.FieldName = source.FieldName
    WHEN MATCHED THEN UPDATE SET
        CanView = source.CanView,
        CanEdit = source.CanEdit
    WHEN NOT MATCHED BY TARGET THEN
        INSERT (RoleId, EntityType, FieldName, CanView, CanEdit)
        VALUES (source.RoleId, source.EntityType, source.FieldName, source.CanView, source.CanEdit);

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF XACT_STATE() <> 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;

-- SELECT N'WorkflowPermissions' AS TableName, COUNT_BIG(*) AS RowCount FROM dbo.WorkflowPermissions
-- UNION ALL
-- SELECT N'FieldPermissions', COUNT_BIG(*) FROM dbo.FieldPermissions;
