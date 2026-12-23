using System.Text.RegularExpressions;
using Microsoft.Data.SqlClient;
using Xunit;

namespace Payroll.IntegrationTests;

/// <summary>Builds a temporary LocalDB database from the real scripts, and drops it afterwards. PayrollDb is never touched.</summary>
public sealed class LocalDbFixture : IDisposable
{
    private readonly string _server = Environment.GetEnvironmentVariable("PAYROLL_TEST_SERVER") ?? @"(localdb)\MSSQLLocalDB";
    private readonly string _database = "PayrollTest_" + Guid.NewGuid().ToString("N");

    public LocalDbFixture()
    {
        try
        {
            using var connection = Connect("master");
            foreach (var script in new[] { "01_schema.sql", "02_seed_rules.sql", "03_seed_demo.sql" })
                foreach (var batch in Batches(script))
                    Run(connection, batch);
        }
        catch { Dispose(); throw; }
    }

    public SqlConnection Open() => Connect(_database);

    /// <summary>Splits a script at its GO lines and points it at the temporary database.</summary>
    public IEnumerable<string> Batches(string script)
    {
        var sql = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "database", script)).Replace("PayrollDb", _database);
        return Regex.Split(sql, @"^\s*GO\s*$", RegexOptions.Multiline | RegexOptions.IgnoreCase).Where(b => !string.IsNullOrWhiteSpace(b));
    }

    public static void Run(SqlConnection connection, string sql)
    {
        using var command = new SqlCommand(sql, connection);
        command.ExecuteNonQuery();
    }

    public void Dispose()
    {
        SqlConnection.ClearAllPools();
        using var connection = Connect("master");
        Run(connection, $"IF DB_ID('{_database}') IS NOT NULL BEGIN ALTER DATABASE [{_database}] SET SINGLE_USER WITH ROLLBACK IMMEDIATE; DROP DATABASE [{_database}]; END");
    }

    private SqlConnection Connect(string database)
    {
        var connection = new SqlConnection($"Server={_server};Database={database};Integrated Security=true;TrustServerCertificate=true");
        connection.Open();
        return connection;
    }
}

[CollectionDefinition("LocalDB")]
public sealed class LocalDbCollection : ICollectionFixture<LocalDbFixture>;
