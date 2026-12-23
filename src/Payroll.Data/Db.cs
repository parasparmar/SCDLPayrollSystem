using System.Data.Common;
using Payroll.Core;

namespace Payroll.Data;

/// <summary>A thin layer over ADO.NET. Values are always passed as parameters, never joined into SQL.</summary>
public sealed class Db(DbConnection connection)
{
    private DbTransaction? _transaction;

    public List<T> Query<T>(string sql, Func<DbDataReader, T> map, params (string, object?)[] parameters)
    {
        using var command = Command(sql, parameters);
        using var reader = command.ExecuteReader();
        var rows = new List<T>();
        while (reader.Read()) rows.Add(map(reader));
        return rows;
    }

    public int Execute(string sql, params (string, object?)[] parameters)
    {
        using var command = Command(sql, parameters);
        return command.ExecuteNonQuery();
    }

    /// <summary>Runs an UPDATE that must change something.</summary>
    public void Change(string sql, params (string, object?)[] parameters)
    {
        if (Execute(sql, parameters) == 0) throw new PayrollException("The record was not found, or can no longer be changed.");
    }

    public long Insert(string sql, params (string, object?)[] parameters)
    {
        using var command = Command(sql + "; SELECT CAST(SCOPE_IDENTITY() AS BIGINT);", parameters);
        return command.ExecuteScalar() is long id ? id : throw new PayrollException("The record could not be saved.");
    }

    /// <summary>Saves everything in <paramref name="work"/>, or nothing.</summary>
    public T InTransaction<T>(Func<T> work)
    {
        if (_transaction is not null) return work();
        using var transaction = connection.BeginTransaction();
        _transaction = transaction;
        try
        {
            var result = work();
            transaction.Commit();
            return result;
        }
        finally { _transaction = null; }
    }

    public void InTransaction(Action work) => InTransaction(() => { work(); return 0; });

    /// <summary>Records who changed what. Call it in the same transaction as the change.</summary>
    public void Audit(long userId, string table, long recordId, string action, string details) =>
        Execute("INSERT INTO dbo.AuditLog (AppUserId, TableName, RecordId, Action, Details) VALUES (@user, @table, @record, @action, @details)",
            ("@user", userId), ("@table", table), ("@record", recordId), ("@action", action), ("@details", details));

    private DbCommand Command(string sql, (string Name, object? Value)[] parameters)
    {
        var command = connection.CreateCommand();
        command.CommandText = sql;
        command.Transaction = _transaction;
        foreach (var (name, value) in parameters)
        {
            var parameter = command.CreateParameter();
            parameter.ParameterName = name;
            parameter.Value = value is DateOnly d ? d.ToDateTime(TimeOnly.MinValue) : value ?? DBNull.Value;
            command.Parameters.Add(parameter);
        }
        return command;
    }
}

public static class ReaderExtensions
{
    public static DateOnly Date(this DbDataReader r, int i) => DateOnly.FromDateTime(r.GetDateTime(i));
    public static DateOnly? DateOrNull(this DbDataReader r, int i) => r.IsDBNull(i) ? null : r.Date(i);
    public static decimal? DecimalOrNull(this DbDataReader r, int i) => r.IsDBNull(i) ? null : r.GetDecimal(i);
    public static string? TextOrNull(this DbDataReader r, int i) => r.IsDBNull(i) ? null : r.GetString(i);
    public static long? IdOrNull(this DbDataReader r, int i) => r.IsDBNull(i) ? null : r.GetInt64(i);
}
