/* Database tests. Each one prints PASS or FAIL and rolls back, so no test data remains.
   Save the output: it is evidence for the Test Procedures section. */
SET QUOTED_IDENTIFIER ON;
SET NOCOUNT ON;
GO
USE PayrollDb;
GO
DECLARE @r TABLE (TestId VARCHAR(10), Test VARCHAR(100), Result VARCHAR(4), Detail NVARCHAR(400));
DECLARE @emp BIGINT = (SELECT EmployeeId FROM dbo.Employee WHERE EmployeeCode = 'E001');
DECLARE @dept BIGINT = (SELECT MIN(DepartmentId) FROM dbo.Department);
DECLARE @u1 BIGINT, @u2 BIGINT, @run BIGINT, @slip BIGINT;

INSERT @r SELECT 'DB-01', 'All 15 tables exist', CASE WHEN COUNT(*) = 15 THEN 'PASS' ELSE 'FAIL' END, CONCAT(COUNT(*), ' tables')
FROM sys.tables WHERE is_ms_shipped = 0 AND name <> 'sysdiagrams';
INSERT @r SELECT 'DB-02', 'Ten employees are loaded', CASE WHEN COUNT(*) = 10 THEN 'PASS' ELSE 'FAIL' END, CONCAT(COUNT(*), ' employees') FROM dbo.Employee;
INSERT @r SELECT 'DB-03', 'Every salary structure has a Basic line', CASE WHEN COUNT(*) = 0 THEN 'PASS' ELSE 'FAIL' END, CONCAT(COUNT(*), ' missing')
FROM dbo.SalaryStructure s WHERE NOT EXISTS (SELECT 1 FROM dbo.SalaryStructureLine l JOIN dbo.PayComponent c ON c.PayComponentId = l.PayComponentId
                                             WHERE l.SalaryStructureId = s.SalaryStructureId AND c.Code = 'BASIC');

BEGIN TRY BEGIN TRAN;
  INSERT dbo.Employee (DepartmentId, EmployeeCode, FullName, Gender, Pan, JoinDate) VALUES (@dept, 'T1', N'Test', 'M', '12345ABCDE', '2026-04-01');
  INSERT @r VALUES ('DB-04', 'Badly formed PAN is rejected', 'FAIL', N'Row was accepted'); ROLLBACK;
END TRY BEGIN CATCH IF @@TRANCOUNT > 0 ROLLBACK; INSERT @r VALUES ('DB-04', 'Badly formed PAN is rejected', IIF(ERROR_MESSAGE() LIKE '%CK_Employee_Pan%','PASS','FAIL'), LEFT(ERROR_MESSAGE(),400)); END CATCH;

BEGIN TRY BEGIN TRAN;
  INSERT dbo.Employee (DepartmentId, EmployeeCode, FullName, Gender, Pan, JoinDate) VALUES (@dept, 'T2', N'Test', 'M', 'AAAPA0001A', '2026-04-01');
  INSERT @r VALUES ('DB-05', 'Duplicate PAN is rejected', 'FAIL', N'Row was accepted'); ROLLBACK;
END TRY BEGIN CATCH IF @@TRANCOUNT > 0 ROLLBACK; INSERT @r VALUES ('DB-05', 'Duplicate PAN is rejected', IIF(ERROR_MESSAGE() LIKE '%UQ_Employee_Pan%','PASS','FAIL'), LEFT(ERROR_MESSAGE(),400)); END CATCH;

BEGIN TRY BEGIN TRAN;
  INSERT dbo.Attendance (EmployeeId, PayMonth, PaidDays, UnpaidDays) VALUES (@emp, '2026-12-01', 30, 2);
  INSERT @r VALUES ('DB-06', 'Attendance days must equal the month', 'FAIL', N'Row was accepted'); ROLLBACK;
END TRY BEGIN CATCH IF @@TRANCOUNT > 0 ROLLBACK; INSERT @r VALUES ('DB-06', 'Attendance days must equal the month', IIF(ERROR_MESSAGE() LIKE '%CK_Attendance_Days%','PASS','FAIL'), LEFT(ERROR_MESSAGE(),400)); END CATCH;

BEGIN TRY BEGIN TRAN;
  INSERT dbo.StatutoryRate (RuleCode, Value, EffectiveFrom) VALUES ('PF_CEILING', 30000, '2026-12-01');
  INSERT @r VALUES ('DB-07', 'Overlapping statutory rate is rejected', 'FAIL', N'Row was accepted'); ROLLBACK;
END TRY BEGIN CATCH IF @@TRANCOUNT > 0 ROLLBACK; INSERT @r VALUES ('DB-07', 'Overlapping statutory rate is rejected', IIF(ERROR_NUMBER() = 50002,'PASS','FAIL'), LEFT(ERROR_MESSAGE(),400)); END CATCH;

BEGIN TRY BEGIN TRAN;
  INSERT dbo.SalaryStructure (EmployeeId, EffectiveFrom) VALUES (@emp, '2026-11-01');
  INSERT @r VALUES ('DB-08', 'Overlapping salary structure is rejected', 'FAIL', N'Row was accepted'); ROLLBACK;
END TRY BEGIN CATCH IF @@TRANCOUNT > 0 ROLLBACK; INSERT @r VALUES ('DB-08', 'Overlapping salary structure is rejected', IIF(ERROR_NUMBER() = 50001,'PASS','FAIL'), LEFT(ERROR_MESSAGE(),400)); END CATCH;

BEGIN TRY BEGIN TRAN;
  INSERT dbo.AppUser (LoginName, PasswordHash, Role) VALUES (N'test.officer', N'not-a-login', 'PayrollOfficer'); SET @u1 = SCOPE_IDENTITY();
  INSERT dbo.PayrollRun (PayMonth, Status, PreparedBy, ApprovedBy, ApprovedAt) VALUES ('2030-01-01', 'Locked', @u1, @u1, SYSUTCDATETIME());
  INSERT @r VALUES ('DB-09', 'Preparer cannot approve own payroll', 'FAIL', N'Row was accepted'); ROLLBACK;
END TRY BEGIN CATCH IF @@TRANCOUNT > 0 ROLLBACK; INSERT @r VALUES ('DB-09', 'Preparer cannot approve own payroll', IIF(ERROR_MESSAGE() LIKE '%CK_PayrollRun_Approver%','PASS','FAIL'), LEFT(ERROR_MESSAGE(),400)); END CATCH;

BEGIN TRY BEGIN TRAN;
  INSERT dbo.AppUser (LoginName, PasswordHash, Role) VALUES (N'test.one', N'not-a-login', 'PayrollOfficer'); SET @u1 = SCOPE_IDENTITY();
  INSERT dbo.AppUser (LoginName, PasswordHash, Role) VALUES (N'test.two', N'not-a-login', 'PayrollOfficer'); SET @u2 = SCOPE_IDENTITY();
  UPDATE dbo.Employee SET IsDeleted = 1 WHERE EmployeeId <> @emp;
  INSERT dbo.Attendance (EmployeeId, PayMonth, PaidDays, UnpaidDays, NonWorkingDays, AccessDays, WorkLoginDays) VALUES (@emp, '2030-01-01', 31, 0, 8, 23, 23);
  INSERT dbo.PayrollRun (PayMonth, PreparedBy) VALUES ('2030-01-01', @u1); SET @run = SCOPE_IDENTITY();
  INSERT dbo.Payslip (PayrollRunId, EmployeeId, PaidDays, GrossPay, WageBase, TotalDeductions, NetPay, EmployerCost) VALUES (@run, @emp, 31, 100, 100, 10, 90, 100); SET @slip = SCOPE_IDENTITY();
  INSERT dbo.PayslipLine (PayslipId, PayComponentId, BaseAmount, Amount) SELECT @slip, PayComponentId, 100, CASE Code WHEN 'BASIC' THEN 100 ELSE 10 END FROM dbo.PayComponent WHERE Code IN ('BASIC','PT');
  UPDATE dbo.PayrollRun SET Status = 'Locked', ApprovedBy = @u2, ApprovedAt = SYSUTCDATETIME() WHERE PayrollRunId = @run;
  UPDATE dbo.Payslip SET TotalDeductions = 0, NetPay = 100 WHERE PayrollRunId = @run;
  INSERT @r VALUES ('DB-10', 'Payslip in a locked payroll cannot change', 'FAIL', N'Row was changed'); ROLLBACK;
END TRY BEGIN CATCH IF @@TRANCOUNT > 0 ROLLBACK; INSERT @r VALUES ('DB-10', 'Payslip in a locked payroll cannot change', IIF(ERROR_NUMBER() = 50004,'PASS','FAIL'), LEFT(ERROR_MESSAGE(),400)); END CATCH;

BEGIN TRY BEGIN TRAN;
  INSERT dbo.AppUser (LoginName, PasswordHash, Role) VALUES (N'test.one', N'not-a-login', 'PayrollOfficer'); SET @u1 = SCOPE_IDENTITY();
  INSERT dbo.AppUser (LoginName, PasswordHash, Role) VALUES (N'test.two', N'not-a-login', 'PayrollOfficer'); SET @u2 = SCOPE_IDENTITY();
  INSERT dbo.LeaveEntry (EmployeeId, PayMonth, LeaveType, Days, Reason, RecordedBy, ApprovedBy) VALUES (@emp, '2030-01-01', 'Paid', 1, N'Test', @u1, @u1);
  INSERT @r VALUES ('DB-11', 'Leave cannot be approved by its recorder', 'FAIL', N'Row was accepted'); ROLLBACK;
END TRY BEGIN CATCH IF @@TRANCOUNT > 0 ROLLBACK; INSERT @r VALUES ('DB-11', 'Leave cannot be approved by its recorder', IIF(ERROR_MESSAGE() LIKE '%CK_LeaveEntry_Approver%','PASS','FAIL'), LEFT(ERROR_MESSAGE(),400)); END CATCH;

INSERT @r SELECT 'DB-12', 'November shows one exception of each type',
    CASE WHEN COUNT(*) = 7 AND COUNT(w.Code) = 7 THEN 'PASS' ELSE 'FAIL' END, CONCAT(COUNT(*), ' exceptions')
FROM dbo.AttendanceException v JOIN dbo.Employee e ON e.EmployeeId = v.EmployeeId
LEFT JOIN (VALUES ('E003','PAID_AFTER_EXIT',15),
                  ('E005','UNSUPPORTED_DAYS',6),
                  ('E006','ACCESS_WITHOUT_WORK',16),
                  ('E006','ON_NOTICE',30),
                  ('E007','NO_ACTIVITY',30),
                  ('E008','OVER_LEAVE_BALANCE',4),
                  ('E009','LEAVE_NOT_DEBITED',2)) w (Code, Kind, Days)
       ON w.Code = e.EmployeeCode AND w.Kind = v.ExceptionType AND w.Days = v.Days
WHERE v.PayMonth = '2026-11-01';
INSERT @r SELECT 'DB-13', 'April to October show no exceptions', CASE WHEN COUNT(*) = 0 THEN 'PASS' ELSE 'FAIL' END, CONCAT(COUNT(*), ' exceptions')
FROM dbo.AttendanceException WHERE PayMonth BETWEEN '2026-04-01' AND '2026-10-01';

BEGIN TRY BEGIN TRAN;
  INSERT dbo.AppUser (LoginName, PasswordHash, Role) VALUES (N'test.one', N'not-a-login', 'PayrollOfficer'); SET @u1 = SCOPE_IDENTITY();
  INSERT dbo.AppUser (LoginName, PasswordHash, Role) VALUES (N'test.two', N'not-a-login', 'PayrollOfficer'); SET @u2 = SCOPE_IDENTITY();
  UPDATE dbo.Employee SET IsDeleted = 1 WHERE EmployeeId <> @emp;
  INSERT dbo.Attendance (EmployeeId, PayMonth, PaidDays, UnpaidDays, NonWorkingDays, AccessDays, WorkLoginDays) VALUES (@emp, '2030-01-01', 31, 0, 8, 23, 0);
  INSERT dbo.PayrollRun (PayMonth, PreparedBy) VALUES ('2030-01-01', @u1); SET @run = SCOPE_IDENTITY();
  INSERT dbo.Payslip (PayrollRunId, EmployeeId, PaidDays, GrossPay, WageBase, TotalDeductions, NetPay, EmployerCost) VALUES (@run, @emp, 31, 100, 100, 10, 90, 100); SET @slip = SCOPE_IDENTITY();
  INSERT dbo.PayslipLine (PayslipId, PayComponentId, BaseAmount, Amount) SELECT @slip, PayComponentId, 100, CASE Code WHEN 'BASIC' THEN 100 ELSE 10 END FROM dbo.PayComponent WHERE Code IN ('BASIC','PT');
  UPDATE dbo.PayrollRun SET Status = 'Locked', ApprovedBy = @u2, ApprovedAt = SYSUTCDATETIME() WHERE PayrollRunId = @run;
  INSERT @r VALUES ('DB-14', 'Door access without work blocks the lock', 'FAIL', N'Payroll was locked'); ROLLBACK;
END TRY BEGIN CATCH IF @@TRANCOUNT > 0 ROLLBACK; INSERT @r VALUES ('DB-14', 'Door access without work blocks the lock', IIF(ERROR_NUMBER() = 50006,'PASS','FAIL'), LEFT(ERROR_MESSAGE(),400)); END CATCH;

BEGIN TRY BEGIN TRAN;
  INSERT dbo.AppUser (LoginName, PasswordHash, Role) VALUES (N'test.one', N'not-a-login', 'PayrollOfficer'); SET @u1 = SCOPE_IDENTITY();
  INSERT dbo.AppUser (LoginName, PasswordHash, Role) VALUES (N'test.two', N'not-a-login', 'PayrollOfficer'); SET @u2 = SCOPE_IDENTITY();
  UPDATE dbo.Employee SET IsDeleted = 1 WHERE EmployeeId <> @emp;
  INSERT dbo.Attendance (EmployeeId, PayMonth, PaidDays, UnpaidDays, NonWorkingDays, AccessDays, WorkLoginDays) VALUES (@emp, '2030-01-01', 31, 0, 8, 23, 0);
  INSERT dbo.PayrollRun (PayMonth, PreparedBy) VALUES ('2030-01-01', @u1); SET @run = SCOPE_IDENTITY();
  INSERT dbo.Payslip (PayrollRunId, EmployeeId, PaidDays, GrossPay, WageBase, TotalDeductions, NetPay, EmployerCost) VALUES (@run, @emp, 31, 100, 100, 10, 90, 100); SET @slip = SCOPE_IDENTITY();
  INSERT dbo.PayslipLine (PayslipId, PayComponentId, BaseAmount, Amount) SELECT @slip, PayComponentId, 100, CASE Code WHEN 'BASIC' THEN 100 ELSE 10 END FROM dbo.PayComponent WHERE Code IN ('BASIC','PT');
  INSERT dbo.AttendanceReview (AttendanceId, ExceptionType, DaysReviewed, Note, ReviewedBy)
  SELECT AttendanceId, ExceptionType, Days, N'Training week, register checked', @u1 FROM dbo.AttendanceException WHERE EmployeeId = @emp AND PayMonth = '2030-01-01';
  UPDATE dbo.PayrollRun SET Status = 'Locked', ApprovedBy = @u2, ApprovedAt = SYSUTCDATETIME() WHERE PayrollRunId = @run;
  INSERT @r VALUES ('DB-15', 'A review by the preparer does not count', 'FAIL', N'Payroll was locked'); ROLLBACK;
END TRY BEGIN CATCH IF @@TRANCOUNT > 0 ROLLBACK; INSERT @r VALUES ('DB-15', 'A review by the preparer does not count', IIF(ERROR_NUMBER() = 50006,'PASS','FAIL'), LEFT(ERROR_MESSAGE(),400)); END CATCH;

BEGIN TRY BEGIN TRAN;
  INSERT dbo.AppUser (LoginName, PasswordHash, Role) VALUES (N'test.one', N'not-a-login', 'PayrollOfficer'); SET @u1 = SCOPE_IDENTITY();
  INSERT dbo.AppUser (LoginName, PasswordHash, Role) VALUES (N'test.two', N'not-a-login', 'PayrollOfficer'); SET @u2 = SCOPE_IDENTITY();
  UPDATE dbo.Employee SET IsDeleted = 1 WHERE EmployeeId <> @emp;
  INSERT dbo.Attendance (EmployeeId, PayMonth, PaidDays, UnpaidDays, NonWorkingDays, AccessDays, WorkLoginDays) VALUES (@emp, '2030-01-01', 31, 0, 8, 23, 0);
  INSERT dbo.PayrollRun (PayMonth, PreparedBy) VALUES ('2030-01-01', @u1); SET @run = SCOPE_IDENTITY();
  INSERT dbo.Payslip (PayrollRunId, EmployeeId, PaidDays, GrossPay, WageBase, TotalDeductions, NetPay, EmployerCost) VALUES (@run, @emp, 31, 100, 100, 10, 90, 100); SET @slip = SCOPE_IDENTITY();
  INSERT dbo.PayslipLine (PayslipId, PayComponentId, BaseAmount, Amount) SELECT @slip, PayComponentId, 100, CASE Code WHEN 'BASIC' THEN 100 ELSE 10 END FROM dbo.PayComponent WHERE Code IN ('BASIC','PT');
  INSERT dbo.AttendanceReview (AttendanceId, ExceptionType, DaysReviewed, Note, ReviewedBy)
  SELECT AttendanceId, ExceptionType, Days, N'Training week, register checked', @u2 FROM dbo.AttendanceException WHERE EmployeeId = @emp AND PayMonth = '2030-01-01';
  UPDATE dbo.PayrollRun SET Status = 'Locked', ApprovedBy = @u2, ApprovedAt = SYSUTCDATETIME() WHERE PayrollRunId = @run;
  UPDATE dbo.Attendance SET WorkLoginDays = 20 WHERE EmployeeId = @emp AND PayMonth = '2030-01-01';
  INSERT @r VALUES ('DB-16', 'Reviewed payroll locks, then attendance is fixed', 'FAIL', N'Row was changed'); ROLLBACK;
END TRY BEGIN CATCH IF @@TRANCOUNT > 0 ROLLBACK; INSERT @r VALUES ('DB-16', 'Reviewed payroll locks, then attendance is fixed', IIF(ERROR_NUMBER() = 50004,'PASS','FAIL'), LEFT(ERROR_MESSAGE(),400)); END CATCH;

BEGIN TRY BEGIN TRAN;
  INSERT dbo.AppUser (LoginName, PasswordHash, Role) VALUES (N'test.one', N'not-a-login', 'PayrollOfficer'); SET @u1 = SCOPE_IDENTITY();
  INSERT dbo.AppUser (LoginName, PasswordHash, Role) VALUES (N'test.two', N'not-a-login', 'PayrollOfficer'); SET @u2 = SCOPE_IDENTITY();
  INSERT dbo.Attendance (EmployeeId, PayMonth, PaidDays, UnpaidDays, NonWorkingDays, AccessDays, WorkLoginDays) VALUES (@emp, '2030-01-01', 31, 0, 8, 23, 23);
  INSERT dbo.PayrollRun (PayMonth, PreparedBy) VALUES ('2030-01-01', @u1); SET @run = SCOPE_IDENTITY();
  INSERT dbo.Payslip (PayrollRunId, EmployeeId, PaidDays, GrossPay, WageBase, TotalDeductions, NetPay, EmployerCost) VALUES (@run, @emp, 31, 100, 100, 10, 90, 100); SET @slip = SCOPE_IDENTITY();
  INSERT dbo.PayslipLine (PayslipId, PayComponentId, BaseAmount, Amount) SELECT @slip, PayComponentId, 100, CASE Code WHEN 'BASIC' THEN 100 ELSE 10 END FROM dbo.PayComponent WHERE Code IN ('BASIC','PT');
  UPDATE dbo.PayrollRun SET Status = 'Locked', ApprovedBy = @u2, ApprovedAt = SYSUTCDATETIME() WHERE PayrollRunId = @run;
  INSERT @r VALUES ('DB-17', 'A missing employee blocks the lock', 'FAIL', N'Payroll was locked'); ROLLBACK;
END TRY BEGIN CATCH IF @@TRANCOUNT > 0 ROLLBACK; INSERT @r VALUES ('DB-17', 'A missing employee blocks the lock', IIF(ERROR_NUMBER() = 50007,'PASS','FAIL'), LEFT(ERROR_MESSAGE(),400)); END CATCH;

BEGIN TRY BEGIN TRAN;
  INSERT dbo.AppUser (LoginName, PasswordHash, Role) VALUES (N'test.one', N'not-a-login', 'PayrollOfficer'); SET @u1 = SCOPE_IDENTITY();
  INSERT dbo.AppUser (LoginName, PasswordHash, Role) VALUES (N'test.two', N'not-a-login', 'PayrollOfficer'); SET @u2 = SCOPE_IDENTITY();
  UPDATE dbo.Employee SET IsDeleted = 1 WHERE EmployeeId <> @emp;
  INSERT dbo.Attendance (EmployeeId, PayMonth, PaidDays, UnpaidDays, NonWorkingDays, AccessDays, WorkLoginDays) VALUES (@emp, '2030-01-01', 31, 0, 8, 23, 23);
  INSERT dbo.PayrollRun (PayMonth, PreparedBy) VALUES ('2030-01-01', @u1); SET @run = SCOPE_IDENTITY();
  INSERT dbo.Payslip (PayrollRunId, EmployeeId, PaidDays, GrossPay, WageBase, TotalDeductions, NetPay, EmployerCost) VALUES (@run, @emp, 31, 100, 100, 10, 90, 100); SET @slip = SCOPE_IDENTITY();
  INSERT dbo.PayslipLine (PayslipId, PayComponentId, BaseAmount, Amount) SELECT @slip, PayComponentId, 100, CASE Code WHEN 'BASIC' THEN 90 ELSE 10 END FROM dbo.PayComponent WHERE Code IN ('BASIC','PT');
  UPDATE dbo.PayrollRun SET Status = 'Locked', ApprovedBy = @u2, ApprovedAt = SYSUTCDATETIME() WHERE PayrollRunId = @run;
  INSERT @r VALUES ('DB-18', 'Totals that do not agree block the lock', 'FAIL', N'Payroll was locked'); ROLLBACK;
END TRY BEGIN CATCH IF @@TRANCOUNT > 0 ROLLBACK; INSERT @r VALUES ('DB-18', 'Totals that do not agree block the lock', IIF(ERROR_NUMBER() = 50009,'PASS','FAIL'), LEFT(ERROR_MESSAGE(),400)); END CATCH;

BEGIN TRY BEGIN TRAN;
  INSERT dbo.AppUser (LoginName, PasswordHash, Role) VALUES (N'test.one', N'not-a-login', 'PayrollOfficer'); SET @u1 = SCOPE_IDENTITY();
  INSERT dbo.AppUser (LoginName, PasswordHash, Role) VALUES (N'test.two', N'not-a-login', 'PayrollOfficer'); SET @u2 = SCOPE_IDENTITY();
  INSERT dbo.AttendanceReview (AttendanceId, ExceptionType, DaysReviewed, Note, ReviewedBy)
  SELECT AttendanceId, ExceptionType, Days, N'Approve everything', @u2 FROM dbo.AttendanceException WHERE PayMonth = '2026-11-01' AND ExceptionType <> 'PAID_AFTER_EXIT';
  INSERT @r VALUES ('DB-19', 'Exceptions cannot be approved in bulk', 'FAIL', N'Bulk approval was accepted'); ROLLBACK;
END TRY BEGIN CATCH IF @@TRANCOUNT > 0 ROLLBACK; INSERT @r VALUES ('DB-19', 'Exceptions cannot be approved in bulk', IIF(ERROR_NUMBER() = 50008,'PASS','FAIL'), LEFT(ERROR_MESSAGE(),400)); END CATCH;

BEGIN TRY BEGIN TRAN;
  INSERT dbo.AppUser (LoginName, PasswordHash, Role) VALUES (N'test.one', N'not-a-login', 'PayrollOfficer'); SET @u1 = SCOPE_IDENTITY();
  INSERT dbo.AppUser (LoginName, PasswordHash, Role) VALUES (N'test.two', N'not-a-login', 'PayrollOfficer'); SET @u2 = SCOPE_IDENTITY();
  UPDATE dbo.Employee SET IsDeleted = 1 WHERE EmployeeId <> @emp;
  UPDATE dbo.Employee SET ExitDate = '2030-01-10' WHERE EmployeeId = @emp;
  INSERT dbo.Attendance (EmployeeId, PayMonth, PaidDays, UnpaidDays, NonWorkingDays, AccessDays, WorkLoginDays) VALUES (@emp, '2030-01-01', 31, 0, 8, 23, 23);
  INSERT dbo.PayrollRun (PayMonth, PreparedBy) VALUES ('2030-01-01', @u1); SET @run = SCOPE_IDENTITY();
  INSERT dbo.Payslip (PayrollRunId, EmployeeId, PaidDays, GrossPay, WageBase, TotalDeductions, NetPay, EmployerCost) VALUES (@run, @emp, 31, 100, 100, 10, 90, 100); SET @slip = SCOPE_IDENTITY();
  INSERT dbo.PayslipLine (PayslipId, PayComponentId, BaseAmount, Amount) SELECT @slip, PayComponentId, 100, CASE Code WHEN 'BASIC' THEN 100 ELSE 10 END FROM dbo.PayComponent WHERE Code IN ('BASIC','PT');
  UPDATE dbo.PayrollRun SET Status = 'Locked', ApprovedBy = @u2, ApprovedAt = SYSUTCDATETIME() WHERE PayrollRunId = @run;
  INSERT @r VALUES ('DB-20', 'Pay after the exit date can never be accepted', 'FAIL', N'Payroll was locked'); ROLLBACK;
END TRY BEGIN CATCH IF @@TRANCOUNT > 0 ROLLBACK; INSERT @r VALUES ('DB-20', 'Pay after the exit date can never be accepted', IIF(ERROR_NUMBER() = 50006,'PASS','FAIL'), LEFT(ERROR_MESSAGE(),400)); END CATCH;

SELECT TestId, Test, Result, Detail FROM @r ORDER BY TestId;
GO
