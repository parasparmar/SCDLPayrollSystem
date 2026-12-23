/* Payroll Management System - database schema (SQL Server LocalDB)
   Creates the PayrollDb database and its 15 tables. Safe to run once on an empty instance. */
SET ANSI_NULLS ON;
SET QUOTED_IDENTIFIER ON;
GO
IF DB_ID(N'PayrollDb') IS NULL CREATE DATABASE PayrollDb;
GO
USE PayrollDb;
GO

CREATE TABLE dbo.Department (
    DepartmentId  BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Department PRIMARY KEY,
    Name          NVARCHAR(100) NOT NULL CONSTRAINT UQ_Department_Name UNIQUE,
    IsDeleted     BIT NOT NULL CONSTRAINT DF_Department_IsDeleted DEFAULT 0
);

CREATE TABLE dbo.Employee (
    EmployeeId       BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Employee PRIMARY KEY,
    DepartmentId     BIGINT NOT NULL CONSTRAINT FK_Employee_Department REFERENCES dbo.Department(DepartmentId),
    EmployeeCode     VARCHAR(20) NOT NULL CONSTRAINT UQ_Employee_Code UNIQUE,
    FullName         NVARCHAR(150) NOT NULL,
    Gender           CHAR(1) NOT NULL CONSTRAINT CK_Employee_Gender CHECK (Gender IN ('M','F')), -- selects the professional tax slab
    Pan              CHAR(10) NOT NULL CONSTRAINT UQ_Employee_Pan UNIQUE,
    Uan              CHAR(12) NULL,
    JoinDate         DATE NOT NULL,
    ResignationDate  DATE NULL,
    ExitDate         DATE NULL,       -- last day of employment, whether resigned or terminated
    AnnualPaidLeave  DECIMAL(4,1) NOT NULL CONSTRAINT DF_Employee_Leave DEFAULT 21
                     CONSTRAINT CK_Employee_Leave CHECK (AnnualPaidLeave >= 0),   -- days per April-March year
    IsPfMember       BIT NOT NULL CONSTRAINT DF_Employee_Pf DEFAULT 1,
    IsPensionMember  BIT NOT NULL CONSTRAINT DF_Employee_Pension DEFAULT 1,
    IsEsiCovered     BIT NOT NULL CONSTRAINT DF_Employee_Esi DEFAULT 0,
    IsDeleted        BIT NOT NULL CONSTRAINT DF_Employee_IsDeleted DEFAULT 0,
    CONSTRAINT CK_Employee_Pan CHECK (Pan LIKE '[A-Z][A-Z][A-Z][A-Z][A-Z][0-9][0-9][0-9][0-9][A-Z]'),
    CONSTRAINT CK_Employee_Dates CHECK ((ExitDate IS NULL OR ExitDate >= JoinDate)
        AND (ResignationDate IS NULL OR ResignationDate >= JoinDate)
        AND (ResignationDate IS NULL OR ExitDate IS NULL OR ExitDate >= ResignationDate)),
    CONSTRAINT CK_Employee_Pension CHECK (IsPensionMember = 0 OR IsPfMember = 1)
);
CREATE UNIQUE INDEX UX_Employee_Uan ON dbo.Employee(Uan) WHERE Uan IS NOT NULL;

CREATE TABLE dbo.PayComponent (
    PayComponentId       BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_PayComponent PRIMARY KEY,
    Code                 VARCHAR(20) NOT NULL CONSTRAINT UQ_PayComponent_Code UNIQUE,
    Name                 NVARCHAR(100) NOT NULL,
    Type                 VARCHAR(10) NOT NULL CONSTRAINT CK_PayComponent_Type CHECK (Type IN ('Earning','Deduction','Employer')),
    IsExcludedFromWages  BIT NOT NULL CONSTRAINT DF_PayComponent_Excluded DEFAULT 0,
    IsDeleted            BIT NOT NULL CONSTRAINT DF_PayComponent_IsDeleted DEFAULT 0
);

CREATE TABLE dbo.SalaryStructure (
    SalaryStructureId  BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SalaryStructure PRIMARY KEY,
    EmployeeId         BIGINT NOT NULL CONSTRAINT FK_SalaryStructure_Employee REFERENCES dbo.Employee(EmployeeId),
    EffectiveFrom      DATE NOT NULL,
    EffectiveTo        DATE NULL,
    CONSTRAINT UQ_SalaryStructure_Start UNIQUE (EmployeeId, EffectiveFrom),
    CONSTRAINT CK_SalaryStructure_Dates CHECK (EffectiveTo IS NULL OR EffectiveTo >= EffectiveFrom)
);

CREATE TABLE dbo.SalaryStructureLine (
    SalaryStructureLineId  BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_SalaryStructureLine PRIMARY KEY,
    SalaryStructureId      BIGINT NOT NULL CONSTRAINT FK_StructureLine_Structure REFERENCES dbo.SalaryStructure(SalaryStructureId),
    PayComponentId         BIGINT NOT NULL CONSTRAINT FK_StructureLine_Component REFERENCES dbo.PayComponent(PayComponentId),
    MonthlyAmount          DECIMAL(12,2) NOT NULL CONSTRAINT CK_StructureLine_Amount CHECK (MonthlyAmount >= 0),
    CONSTRAINT UQ_StructureLine UNIQUE (SalaryStructureId, PayComponentId)
);

CREATE TABLE dbo.AppUser (
    AppUserId     BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_AppUser PRIMARY KEY,
    EmployeeId    BIGINT NULL CONSTRAINT FK_AppUser_Employee REFERENCES dbo.Employee(EmployeeId),
    LoginName     NVARCHAR(100) NOT NULL CONSTRAINT UQ_AppUser_Login UNIQUE,
    PasswordHash  NVARCHAR(256) NOT NULL,
    Role          VARCHAR(20) NOT NULL CONSTRAINT CK_AppUser_Role CHECK (Role IN ('PayrollOfficer','Employee')),
    IsDeleted     BIT NOT NULL CONSTRAINT DF_AppUser_IsDeleted DEFAULT 0,
    CONSTRAINT CK_AppUser_Employee CHECK ((Role = 'Employee' AND EmployeeId IS NOT NULL)
                                       OR (Role <> 'Employee' AND EmployeeId IS NULL))
);

CREATE TABLE dbo.Attendance (
    AttendanceId  BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Attendance PRIMARY KEY,
    EmployeeId    BIGINT NOT NULL CONSTRAINT FK_Attendance_Employee REFERENCES dbo.Employee(EmployeeId),
    PayMonth      DATE NOT NULL CONSTRAINT CK_Attendance_Month CHECK (DAY(PayMonth) = 1),
    PaidDays      DECIMAL(4,1) NOT NULL,
    UnpaidDays    DECIMAL(4,1) NOT NULL,
    NonWorkingDays      DECIMAL(4,1) NOT NULL CONSTRAINT DF_Attendance_NonWorking DEFAULT 0,  -- weekly offs and holidays
    AccessDays          DECIMAL(4,1) NULL,        -- days the ID card opened a door. Shows a card was used, not that work was done
    WorkLoginDays       DECIMAL(4,1) NULL,        -- days logged in to a work system (dialler, application). NULL = nothing received
    CONSTRAINT UQ_Attendance UNIQUE (EmployeeId, PayMonth),
    CONSTRAINT CK_Attendance_Evidence CHECK (NonWorkingDays >= 0 AND ISNULL(WorkLoginDays, 0) >= 0
                                             AND ISNULL(AccessDays, 0) BETWEEN 0 AND DAY(EOMONTH(PayMonth))
                                             AND NonWorkingDays + ISNULL(WorkLoginDays, 0) <= DAY(EOMONTH(PayMonth))),
    CONSTRAINT CK_Attendance_Days CHECK (PaidDays >= 0 AND UnpaidDays >= 0
                                         AND PaidDays + UnpaidDays = DAY(EOMONTH(PayMonth)))
);

/* One row per exception accepted, with the reason. It counts only while the number of days is unchanged. */
CREATE TABLE dbo.AttendanceReview (
    AttendanceReviewId  BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_AttendanceReview PRIMARY KEY,
    AttendanceId        BIGINT NOT NULL CONSTRAINT FK_AttendanceReview_Attendance REFERENCES dbo.Attendance(AttendanceId),
    ExceptionType       VARCHAR(20) NOT NULL CONSTRAINT CK_AttendanceReview_Type CHECK (ExceptionType IN
                        ('NO_ACTIVITY','ACCESS_WITHOUT_WORK','UNSUPPORTED_DAYS','LEAVE_NOT_DEBITED','OVER_LEAVE_BALANCE','ON_NOTICE')),
    DaysReviewed        DECIMAL(5,1) NOT NULL,
    Note                NVARCHAR(500) NOT NULL CONSTRAINT CK_AttendanceReview_Note CHECK (LEN(Note) >= 10),
    ReviewedBy          BIGINT NOT NULL CONSTRAINT FK_AttendanceReview_User REFERENCES dbo.AppUser(AppUserId),
    ReviewedAt          DATETIME2(0) NOT NULL CONSTRAINT DF_AttendanceReview_At DEFAULT SYSUTCDATETIME(),
    CONSTRAINT UQ_AttendanceReview UNIQUE (AttendanceId, ExceptionType, DaysReviewed)
);

CREATE TABLE dbo.LeaveEntry (
    LeaveEntryId  BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_LeaveEntry PRIMARY KEY,
    EmployeeId    BIGINT NOT NULL CONSTRAINT FK_LeaveEntry_Employee REFERENCES dbo.Employee(EmployeeId),
    PayMonth      DATE NOT NULL CONSTRAINT CK_LeaveEntry_Month CHECK (DAY(PayMonth) = 1),
    LeaveType     VARCHAR(10) NOT NULL CONSTRAINT CK_LeaveEntry_Type CHECK (LeaveType IN ('Paid','Unpaid')),
    Days          DECIMAL(4,1) NOT NULL,
    Reason        NVARCHAR(200) NOT NULL,
    RecordedBy    BIGINT NOT NULL CONSTRAINT FK_LeaveEntry_RecordedBy REFERENCES dbo.AppUser(AppUserId),
    ApprovedBy    BIGINT NULL CONSTRAINT FK_LeaveEntry_ApprovedBy REFERENCES dbo.AppUser(AppUserId),  -- NULL = pending, not counted
    CONSTRAINT CK_LeaveEntry_Days CHECK (Days > 0 AND Days <= DAY(EOMONTH(PayMonth))),
    CONSTRAINT CK_LeaveEntry_Approver CHECK (ApprovedBy IS NULL OR ApprovedBy <> RecordedBy)
);

CREATE TABLE dbo.StatutoryRate (
    StatutoryRateId  BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_StatutoryRate PRIMARY KEY,
    RuleCode         VARCHAR(30) NOT NULL,
    Value            DECIMAL(14,4) NOT NULL CONSTRAINT CK_StatutoryRate_Value CHECK (Value >= 0),
    EffectiveFrom    DATE NOT NULL,
    EffectiveTo      DATE NULL,
    CONSTRAINT UQ_StatutoryRate UNIQUE (RuleCode, EffectiveFrom),
    CONSTRAINT CK_StatutoryRate_Dates CHECK (EffectiveTo IS NULL OR EffectiveTo >= EffectiveFrom)
);

CREATE TABLE dbo.StatutorySlab (
    StatutorySlabId  BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_StatutorySlab PRIMARY KEY,
    RuleCode         VARCHAR(30) NOT NULL,
    Gender           CHAR(1) NULL CONSTRAINT CK_StatutorySlab_Gender CHECK (Gender IN ('M','F')),
    FromAmount       DECIMAL(12,2) NOT NULL,       -- slab covers amounts above this value ...
    ToAmount         DECIMAL(12,2) NULL,           -- ... up to and including this one (NULL = no limit)
    Rate             DECIMAL(9,4) NOT NULL CONSTRAINT DF_StatutorySlab_Rate DEFAULT 0,
    FixedAmount      DECIMAL(12,2) NOT NULL CONSTRAINT DF_StatutorySlab_Fixed DEFAULT 0,
    FebruaryAmount   DECIMAL(12,2) NULL,
    EffectiveFrom    DATE NOT NULL,
    EffectiveTo      DATE NULL,
    CONSTRAINT CK_StatutorySlab_Range CHECK (FromAmount >= 0 AND (ToAmount IS NULL OR ToAmount > FromAmount)),
    CONSTRAINT CK_StatutorySlab_Dates CHECK (EffectiveTo IS NULL OR EffectiveTo >= EffectiveFrom)
);

CREATE TABLE dbo.PayrollRun (
    PayrollRunId  BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_PayrollRun PRIMARY KEY,
    PayMonth      DATE NOT NULL CONSTRAINT UQ_PayrollRun_Month UNIQUE,
    Status        VARCHAR(10) NOT NULL CONSTRAINT DF_PayrollRun_Status DEFAULT 'Draft',
    PreparedBy    BIGINT NOT NULL CONSTRAINT FK_PayrollRun_PreparedBy REFERENCES dbo.AppUser(AppUserId),
    ApprovedBy    BIGINT NULL CONSTRAINT FK_PayrollRun_ApprovedBy REFERENCES dbo.AppUser(AppUserId),
    ApprovedAt    DATETIME2(0) NULL,
    CONSTRAINT CK_PayrollRun_Month CHECK (DAY(PayMonth) = 1),
    CONSTRAINT CK_PayrollRun_Status CHECK (Status IN ('Draft','Locked')),
    CONSTRAINT CK_PayrollRun_Approver CHECK (ApprovedBy IS NULL OR ApprovedBy <> PreparedBy),
    CONSTRAINT CK_PayrollRun_Lock CHECK ((Status = 'Draft'  AND ApprovedBy IS NULL     AND ApprovedAt IS NULL)
                                      OR (Status = 'Locked' AND ApprovedBy IS NOT NULL AND ApprovedAt IS NOT NULL))
);

CREATE TABLE dbo.Payslip (
    PayslipId        BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_Payslip PRIMARY KEY,
    PayrollRunId     BIGINT NOT NULL CONSTRAINT FK_Payslip_Run REFERENCES dbo.PayrollRun(PayrollRunId),
    EmployeeId       BIGINT NOT NULL CONSTRAINT FK_Payslip_Employee REFERENCES dbo.Employee(EmployeeId),
    PaidDays         DECIMAL(4,1) NOT NULL,
    GrossPay         DECIMAL(12,2) NOT NULL,
    WageBase         DECIMAL(12,2) NOT NULL,
    TotalDeductions  DECIMAL(12,2) NOT NULL,
    NetPay           DECIMAL(12,2) NOT NULL,
    EmployerCost     DECIMAL(12,2) NOT NULL,
    CONSTRAINT UQ_Payslip UNIQUE (PayrollRunId, EmployeeId),
    CONSTRAINT CK_Payslip_Net CHECK (NetPay >= 0 AND NetPay = GrossPay - TotalDeductions)
);

CREATE TABLE dbo.PayslipLine (
    PayslipLineId   BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_PayslipLine PRIMARY KEY,
    PayslipId       BIGINT NOT NULL CONSTRAINT FK_PayslipLine_Payslip REFERENCES dbo.Payslip(PayslipId),
    PayComponentId  BIGINT NOT NULL CONSTRAINT FK_PayslipLine_Component REFERENCES dbo.PayComponent(PayComponentId),
    BaseAmount      DECIMAL(12,2) NOT NULL,
    RateUsed        DECIMAL(9,4) NULL,
    Amount          DECIMAL(12,2) NOT NULL,
    CONSTRAINT UQ_PayslipLine UNIQUE (PayslipId, PayComponentId)
);

CREATE TABLE dbo.AuditLog (
    AuditLogId  BIGINT IDENTITY(1,1) NOT NULL CONSTRAINT PK_AuditLog PRIMARY KEY,
    AppUserId   BIGINT NOT NULL CONSTRAINT FK_AuditLog_User REFERENCES dbo.AppUser(AppUserId),
    TableName   VARCHAR(50) NOT NULL,
    RecordId    BIGINT NOT NULL,
    Action      VARCHAR(20) NOT NULL,
    ChangedAt   DATETIME2(0) NOT NULL CONSTRAINT DF_AuditLog_ChangedAt DEFAULT SYSUTCDATETIME(),
    Details     NVARCHAR(1000) NULL
);
GO

/* Everyone who should be in a month's payroll. */
CREATE FUNCTION dbo.ActiveEmployees (@month DATE) RETURNS TABLE AS RETURN
    SELECT EmployeeId, EmployeeCode, FullName FROM dbo.Employee
    WHERE IsDeleted = 0 AND JoinDate <= EOMONTH(@month) AND (ExitDate IS NULL OR ExitDate >= @month);
GO

/* Attendance exceptions: paid days that the records do not support.
   A flag is a question to answer, not proof of wrongdoing. PAID_AFTER_EXIT must be corrected; it can never be accepted. */
CREATE VIEW dbo.AttendanceException AS
WITH MonthLeave AS (
    SELECT EmployeeId, PayMonth,
           SUM(CASE WHEN LeaveType = 'Paid'   THEN Days ELSE 0 END) AS PaidLeave,
           SUM(CASE WHEN LeaveType = 'Unpaid' THEN Days ELSE 0 END) AS UnpaidLeave
    FROM dbo.LeaveEntry WHERE ApprovedBy IS NOT NULL
    GROUP BY EmployeeId, PayMonth
),
Base AS (
    SELECT a.AttendanceId, a.EmployeeId, a.PayMonth, a.PaidDays, a.NonWorkingDays,
           ISNULL(a.WorkLoginDays, 0) AS LoginDays, ISNULL(a.AccessDays, 0) AS AccessDays, ISNULL(m.PaidLeave, 0) AS PaidLeave,
           CASE WHEN ISNULL(m.UnpaidLeave, 0) > a.UnpaidDays THEN m.UnpaidLeave - a.UnpaidDays ELSE 0 END AS NotDebited,
           CASE WHEN e.ExitDate IS NULL OR e.ExitDate >= EOMONTH(a.PayMonth) THEN 0
                WHEN e.ExitDate < a.PayMonth THEN a.PaidDays
                WHEN a.PaidDays > DAY(e.ExitDate) THEN a.PaidDays - DAY(e.ExitDate)
                ELSE 0 END AS AfterExit,
           CASE WHEN e.ResignationDate <= EOMONTH(a.PayMonth) THEN 1 ELSE 0 END AS OnNotice,
           ISNULL((SELECT SUM(y.PaidLeave) FROM MonthLeave y
                   WHERE y.EmployeeId = a.EmployeeId AND y.PayMonth <= a.PayMonth
                     AND y.PayMonth >= DATEFROMPARTS(YEAR(a.PayMonth) - CASE WHEN MONTH(a.PayMonth) < 4 THEN 1 ELSE 0 END, 4, 1)), 0)
             - e.AnnualPaidLeave AS OverBalance
    FROM dbo.Attendance a
    JOIN dbo.Employee e ON e.EmployeeId = a.EmployeeId
    LEFT JOIN MonthLeave m ON m.EmployeeId = a.EmployeeId AND m.PayMonth = a.PayMonth
),
Facts AS (
    SELECT AttendanceId, EmployeeId, PayMonth, PaidDays, LoginDays, AccessDays, PaidLeave, NotDebited, AfterExit, OnNotice, OverBalance,
           PaidDays - AfterExit AS InService,
           PaidDays - AfterExit - (LoginDays + NonWorkingDays + PaidLeave + NotDebited) AS Unsupported
    FROM Base
),
Found AS (
    SELECT AttendanceId, EmployeeId, PayMonth, 'NO_ACTIVITY' AS ExceptionType, InService AS Days
    FROM Facts WHERE InService > 0 AND LoginDays = 0 AND AccessDays = 0 AND PaidLeave = 0
    UNION ALL
    SELECT AttendanceId, EmployeeId, PayMonth, 'ACCESS_WITHOUT_WORK', Unsupported
    FROM Facts WHERE Unsupported > 0 AND AccessDays > LoginDays
    UNION ALL
    SELECT AttendanceId, EmployeeId, PayMonth, 'UNSUPPORTED_DAYS', Unsupported
    FROM Facts WHERE Unsupported > 0 AND AccessDays <= LoginDays AND (LoginDays > 0 OR PaidLeave > 0)
    UNION ALL
    SELECT AttendanceId, EmployeeId, PayMonth, 'LEAVE_NOT_DEBITED', NotDebited FROM Facts WHERE NotDebited > 0
    UNION ALL
    SELECT AttendanceId, EmployeeId, PayMonth, 'OVER_LEAVE_BALANCE', OverBalance FROM Facts WHERE PaidLeave > 0 AND OverBalance > 0
    UNION ALL
    SELECT AttendanceId, EmployeeId, PayMonth, 'ON_NOTICE', InService FROM Facts WHERE OnNotice = 1 AND InService > 0
    UNION ALL
    SELECT AttendanceId, EmployeeId, PayMonth, 'PAID_AFTER_EXIT', AfterExit FROM Facts WHERE AfterExit > 0
)
SELECT f.AttendanceId, f.EmployeeId, f.PayMonth, f.ExceptionType, f.Days, v.Note AS ReviewNote, v.ReviewedBy
FROM Found f
LEFT JOIN dbo.AttendanceReview v ON v.AttendanceId = f.AttendanceId AND v.ExceptionType = f.ExceptionType AND v.DaysReviewed = f.Days;
GO

/* Each total is worked out twice, from different tables. Payroll locks only when every pair agrees. */
CREATE VIEW dbo.PayrollReconciliation AS
WITH Slips AS (
    SELECT PayrollRunId, COUNT(*) AS Employees, SUM(PaidDays) AS PaidDays, SUM(GrossPay) AS Gross, SUM(TotalDeductions) AS Deductions,
           SUM(NetPay) AS Net, SUM(EmployerCost) AS Cost
    FROM dbo.Payslip GROUP BY PayrollRunId
),
Lines AS (
    SELECT p.PayrollRunId,
           SUM(CASE WHEN c.Type = 'Earning'   THEN l.Amount ELSE 0 END) AS Earnings,
           SUM(CASE WHEN c.Type = 'Deduction' THEN l.Amount ELSE 0 END) AS Deductions,
           SUM(CASE WHEN c.Type = 'Employer'  THEN l.Amount ELSE 0 END) AS Employer
    FROM dbo.PayslipLine l
    JOIN dbo.Payslip p ON p.PayslipId = l.PayslipId
    JOIN dbo.PayComponent c ON c.PayComponentId = l.PayComponentId
    GROUP BY p.PayrollRunId
),
Days AS (
    SELECT r.PayrollRunId, SUM(a.PaidDays) AS PaidDays
    FROM dbo.PayrollRun r
    JOIN dbo.Payslip p ON p.PayrollRunId = r.PayrollRunId
    JOIN dbo.Attendance a ON a.EmployeeId = p.EmployeeId AND a.PayMonth = r.PayMonth
    GROUP BY r.PayrollRunId
),
Pairs AS (
    SELECT r.PayrollRunId, 1 AS SortOrder, 'Employees' AS CheckName,
           (SELECT COUNT(*) FROM dbo.ActiveEmployees(r.PayMonth) x) AS Expected, ISNULL(s.Employees, 0) AS Actual
    FROM dbo.PayrollRun r LEFT JOIN Slips s ON s.PayrollRunId = r.PayrollRunId
    UNION ALL
    SELECT s.PayrollRunId, 2, 'Paid days', ISNULL(d.PaidDays, 0), s.PaidDays FROM Slips s LEFT JOIN Days d ON d.PayrollRunId = s.PayrollRunId
    UNION ALL
    SELECT s.PayrollRunId, 3, 'Gross pay', ISNULL(l.Earnings, 0), s.Gross FROM Slips s LEFT JOIN Lines l ON l.PayrollRunId = s.PayrollRunId
    UNION ALL
    SELECT s.PayrollRunId, 4, 'Deductions', ISNULL(l.Deductions, 0), s.Deductions FROM Slips s LEFT JOIN Lines l ON l.PayrollRunId = s.PayrollRunId
    UNION ALL
    SELECT s.PayrollRunId, 5, 'Net pay', ISNULL(l.Earnings - l.Deductions, 0), s.Net FROM Slips s LEFT JOIN Lines l ON l.PayrollRunId = s.PayrollRunId
    UNION ALL
    SELECT s.PayrollRunId, 6, 'Employer cost', ISNULL(l.Earnings + l.Employer, 0), s.Cost FROM Slips s LEFT JOIN Lines l ON l.PayrollRunId = s.PayrollRunId
)
SELECT PayrollRunId, SortOrder, CheckName, CAST(Expected AS DECIMAL(14,2)) AS Expected, CAST(Actual AS DECIMAL(14,2)) AS Actual,
       CAST(Actual - Expected AS DECIMAL(14,2)) AS Difference
FROM Pairs;
GO

/* Rules a CHECK constraint cannot express, because they compare rows. */
CREATE TRIGGER dbo.TR_SalaryStructure_NoOverlap ON dbo.SalaryStructure AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.SalaryStructure s
               ON s.EmployeeId = i.EmployeeId AND s.SalaryStructureId <> i.SalaryStructureId
               AND s.EffectiveFrom <= ISNULL(i.EffectiveTo, '9999-12-31')
               AND i.EffectiveFrom <= ISNULL(s.EffectiveTo, '9999-12-31'))
        BEGIN; THROW 50001, 'Salary structure dates overlap for this employee.', 1; END;
END;
GO
CREATE TRIGGER dbo.TR_StatutoryRate_NoOverlap ON dbo.StatutoryRate AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.StatutoryRate s
               ON s.RuleCode = i.RuleCode AND s.StatutoryRateId <> i.StatutoryRateId
               AND s.EffectiveFrom <= ISNULL(i.EffectiveTo, '9999-12-31')
               AND i.EffectiveFrom <= ISNULL(s.EffectiveTo, '9999-12-31'))
        BEGIN; THROW 50002, 'Statutory rate dates overlap for this rule.', 1; END;
END;
GO
CREATE TRIGGER dbo.TR_StatutorySlab_NoOverlap ON dbo.StatutorySlab AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM inserted i JOIN dbo.StatutorySlab s
               ON s.RuleCode = i.RuleCode AND s.StatutorySlabId <> i.StatutorySlabId
               AND (s.Gender = i.Gender OR s.Gender IS NULL OR i.Gender IS NULL)
               AND s.FromAmount < ISNULL(i.ToAmount, 9999999999.99)
               AND i.FromAmount < ISNULL(s.ToAmount, 9999999999.99)
               AND s.EffectiveFrom <= ISNULL(i.EffectiveTo, '9999-12-31')
               AND i.EffectiveFrom <= ISNULL(s.EffectiveTo, '9999-12-31'))
        BEGIN; THROW 50003, 'Slab ranges overlap for this rule.', 1; END;
END;
GO
CREATE TRIGGER dbo.TR_PayrollRun_Locked ON dbo.PayrollRun AFTER UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted WHERE Status = 'Locked')
        BEGIN; THROW 50004, 'A locked payroll cannot be changed.', 1; END;
END;
GO
CREATE TRIGGER dbo.TR_Payslip_Locked ON dbo.Payslip AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM (SELECT PayrollRunId FROM inserted UNION SELECT PayrollRunId FROM deleted) x
               JOIN dbo.PayrollRun r ON r.PayrollRunId = x.PayrollRunId WHERE r.Status = 'Locked')
        BEGIN; THROW 50004, 'A locked payroll cannot be changed.', 1; END;
END;
GO
CREATE TRIGGER dbo.TR_PayslipLine_Locked ON dbo.PayslipLine AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM (SELECT PayslipId FROM inserted UNION SELECT PayslipId FROM deleted) x
               JOIN dbo.Payslip p ON p.PayslipId = x.PayslipId
               JOIN dbo.PayrollRun r ON r.PayrollRunId = p.PayrollRunId WHERE r.Status = 'Locked')
        BEGIN; THROW 50004, 'A locked payroll cannot be changed.', 1; END;
END;
GO
CREATE TRIGGER dbo.TR_AuditLog_InsertOnly ON dbo.AuditLog AFTER UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM deleted)
        BEGIN; THROW 50005, 'Audit records cannot be changed or deleted.', 1; END;
END;
GO
CREATE TRIGGER dbo.TR_PayrollRun_Lock ON dbo.PayrollRun AFTER INSERT, UPDATE AS
BEGIN
    SET NOCOUNT ON;
    IF NOT EXISTS (SELECT 1 FROM inserted WHERE Status = 'Locked') RETURN;

    IF EXISTS (SELECT 1 FROM inserted r CROSS APPLY dbo.ActiveEmployees(r.PayMonth) e
               WHERE r.Status = 'Locked'
                 AND NOT EXISTS (SELECT 1 FROM dbo.Payslip p WHERE p.PayrollRunId = r.PayrollRunId AND p.EmployeeId = e.EmployeeId))
        BEGIN; THROW 50007, 'An active employee is missing from this payroll.', 1; END;

    IF EXISTS (SELECT 1 FROM inserted r
               JOIN dbo.Payslip p ON p.PayrollRunId = r.PayrollRunId
               JOIN dbo.AttendanceException x ON x.EmployeeId = p.EmployeeId AND x.PayMonth = r.PayMonth
               WHERE r.Status = 'Locked' AND (x.ReviewedBy IS NULL OR x.ReviewedBy = r.PreparedBy))
        BEGIN; THROW 50006, 'Every attendance exception must be reviewed by someone other than the preparer before payroll is locked.', 1; END;

    IF EXISTS (SELECT 1 FROM inserted r JOIN dbo.PayrollReconciliation t ON t.PayrollRunId = r.PayrollRunId
               WHERE r.Status = 'Locked' AND t.Difference <> 0)
        BEGIN; THROW 50009, 'The payroll totals do not reconcile. Recalculate the payroll.', 1; END;
END;
GO
CREATE TRIGGER dbo.TR_AttendanceReview_Rules ON dbo.AttendanceReview AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF (SELECT COUNT(*) FROM inserted) > 1
        BEGIN; THROW 50008, 'Exceptions must be reviewed one at a time.', 1; END;
    IF EXISTS (SELECT 1 FROM (SELECT AttendanceId FROM inserted UNION SELECT AttendanceId FROM deleted) x
               JOIN dbo.Attendance a ON a.AttendanceId = x.AttendanceId
               JOIN dbo.PayrollRun r ON r.PayMonth = a.PayMonth WHERE r.Status = 'Locked')
        BEGIN; THROW 50004, 'A locked payroll cannot be changed.', 1; END;
END;
GO
CREATE TRIGGER dbo.TR_Attendance_Locked ON dbo.Attendance AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM (SELECT PayMonth FROM inserted UNION SELECT PayMonth FROM deleted) x
               JOIN dbo.PayrollRun r ON r.PayMonth = x.PayMonth WHERE r.Status = 'Locked')
        BEGIN; THROW 50004, 'A locked payroll cannot be changed.', 1; END;
END;
GO
CREATE TRIGGER dbo.TR_LeaveEntry_Locked ON dbo.LeaveEntry AFTER INSERT, UPDATE, DELETE AS
BEGIN
    SET NOCOUNT ON;
    IF EXISTS (SELECT 1 FROM (SELECT PayMonth FROM inserted UNION SELECT PayMonth FROM deleted) x
               JOIN dbo.PayrollRun r ON r.PayMonth = x.PayMonth WHERE r.Status = 'Locked')
        BEGIN; THROW 50004, 'A locked payroll cannot be changed.', 1; END;
END;
GO
