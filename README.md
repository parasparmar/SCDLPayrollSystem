# Payroll Management System

A payroll web application, calculation engine and SQL Server LocalDB database for a fictitious Maharashtra company. All data is dummy data.

## You need

- .NET 10 SDK (Visual Studio 2026, or VS Code). For Visual Studio 2022, change `net10.0` to `net8.0` in `Directory.Build.props` and `10.0.x` to `8.0.x` in `azure-pipelines.yml`; .NET 8 is out of support, so .NET 10 is preferred.
- SQL Server Express LocalDB (part of the Visual Studio data workload) and `sqlcmd`

## Create the database

Run these from this folder in a terminal:

```
sqllocaldb start MSSQLLocalDB
sqlcmd -S "(localdb)\MSSQLLocalDB" -b -i database\01_schema.sql
sqlcmd -S "(localdb)\MSSQLLocalDB" -b -i database\02_seed_rules.sql
sqlcmd -S "(localdb)\MSSQLLocalDB" -b -i database\03_seed_demo.sql
sqlcmd -S "(localdb)\MSSQLLocalDB" -b -i database\04_verify.sql
```

The last command should list twenty checks, all PASS. To start again, or if you created an earlier version, run this first:

```
sqlcmd -S "(localdb)\MSSQLLocalDB" -Q "DROP DATABASE PayrollDb"
```

## Run the application

```
dotnet run --project src\Payroll.Web
```

Open http://localhost:5080. The first visit asks you to choose passwords for `demo.officer1` and `demo.officer2`. You need both: one prepares a payroll and the other approves it. Use a second browser, or a private window, to stay signed in as both.

**Demonstration:** calculate April to October in order as one officer and lock each month as the other. Then do November, which has seven exceptions.

## Run the tests

```
dotnet test tests\Payroll.UnitTests
dotnet test tests\Payroll.IntegrationTests
```

Integration tests create a temporary database and drop it afterwards. They never touch `PayrollDb`.

## Folders

| Folder | Contents |
|---|---|
| `database` | Schema, statutory rules, dummy data and database checks |
| `src/Payroll.Core` | Payroll calculation, with no database code |
| `src/Payroll.Data` | All database reads and changes, with the audit trail |
| `src/Payroll.Web` | Razor Pages screens |
| `tests` | Unit and integration tests |
| `azure-pipelines.yml` | Build and test pipeline |

## Controls before payroll is locked

1. **Nobody is missing.** Every active employee needs a payslip.
2. **Every exception is reviewed.** Paid days are compared with work-system logins, weekly offs and approved leave. Door access alone does not support a paid day. Each exception needs its own reason, from someone other than the preparer, and bulk approval is refused.
3. **Pay stops at the exit date.** Paid days after it must be corrected. They cannot be accepted.
4. **Totals reconcile.** Employees, paid days, gross, deductions, net pay and employer cost are each worked out twice.

Any payroll officer can prepare or approve, but not both for the same payroll. November 2026 holds one example of each exception.

## Known limitations

- An employee whose wages cross the ESI limit leaves ESI at once, not at the end of the contribution period.
- Income tax covers the new regime only, without surcharge, marginal relief or income from a previous employer.
- Tax slabs are shown on the Rules page but changed by script.
- There is no forgotten-password page.
- Joining dates and pay rises must fall on the first of a month.
- Access and login days are entered as monthly totals. There is no live link to access or dialler systems.
- The minimum monthly PF administration charge for a whole company is not applied.
