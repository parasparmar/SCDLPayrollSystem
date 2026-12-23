/* Pay components and dated statutory rules for tax year 2026-27 (Maharashtra).
   Check every value against the official notification before citing it. */
SET QUOTED_IDENTIFIER ON;
GO
USE PayrollDb;
GO
INSERT INTO dbo.PayComponent (Code, Name, Type, IsExcludedFromWages) VALUES
('BASIC',      N'Basic pay',                    'Earning',   0),
('HRA',        N'House rent allowance',         'Earning',   1),
('CONVEYANCE', N'Conveyance allowance',         'Earning',   1),
('PF_EE',      N'Provident fund',               'Deduction', 0),
('ESI_EE',     N'Employee State Insurance',     'Deduction', 0),
('PT',         N'Professional tax',             'Deduction', 0),
('TDS',        N'Income tax (TDS)',             'Deduction', 0),
('PF_ER',      N'Employer provident fund',      'Employer',  0),
('PENSION_ER', N'Employer pension (EPS)',       'Employer',  0),
('EDLI_ER',    N'Employer PF insurance (EDLI)', 'Employer',  0),
('ADMIN_ER',   N'PF administration charge',     'Employer',  0),
('ESI_ER',     N'Employer ESI',                 'Employer',  0);

INSERT INTO dbo.StatutoryRate (RuleCode, Value, EffectiveFrom, EffectiveTo) VALUES
('PF_EMPLOYEE_RATE',       12.0000, '2026-04-01', NULL),
('PF_EMPLOYER_RATE',       12.0000, '2026-04-01', NULL),
('PENSION_RATE',            8.3300, '2026-04-01', NULL),
('EDLI_RATE',               0.5000, '2026-04-01', NULL),
('PF_ADMIN_RATE',           0.5000, '2026-04-01', NULL),
('PF_CEILING',          15000.0000, '2026-04-01', '2026-09-16'),
('PF_CEILING',          25000.0000, '2026-09-17', NULL),
('ESI_EMPLOYEE_RATE',       0.7500, '2026-04-01', NULL),
('ESI_EMPLOYER_RATE',       3.2500, '2026-04-01', NULL),
('ESI_CEILING',         21000.0000, '2026-04-01', NULL),
('WAGE_EXCLUSION_LIMIT',   50.0000, '2026-04-01', NULL),
('STANDARD_DEDUCTION',  75000.0000, '2026-04-01', NULL),
('REBATE_INCOME_LIMIT', 1200000.0000, '2026-04-01', NULL),
('REBATE_MAXIMUM',      60000.0000, '2026-04-01', NULL),
('CESS_RATE',               4.0000, '2026-04-01', NULL);

INSERT INTO dbo.StatutorySlab (RuleCode, Gender, FromAmount, ToAmount, Rate, FixedAmount, FebruaryAmount, EffectiveFrom, EffectiveTo) VALUES
('PROFESSIONAL_TAX', 'M',       0,    7500,  0,   0, NULL, '2026-04-01', NULL),
('PROFESSIONAL_TAX', 'M',    7500,   10000,  0, 175, NULL, '2026-04-01', NULL),
('PROFESSIONAL_TAX', 'M',   10000,    NULL,  0, 200,  300, '2026-04-01', NULL),
('PROFESSIONAL_TAX', 'F',       0,   25000,  0,   0, NULL, '2026-04-01', NULL),
('PROFESSIONAL_TAX', 'F',   25000,    NULL,  0, 200,  300, '2026-04-01', NULL),
('INCOME_TAX', NULL,       0,  400000,  0, 0, NULL, '2026-04-01', NULL),
('INCOME_TAX', NULL,  400000,  800000,  5, 0, NULL, '2026-04-01', NULL),
('INCOME_TAX', NULL,  800000, 1200000, 10, 0, NULL, '2026-04-01', NULL),
('INCOME_TAX', NULL, 1200000, 1600000, 15, 0, NULL, '2026-04-01', NULL),
('INCOME_TAX', NULL, 1600000, 2000000, 20, 0, NULL, '2026-04-01', NULL),
('INCOME_TAX', NULL, 2000000, 2400000, 25, 0, NULL, '2026-04-01', NULL),
('INCOME_TAX', NULL, 2400000,    NULL, 30, 0, NULL, '2026-04-01', NULL);
GO
