/* Dummy data for a fictitious company. No real person, PAN or UAN is used.
   Attendance runs April-November 2026; December is left for you to enter in the application. */
SET QUOTED_IDENTIFIER ON;
GO
USE PayrollDb;
GO
INSERT INTO dbo.Department (Name) VALUES (N'Software'), (N'Operations'), (N'Human Resources'), (N'Accounts');

INSERT INTO dbo.Employee (DepartmentId, EmployeeCode, FullName, Gender, Pan, Uan, JoinDate, IsPfMember, IsPensionMember, IsEsiCovered)
SELECT d.DepartmentId, v.Code, v.FullName, v.Gender, v.Pan, v.Uan, v.JoinDate, v.Pf, v.Pension, v.Esi
FROM (VALUES
 (N'Software',        'E001', N'Demo Employee One',   'M', 'AAAPA0001A', '100000000001', '2024-04-01', 1, 1, 1),
 (N'Software',        'E002', N'Demo Employee Two',   'M', 'AAAPA0002B', '100000000002', '2022-06-01', 1, 0, 0),
 (N'Software',        'E003', N'Demo Employee Three', 'F', 'AAAPA0003C', '100000000003', '2023-01-01', 1, 1, 0),
 (N'Software',        'E004', N'Demo Employee Four',  'M', 'AAAPA0004D', '100000000004', '2025-07-01', 1, 1, 0),
 (N'Operations',      'E005', N'Demo Employee Five',  'F', 'AAAPA0005E', '100000000005', '2025-02-01', 1, 1, 1),
 (N'Operations',      'E006', N'Demo Employee Six',   'M', 'AAAPA0006F', '100000000006', '2024-09-01', 1, 1, 1),
 (N'Operations',      'E007', N'Demo Trainee Seven',  'M', 'AAAPA0007G', NULL,           '2026-07-01', 0, 0, 0),
 (N'Human Resources', 'E008', N'Demo Employee Eight', 'F', 'AAAPA0008H', '100000000008', '2021-11-01', 1, 1, 0),
 (N'Accounts',        'E009', N'Demo Employee Nine',  'M', 'AAAPA0009J', '100000000009', '2020-03-01', 1, 0, 0),
 (N'Accounts',        'E010', N'Demo Employee Ten',   'F', 'AAAPA0010K', '100000000010', '2026-07-01', 1, 1, 0)
) v (Dept, Code, FullName, Gender, Pan, Uan, JoinDate, Pf, Pension, Esi)
JOIN dbo.Department d ON d.Name = v.Dept;

/* E004 has a pay rise from 1 October 2026, to show dated salary structures. */
INSERT INTO dbo.SalaryStructure (EmployeeId, EffectiveFrom, EffectiveTo)
SELECT EmployeeId,
       CASE WHEN JoinDate > '2026-04-01' THEN JoinDate ELSE '2026-04-01' END,
       CASE WHEN EmployeeCode = 'E004' THEN '2026-09-30' ELSE NULL END
FROM dbo.Employee;
INSERT INTO dbo.SalaryStructure (EmployeeId, EffectiveFrom, EffectiveTo)
SELECT EmployeeId, '2026-10-01', NULL FROM dbo.Employee WHERE EmployeeCode = 'E004';

INSERT INTO dbo.SalaryStructureLine (SalaryStructureId, PayComponentId, MonthlyAmount)
SELECT s.SalaryStructureId, c.PayComponentId, v.Amount
FROM (VALUES
 ('E001','2026-04-01','BASIC', 18000), ('E001','2026-04-01','HRA', 14000), ('E001','2026-04-01','CONVEYANCE',  8000),
 ('E002','2026-04-01','BASIC', 75000), ('E002','2026-04-01','HRA', 50000), ('E002','2026-04-01','CONVEYANCE', 25000),
 ('E003','2026-04-01','BASIC', 45000), ('E003','2026-04-01','HRA', 25000), ('E003','2026-04-01','CONVEYANCE', 10000),
 ('E004','2026-04-01','BASIC', 30000), ('E004','2026-04-01','HRA', 20000), ('E004','2026-04-01','CONVEYANCE',  5000),
 ('E004','2026-10-01','BASIC', 35000), ('E004','2026-10-01','HRA', 22000), ('E004','2026-10-01','CONVEYANCE',  6000),
 ('E005','2026-04-01','BASIC', 14000), ('E005','2026-04-01','HRA',  7000), ('E005','2026-04-01','CONVEYANCE',  3000),
 ('E006','2026-04-01','BASIC', 16000), ('E006','2026-04-01','HRA',  8000), ('E006','2026-04-01','CONVEYANCE',  2000),
 ('E007','2026-07-01','BASIC',  9500),
 ('E008','2026-04-01','BASIC', 25000), ('E008','2026-04-01','HRA', 12000), ('E008','2026-04-01','CONVEYANCE',  5000),
 ('E009','2026-04-01','BASIC', 65000), ('E009','2026-04-01','HRA', 40000), ('E009','2026-04-01','CONVEYANCE', 15000),
 ('E010','2026-07-01','BASIC', 22000), ('E010','2026-07-01','HRA', 10000), ('E010','2026-07-01','CONVEYANCE',  4000)
) v (Code, StartsOn, Component, Amount)
JOIN dbo.Employee e ON e.EmployeeCode = v.Code
JOIN dbo.SalaryStructure s ON s.EmployeeId = e.EmployeeId AND s.EffectiveFrom = v.StartsOn
JOIN dbo.PayComponent c ON c.Code = v.Component;

/* These two accounts have no usable password. The application sets one at first run. */
INSERT INTO dbo.AppUser (LoginName, PasswordHash, Role) VALUES (N'demo.officer1', N'*', 'PayrollOfficer'), (N'demo.officer2', N'*', 'PayrollOfficer');

/* Full attendance, with door access and work logins on every working day. */
INSERT INTO dbo.Attendance (EmployeeId, PayMonth, PaidDays, UnpaidDays, NonWorkingDays, AccessDays, WorkLoginDays)
SELECT e.EmployeeId, m.PayMonth, DAY(EOMONTH(m.PayMonth)), 0, m.WeeklyOffs,
       DAY(EOMONTH(m.PayMonth)) - m.WeeklyOffs, DAY(EOMONTH(m.PayMonth)) - m.WeeklyOffs
FROM dbo.Employee e
CROSS JOIN (VALUES ('2026-04-01', 8),('2026-05-01',10),('2026-06-01', 8),('2026-07-01', 8),
                   ('2026-08-01',10),('2026-09-01', 8),('2026-10-01', 9),('2026-11-01', 9)) m (PayMonth, WeeklyOffs)
WHERE e.JoinDate <= m.PayMonth;

/* Approved leave. */
INSERT INTO dbo.LeaveEntry (EmployeeId, PayMonth, LeaveType, Days, Reason, RecordedBy, ApprovedBy)
SELECT e.EmployeeId, v.PayMonth, v.LeaveType, v.Days, v.Reason, o.AppUserId, a.AppUserId
FROM (VALUES
 ('E003','2026-06-01','Unpaid', 2.0, N'Personal leave'),
 ('E006','2026-10-01','Unpaid', 1.5, N'Personal leave'),
 ('E008','2026-07-01','Paid',   5.0, N'Family leave'),
 ('E008','2026-08-01','Paid',   5.0, N'Family leave'),
 ('E008','2026-09-01','Paid',   5.0, N'Family leave'),
 ('E008','2026-10-01','Paid',   5.0, N'Family leave'),
 ('E008','2026-11-01','Paid',   5.0, N'Family leave'),
 ('E009','2026-11-01','Unpaid', 2.0, N'Personal leave'),
 ('E006','2026-11-01','Paid',   5.0, N'Marked as leave on days without a card swipe')
) v (Code, PayMonth, LeaveType, Days, Reason)
JOIN dbo.Employee e ON e.EmployeeCode = v.Code
JOIN dbo.AppUser o ON o.LoginName = N'demo.officer1'
JOIN dbo.AppUser a ON a.LoginName = N'demo.officer2';

/* Nobody swipes in or logs in while on leave. */
UPDATE dbo.Attendance SET
    AccessDays    = AccessDays    - (SELECT SUM(l.Days) FROM dbo.LeaveEntry l WHERE l.EmployeeId = dbo.Attendance.EmployeeId AND l.PayMonth = dbo.Attendance.PayMonth),
    WorkLoginDays = WorkLoginDays - (SELECT SUM(l.Days) FROM dbo.LeaveEntry l WHERE l.EmployeeId = dbo.Attendance.EmployeeId AND l.PayMonth = dbo.Attendance.PayMonth)
WHERE EXISTS (SELECT 1 FROM dbo.LeaveEntry l WHERE l.EmployeeId = dbo.Attendance.EmployeeId AND l.PayMonth = dbo.Attendance.PayMonth);

/* Unpaid leave correctly debited, including a half day. */
UPDATE dbo.Attendance SET PaidDays = 28, UnpaidDays = 2
WHERE PayMonth = '2026-06-01' AND EmployeeId = (SELECT EmployeeId FROM dbo.Employee WHERE EmployeeCode = 'E003');
UPDATE dbo.Attendance SET PaidDays = 29.5, UnpaidDays = 1.5
WHERE PayMonth = '2026-10-01' AND EmployeeId = (SELECT EmployeeId FROM dbo.Employee WHERE EmployeeCode = 'E006');

/* November 2026 holds one example of each exception:
   E003 left on 15 November but is marked present all month.
   E005 has six paid days with no swipe, login or leave behind them.
   E006 has resigned: the card is swiped, no work is done, and the other days are marked as leave.
   E007 is paid with no activity at all.
   E008 is four days over the yearly leave balance.
   E009 had two days of unpaid leave approved but not debited. */
UPDATE dbo.Employee SET ExitDate = '2026-11-15' WHERE EmployeeCode = 'E003';
UPDATE dbo.Employee SET ResignationDate = '2026-11-01', ExitDate = '2027-01-31' WHERE EmployeeCode = 'E006';
UPDATE dbo.Attendance SET AccessDays = 10, WorkLoginDays = 10
WHERE PayMonth = '2026-11-01' AND EmployeeId = (SELECT EmployeeId FROM dbo.Employee WHERE EmployeeCode = 'E003');
UPDATE dbo.Attendance SET AccessDays = 15, WorkLoginDays = 15
WHERE PayMonth = '2026-11-01' AND EmployeeId = (SELECT EmployeeId FROM dbo.Employee WHERE EmployeeCode = 'E005');
UPDATE dbo.Attendance SET WorkLoginDays = 0
WHERE PayMonth = '2026-11-01' AND EmployeeId = (SELECT EmployeeId FROM dbo.Employee WHERE EmployeeCode = 'E006');
UPDATE dbo.Attendance SET AccessDays = 0, WorkLoginDays = 0
WHERE PayMonth = '2026-11-01' AND EmployeeId = (SELECT EmployeeId FROM dbo.Employee WHERE EmployeeCode = 'E007');
GO
